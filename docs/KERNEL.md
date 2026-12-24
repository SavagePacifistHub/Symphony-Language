# Symphony 0.2.0 — bounded FP32 kernels

The standalone host now runs an **explicit**, sequential vector computation. It does not interpret ordinary descriptive model graph equations, launch agents, train a model, allocate declared neural tensors or implement general inference. This new optional `kernel` stave is a small, testable execution subset.

## Syntax

Use source version 5 or higher in an authored or prototype model score. A reserved model or agent cannot contain a kernel. The other score rules remain unchanged.

Inside `stave kernel`:

| Declaration | Form | Behavior |
| --- | --- | --- |
| Input | `input NAME` | Bind a scalar or vector from an explicitly supplied JSON object. |
| Constant | `constant NAME NUMBER` | Declare one finite FP32 scalar. |
| Equation | `equation RESULT OP ARG...` | Call a supported operator with previously defined names; bind a new result. |
| Emit | `emit NAME` | Mark a binding for the result JSON. |

Names are case-sensitive ASCII identifiers (letter followed by letters, digits or underscore, max 64). Each input, constant, result and emitted name must be unique in its corresponding namespace; inputs/constants/results share one binding namespace. No forward references; no loops, recursion, dynamic code or file operations. Operator names are case-insensitive. Example declaration fragments (not complete programs):

```text
input activations
constant gain 0.5
equation scaled MULTIPLY activations gain
equation normalized STABLE_SOFTMAX scaled
emit normalized
```

With a model score containing that stave and a JSON object such as `{"activations":[1,2,3]}`:

```text
symphony run-kernel MODEL.fgsym --input INPUT.json --output RESULT.json
```

Every emitted value is an array, even a scalar. Input scalar numbers or nonempty numeric arrays are permitted. JSON duplicate, missing or unknown inputs, nonfinite results, invalid domains, overflow, and incompatible lengths are rejected (exit 65). Division by zero and negative square roots are rejected. `validate-source` checks the kernel declarations, arity, names and reference order without data. `run-kernel` checks the actual data and computation. Public profile validation applies to the enclosing score, not as a substitute for kernel execution ceilings.

## 24 executable operators

| Operation | Operands | Output |
| --- | --- | --- |
| ADD | A B | Elementwise addition |
| SUBTRACT | A B | Elementwise subtraction |
| MULTIPLY | A B | Elementwise multiplication |
| DIVIDE | A B | Elementwise division |
| MINIMUM | A B | Elementwise minimum |
| MAXIMUM | A B | Elementwise maximum |
| NEGATE | A | Negation |
| ABS | A | Absolute value |
| RELU | A | Maximum with zero |
| SQRT | A | Square root |
| EXP | A | Exponential |
| LOG | A | Natural logarithm |
| SIGMOID | A | Logistic activation |
| TANH | A | Hyperbolic tangent |
| CLAMP | A LO HI | Clamp to scalar bounds, LO ≤ HI |
| SUM | A | Scalar sum |
| MEAN | A | Scalar mean |
| L2_NORM | A | Scalar Euclidean norm |
| DOT | A B | Scalar dot product, equal vector lengths |
| STABLE_SOFTMAX | A | Normalized vector with maximum subtraction |
| GATHER | A INDICES | Select zero-based integer indices |
| CROSS_ENTROPY | LOGITS INDEX | Scalar stable negative log probability for a zero-based class index |
| ONE_HOT | INDEX SIZE | Vector with one 1 at the zero-based scalar index |
| MATMUL | A B ROWS INNER COLS | Row-major matrix product; checked scalar dimensions |

Binary elementwise operators support equal lengths or scalar broadcast. Unary operators preserve length; reductions return one element. Computations store FP32 values; SUM, MEAN, DOT, L2_NORM and softmax/cross-entropy intermediate reductions use FP64 for stability. SIMD is used when hardware supports it for binary arithmetic, min/max, simple unary functions and finite-output checks; scalar tails and fallback preserve numerical semantics within FP32 rounding. Signed-zero representation can differ across SIMD hardware.

## Resource limits

- JSON input up to 8 MiB; maximum 262,144 elements per binding.
- A cumulative maximum 4,194,304 elements allocated by inputs, constants and operations per execution (16 MiB of FP32 data, excluding JSON/runtime overhead).
- Maximum 256 bindings, 128 equations, 16 outputs. Existing lexical limits remain.
- MATMUL is limited to 134,217,728 cumulative multiplication terms per execution. The kernel does not imply execution of other staves or existing design-only operators. The separate [neural stave](NEURAL.md) supports dense network training.

## Performance

Semantic parsing directly consumes canonical scanner records rather than allocating and immediately decoding a SYMT1 artifact. Lex encoding writes exactly one result buffer instead of intermediate per-token byte arrays and stream copies. Routing collapses whitespace in the normalization pass and reuses rules parsed during validation. No change was made to SYMT1 or reserved SYMP1 binary layout.

Benchmark source and reproducibility instructions: [PERFORMANCE.md](PERFORMANCE.md).
