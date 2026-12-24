# Symphony neural runtime — 0.2.0

Symphony has a bounded, built-in dense feed-forward neural runtime on CPU. The model describes the topology, activation, loss and training settings; the standalone host allocates FP32 parameters, performs inference, reverse-mode propagation through dense layers and mini-batch optimization, and saves/reloads checkpoints. No external ML framework is needed. It is not a general tensor graph compiler, transformer runtime, tokenizer, GPU trainer or arbitrary automatic differentiation engine.

## Source version 5+ neural stave

Opt in using `stave neural` in a prototype or authored model. The remainder of the score obeys existing rules. A reserved score or agent cannot declare it. Valid declaration forms:

| Declaration | Meaning |
| --- | --- |
| `input WIDTH` | Input dimension, 1–4096, before dense layers |
| `dense NAME WIDTH ACTIVATION` | Ordered fully connected layer with bias, width 1–4096 |
| `loss mse` / `loss cross_entropy` | Mean squared error or categorical cross entropy |
| `optimizer sgd` / `optimizer adamw` | SGD with mini-batches or decoupled-weight-decay AdamW |
| `learning_rate VALUE` | Required finite rate greater than 0 and at most 1 |
| `weight_decay VALUE` | AdamW weight decay, 0–1, excludes biases (default 0) |
| `gradient_clip VALUE` | L2-norm clipping of averaged gradient, 0 disables (default 0) |
| `batch N` | Examples per update, 1–256 (default 1) |
| `epochs N` | Passes in one command, 1–10,000 (default 1) |
| `seed N` | Positive deterministic Xorshift32 initialization seed (default 1) |
| `threads N` | Maximum requested CPU threads (1–64; default 1); large dense layers may parallelize |

Layer activations: `linear`, `relu`, `tanh`, `sigmoid`, `softmax`. Softmax is permitted only at the last layer with cross_entropy; at least two classes are required. MSE uses a non-softmax final activation. AdamW uses β1=0.9, β2=0.999 and ε=1e-8 with bias correction. Weight initialization is bounded Xavier uniform, and biases start at zero. Training uses deterministic input order; users can prepare/shuffle their datasets externally.

## Commands

```text
symphony validate-source MODEL.fgsym
symphony neural-init MODEL.fgsym --output INITIAL.symn1
symphony neural-train MODEL.fgsym --input TRAIN.json --checkpoint INITIAL.symn1 --output TRAINED.symn1
symphony neural-run MODEL.fgsym --input QUERY.json --checkpoint TRAINED.symn1 --output PREDICTIONS.json
symphony neural-evaluate MODEL.fgsym --input EVAL.json --checkpoint TRAINED.symn1
symphony --runtime-info
```

Training without `--checkpoint` uses fresh deterministic initialization. The training report (initial/final loss and cumulative optimizer steps) is emitted as JSON to stdout; the trained checkpoint always uses an explicit new output path. Never silently overwrites files. Inference returns `{"outputs":[[...],...]}`. Evaluation returns mean loss and classification accuracy (null for MSE). The complete neural source may also be analyzed using `analyze-source`.

Input JSON contains an `inputs` array of rows of the declared input width. Training/evaluation also require `targets`, matching the number of examples and the output width. Cross-entropy targets are finite probability distributions (including one-hot). Inference JSON must not include targets. Numeric values are finite FP32. Non-finite results, malformed data, incompatible shapes and missing/duplicate/unknown fields are rejected. Loss reporting clamps very small categorical probabilities at 1e-30 before logarithm; gradients use softmax minus target.

Checkpoint format `SYMN1`: version, parameter count, cumulative step, SHA-256 topology+loss+optimizer fingerprint, little-endian FP32 weights/biases and both AdamW moments when used, SHA-256 integrity digest. A compatible source can resume training with a new epoch count or rate; same runtime/hardware and identical inputs/settings produce reproducible split-run training. SHA-256 detects corruption, not authentication.

## CPU math and execution variants

- Portable scalar reference implementation, hardware vector fallback, and runtime AVX/FMA dispatch with four independent accumulators for dot products and vectorized add-scaled operations.
- Dense weights are contiguous per output neuron; reusable forward/backward buffers and batched gradient accumulation avoid per-example tensor allocation.
- Kernel `MATMUL A B ROWS INNER COLS`: row-major rectangular matrix product; dimension operands are scalar values, shapes checked. Cache-blocked transpose packs the right-hand matrix for contiguous SIMD dot products. The typed host API `SymphonyCpuMath.MatMul` accepts explicit thread bounds; default single-thread avoids unnecessary parallel overhead on constrained systems.
- JIT host (.NET, tiered compilation and dynamic PGO) and optional NativeAOT host (precompiled machine code, no JIT compiler, no reflection-based JSON serialization). `--runtime-info` identifies actual execution mode and CPU backend. The generic NativeAOT binary targets the default x64 baseline; the additional x86-64-v3 package requires AVX2/FMA-capable CPUs and includes CPU-specialized machine code. Both AOT variants and the JIT host use the same language grammar and checkpoint format. Neither is a standalone custom compiler emitting arbitrary Symphony source to machine code; AOT compiles the host and its numerical kernels.
- Tests check vector tails, rectangular matrices against independent scalar results, XOR learning, multiclass classification, exact same-hardware split-run AdamW resume, checkpoint corruption, invalid data and old CLI contracts. Timing depends strongly on the host's available resources; benchmark actual mathematics separately from JSON, disk I/O or startup.

## Independent execution limits

At most 16 dense layers, 2,000,000 parameters, 8,192 examples, 4,194,304 dataset elements, 32 MiB JSON, 10,000 epochs, and an estimated 4 billion arithmetic terms per training invocation (checked conservatively from samples × epochs × parameters × 3). The declared resource profile remains a validation ceiling for the enclosing model and is not an OS allocation or isolation limit. A network may be small enough to initialize yet too large to train on that dataset under the work bound. Do not equate these ceilings to a large language model or assume GPU acceleration.
