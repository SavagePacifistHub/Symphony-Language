namespace Symphony.Language;

/// <summary>Reusable, bounded dense FP32 network. No external framework or dynamic code generation.</summary>
public sealed class SymphonyNeuralNetwork
{
    public SymphonyNeuralSpec Spec {get;}
    public float[] Weights {get;}
    internal float[] FirstMoment {get;}
    internal float[] SecondMoment {get;}
    public long Steps {get; private set;}
    private readonly float[][] activations;
    private readonly float[][] deltas;
    private readonly float[] gradient;

    public sealed record Evaluation(double Loss,double? Accuracy);
    public sealed record Training(double InitialLoss,double FinalLoss,long Steps);

    public SymphonyNeuralNetwork(SymphonyNeuralSpec spec)
    {
        Spec=spec;
        Weights=new float[spec.Parameters];
        FirstMoment=spec.Optimizer==NeuralOptimizer.Adamw?new float[spec.Parameters]:[];
        SecondMoment=spec.Optimizer==NeuralOptimizer.Adamw?new float[spec.Parameters]:[];
        activations=new float[spec.Layers.Count+1][];
        deltas=new float[spec.Layers.Count][];
        activations[0]=new float[spec.InputWidth];
        for(int i=0;i<spec.Layers.Count;i++)
        {
            activations[i+1]=new float[spec.Layers[i].Width];
            deltas[i]=new float[spec.Layers[i].Width];
        }
        gradient=new float[spec.Parameters];
        uint state=(uint)spec.Seed;
        foreach(var layer in spec.Layers)
        {
            float limit=MathF.Sqrt(6f/(layer.InputWidth+layer.Width));
            for(int i=layer.WeightOffset;i<layer.BiasOffset;i++)
            {
                state^=state<<13;state^=state>>17;state^=state<<5;
                Weights[i]=((state>>8)*(1f/16777216f)*2f-1f)*limit;
            }
        }
    }

    internal void Restore(float[] weights,float[] first,float[] second,long steps)
    {
        if(weights.Length!=Weights.Length||first.Length!=FirstMoment.Length||second.Length!=SecondMoment.Length||steps<0||steps>1_000_000_000)
            throw new FormatException("Invalid checkpoint arrays or update count.");
        SymphonyCpuMath.RequireFinite(weights);SymphonyCpuMath.RequireFinite(first);SymphonyCpuMath.RequireFinite(second);
        if(second.Any(x=>x<0)) throw new FormatException("Negative optimizer variance in checkpoint.");
        weights.CopyTo(Weights,0);first.CopyTo(FirstMoment,0);second.CopyTo(SecondMoment,0);Steps=steps;
    }

    private float[] Forward(float[] input)
    {
        if(input.Length!=Spec.InputWidth) throw new FormatException("Invalid neural input width.");
        SymphonyCpuMath.RequireFinite(input);
        input.CopyTo(activations[0],0);
        for(int l=0;l<Spec.Layers.Count;l++)
        {
            var layer=Spec.Layers[l];var previous=activations[l];var output=activations[l+1];
            if(Spec.Threads>1&&(long)layer.Width*layer.InputWidth>=1_048_576&&layer.Width>1)
                Parallel.For(0,layer.Width,new ParallelOptions {MaxDegreeOfParallelism=Math.Min(Spec.Threads,Environment.ProcessorCount)},row=>
                    output[row]=SymphonyCpuMath.Dot(previous,Weights.AsSpan(layer.WeightOffset+row*layer.InputWidth,layer.InputWidth))+
                        Weights[layer.BiasOffset+row]);
            else for(int row=0;row<layer.Width;row++)
                output[row]=SymphonyCpuMath.Dot(previous,Weights.AsSpan(layer.WeightOffset+row*layer.InputWidth,layer.InputWidth))+
                    Weights[layer.BiasOffset+row];
            SymphonyCpuMath.RequireFinite(output);
            if(layer.Activation!=NeuralActivation.Softmax)
                for(int row=0;row<output.Length;row++) output[row]=Activate(output[row],layer.Activation);
            if(layer.Activation==NeuralActivation.Softmax)
            {
                float max=output.Max();double sum=0;
                for(int i=0;i<output.Length;i++){output[i]=(float)Math.Exp((double)output[i]-max);sum+=output[i];}
                for(int i=0;i<output.Length;i++) output[i]=(float)(output[i]/sum);
            }
        }
        return activations[^1];
    }

