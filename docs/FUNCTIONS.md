# Symphony 0.2.0: keywords, functions and operations

This reference catalogs the complete public source declaration vocabulary of Symphony 0.2.0, the registered agent voice families, model profile fields and the operation names from the original language design. It complements the [language reference](LANGUAGE.md).

Symphony is a declarative, score-based AI language. A keyword such as `pulse`, `chord` or `route` is a declaration, not a conventional callable function. **A declaration being recognized is not proof that its intended operation runs.** The final standalone release implements lexing, structural source validation, non-executable reserved-model compilation, profile management, JSON source analysis, deterministic route resolution and plan inspection. Version 0.2.0 also implements 24 bounded FP32 operators inside an explicit source version 5+ kernel stave. It does not execute arbitrary model graphs, training, agents or tools. Route resolution selects role names only.

## How to read this reference

- **Validated:** the released source parser checks the indicated form or rule. This is not execution.
- **Partially validated / recognized; count checked:** the parser checks part of the declaration, not its complete intended semantics.
- **Recognized:** the keyword is accepted by the general score parser, subject to score and stave restrictions. The purpose is descriptive; operand types, arity and runtime behavior are not fully implemented.
- **Design vocabulary:** the original language design names an operation or contract. It is not a callable function of the public host.
- `NAME`, `N`, `KEY`, `VALUE`, `TEXT` are placeholders. `...` indicates operands not exhaustively specified by the public parser; it is not literal syntax. The snippets are declaration forms, not complete sample programs.

## Contents

