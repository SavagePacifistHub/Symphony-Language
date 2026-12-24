using System.Globalization;
using System.Numerics;
using System.Text.Json;

namespace Symphony.Language;

/// <summary>A bounded, explicitly opted-in FP32 vector kernel. It does not execute existing
/// descriptive equations, allocate model tensors, perform training or invoke tools.</summary>
public static class SymphonyKernel
{
    public const int MaximumInputBytes = 8 * 1024 * 1024;
    public const int MaximumElements = 262_144;
    public const int MaximumTotalElements = 4_194_304;
    private const int MaximumBindings = 256;
    private const int MaximumOperations = 128;
    private const int MaximumOutputs = 16;

    public enum Operator
    {
        ADD, SUBTRACT, MULTIPLY, DIVIDE, MAXIMUM, MINIMUM, NEGATE, ABS, RELU, SQRT,
        EXP, LOG, SIGMOID, TANH, SUM, MEAN, L2_NORM, DOT, STABLE_SOFTMAX, CLAMP,
        GATHER, CROSS_ENTROPY, ONE_HOT, MATMUL
    }
    private sealed record Step(int Destination, Operator Operation, int[] Operands, int Line);
    public sealed class Plan
    {
        internal readonly Dictionary<string,int> Inputs = new(StringComparer.Ordinal);
        internal readonly Dictionary<string,int> Outputs = new(StringComparer.Ordinal);
        internal readonly Dictionary<int,float> Constants = new();
        private readonly List<Step> steps = new();
        internal int Slots;
        internal void AddStep(int destination, Operator op, int[] operands, int line) =>
            steps.Add(new Step(destination,op,operands,line));
        internal int OperationCount => steps.Count;

        public Dictionary<string,float[]> Execute(ReadOnlyMemory<byte> json)
        {
            if (json.Length is 0 or > MaximumInputBytes) throw new FormatException("Kernel input JSON exceeds its byte limit.");
            var slots = new float[Slots][];
            int allocated = 0;
            void Charge(int count)
            {
                if (count < 1 || count > MaximumElements || count > MaximumTotalElements - allocated)
                    throw new FormatException("Kernel element budget exceeded.");
                allocated += count;
            }
            try
            {
                using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 4 });
                if (document.RootElement.ValueKind != JsonValueKind.Object)
                    throw new FormatException("Kernel input must be a JSON object.");
                foreach (var property in document.RootElement.EnumerateObject())
                {
                    if (!Inputs.TryGetValue(property.Name, out var slot) || slots[slot] is not null)
                        throw new FormatException("Unknown or duplicate kernel input.");
                    int count = property.Value.ValueKind == JsonValueKind.Array ? property.Value.GetArrayLength() : 1;
                    Charge(count);
                    var values = new float[count];
                    if (property.Value.ValueKind == JsonValueKind.Array)
                    {
                        int i = 0;
                        foreach (var element in property.Value.EnumerateArray()) values[i++] = Number(element);
                    }
                    else values[0] = Number(property.Value);
                    slots[slot] = values;
                }
            }
            catch (JsonException exception) { throw new FormatException("Invalid kernel input JSON.",exception); }
            foreach (var slot in Inputs.Values)
                if (slots[slot] is null) throw new FormatException("Missing kernel input.");
            foreach (var (slot,value) in Constants) { Charge(1); slots[slot] = [value]; }