    private static float Activate(float x,NeuralActivation activation)=>activation switch
    {
        NeuralActivation.Linear=>x,NeuralActivation.Relu=>Math.Max(0,x),NeuralActivation.Tanh=>MathF.Tanh(x),
        NeuralActivation.Sigmoid=>x>=0?1f/(1f+MathF.Exp(-x)):MathF.Exp(x)/(1f+MathF.Exp(x)),
        _=>throw new FormatException("Unexpected activation.")
    };
    private static float Derivative(float activated,NeuralActivation activation)=>activation switch
    {
        NeuralActivation.Linear=>1f,NeuralActivation.Relu=>activated>0?1f:0f,
        NeuralActivation.Tanh=>1f-activated*activated,NeuralActivation.Sigmoid=>activated*(1f-activated),
        _=>throw new FormatException("Unexpected activation derivative.")
    };

    private double Loss(float[] prediction,float[] target)
    {
        double loss=0;
        for(int i=0;i<prediction.Length;i++)
            if(Spec.Loss==NeuralLoss.CrossEntropy)
                loss-=target[i]*Math.Log(Math.Max(1e-30,prediction[i]));
            else {double error=(double)prediction[i]-target[i];loss+=error*error;}
        return Spec.Loss==NeuralLoss.Mse?loss/prediction.Length:loss;
    }

    private static int Argmax(float[] x)
    {
        int at=0;for(int i=1;i<x.Length;i++) if(x[i]>x[at]) at=i;return at;
    }

    private void CheckData(SymphonyNeuralData data,bool requireTargets)
    {
        int rows=data.Inputs.Length;
        if(rows<1||rows>SymphonyNeuralSpec.MaximumSamples||
            (long)rows*(Spec.InputWidth+(requireTargets?Spec.OutputWidth:0))>SymphonyNeuralSpec.MaximumDataElements||
            data.Inputs.Any(x=>x.Length!=Spec.InputWidth)) throw new FormatException("Invalid neural input shape.");
        if(requireTargets && (data.Targets is null||data.Targets.Length!=rows||data.Targets.Any(x=>x.Length!=Spec.OutputWidth)))
            throw new FormatException("Invalid neural target shape.");
        if(data.Targets is not null && requireTargets)
            foreach(var y in data.Targets)
            {
                SymphonyCpuMath.RequireFinite(y);
                if(Spec.Loss==NeuralLoss.CrossEntropy&&(y.Any(v=>v<0||v>1)||Math.Abs(y.Sum(v=>(double)v)-1)>1e-5))
                    throw new FormatException("Cross entropy requires probability targets.");
            }
    }

    public float[][] Predict(SymphonyNeuralData data)
    {
        CheckData(data,false);
        if((long)data.Inputs.Length*Spec.OutputWidth>SymphonyNeuralSpec.MaximumDataElements||
            (long)data.Inputs.Length*Spec.Parameters>SymphonyNeuralSpec.MaximumTrainingTerms)
            throw new FormatException("Neural inference work budget exceeded.");
        var results=new float[data.Inputs.Length][];
        for(int i=0;i<results.Length;i++) results[i]=(float[])Forward(data.Inputs[i]).Clone();
        return results;
    }

    public Evaluation Evaluate(SymphonyNeuralData data)
    {
        CheckData(data,true);
        if((long)data.Inputs.Length*Spec.Parameters>SymphonyNeuralSpec.MaximumTrainingTerms)
            throw new FormatException("Neural evaluation work budget exceeded.");
        double total=0;int correct=0;
        for(int i=0;i<data.Inputs.Length;i++)
        {
            var y=Forward(data.Inputs[i]);var t=data.Targets![i];
            total+=Loss(y,t);
            if(Spec.Loss==NeuralLoss.CrossEntropy&&Argmax(y)==Argmax(t)) correct++;
        }
        return new Evaluation(total/data.Inputs.Length,Spec.Loss==NeuralLoss.CrossEntropy?(double)correct/data.Inputs.Length:null);
    }

