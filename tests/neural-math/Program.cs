using Symphony.Language;
using System.Diagnostics;
using System.Runtime.CompilerServices;

static void Close(float a,float b,float tolerance=0.0002f)
{
    if(!float.IsFinite(a)||!float.IsFinite(b)||Math.Abs(a-b)>tolerance*Math.Max(1f,Math.Max(Math.Abs(a),Math.Abs(b))))
        throw new Exception($"Numerical mismatch {a} versus {b}");
}
static void Equal(float[] a,float[] b) {if(a.Length!=b.Length)throw new Exception("Length mismatch.");for(int i=0;i<a.Length;i++) Close(a[i],b[i]);}
var rng=new Random(31);
float[] Values(int n)=>Enumerable.Range(0,n).Select(_=>(float)(rng.NextDouble()-.5)).ToArray();
foreach(int length in new[]{1,7,8,9,31,32,33,103,4096,65536})
{
    var a=Values(length);var b=Values(length);
    Close(SymphonyCpuMath.Dot(a,b,false),SymphonyCpuMath.Dot(a,b));
    float[] first=(float[])a.Clone(),second=(float[])a.Clone();
    SymphonyCpuMath.AddScaled(first,b,.37f,false);SymphonyCpuMath.AddScaled(second,b,.37f);Equal(first,second);
}
Console.WriteLine("PASS scalar/vector DOT and AXPY including odd vector tails");
foreach(var shape in new[]{(2,3,4),(5,7,9),(64,128,64),(129,257,131)})
{
    var (m,k,n)=shape;var a=Values(m*k);var b=Values(k*n);var reference=new float[m*n];var result=new float[m*n];
    SymphonyCpuMath.MatMul(a,b,reference,m,k,n,1,false);
    SymphonyCpuMath.MatMul(a,b,result,m,k,n,4,true);
    Equal(reference,result);
    // Independent reference for rectangular layout.
    for(int row=0;row<m;row++)for(int col=0;col<n;col++)
    {double sum=0;for(int inner=0;inner<k;inner++)sum+=(double)a[row*k+inner]*b[inner*n+col];Close(reference[row*n+col],(float)sum);}
}
Console.WriteLine("PASS independent rectangular MATMUL, scalar and parallel SIMD comparison");
Console.WriteLine($"DynamicCode={RuntimeFeature.IsDynamicCodeSupported}, backend={SymphonyCpuMath.Backend}, CPUs={Environment.ProcessorCount}");
if(args.Contains("--verify-only"))return;
const int size=384;var aa=Values(size*size);var bb=Values(size*size);var rr=new float[size*size];
double Measure(bool simd,int threads)
{
    var sw=Stopwatch.StartNew();
    for(int i=0;i<3;i++)SymphonyCpuMath.MatMul(aa,bb,rr,size,size,size,threads,simd);
    sw.Stop();return sw.Elapsed.TotalMilliseconds/3;
}
for(int i=0;i<3;i++){Measure(false,1);Measure(true,1);}
var scalar=new List<double>();var vector=new List<double>();var ratios=new List<double>();
for(int i=0;i<7;i++)
{
    double s,v;if(i%2==0){s=Measure(false,1);v=Measure(true,1);}else{v=Measure(true,1);s=Measure(false,1);}
    scalar.Add(s);vector.Add(v);ratios.Add(s/v);Console.WriteLine($"MATMUL pair {i+1}: scalar={s:F3} ms optimized={v:F3} ms");
}
scalar.Sort();vector.Sort();ratios.Sort();
Console.WriteLine($"MATMUL {size}x{size}, median scalar={scalar[3]:F3} ms, optimized={vector[3]:F3} ms, paired speedup={ratios[3]:F2}x");
var parallel=new List<double>();for(int i=0;i<5;i++)parallel.Add(Measure(true,Math.Min(4,Environment.ProcessorCount)));
parallel.Sort();Console.WriteLine($"MATMUL optimized parallel median={parallel[2]:F3} ms");
