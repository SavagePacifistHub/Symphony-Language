# Symphony Language

**Symphony 0.2.0** is an experimental, domain-specific programming language designed for defining AI models, agents, neural graphs, and bounded operations.

The original experimental runtime development was discontinued due to insufficient runtime performance. The independent public 0.1.53 release introduced configurable resource profiles and standalone tooling. The expanded 0.2.0 release adds a bounded dense neural network runtime, SIMD/FMA CPU math, training, inference, and both JIT and NativeAOT builds. Anyone may study, use, modify, or extend the language.

## Overview

Symphony uses the `.fgsym` source format and a score-based structure inspired by musical terminology. Scores describe models or agents; staves group their declarations. The language focuses on explicit limits, structured definitions, and predictable behavior.

### Current capabilities

- Lexical analysis and structured validation of model and agent sources.
- Declarations for model profiles, tensors, equations, memory, resource limits, and agent behavior.
- Bounded source processing and checks for invalid declarations.
- Generation of SYMT1 lexical artifacts and non-executable SYMP1 plans for reserved model profiles.
- Inspection and validation of SYMP1 plans.
- Direct canonical source parsing, reduced lexical allocations and single-pass routing normalization.
- Explicit bounded FP32 kernel execution, including rectangular matrix multiplication.
- Built-in dense neural networks: layers, activations, MSE/cross-entropy, SGD/AdamW, training, inference, evaluation and resumable weights.
- Hardware SIMD/FMA dispatch and optional precompiled NativeAOT host (see [neural reference](docs/NEURAL.md)).
- Independently configurable public validation ceilings, custom vocabulary-size declarations, JSON source analysis, and deterministic text-to-role routing.

Symphony is **not** a general-purpose neural network execution framework. A bounded dense-network runtime is implemented; arbitrary tensor graphs, large language model training and general inference are not supported. Declared operations are not necessarily executable by the standalone host.

## Installation

The standalone host targets Windows AMD64 and Linux AMD64. It is self-contained and requires no separate .NET installation or other game-engine toolchain. Linux distributions must provide the standard GNU/Linux system libraries required by .NET.

Download packages from the [Releases](https://github.com/SavagePacifistHub/Symphony-Language/releases) page.

| Package | Platform |
| --- | --- |
| `Symphony-0.2.0-windows-x64-setup.exe` | Windows per-user installer |
| `Symphony-0.2.0-linux-x64-install.sh` | Linux per-user installer |
| `Symphony-0.2.0-windows-x64.zip` | Windows portable ZIP |
| `Symphony-0.2.0-linux-x64.zip` | Linux portable ZIP |
| `Symphony-0.2.0-windows-x64-aot.zip` | Windows portable NativeAOT |
| `Symphony-0.2.0-linux-x64-aot.zip` | Linux portable NativeAOT |
| `Symphony-0.2.0-windows-x64-aot-v3.zip` | Windows NativeAOT requiring x86-64-v3 / AVX2/FMA |
| `Symphony-0.2.0-linux-x64-aot-v3.zip` | Linux NativeAOT requiring x86-64-v3 / AVX2/FMA |


### Windows

Run the setup executable from a terminal. It installs to `%LOCALAPPDATA%\Programs\Symphony` and adds that directory to the current user's PATH. Open a new terminal afterward.

```powershell
.\Symphony-0.2.0-windows-x64-setup.exe
symphony --version
```

For a custom directory use `--prefix "D:\Tools\Symphony"`. Use `--no-path` to leave PATH unchanged. Run the same setup file with `--uninstall` (and the same prefix if customized) to remove the installation.

### Linux

```sh
sh Symphony-0.2.0-linux-x64-install.sh
symphony --version
```

The default prefix is `$HOME/.local`. If needed, add `$HOME/.local/bin` to your PATH. Use `--prefix /path/to/directory` for another prefix. The same installer with `--uninstall` removes the installed files. No system-wide changes or administrator privileges are required for the default installation.

For portable ZIPs, extract them into any directory and run the included executable directly. On Linux, grant execute permission with `chmod +x symphony` if necessary.

## Command line

```text
symphony --version
symphony --help
symphony lex model.fgsym --output model.symt1
symphony profile-init --output public.json
symphony validate-profile public.json
symphony validate-source model.fgsym --profile public.json
symphony validate-source agent.fgsym --model model.fgsym --profile public.json
symphony analyze-source model.fgsym --profile public.json --output analysis.json
symphony resolve-route agent.fgsym --model model.fgsym --text "build a project"
symphony run-kernel model.fgsym --input input.json --output result.json
symphony neural-train model.fgsym --input training.json --output trained.symn1
symphony neural-run model.fgsym --input query.json --checkpoint trained.symn1
symphony --runtime-info
symphony compile-reserved model.fgsym --output model.symp1
symphony inspect model.symp1
```

File paths may be absolute or relative to the current directory. No fixed source or project folder is required. Agent validation checks the explicitly supplied model: it must be an authored model with the exact score name declared by the agent. The host does not discover or load other files automatically.

Artifact and JSON outputs are written to standard output unless `--output` specifies a new file. Existing output files are not overwritten. Use `--output` when redirecting binary data in a shell that does not preserve raw bytes.

The exit codes are `0` for success, `2` for invalid command usage, and `65` for rejected input or file operations.

## Public resource profile

`profile-init` writes a JSON profile with independent, illustrative public defaults.
Edit the positive integer ceilings under `limits` and pass the file explicitly using `--profile`.
Unspecified keys inherit public defaults; unknown or duplicate keys and invalid values are rejected.
No implicit profile or engine directory is searched. Bounds apply to source validation, not actual allocation of model memory or hardware. See [configuration details](docs/FUNCTIONS.md#4-model-profile-fields).

`tokens custom N` permits authored or prototype model metadata describing a user-defined vocabulary size within the selected profile. It does not create an executable tokenizer.

`analyze-source` emits JSON about a validated score. `resolve-route` evaluates declared routes and returns matching role names; it does not dispatch or launch agents. Both require the explicit authored model for an agent score.

## Build from source

The C# source targets .NET 11. To build a self-contained executable, install the .NET 11 SDK and run:

```sh
dotnet publish src/Symphony/Symphony.csproj -c Release -r win-x64 --self-contained true
dotnet publish src/Symphony/Symphony.csproj -c Release -r linux-x64 --self-contained true
```

See the [language reference](docs/LANGUAGE.md) for the source contract and the [complete keyword, function and operation reference](docs/FUNCTIONS.md) for every registered declaration, stave, voice family and model limit, with implementation status. No training data or sample models are distributed with this release.

## Language status

Existing source and artifact formats are retained. The new optional source version 5 kernel stave supports a bounded execution subset; see [kernel reference](docs/KERNEL.md), [performance measurements](docs/PERFORMANCE.md), and the complete function catalog. The general graph execution runtime remains incomplete; the explicit neural stave supports actual bounded dense networks. Independent modifications and forks are welcome.

## License

Symphony is released under the [BSD Zero Clause License (0BSD)](LICENSE). It may be used, modified, and distributed for commercial or non-commercial purposes without attribution requirements.

Third-party components are governed by their own licenses. The distribution includes the .NET runtime license and third-party notices.