    private void Backward(float[] target)
    {
        int last=Spec.Layers.Count-1;
        var predicted=activations[^1];var delta=deltas[last];
        for(int i=0;i<delta.Length;i++)
        {
            float error=predicted[i]-target[i];
            delta[i]=Spec.Loss==NeuralLoss.CrossEntropy?error:
                (2f/predicted.Length)*error*Derivative(predicted[i],Spec.Layers[last].Activation);
        }
        for(int l=last;l>=0;l--)
        {
            var layer=Spec.Layers[l];var previous=activations[l];var currentDelta=deltas[l];
            SymphonyCpuMath.RequireFinite(currentDelta);
            var prior=l>0?deltas[l-1]:null;
            if(prior is not null) Array.Clear(prior);
            for(int row=0;row<layer.Width;row++)
            {
                int offset=layer.WeightOffset+row*layer.InputWidth;
                float d=currentDelta[row];
                SymphonyCpuMath.AddScaled(gradient.AsSpan(offset,layer.InputWidth),previous,d);
                gradient[layer.BiasOffset+row]+=d;
                if(prior is not null) SymphonyCpuMath.AddScaled(prior,Weights.AsSpan(offset,layer.InputWidth),d);
            }
            if(prior is not null)
                for(int i=0;i<prior.Length;i++) prior[i]*=Derivative(previous[i],Spec.Layers[l-1].Activation);
        }
    }

    private void Update(int samples)
    {
        float inv=1f/samples;
        if(Spec.GradientClip>0)
        {
            double square=0;foreach(float g in gradient) square+=(double)g*g;
            double norm=Math.Sqrt(square)*inv;
            if(norm>Spec.GradientClip) inv*=(float)(Spec.GradientClip/norm);
        }
        SymphonyCpuMath.RequireFinite(gradient);
        if(Steps>=1_000_000_000) throw new FormatException("Neural update counter exhausted.");
        Steps++;
        if(Spec.Optimizer==NeuralOptimizer.Sgd)
            SymphonyCpuMath.AddScaled(Weights,gradient,-Spec.LearningRate*inv);
        else
        {
            const float beta1=.9f,beta2=.999f,eps=1e-8f;
            float corr1=(float)(1-Math.Pow(beta1,Steps)),corr2=(float)(1-Math.Pow(beta2,Steps));
            foreach(var layer in Spec.Layers)
                for(int i=layer.WeightOffset;i<layer.BiasOffset+layer.Width;i++)
                {
                    float g=gradient[i]*inv;
                    FirstMoment[i]=beta1*FirstMoment[i]+(1-beta1)*g;
                    SecondMoment[i]=beta2*SecondMoment[i]+(1-beta2)*g*g;
                    float decay=i<layer.BiasOffset?Spec.WeightDecay*Weights[i]:0;
                    Weights[i]-=Spec.LearningRate*(FirstMoment[i]/corr1/(MathF.Sqrt(SecondMoment[i]/corr2)+eps)+decay);
                }
            SymphonyCpuMath.RequireFinite(FirstMoment);SymphonyCpuMath.RequireFinite(SecondMoment);
        }
        SymphonyCpuMath.RequireFinite(Weights);
    }

    public Training Train(SymphonyNeuralData data)
    {
        CheckData(data,true);
        long work=(long)data.Inputs.Length*Spec.Epochs*Spec.Parameters;
        if(work>(SymphonyNeuralSpec.MaximumTrainingTerms/3))
            throw new FormatException("Neural training work budget exceeded.");
        double initial=Evaluate(data).Loss;
        for(int epoch=0;epoch<Spec.Epochs;epoch++)
            for(int batch=0;batch<data.Inputs.Length;batch+=Spec.Batch)
            {
                Array.Clear(gradient);int count=Math.Min(Spec.Batch,data.Inputs.Length-batch);
                for(int s=0;s<count;s++)
                {
                    Forward(data.Inputs[batch+s]);Backward(data.Targets![batch+s]);
                }
                Update(count);
            }
        return new Training(initial,Evaluate(data).Loss,Steps);
    }
}
