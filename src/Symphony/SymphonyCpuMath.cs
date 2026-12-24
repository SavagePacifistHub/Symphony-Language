using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace Symphony.Language;

/// <summary>Contiguous FP32 CPU kernels, with runtime ISA dispatch and scalar reference paths.</summary>
public static class SymphonyCpuMath
{
    public static string Backend => Avx.IsSupported && Fma.IsSupported ? "AVX/FMA" :
        Vector.IsHardwareAccelerated ? "SIMD" : "scalar";
    public static float Dot(ReadOnlySpan<float> a, ReadOnlySpan<float> b, bool accelerate = true)
    {
        if (a.Length != b.Length) throw new ArgumentException("Dot operands must have equal lengths.");
        int n=a.Length,i=0;
        float sum=0;
        if (accelerate && Avx.IsSupported && Fma.IsSupported)
        {
            ref float x=ref MemoryMarshal.GetReference(a);
            ref float y=ref MemoryMarshal.GetReference(b);
            var s0=Vector256<float>.Zero; var s1=s0; var s2=s0; var s3=s0;
            for (;i<=n-32;i+=32)
            {
                s0=Fma.MultiplyAdd(Vector256.LoadUnsafe(ref x,(nuint)i),Vector256.LoadUnsafe(ref y,(nuint)i),s0);
                s1=Fma.MultiplyAdd(Vector256.LoadUnsafe(ref x,(nuint)(i+8)),Vector256.LoadUnsafe(ref y,(nuint)(i+8)),s1);
                s2=Fma.MultiplyAdd(Vector256.LoadUnsafe(ref x,(nuint)(i+16)),Vector256.LoadUnsafe(ref y,(nuint)(i+16)),s2);
                s3=Fma.MultiplyAdd(Vector256.LoadUnsafe(ref x,(nuint)(i+24)),Vector256.LoadUnsafe(ref y,(nuint)(i+24)),s3);
            }
            s0=Avx.Add(Avx.Add(s0,s1),Avx.Add(s2,s3));
            for (;i<=n-8;i+=8)
                s0=Fma.MultiplyAdd(Vector256.LoadUnsafe(ref x,(nuint)i),Vector256.LoadUnsafe(ref y,(nuint)i),s0);
            sum=Vector256.Sum(s0);
        }
        else if (accelerate && Vector.IsHardwareAccelerated)
        {
            var s=Vector<float>.Zero;
            for (;i<=n-Vector<float>.Count;i+=Vector<float>.Count)
                s+=new Vector<float>(a.Slice(i))*new Vector<float>(b.Slice(i));
            sum=Vector.Sum(s);
        }
        for (;i<n;i++) sum += a[i]*b[i];
        return sum;
    }

    /// <summary>dest += scale * source; used for gradient and weight updates.</summary>
    public static void AddScaled(Span<float> dest, ReadOnlySpan<float> source,float scale,bool accelerate=true)
    {
        if(dest.Length!=source.Length) throw new ArgumentException("AXPY operands must have equal lengths.");
        int i=0,n=dest.Length;
        if(accelerate && Avx.IsSupported && Fma.IsSupported)
        {
            ref float d=ref MemoryMarshal.GetReference(dest);
            ref float s=ref MemoryMarshal.GetReference(source);
            var factor=Vector256.Create(scale);
            for(;i<=n-8;i+=8)
                Fma.MultiplyAdd(Vector256.LoadUnsafe(ref s,(nuint)i),factor,Vector256.LoadUnsafe(ref d,(nuint)i))
                    .StoreUnsafe(ref d,(nuint)i);
        }
        else if(accelerate && Vector.IsHardwareAccelerated)
        {
            var factor=new Vector<float>(scale);
            for(;i<=n-Vector<float>.Count;i+=Vector<float>.Count)
                (new Vector<float>(dest.Slice(i))+new Vector<float>(source.Slice(i))*factor).CopyTo(dest.Slice(i));
        }
        for(;i<n;i++) dest[i]+=scale*source[i];
    }

    /// <summary>Row-major matrix multiply, transient packed transpose, bounded parallel row scheduling.</summary>
    public static void MatMul(float[] a,float[] b,float[] result,int rows,int inner,int columns,int threads=1,bool accelerate=true)
    {
        if(rows<=0||inner<=0||columns<=0||threads<1||threads>64||
            (long)rows*inner!=a.Length||(long)inner*columns!=b.Length||(long)rows*columns!=result.Length)
            throw new ArgumentException("Invalid matrix shapes or CPU thread limit.");
        if(ReferenceEquals(a,result)||ReferenceEquals(b,result)) throw new ArgumentException("Matrix result must not alias an input.");
        var transposed=new float[b.Length];
        // Block transpose to improve cache locality for wide matrices.
        const int block=32;
        for(int r=0;r<inner;r+=block)
            for(int c=0;c<columns;c+=block)
                for(int i=r;i<Math.Min(inner,r+block);i++)
                    for(int j=c;j<Math.Min(columns,c+block);j++) transposed[j*inner+i]=b[i*columns+j];
        void Row(int row)
        {
            var input=a.AsSpan(row*inner,inner);
            for(int col=0;col<columns;col++) result[row*columns+col]=Dot(input,transposed.AsSpan(col*inner,inner),accelerate);
        }
        if(threads>1 && rows>1 && (long)rows*inner*columns>=1_048_576)
            Parallel.For(0,rows,new ParallelOptions {MaxDegreeOfParallelism=Math.Min(threads,Environment.ProcessorCount)},Row);
        else for(int i=0;i<rows;i++) Row(i);
    }

    internal static void RequireFinite(ReadOnlySpan<float> values)
    {
        foreach(float value in values)
            if(!float.IsFinite(value)) throw new FormatException("Neural computation produced non-finite data.");
    }
}
