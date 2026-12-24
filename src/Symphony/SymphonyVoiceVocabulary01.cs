namespace Symphony.Language;

/// <summary>Registered voice families used by canonical agent operation declarations.</summary>
internal static class SymphonyVoiceVocabulary01
{
    private static readonly HashSet<string> AgentFamilies = new(StringComparer.OrdinalIgnoreCase)
    {
        "input", "frame", "encode", "escape", "prompt", "generated", "initializer", "shifts",
        "mapping", "embed", "project", "normalize", "parameters", "token_input", "hidden_state",
        "context", "initial_hidden", "sampler", "sample", "generation", "incomplete_escape", "prng",
        "objective", "optimizer", "corpus", "access", "run_id", "epochs", "sequence", "backpropagation",
        "gradient", "clip_scale", "update", "progress", "checkpoint", "working", "longterm", "remember",
        "recall", "working_store", "layout", "longterm_store", "persist", "weights", "order", "state",
        "checksum", "commit", "load", "emit_text", "output", "vm_memory_cap", "architecture", "bpe"
    };

    public static bool IsRegisteredAgentFamily(string value) => AgentFamilies.Contains(value);
}
