# Symphony 0.2.0 language reference

This is the standalone public source contract, not a promise of general neural-network execution. The standalone host implements lexical analysis, canonical score validation, reserved-model lowering, plan inspection, and explicit bounded FP32 vector kernel execution.

For a complete catalog of keywords such as `pulse`, `chord`, and `route`, see the [keyword, function and operation reference](FUNCTIONS.md).

## Source files

The extension is `.fgsym`. The source is strict UTF-8. Canonical declaration tokens use printable ASCII apart from the comment marker `#`. Spaces and tabs separate tokens; quotes do not group them. The lexer accepts LF, CRLF and CR line boundaries. Symbols and score names retain their spelling, while the supported declaration keywords are matched case-insensitively.

| Limit | Value |
| --- | ---: |
| Source bytes | 65,536 |
| Lines | 4,096 |
| Bytes per line | 4,096 |
| Bytes per token | 128 |
| Tokens per line | 256 |
| Staves per score | 32 |
| Voices per stave | 256 |
| Artifact bytes | 1,048,576 |

## Header and score structure

The ordered header fields are:

| Field | Accepted form |
| --- | --- |
| Domain | `forge domain symph` (or `forge` and `domain symph` on separate lines) |
| Component | `comp 15` |
| Source format version | `vers N`, one digit from 1 through 9 |
| Role | `role model` or `role agent` |
| State | `state authored`, `state reserved`, or `state prototype`; agents must be authored |
| Score name | `score NAME`, one safe token of at most 64 bytes |

A score ends with a final `end`. The domain identifier is preserved for source compatibility; the standalone host requires no companion compiler or engine.

A stave is opened by `stave NAME` and closed by `endstave`. Staves cannot nest or repeat. Model staves: tokenizer, network, inference, practice, memory, checkpoint, profile_limits, behavior, diagnostics, knowledge, output_safety, resources, tool_api, architecture, kernel and neural (source version 5+). Agent staves: listen, perceive, decide, perform, registry, role_guidance, routing, scheduler.

Declarations `voice`, `tensor`, `scratch`, `equation`, `motif` and `chord` belong inside a stave. The structural parser does not imply that every tensor or equation declaration can be lowered to an executable plan.

## Models

Authored models declare exactly one supported `tier` (strongest, strong, medium, weak, very_light), one token profile, a pulse and virtual-memory bound, a nonempty profile-limits stave, and a terminal cadence. The independent resource profile supplies the ceilings for authored fields, pulse, VM memory and vocabulary; it can be passed explicitly as JSON via `--profile`.

- `tokens PROFILE SIZE`: bpe8192 / 8192; bpe512 / 512; sixbit_64 / 64; or custom / positive vocabulary size within the selected public profile. Custom declares metadata only.
- `pulse message N tokens`: positive N within the configured parser bound.
- `vm memory_mib N`: positive N within the configured parser bound.
- Inside `profile_limits`, authored models use `voice` with registered key/value pairs. Reserved and prototype models use `limits` instead. Values are bounded positive integers where required; training_files and training_samples may accept unlimited (for an authored model, the public profile must explicitly permit unlimited).
- The terminal cadence is `cadence eos` or `cadence handoff`, immediately before `end`.

A reserved model declares a tier, one `reserved_state` reason, and one profile_limits stave. It cannot contain executable declarations. `compile-reserved` validates the source and produces a **non-runnable** SYMP1 role-3 plan. It does not lower the full model graph or its limit values.

Prototype models describe prospective profiles, not trained executable models. Version 5+ authored/prototype models may explicitly declare a bounded executable kernel stave (see [KERNEL.md](KERNEL.md)); The separate neural stave supports bounded dense-network training and inference, described in [NEURAL.md](NEURAL.md); neither enables arbitrary graph execution.

## Agents

An authored agent binds exactly one model using `model NAME` outside staves and ends with a terminal cadence. Agent voice declarations must start with a registered voice family. During standalone `validate-source`, the user supplies the model file explicitly with `--model`. Its role must be model, state authored, and score name must match the binding exactly, including case. The same selected resource profile is applied to the bound model.

The routing stave permits ordered `route PRIMARY SECONDARY TERMS SECONDARY_TERMS` declarations. Primary roles are identifiers, secondary roles may be `-`, and terms are comma-separated identifiers; `*` is a wildcard. A wildcard primary term can occur only in the final rule. `resolve-route` returns the first matching role and a secondary role if its terms match. It does not execute agents or tools.

## Tools

- `profile-init [--output FILE.json]`: generate the public defaults.
- `validate-profile FILE.json`: check the profile schema and individual ceilings.
- `analyze-source SOURCE.fgsym [--profile FILE.json] [--model MODEL.fgsym]`: emit validated score metadata as JSON.
- `resolve-route AGENT.fgsym --model MODEL.fgsym --text TEXT [--profile FILE.json]`: evaluate routing rules and emit the selected roles as JSON.

A profile JSON has schema 1 and a limits object; omitted values inherit public defaults. The profile does not automatically allocate resources. See [FUNCTIONS.md](FUNCTIONS.md#4-model-profile-fields) for the field catalog.

- `run-kernel MODEL.fgsym --input INPUT.json [--profile FILE.json] [--output FILE.json]`: validate and execute an explicit bounded FP32 kernel.

## Artifacts

- **SYMT1:** lexical interchange stream, version 1. A successful lex command confirms only lexical encoding, not full source semantics.
- **SYMP1:** bounded plan envelope, version 2. Record and header structure are checked by the inspector. Current standalone lowering is limited to reserved models.
- **SYR1:** 16-byte binary inspection result. A zero status indicates acceptance of the checked envelope; it does not prove execution.

The implementation source in `src/Symphony` is the authoritative reference for exact limits, supported fields, record layouts, and validation rules.
