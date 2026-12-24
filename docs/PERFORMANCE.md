# Performance qualification, Symphony 0.2.0

A local Release-build comparison of the public v0.1.53 source (commit b205638d10e5d7043a16e5d4199c361e99384fe6) and the 0.2.0 scanner/parser implementation, running on the same Linux AMD64 environment with .NET SDK 11.0.100. Source: a 64,010-byte prototype model containing 1,000 descriptive records. After 100 warm-ups, seven groups of 150 operations; median per operation and current-thread allocations. These are measurements of host data processing, not training, inference, or application startup.

| Operation | 0.1.53 ms | 0.2.0 ms | Speedup | Allocations old / new |
| --- | ---: | ---: | ---: | ---: |
| Semantic parse and validation | 2.2727 | 0.8589 | 2.65x | 1,907,616 / 908,760 bytes |
| SYMT1 lexical encoding | 1.3736 | 0.8917 | 1.54x | 1,352,192 / 968,504 bytes |

Performance varies with hardware, source shape, runtime and JIT behavior. The new kernel has no equivalent executable in the old standalone host. No end-to-end neural model performance comparison is claimed.

Reproduce: build each checkout's host project in Release and use its absolute `symphony.dll` with the same benchmark project.

```sh
dotnet build src/Symphony/Symphony.csproj -c Release -o /tmp/symphony-new
dotnet build tests/performance/Bench.csproj -c Release -p:SymphonyDll=/tmp/symphony-new/symphony.dll -o /tmp/bench-new
dotnet /tmp/bench-new/Bench.dll
```

For v0.1.53, build the same host project in a separate checkout and point the benchmark at that DLL, using a distinct output directory. The kernel correctness suite is `tests/v20-kernel.py`; test against the actual installed or portable executable. The optional `tests/legacy-parity.py OLD NEW` compares existing lexical bytes, reserved plans, validation status, analysis and route output with the old host.