1. [Complete declaration catalog](#1-complete-declaration-catalog)
2. [Staves](#2-staves)
3. [Registered agent voice families](#3-registered-agent-voice-families)
4. [Model profile fields](#4-model-profile-fields)
5. [Original graph operator vocabulary](#5-original-graph-operator-vocabulary)
6. [Standalone commands](#6-standalone-commands-that-actually-run)
7. [Implementation references](#7-implementation-references)

## 1. Complete declaration catalog

### Score structure

| Keyword | Form | Meaning and constraints | Public status |
| --- | --- | --- | --- |
| `forge` | `forge domain symph` or `forge` followed by `domain symph` on the next line | Identifies the Symphony source domain. Required first header field. | Validated |
| `domain` | `domain symph` (part of the domain header) | Selects the Symphony domain identifier; not a runtime import. | Validated |
| `comp` | `comp 15` | Selects Symphony's source language identifier. | Validated |
| `vers` | `vers N` | Source format version, a single digit 1–9 (not the product release number). | Validated |
| `role` | `role model` or `role agent` | Chooses the permitted score type and its stave vocabulary. | Validated |
| `state` | `state authored`, `state reserved`, `state prototype` | Declares whether a model is authored, reserved or a prototype. Agents must be authored. | Validated |
| `score` | `score NAME` | Names the score with one safe token, 1–64 bytes; spelling is preserved. | Validated |
| `stave` | `stave NAME` | Starts a named section. Names must be unique, role-appropriate and cannot nest; at most 32. | Validated |
| `endstave` | `endstave` | Closes the currently open stave. | Validated |
| `end` | `end` | Closes the score after all staves. No further declarations may follow. | Validated |
| `cadence` | `cadence eos` or `cadence handoff` | Declares the intended end-of-sequence or handoff policy. Required for authored scores, outside staves immediately before `end`. The parser checks the second token but does not execute this policy. | Validated |

### Model profiles and resource declarations

| Keyword | Form | Meaning and constraints | Public status |
| --- | --- | --- | --- |
| `tier` | `tier strongest`, `tier strong`, `tier medium`, `tier weak`, `tier very_light` | Labels the model's capability tier. Exactly one required per model; not a benchmark or automatic architecture selector. | Validated |
| `tokens` | `tokens bpe8192 8192`, `tokens bpe512 512`, `tokens sixbit_64 64`, `tokens custom N` | Selects a registered tokenizer vocabulary profile or declares a positive custom size within the public vocabulary ceiling. Exactly one for an authored model; optional for a prototype. Does not train or run a tokenizer. | Validated |
| `pulse` | `pulse message N tokens` | Message token budget, expressed as a positive integer within the selected public profile's message_tokens bound; a token-count limit, not seconds, a timer or a frequency. Exactly one outside staves in authored models. | Validated |
| `vm` | `vm memory_mib N` | Declares the model process memory budget in MiB, expressed as a positive integer within both selected process-memory ceilings (MiB and bytes). Exactly one outside staves in authored models. Validation checks consistency, not live OS memory usage. | Validated |
| `limits` | `limits KEY VALUE [KEY VALUE ...]` | Reserved/prototype model profile limits within `profile_limits`; registered fields, positive integers, no duplicates. See the complete table below. | Validated (model profile) |
| `reserved_state` | `reserved_state REASON` | Required reason for a reserved model; one ASCII letter/digit/underscore identifier, up to 128 bytes. Only permitted in a reserved score, outside staves. | Validated |
| `voice` | `voice FAMILY ARGUMENTS...` or `voice KEY VALUE [KEY VALUE ...]` | Role-dependent statement inside a stave. Describes a profile field or intended operation. In an authored model's `profile_limits`, checks the registered keys and limits; in an agent, checks the first family against the registered list. Other model voice arguments are not fully validated. | Partially validated |
| `memory` | `memory STORE scope SCOPE namespace NAME access ACCESS capacity N scope_capacity N retention RETENTION` | Declares a bounded memory store with an explicit namespace, access mode, per-store and scope-wide quota, and retention. Intended scopes: conversation, project, sandbox, model and role; access: private, shared_read, shared_read_write; retention: volatile or durable. The standalone parser does not instantiate a store or check the full operand grammar. | Recognized |
| `practice` | `practice ...` | Intended local-corpus training policy: bounded training passes and durable checkpoints. Does not start training. | Recognized |
| `training_memory` | `training_memory ...` | Describes the memory budget or isolation policy intended for training. | Recognized |

### Neural graph and signal declarations

| Keyword | Form | Meaning and constraints | Public status |
| --- | --- | --- | --- |
| `tensor` | `tensor ...` | Declares a named, typed multidimensional parameter or data array. Design types U8, I32, U32, F32, Q16; intended ranks 1–4. In a stave; max 256 tensor declarations per score. Shape/type checking and allocation are not implemented by the public parser. | Recognized; count checked |
| `scratch` | `scratch ...` | Declares temporary typed working storage used by graph operations rather than persistent model weights. Inside a stave; intended bounded rank 1–4. | Recognized |
| `equation` | `equation ...` | Describes an ordered operation or expression in a neural graph. Intended to reference signals, tensor indices and registered operators. Inside a stave; no general expression evaluator or lowering in the standalone release. | Recognized |
| `motif` | `motif ...` | Declares a bounded feature extraction or retrieval rule. Inside a stave; up to 64 per score. | Recognized; count checked |
| `chord` | `chord ...` | Declares a combination of registered input signals; intended to combine several inputs in a bounded graph (design maximum 16 inputs). Inside a stave. The released parser does not validate chord operands, perform aggregation or enforce the input-count design limit. | Recognized |
| `hush` | `hush ...` | Intended no-operation or unsafe-text fallback policy; not a command that silently runs a program. | Recognized |
| `network` | `network ...` | Describes network structure or operating policy. Also the name of a model stave; the two uses are distinct. | Recognized |

### Agent binding, routing and guidance

| Keyword | Form | Meaning and constraints | Public status |
| --- | --- | --- | --- |
| `model` | `model NAME` | Binds an agent to exactly one authored model score, outside staves. Standalone validation requires `--model` and a case-exact matching score name. Forbidden in model scores. | Validated |
| `guide` | `guide ROLE prompt TEXT...` or `guide ROLE tools TEXT...` | Intended role-specific instruction or tool guidance. The design describes bounded text, but the public parser only recognizes the declaration keyword. | Recognized |
| `route` | `route PRIMARY SECONDARY TERMS SECONDARY_TERMS` | Routing rule in an agent's routing stave: primary role, secondary role or `-`, comma-separated matching terms or `*`, and secondary terms, `*` (always) or `-`. The validator checks syntax and a final-only wildcard fallback. `resolve-route` performs deterministic text matching and returns names, without executing agents. | Validated and resolvable |
| `active_agents_per_role` | `active_agents_per_role ...` | Intended maximum number of concurrently active agents within one role. | Recognized |
| `registered_count` | `registered_count ...` | Describes number of registered agent entries. | Recognized |
| `role_family_count` | `role_family_count ...` | Describes count of agent role families. | Recognized |
| `shared_model` | `shared_model ...` | Describes a model shared by multiple agents; not a replacement for required `model NAME` binding. | Recognized |
| `model_access` | `model_access ...` | Describes allowed access to a model. | Recognized |
| `coordinator_finalize` | `coordinator_finalize ...` | Describes coordination and finalization of an agent task. | Recognized |

### Agent task, memory and output policies

| Keyword | Form | Meaning and constraints | Public status |
| --- | --- | --- | --- |
| `agent_context` | `agent_context ...` | Intended context available to an agent. | Recognized |
| `agent_memory` | `agent_memory ...` | Intended agent memory capacity or access policy. | Recognized |
| `agent_output` | `agent_output ...` | Intended output budget or format for an agent. | Recognized |
| `agent_revisions` | `agent_revisions ...` | Intended limits on agent revision attempts. | Recognized |
| `agent_tools` | `agent_tools ...` | Describes tools available to an agent. | Recognized |
| `context_tail` | `context_tail ...` | Describes the recent portion of context retained for a task. | Recognized |
| `failure` | `failure ...` | Describes failure handling or fallback behavior. | Recognized |
| `memory_namespace` | `memory_namespace ...` | Names the intended partition of memory for a task, role or model. | Recognized |
| `mode` | `mode ...` | Describes a selected operating mode. | Recognized |
| `preempt_at` | `preempt_at ...` | Describes a point or condition for interrupting scheduled work. | Recognized |
| `restart` | `restart ...` | Describes a restart or recovery policy. | Recognized |
| `result` | `result ...` | Describes the intended task result or its format. | Recognized |
| `role_memory` | `role_memory ...` | Describes memory scoped to an agent role. | Recognized |
| `task_journal` | `task_journal ...` | Describes a task progress journal. | Recognized |
| `task_restart` | `task_restart ...` | Describes task resumption or restart policy. | Recognized |
| `task_tool_budget` | `task_tool_budget ...` | Describes permitted tool-call budget per task. | Recognized |
| `tool_dispatch` | `tool_dispatch ...` | Describes dispatch rules for registered tools. | Recognized |
| `tool_result` | `tool_result ...` | Describes how tool results are represented or handled. | Recognized |
| `tool_result_size` | `tool_result_size ...` | Describes a bound on returned tool data. | Recognized |

### Permission and workspace policies

| Keyword | Form | Meaning and constraints | Public status |
| --- | --- | --- | --- |
| `permission_denied` | `permission_denied ...` | Describes behavior when permission is denied. | Recognized |
| `permission_modes` | `permission_modes ...` | Describes supported permission modes. | Recognized |
| `permission_profile` | `permission_profile ...` | Describes a permission profile. | Recognized |
| `project_access` | `project_access ...` | Describes allowed project access. | Recognized |
| `project_delete` | `project_delete ...` | Describes policy for deleting project entries; does not delete files. | Recognized |
| `project_move` | `project_move ...` | Describes policy for moving project entries; does not move files. | Recognized |
| `project_path` | `project_path ...` | Describes a project path policy, not arbitrary host filesystem access. | Recognized |
| `project_write` | `project_write ...` | Describes policy for writing project entries; does not write files. | Recognized |
| `workspace` | `workspace ...` | Describes a workspace and its logical scope. | Recognized |
| `workspace_context` | `workspace_context ...` | Describes workspace context exposed to a task. | Recognized |
| `workspace_entry` | `workspace_entry ...` | Describes a workspace entry or its metadata. | Recognized |
| `workspace_flush` | `workspace_flush ...` | Describes intended persistence or flushing of workspace data. | Recognized |

### Additional design bounds for guidance and routes

The historical guidance specification is descriptive. Public route resolution accepts at most 128 rules, with 64 terms per list and 64 bytes per term (subject to the general token limit), and at most 65,536 bytes of input text. It uses first-match, case-insensitive, accent-normalized substring matching after collapsing whitespace, underscores and hyphens. Role names are ASCII identifiers and a wildcard primary term is legal only as the last rule. A secondary role must have secondary terms or a wildcard; a missing secondary role must have `-`. No registry or agent execution is implied.

### Common constraints

- Source must be strict UTF-8 without a BOM; declaration tokens are printable ASCII. `#` starts a comment; spaces and tabs separate tokens. There is no token quoting.
- Source maximum 65,536 bytes, 4,096 lines, 4,096 bytes per line, 256 tokens per line and 128 bytes per token.
- Header order is domain, component, version, role, state, score. Declaration keywords and checked enum values are case-insensitive; identifiers retain spelling.
- `voice`, `tensor`, `scratch`, `equation`, `motif`, `chord` must be within staves. At most 256 voices per stave; 256 tensors and 64 motifs per score.
- Authored models need tier, tokens, pulse, vm, a nonempty profile_limits stave and terminal cadence. Prototypes require tier; tokens, pulse, vm, profile_limits and terminal cadence are optional. Reserved models permit only tier, reserved reason, profile_limits with `limits` and final end. They cannot include executable declarations.
- Agents may not declare tier, tokens, pulse, vm or reserved_state. Their model binding and terminal cadence are mandatory. The host checks a supplied authored model, not an installed model catalog.

### Executable kernel declarations (0.2.0)

Inside the source-version 5+ model `kernel` stave: `input NAME`, `constant NAME NUMBER`, `equation RESULT OP ARG...`, `emit NAME`. They are statically checked; `run-kernel` executes them on supplied JSON data. See [complete executable operator signatures](KERNEL.md).

## 2. Staves

These are all registered stave names. Their purpose is conceptual except for specifically validated structures such as model `profile_limits`.

| Role | Stave | Purpose |
| --- | --- | --- |
| model | `tokenizer` | Encoding, vocabulary and token framing. |
| model | `network` | Graph, parameters and neural signals. |
| model | `inference` | Generation, sampling and output. |
| model | `practice` | Training plan and corpus policy. |
| model | `memory` | Memory declarations and access. |
| model | `checkpoint` | Saving and restoring state. |
| model | `profile_limits` | Registered model resource-limit fields. |
| model | `behavior` | Model behavior policies. |
| model | `diagnostics` | Diagnostic settings. |
| model | `knowledge` | Knowledge or retrieval settings. |
| model | `output_safety` | Output fallback and safety policy. |
| model | `resources` | Resource budgets. |
| model | `tool_api` | Intended tool interface policy. |
| model | `architecture` | Model architecture definitions. |
| model | `kernel` | Explicit bounded FP32 execution (source version 5+; see KERNEL.md). |
| model | `neural` | Explicit dense neural topology and training settings (source version 5+; see NEURAL.md). |
| agent | `listen` | Agent input reception. |
| agent | `perceive` | Agent interpretation of input. |
| agent | `decide` | Decision policy. |
| agent | `perform` | Planned actions. |
| agent | `registry` | Agent or role registry. |
| agent | `role_guidance` | Role-specific guidance. |
| agent | `routing` | Task-route declarations. |
| agent | `scheduler` | Scheduling and task lifecycle policies. |

## 3. Registered agent voice families

An agent uses `voice FAMILY ARGUMENTS...` inside a stave. The published validator checks that FAMILY is in this complete list; it does not evaluate these operations or fully check their operands. Model voice fields outside `profile_limits` are profile-specific, not restricted to this agent list.

| Family | Intended purpose |
| --- | --- |
| `input` | Input data or its format. |
| `frame` | Control-token framing. |
| `encode` | Encoding data into token IDs. |
| `escape` | Escape/fallback handling during encoding. |
| `prompt` | Prompt preparation. |
| `generated` | Generated-token handling. |
| `initializer` | Parameter or state initialization. |
| `shifts` | Indexed positional shifts. |
| `mapping` | Mapping values or identifiers. |
| `embed` | Token or feature embedding. |
| `project` | Projection between representation spaces. |
| `normalize` | Normalization of representations. |
| `parameters` | Model weight or parameter definitions. |
| `token_input` | Current input token signal. |
| `hidden_state` | Recurrent or hidden representation. |
| `context` | Context construction or access. |
| `initial_hidden` | Initial hidden representation. |
| `sampler` | Token-selection policy. |
| `sample` | Selecting a token or value. |
| `generation` | Generation configuration and control. |
| `incomplete_escape` | Handling incomplete encoded escape sequences. |
| `prng` | Seeded pseudo-random number generation. |
| `objective` | Training objective. |
| `optimizer` | Optimizer choice and settings. |
| `corpus` | Training-data source and scope. |
| `access` | Data or memory access policy. |
| `run_id` | Training run identity. |
| `epochs` | Number or ordering of training passes. |
| `sequence` | Sequence preparation or ordering. |
| `backpropagation` | Backpropagation policy. |
| `gradient` | Gradient computation or handling. |
| `clip_scale` | Gradient clipping scale. |
| `update` | Weight or state update policy. |
| `progress` | Training progress reporting. |
| `checkpoint` | Checkpoint policy. |
| `working` | Working-memory configuration. |
| `longterm` | Long-term-memory configuration. |
| `remember` | Writing a memory entry. |
| `recall` | Retrieving a memory entry. |
| `working_store` | Working-memory store definition. |
| `layout` | Data or storage layout. |
| `longterm_store` | Persistent store definition. |
| `persist` | Durable persistence policy. |
| `weights` | Weight storage or handling. |
| `order` | Ordering of operations. |
| `state` | State definition or transition. |
| `checksum` | Integrity check policy. |
| `commit` | Commit of persistent data. |
| `load` | Loading saved state or data. |
| `emit_text` | Decoding/outputting text. |
| `output` | Output settings or destination. |
| `vm_memory_cap` | Virtual-machine memory bound. |
| `architecture` | Model architecture declaration. |
| `bpe` | Byte-pair-encoding configuration. |

## 4. Model profile fields

Inside `stave profile_limits`, an authored model uses `voice KEY VALUE [KEY VALUE ...]`; reserved and prototype models use `limits KEY VALUE [KEY VALUE ...]`. One or more pairs per line, no duplicate keys. Numeric values must be positive decimal integers within signed 64-bit range. Authored models are subject to independently configurable public ceilings; reserved/prototype numeric profile-limit values are not subject to those authored ceilings, but all three percentage fields must remain at most 100. Only `training_files` and `training_samples` accept the literal `unlimited`; for authored models this also requires an explicit `"unlimited"` public ceiling for the same key.

The table lists the independent default public ceilings, chosen as a configurable local-assistant resource profile. They are validation budgets, not measured capabilities or hardware requirements. Generate the complete profile using `symphony profile-init --output public.json`, edit the `limits` object, then pass `--profile public.json` to source validation, analysis, routing or reserved compilation. The JSON root must contain `"schema": 1` and a `"limits"` object. Omitted keys inherit defaults, unknown or duplicate keys and invalid values are rejected. Numeric separators are for readability; remove commas from numeric literals in source or JSON. Profile file size is bounded to 65,536 bytes. `message_tokens` is an additional profile-only ceiling for the `pulse` declaration.

| Field | Purpose | Default public ceiling |
| --- | --- | ---: |
| `message_tokens` | Ceiling for the top-level pulse declaration (profile only). | 131,072 |
| `prompt_tokens` | Input prompt token allowance. | 32,768 |
| `result_tokens` | Result token allowance. | 16,384 |
| `generator_tokens` | Generation token budget. | 16,384 |
| `beam_preview_tokens` | Token budget for candidate previews. | 512 |
| `context_tokens` | Context token capacity. | 65,536 |
| `working_memory_tokens` | Working-memory capacity in tokens. | 131,072 |
| `longterm_memory_tokens` | Long-term-memory capacity in tokens. | 2,000,000 |
| `private_memory_tokens` | Private-memory capacity in tokens. | 262,144 |
| `process_memory_mib` | Process memory in MiB; must equal vm memory_mib if authored. | 12,288 |
| `process_memory_bytes` | Process memory in bytes; must equal vm memory_mib × 1,048,576 if authored. | 12,884,901,888 |
| `training_tokens` | Training token budget. | 1,000,000,000 |
| `training_files` | Training file-count limit (also accepts unlimited). | 50,000 |
| `training_samples` | Training sample-count limit (also accepts unlimited). | 5,000,000 |
| `validation_tokens` | Validation token budget. | 10,000,000 |
| `test_tokens` | Test token budget. | 5,000,000 |
| `epochs` | Training epoch limit. | 12 |
| `task_steps` | Task-step limit. | 128 |
| `tool_calls` | Tool-call limit. | 64 |
| `training_environment_mib` | Training environment memory in MiB. | 8,192 |
| `training_file_bytes` | Maximum bytes for one training file. | 16,777,216 |
| `training_total_bytes` | Maximum combined bytes of training data. | 34,359,738,368 |
| `max_agents` | Agent-count limit. | 64 |
| `agent_working_memory_tokens` | Agent working-memory capacity in tokens. | 65,536 |
| `agent_result_tokens` | Agent result token allowance. | 16,384 |
| `cpu_hard_cap_percent` | CPU-use cap (%). | 85 |
| `available_ram_cap_percent` | Available RAM-use cap (%). | 80 |
| `gpu_usage_cap_percent` | GPU-use cap (%). | 90 |
| `tokenizer_vocabulary` | Tokenizer vocabulary capacity; must match tokens size if authored. | 65,536 |
| `tokenizer_training_tokens` | Tokenizer training token budget. | 20,000,000 |

Each profile supports at most one `profile_limits` stave and up to 64 fields (the registry currently contains 29 distinct keys). An authored or reserved profile must declare at least one key. The authored cross-field rules for VM memory and vocabulary apply when their corresponding profile fields are declared.

### Registered token profiles

| Profile | Vocabulary | Intended encoding |
| --- | ---: | --- |
| `bpe8192` | 8,192 | 13-bit byte-pair encoding profile |
| `bpe512` | 512 | 9-bit legacy byte-pair encoding profile |
| `sixbit_64` | 64 | 6-bit legacy compatibility profile |
| `custom` | User-defined | Vocabulary metadata, bounded by the selected public profile |

The standalone source parser checks the exact profile-name/size pair; it does not implement a general tokenizer training or inference command. A `tokens custom N` declaration permits describing any positive vocabulary size within the selected public profile's vocabulary ceiling; this is metadata only and does not create a tokenizer. These are model token IDs, not the encoding of SYMT1 lexical declarations.

## 5. Original graph operator vocabulary

These 26 names are part of the original design. A subset now has explicit executable signatures in the separate bounded kernel; the table below describes the historical design, not a general executable standard library. They explain the intended meaning of the operator names used with graph declarations. For actual signatures, limits and all 24 supported operations (including new operators), consult [KERNEL.md](KERNEL.md). The design also described indexed signals, addition, subtraction, multiplication, bounded sums, registered calls, zero initialization and seeded uniform initialization.

| Operator | Intended operation |
| --- | --- |
| `GATHER` | Select values by index. |
| `MATMUL` | Multiply matrices or compatible tensor dimensions. |
| `ADD` | Add values. |
| `SUBTRACT` | Subtract values. |
| `MULTIPLY` | Multiply values. |
| `DIVIDE` | Divide values. |
| `MAXIMUM` | Select the maximum of values. |
| `SQRT` | Square root. |
| `SUM` | Sum a bounded range or collection. |
| `SIGMOID` | Logistic activation. |
| `TANH` | Hyperbolic tangent activation. |
| `EXP` | Exponential. |
| `LOG` | Logarithm. |
| `ONE_HOT` | Represent a selected index as a one-hot vector. |
| `CLAMP` | Restrict values to a bounded range. |
| `STABLE_SOFTMAX` | Numerically stabilized softmax. |
| `CROSS_ENTROPY` | Cross-entropy loss. |
| `GRADIENT` | Compute derivatives. |
| `L2_NORM` | Euclidean norm. |
| `CLIP_GLOBAL` | Clip gradients using a global norm. |
| `APPLY_SGD` | Apply a stochastic-gradient-descent update. |
| `APPLY_ADAMW` | Apply a decoupled-weight-decay Adam update. |
| `XORSHIFT32` | 32-bit xorshift pseudo-random sequence. |
| `CATEGORICAL_SAMPLE` | Sample from categorical probabilities. |
| `SHA256` | SHA-256 digest. |
| `CRC32_IEEE` | IEEE CRC-32 checksum. |

Note: although the actual standalone host uses CRC-32 for artifact header integrity, that implementation does not make `CRC32_IEEE` callable from a Symphony equation. The original design listed SGD and AdamW optimizers and next-token cross-entropy; none is a standalone training command. The new kernel CROSS_ENTROPY computes a scalar loss only, not gradients or training.

## 6. Standalone commands that actually run

The neural candidate also provides `neural-init`, `neural-train`, `neural-run`, `neural-evaluate` and `--runtime-info`. See [neural runtime](NEURAL.md).

New: `run-kernel MODEL.fgsym --input INPUT.json [--profile FILE.json] [--output RESULT.json]`; see [the executable kernel catalog](KERNEL.md).

| Command | Behavior |
| --- | --- |
| `symphony --version` | Displays the published language and host version. |
| `symphony --help` (or `-h`) | Displays command usage. |
| `symphony profile-init [--output FILE.json]` | Generates the default independent profile as JSON. |
| `symphony validate-profile FILE.json` | Validates profile keys, numeric bounds, and schema. |
| `symphony analyze-source SOURCE.fgsym [--model MODEL.fgsym] [--profile FILE.json] [--output FILE.json]` | Emits validated score metadata, declared limits, tokenizer and declaration counts. |
| `symphony resolve-route AGENT.fgsym --model MODEL.fgsym --text TEXT [--profile FILE.json] [--output FILE.json]` | Returns matching primary and optional secondary role names and source line, or null fields if no match. Does not launch agents. |
| `symphony lex SOURCE.fgsym [--output FILE.symt1]` | Lexically encodes the source to SYMT1; not semantic validation. |
| `symphony validate-source SOURCE.fgsym [--model MODEL.fgsym] [--profile FILE.json]` | Validates canonical source and its checked declarations. Agents require the explicit model file. Does not execute a score. |
| `symphony compile-reserved SOURCE.fgsym [--profile FILE.json] [--output FILE.symp1]` | Validates and lowers a reserved model to a non-runnable SYMP1 plan containing its name, tier and reason; profile limits are validated but not serialized into the plan. |
| `symphony inspect PLAN.symp1 [--output FILE]` | Inspects a SYMP1 envelope and writes a binary SYR1 inspection result. Successful inspection is not execution. |

Binary artifacts and JSON are emitted to stdout unless `--output` names a new file. `--output` is not accepted by `validate-source`. Exit codes: 0 success, 2 invalid command usage, 65 rejected input or file operations. See [README](../README.md) for installing and running the commands.

## 7. Implementation references

The released source is authoritative for what the standalone program actually checks and executes:

- [SymphonyLex01.cs](../src/Symphony/SymphonyLex01.cs): lexical alphabet, limits and SYMT1 encoding.
- [SymphonySourceParser01.cs](../src/Symphony/SymphonySourceParser01.cs): complete recognized declaration vocabulary, score and stave rules, core field validation.
- [SymphonyVoiceVocabulary01.cs](../src/Symphony/SymphonyVoiceVocabulary01.cs): registered agent voice families.
- [SymphonyModelProfileLimits01.cs](../src/Symphony/SymphonyModelProfileLimits01.cs): registered model limit fields, authored maxima and value validation.
- [SymphonyReservedModelCompiler01.cs](../src/Symphony/SymphonyReservedModelCompiler01.cs): reserved-model plan generation.
- [SymphonyPlanEnvelopeInspector01.cs](../src/Symphony/SymphonyPlanEnvelopeInspector01.cs): SYMP1 envelope inspection.
- [SymphonyResourceProfile.cs](../src/Symphony/SymphonyResourceProfile.cs): configurable public ceilings and JSON profile validation.
- [SymphonyRouteRules.cs](../src/Symphony/SymphonyRouteRules.cs): validated route syntax and deterministic matching.
- [SymphonySourceAnalysis.cs](../src/Symphony/SymphonySourceAnalysis.cs): validated JSON source metadata.
- [Program.cs](../src/Symphony/Program.cs): standalone CLI and explicit file/model binding.

The original experimental runtime was discontinued; public development resumes experimentally in 0.2.0 with a bounded kernel and optimized tooling, without claiming general neural graph execution.
