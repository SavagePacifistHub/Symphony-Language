using System.Globalization;
using System.Text;
using System.Security.Cryptography;

namespace Symphony.Language;

public enum NeuralActivation { Linear, Relu, Tanh, Sigmoid, Softmax }
public enum NeuralLoss { Mse, CrossEntropy }
public enum NeuralOptimizer { Sgd, Adamw }

public sealed record NeuralLayer(string Name,int InputWidth,int Width,NeuralActivation Activation,int WeightOffset)
{
    public int BiasOffset => WeightOffset+InputWidth*Width;
}

/// <summary>Validated immutable sequential network topology and bounded training settings.</summary>
public sealed class SymphonyNeuralSpec
{
    public const int MaximumParameters=2_000_000;
    public const int MaximumDataBytes=32*1024*1024;
    public const int MaximumDataElements=4_194_304;
    public const int MaximumSamples=8192;
    public const long MaximumTrainingTerms=4_000_000_000L;
    public const int MaximumCheckpointBytes=24_000_128;
    public int InputWidth {get;}
    public int OutputWidth=>Layers[^1].Width;
    public IReadOnlyList<NeuralLayer> Layers {get;}
    public int Parameters {get;}
    public NeuralLoss Loss {get;}
    public NeuralOptimizer Optimizer {get;}
    public float LearningRate {get;}
    public float WeightDecay {get;}
    public float GradientClip {get;}
    public int Batch {get;}
    public int Epochs {get;}
    public int Seed {get;}
    public int Threads {get;}
    private SymphonyNeuralSpec(int input,List<NeuralLayer> layers,int parameters,NeuralLoss loss,NeuralOptimizer optimizer,
        float rate,float decay,float clip,int batch,int epochs,int seed,int threads)
    {
        InputWidth=input; Layers=layers.AsReadOnly(); Parameters=parameters; Loss=loss; Optimizer=optimizer;
        LearningRate=rate; WeightDecay=decay; GradientClip=clip; Batch=batch; Epochs=epochs; Seed=seed; Threads=threads;
    }
    // Deliberately excludes learning rate, epochs and thread count: a resumed run may change those.
    internal byte[] Fingerprint()
    {
        var sb=new StringBuilder();
        sb.Append(InputWidth.ToString(CultureInfo.InvariantCulture)).Append('|').Append(Optimizer).Append('|').Append(Loss);
        foreach(var layer in Layers)
            sb.Append('|').Append(layer.Name).Append(':').Append(layer.Width.ToString(CultureInfo.InvariantCulture)).Append(':').Append(layer.Activation);
        return SHA256.HashData(Encoding.ASCII.GetBytes(sb.ToString()));
    }

    public static SymphonyNeuralSpec? Compile(IReadOnlyList<SymphonySourceLine> body)
    {
        var lines=body.Where(l=>string.Equals(l.Stave,"neural",StringComparison.OrdinalIgnoreCase)).ToArray();
        if(lines.Length==0) return null;
        int input=0,parameters=0,batch=1,epochs=1,seed=1,threads=1;
        float rate=0,decay=0,clip=0;
        NeuralLoss? loss=null;
        NeuralOptimizer? optimizer=null;
        var layers=new List<NeuralLayer>();
        var names=new HashSet<string>(StringComparer.Ordinal);
        var settings=new HashSet<string>(StringComparer.Ordinal);
        foreach(var line in lines)
        {
            var t=line.Tokens;
            if(t[0] is "stave" or "endstave") continue;
            if(t[0]=="dense")
            {
                if(t.Count!=4||input==0||layers.Count>=16||!Identifier(t[1])||!names.Add(t[1])||
                   (layers.Count>0 && layers[^1].Activation==NeuralActivation.Softmax))
                    throw Error(line,"invalid dense declaration, duplicate name, missing input, or softmax before final layer");
                int width=Integer(t[2],1,4096,line);
                if(!Enum.TryParse<NeuralActivation>(t[3],true,out var activation)||!Enum.IsDefined(activation)||
                   !activation.ToString().Equals(t[3],StringComparison.OrdinalIgnoreCase)) throw Error(line,"unknown activation");
                int previous=layers.Count==0?input:layers[^1].Width;
                long next=(long)parameters+previous* (long)width+width;
                if(next>MaximumParameters) throw Error(line,"parameter ceiling exceeded");
                layers.Add(new NeuralLayer(t[1],previous,width,activation,parameters)); parameters=(int)next;
                continue;
            }
            if(t.Count!=2||!settings.Add(t[0])) throw Error(line,"invalid or duplicate neural setting");
            switch(t[0])
            {
                case "input": if(layers.Count!=0) throw Error(line,"input must precede layers"); input=Integer(t[1],1,4096,line); break;
                case "loss": loss=t[1].ToLowerInvariant() switch {"mse"=>NeuralLoss.Mse,"cross_entropy"=>NeuralLoss.CrossEntropy,_=>throw Error(line,"unknown loss")}; break;
                case "optimizer": optimizer=t[1].ToLowerInvariant() switch {"sgd"=>NeuralOptimizer.Sgd,"adamw"=>NeuralOptimizer.Adamw,_=>throw Error(line,"unknown optimizer")}; break;
                case "learning_rate": rate=Number(t[1],0,1,line,false); break;
                case "weight_decay": decay=Number(t[1],0,1,line,true); break;
                case "gradient_clip": clip=Number(t[1],0,1000000,line,true); break;
                case "batch": batch=Integer(t[1],1,256,line); break;
                case "epochs": epochs=Integer(t[1],1,10000,line); break;
                case "seed": seed=Integer(t[1],1,int.MaxValue,line); break;
                case "threads": threads=Integer(t[1],1,64,line); break;
                default: throw Error(line,"unknown neural setting");
            }
        }
        if(input==0||layers.Count==0||loss is null||optimizer is null||rate==0)
            throw new FormatException("Neural stave requires input, dense, loss, optimizer and learning_rate.");
        bool softmax=layers[^1].Activation==NeuralActivation.Softmax;
        if((loss==NeuralLoss.CrossEntropy)!=softmax||(softmax&&layers[^1].Width<2))
            throw new FormatException("Cross entropy requires final softmax with at least two classes; MSE requires a non-softmax output.");
        if(optimizer==NeuralOptimizer.Sgd && decay!=0) throw new FormatException("weight_decay is only supported by AdamW.");
        return new SymphonyNeuralSpec(input,layers,parameters,loss.Value,optimizer.Value,rate,decay,clip,batch,epochs,seed,threads);
    }
    private static bool Identifier(string s)=>s.Length is >0 and <=64 && char.IsAsciiLetter(s[0])&&s.All(c=>char.IsAsciiLetterOrDigit(c)||c=='_');
    private static int Integer(string s,int min,int max,SymphonySourceLine line)=>
        int.TryParse(s,NumberStyles.None,CultureInfo.InvariantCulture,out var n)&&n>=min&&n<=max?n:throw Error(line,"integer outside neural bounds");
    private static float Number(string s,float min,float max,SymphonySourceLine line,bool allowMin)=>
        float.TryParse(s,NumberStyles.Float,CultureInfo.InvariantCulture,out var n)&&float.IsFinite(n)&&
        (allowMin?n>=min:n>min)&&n<=max?n:throw Error(line,"number outside neural bounds");
    private static FormatException Error(SymphonySourceLine line,string message)=>new($"Symphony line {line.Line}: {message}.");
}
