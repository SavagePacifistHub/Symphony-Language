using System.Text.Json;

namespace Symphony.Language;

public sealed class SymphonyNeuralData
{
    public float[][] Inputs {get;}
    public float[][]? Targets {get;}
    public SymphonyNeuralData(float[][] inputs,float[][]? targets) {Inputs=inputs;Targets=targets;}

    public static SymphonyNeuralData Parse(ReadOnlyMemory<byte> bytes,SymphonyNeuralSpec spec,bool targetsRequired)
    {
        if(bytes.Length is 0 or > SymphonyNeuralSpec.MaximumDataBytes) throw new FormatException("Neural dataset byte limit exceeded.");
        try
        {
            using var doc=JsonDocument.Parse(bytes,new JsonDocumentOptions {MaxDepth=5});
            if(doc.RootElement.ValueKind!=JsonValueKind.Object) throw new FormatException("Neural dataset must be a JSON object.");
            JsonElement input=default,target=default;
            var names=new HashSet<string>(StringComparer.Ordinal);
            foreach(var p in doc.RootElement.EnumerateObject())
            {
                if(!names.Add(p.Name)) throw new FormatException("Duplicate neural dataset field.");
                if(p.Name=="inputs") input=p.Value;
                else if(p.Name=="targets" && targetsRequired) target=p.Value;
                else throw new FormatException("Unknown or unexpected neural dataset field.");
            }
            if(input.ValueKind!=JsonValueKind.Array) throw new FormatException("Neural dataset requires inputs array.");
            int rows=input.GetArrayLength();
            if(rows<1||rows>SymphonyNeuralSpec.MaximumSamples||
                (long)rows*(spec.InputWidth+(targetsRequired?spec.OutputWidth:0))>SymphonyNeuralSpec.MaximumDataElements)
                throw new FormatException("Neural dataset shape exceeds limits.");
            var xs=ReadRows(input,rows,spec.InputWidth);
            float[][]? ys=null;
            if(targetsRequired)
            {
                ys=ReadRows(target,rows,spec.OutputWidth);
                if(spec.Loss==NeuralLoss.CrossEntropy)
                    foreach(var sample in ys)
                    {
                        double sum=0;
                        foreach(var y in sample)
                        {
                            if(y<0||y>1) throw new FormatException("Cross entropy targets must be probabilities.");
                            sum+=y;
                        }
                        if(Math.Abs(sum-1)>1e-5) throw new FormatException("Cross entropy target probabilities must sum to one.");
                    }
            }
            return new SymphonyNeuralData(xs,ys);
        }
        catch(JsonException error) {throw new FormatException("Invalid neural dataset JSON.",error);}
    }

    private static float[][] ReadRows(JsonElement value,int rows,int width)
    {
        if(value.ValueKind!=JsonValueKind.Array||value.GetArrayLength()!=rows) throw new FormatException("Neural dataset row count mismatch.");
        var result=new float[rows][];
        int i=0;
        foreach(var row in value.EnumerateArray())
        {
            if(row.ValueKind!=JsonValueKind.Array||row.GetArrayLength()!=width) throw new FormatException("Neural dataset column count mismatch.");
            var values=new float[width];
            int j=0;
            foreach(var number in row.EnumerateArray())
            {
                if(number.ValueKind!=JsonValueKind.Number||!number.TryGetSingle(out var f)||!float.IsFinite(f))
                    throw new FormatException("Neural dataset requires finite FP32 numbers.");
                values[j++]=f;
            }
            result[i++]=values;
        }
        return result;
    }
}
