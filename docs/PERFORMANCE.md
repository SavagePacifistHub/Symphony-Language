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


## Follow-up paired measurement

To limit timing drift on the shared Linux host, the exact old and new C# implementations were also compiled in one Release benchmark process under separate namespaces. Both processed the same source; after 150 warm-ups per implementation, nine pairs of 100 operations were alternated old-first/new-first. The median of within-pair speedup ratios is more conservative:

| Operation | Old median (ms) | New median (ms) | Median paired speedup | Allocation reduction |
| --- | ---: | ---: | ---: | ---: |
| Semantic parse and validation | 2.9759 | 1.6584 | 1.86x | 52.4% |
| SYMT1 lexical encoding | 1.7376 | 1.2419 | 1.25x | 28.4% |

One earlier standalone run had overlapping local workloads and timing was noisier; the allocation measurements remained consistent. The paired results and initial measurements describe the observed range, not a guaranteed speedup. A separate 262,144-element, 12-equation kernel execution test produced the same checksum with and without hardware SIMD. It includes JSON input parsing and allocations, and did not show an end-to-end SIMD speedup (56.606 ms enabled versus 54.545 ms disabled). This is why the release does not claim accelerated training or inference.

## Neural candidate — FP32 arithmetic benchmark

A direct typed matrix multiplication test uses A and B of shape 384×384 and includes packing the right-hand matrix and result calculation, but not CLI startup, JSON parsing, serialization or disk I/O. Seven alternating pairs (each timing averages three full operations); the same CPU backend is run with ISA acceleration disabled and enabled. Local Linux AMD64, .NET 11 JIT, AVX/FMA capable CPU:

| Implementation | Median |
| --- | ---: |
| Scalar one thread | 75.333 ms |
| AVX/FMA one thread | 7.769 ms |
| Median within-pair speedup | **9.82×** |
| AVX/FMA requested four threads | 19.748 ms |

Numerical agreement is checked against the scalar implementation and an independent FP64 reference, including rectangular shapes. Parallelism is not always faster; the general kernel defaults to one thread. Model parallelism is opt-in. This measures a numerical building block, not a 9.82× whole-model training improvement. The GitHub qualification workflow runs the same benchmark with JIT and NativeAOT, and verifies that the two hosts can exchange trained SYMN1 checkpoints.


A complete, two-epoch typed training benchmark (32 examples, 256→512→128 architecture, 197,248 weights/biases, batch 8), excluding JSON and process launch, also compared the accelerated JIT host and `DOTNET_EnableHWIntrinsic=0` fallback. Measured locally after warm-up over five runs:

| Optimizer | Accelerated | Scalar | Speedup |
| --- | ---: | ---: | ---: |
| SGD | 50.146 ms | 108.658 ms | 2.17× |
| AdamW | 35.016 ms | 66.350 ms | 1.89× |

Loss matched within numerical rounding. These are small dense-network workloads on one machine, not a guarantee for other networks or LLM training.


### JIT and NativeAOT qualification (Windows and Linux)

Qualified run [51668188566](https://github.com/SavagePacifistHub/Symphony-Language/actions/runs/51668188566), same source as the published neural build. Matrix multiplication includes transpose and computation, excludes JSON and process launch. Generic AOT uses portable SIMD on these targets; the optimized x86-64-v3 binary enables AVX/FMA.

| Platform / variant | Scalar median (ms) | Optimized median (ms) | Paired speedup | Requested parallel median (ms) |
| --- | ---: | ---: | ---: | ---: |
| Linux JIT | 43.881 | 4.171 | 10.47x | 17.603 |
| Linux generic AOT | 42.078 | 12.513 | 3.36x | 6.528 |
| Linux AOT x86-64-v3 | 42.099 | 3.798 | 11.10x | 1.974 |
| Windows JIT | 30.180 | 3.356 | 8.97x | 13.061 |
| Windows generic AOT | 25.100 | 9.435 | 2.68x | 4.944 |
| Windows AOT x86-64-v3 | 25.144 | 2.902 | 8.62x | 1.593 |

All variants executed the training, kernel, numeric agreement and JIT/AOT interoperability tests. AOT x86-64-v3 requires a compatible processor; generic AOT remains available for broader compatibility. The publication run rebuilt and requalified packages on both platforms before their upload. Results depend on CPU, runtime, scheduler and source workload; hardware-specific math improvements are not guarantees of end-to-end application acceleration.