            long matrixTerms=0;
            foreach (var step in steps)
            {
                try
                {
                    var a = slots[step.Operands[0]];
                    var b = step.Operands.Length > 1 ? slots[step.Operands[1]] : null;
                    var c = step.Operands.Length > 2 ? slots[step.Operands[2]] : null;
                    int count;
                    if(step.Operation==Operator.MATMUL)
                    {
                        int rows=Index(Scalar(c!),MaximumElements+1);
                        int inner=Index(Scalar(slots[step.Operands[3]]),MaximumElements+1);
                        int columns=Index(Scalar(slots[step.Operands[4]]),MaximumElements+1);
                        if(rows==0||inner==0||columns==0||(long)rows*inner!=a.Length||
                            (long)inner*columns!=b!.Length||(long)rows*columns>MaximumElements)
                            throw new FormatException("Invalid MATMUL shapes.");
                        matrixTerms+=(long)rows*inner*columns;
                        if(matrixTerms>134_217_728) throw new FormatException("MATMUL work budget exceeded.");
                        count=rows*columns;
                        Charge(count);
                        var matrix=new float[count];
                        SymphonyCpuMath.MatMul(a,b,matrix,rows,inner,columns,1);
                        RequireFinite(matrix);
                        slots[step.Destination]=matrix;
                        continue;
                    }
                    count = OutputCount(step.Operation,a,b,c);
                    Charge(count);
                    var result = new float[count];
                    Calculate(step.Operation,a,b,c,result);
                    RequireFinite(result);
                    slots[step.Destination] = result;
                }
                catch (FormatException error) { throw new FormatException($"Symphony line {step.Line}: {error.Message}",error); }
            }
            var output = new Dictionary<string,float[]>(Outputs.Count,StringComparer.Ordinal);
            foreach (var (name,slot) in Outputs) output.Add(name,slots[slot]);
            return output;
        }
    }

    public static Plan? Compile(IReadOnlyList<SymphonySourceLine> body)
    {
        var plan = new Plan();
        var names = new Dictionary<string,int>(StringComparer.Ordinal);
        bool hasKernel = false;
        int Define(string name, SymphonySourceLine line)
        {
            if (name.Length is < 1 or > 64 || !char.IsAsciiLetter(name[0]) ||
                !name.All(c => char.IsAsciiLetterOrDigit(c) || c == '_') ||
                names.Count >= MaximumBindings || !names.TryAdd(name,plan.Slots))
                throw Error(line,"expected a unique kernel identifier within binding limits");
            return plan.Slots++;
        }
        int Lookup(string name, SymphonySourceLine line) =>
            names.TryGetValue(name,out var slot) ? slot : throw Error(line,"unknown or forward kernel reference");
        foreach (var line in body)
        {
            if (!string.Equals(line.Stave,"kernel",StringComparison.OrdinalIgnoreCase)) continue;
            hasKernel = true;
            var t=line.Tokens;
            switch (t[0])
            {
                case "stave": case "endstave": break;
                case "input" when t.Count==2:
                    plan.Inputs.Add(t[1],Define(t[1],line));
                    break;
                case "constant" when t.Count==3:
                    if (!float.TryParse(t[2],NumberStyles.Float,CultureInfo.InvariantCulture,out var number) || !float.IsFinite(number))
                        throw Error(line,"constant must be a finite FP32 number");
                    plan.Constants.Add(Define(t[1],line),number);
                    break;
                case "equation" when t.Count>=4:
                    if (!Enum.TryParse<Operator>(t[2],true,out var op) || !Enum.IsDefined(op) ||
                        !string.Equals(op.ToString(),t[2],StringComparison.OrdinalIgnoreCase) ||
                        t.Count != 3+Arity(op) || plan.OperationCount >= MaximumOperations)
                        throw Error(line,"unknown kernel operator, wrong arity, or operation limit exceeded");
                    var references = new int[t.Count-3];
                    for (int i=0;i<references.Length;i++) references[i]=Lookup(t[i+3],line);
                    plan.AddStep(Define(t[1],line),op,references,line.Line);
                    break;
                case "emit" when t.Count==2:
                    if (plan.Outputs.Count >= MaximumOutputs || !plan.Outputs.TryAdd(t[1],Lookup(t[1],line)))
                        throw Error(line,"duplicate kernel output or output limit exceeded");
                    break;
                default: throw Error(line,"invalid kernel declaration");
            }
        }
        if (!hasKernel) return null;
        if (plan.Outputs.Count==0) throw new FormatException("Kernel requires at least one emit declaration.");
        return plan;
    }

    private static int Arity(Operator op) => op switch
    {
        Operator.CLAMP => 3,
        Operator.MATMUL => 5,
        Operator.ADD or Operator.SUBTRACT or Operator.MULTIPLY or Operator.DIVIDE or
        Operator.MAXIMUM or Operator.MINIMUM or Operator.DOT or Operator.GATHER or
        Operator.CROSS_ENTROPY or Operator.ONE_HOT => 2,
        _ => 1
    };
    private static float Number(JsonElement element)=>
        element.ValueKind==JsonValueKind.Number && element.TryGetSingle(out var value) && float.IsFinite(value)
        ? value : throw new FormatException("Expected a finite FP32 input number.");
    private static int Index(float f,int exclusive)
    {
        if (!float.IsFinite(f) || f < 0 || f >= exclusive || f != MathF.Truncate(f))
            throw new FormatException("Kernel index or size is outside its integer range.");
        return (int)f;
    }
    private static float Scalar(float[] values)
    {
        if (values.Length != 1) throw new FormatException("Expected a scalar operand.");
        return values[0];
    }
    private static int BroadcastLength(float[] a,float[] b)
    {
        if (a.Length != b.Length && a.Length != 1 && b.Length != 1)
            throw new FormatException("Vector lengths must match or one operand must be scalar.");
        return Math.Max(a.Length,b.Length);
    }
    private static int OutputCount(Operator op,float[] a,float[]? b,float[]? c) => op switch
    {
        Operator.SUM or Operator.MEAN or Operator.L2_NORM or Operator.DOT or Operator.CROSS_ENTROPY => 1,
        Operator.GATHER => b!.Length,
        Operator.ONE_HOT => Index(Scalar(b!),MaximumElements+1),
        Operator.CLAMP => a.Length,
        Operator.ADD or Operator.SUBTRACT or Operator.MULTIPLY or Operator.DIVIDE or
        Operator.MAXIMUM or Operator.MINIMUM => BroadcastLength(a,b!),
        _ => a.Length
    };

    private static void RequireFinite(float[] values)
    {
        int i=0;
        if (Vector.IsHardwareAccelerated)
        {
            var max = new Vector<float>(float.MaxValue);
            for (;i<=values.Length-Vector<float>.Count;i+=Vector<float>.Count)
                if (!Vector.LessThanOrEqualAll(Vector.Abs(new Vector<float>(values,i)),max))
                    throw new FormatException("Kernel generated a non-finite result.");
        }
        for (;i<values.Length;i++)
            if (!float.IsFinite(values[i])) throw new FormatException("Kernel generated a non-finite result.");
    }

    private static void Calculate(Operator op,float[] a,float[]? b,float[]? c,float[] result)
    {
        switch(op)
        {
            case Operator.ADD: case Operator.SUBTRACT: case Operator.MULTIPLY: case Operator.DIVIDE:
            case Operator.MAXIMUM: case Operator.MINIMUM: Binary(op,a,b!,result); return;
            case Operator.NEGATE: case Operator.ABS: case Operator.RELU: case Operator.SQRT:
                UnaryVector(op,a,result); return;
            case Operator.EXP: case Operator.LOG: case Operator.SIGMOID: case Operator.TANH:
                for(int i=0;i<a.Length;i++) result[i]= op switch {
                    Operator.EXP => MathF.Exp(a[i]), Operator.LOG => MathF.Log(a[i]),
                    Operator.SIGMOID => a[i]>=0 ? 1f/(1f+MathF.Exp(-a[i])) : MathF.Exp(a[i])/(1f+MathF.Exp(a[i])),
                    _ => MathF.Tanh(a[i]) };
                return;
            case Operator.SUM: case Operator.MEAN: case Operator.L2_NORM:
                double sum=0;
                foreach(float v in a) sum += op==Operator.L2_NORM ? (double)v*v : v;
                result[0]=(float)(op==Operator.MEAN ? sum/a.Length : op==Operator.L2_NORM ? Math.Sqrt(sum) : sum);
                return;
            case Operator.DOT:
                if(a.Length!=b!.Length) throw new FormatException("DOT requires equal vector lengths.");
                double dot=0;
                for(int i=0;i<a.Length;i++) dot+=(double)a[i]*b[i];
                result[0]=(float)dot; return;
            case Operator.STABLE_SOFTMAX: case Operator.CROSS_ENTROPY:
                float max=a[0]; for(int i=1;i<a.Length;i++) max=Math.Max(max,a[i]);
                double expSum=0;
                for(int i=0;i<a.Length;i++)
                {
                    double exp=Math.Exp((double)a[i]-max); expSum+=exp;
                    if(op==Operator.STABLE_SOFTMAX) result[i]=(float)exp;
                }
                if(op==Operator.CROSS_ENTROPY) result[0]=(float)((double)max-a[Index(Scalar(b!),a.Length)]+Math.Log(expSum));
                else for(int i=0;i<result.Length;i++) result[i]=(float)(result[i]/expSum);
                return;
            case Operator.CLAMP:
                float lo=Scalar(b!), hi=Scalar(c!);
                if(lo>hi) throw new FormatException("CLAMP lower bound exceeds upper bound.");
                for(int i=0;i<a.Length;i++) result[i]=Math.Clamp(a[i],lo,hi);
                return;
            case Operator.GATHER:
                for(int i=0;i<b!.Length;i++) result[i]=a[Index(b[i],a.Length)];
                return;
            case Operator.ONE_HOT: result[Index(Scalar(a),result.Length)]=1; return;
            default: throw new FormatException("Unsupported kernel operator.");
        }
    }

    private static void Binary(Operator op,float[] a,float[] b,float[] result)
    {
        int i=0;
        int lanes=Vector<float>.Count;
        if (Vector.IsHardwareAccelerated)
        {
            var av = a.Length==1 ? new Vector<float>(a[0]) : default;
            var bv = b.Length==1 ? new Vector<float>(b[0]) : default;
            for(;i<=result.Length-lanes;i+=lanes)
            {
                var x=a.Length==1 ? av : new Vector<float>(a,i);
                var y=b.Length==1 ? bv : new Vector<float>(b,i);
                var r=op switch {
                    Operator.ADD=>x+y, Operator.SUBTRACT=>x-y, Operator.MULTIPLY=>x*y,
                    Operator.DIVIDE=>x/y, Operator.MAXIMUM=>Vector.Max(x,y), _=>Vector.Min(x,y)};
                r.CopyTo(result,i);
            }
        }
        for(;i<result.Length;i++)
        {
            float x=a[a.Length==1?0:i],y=b[b.Length==1?0:i];
            result[i]=op switch {
                Operator.ADD=>x+y,Operator.SUBTRACT=>x-y,Operator.MULTIPLY=>x*y,
                Operator.DIVIDE=>x/y,Operator.MAXIMUM=>Math.Max(x,y),_=>Math.Min(x,y)};
        }
    }
    private static void UnaryVector(Operator op,float[] a,float[] result)
    {
        int i=0,lanes=Vector<float>.Count;
        if(Vector.IsHardwareAccelerated)
            for(;i<=a.Length-lanes;i+=lanes)
            {
                var x=new Vector<float>(a,i);
                var r=op switch {Operator.NEGATE=>-x,Operator.ABS=>Vector.Abs(x),
                    Operator.RELU=>Vector.Max(Vector<float>.Zero,x),_=>Vector.SquareRoot(x)};
                r.CopyTo(result,i);
            }
        for(;i<a.Length;i++)
            result[i]=op switch {Operator.NEGATE=>-a[i],Operator.ABS=>MathF.Abs(a[i]),
                Operator.RELU=>Math.Max(0,a[i]),_=>MathF.Sqrt(a[i])};
    }
    private static FormatException Error(SymphonySourceLine line,string message) =>
        new($"Symphony line {line.Line}: {message}.");
}
