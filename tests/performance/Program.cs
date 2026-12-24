using Symphony.Language;
using System.Diagnostics;
using System.Text;
var sb=new StringBuilder("forge domain symph\ncomp 15\nvers 4\nrole model\nstate prototype\nscore Benchmark\ntier medium\nstave diagnostics\n");
for(int i=0;i<1000;i++) sb.AppendLine($"hush label{i} check-alpha beta delta epsilon theta omega record");
sb.AppendLine("endstave\nend");
byte[] score = Encoding.UTF8.GetBytes(sb.ToString());
Console.WriteLine($"source={score.Length} bytes");
int total=0;
foreach(var workload in new[]{"parse","lex"}) {
  Func<int> action=workload=="parse" ? ()=>SymphonySourceParser01.Parse(score).Body.Count : ()=>SymphonyLex01.Encode(score).Length;
  for(int i=0;i<100;i++) total+=action();
  var elapsed=new List<double>(); var bytes=new List<long>();
  for(int trial=0;trial<7;trial++) {
    GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
    long start=GC.GetAllocatedBytesForCurrentThread(); var watch=Stopwatch.StartNew();
    for(int i=0;i<150;i++) total+=action();
    watch.Stop(); elapsed.Add(watch.Elapsed.TotalMilliseconds/150); bytes.Add((GC.GetAllocatedBytesForCurrentThread()-start)/150);
  }
  elapsed.Sort();bytes.Sort(); Console.WriteLine($"{workload} median_ms={elapsed[3]:F4} alloc_bytes={bytes[3]}");
}
GC.KeepAlive(total);
