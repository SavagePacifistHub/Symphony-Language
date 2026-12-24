namespace Symphony.Language;

/// <summary>Validates the shared key/value vocabulary used by model profile limit staves.</summary>
internal static class SymphonyModelProfileLimits01
{
    private const int MaximumLimitFields = 64;
    private static readonly HashSet<string> KnownLimitFields = new(StringComparer.OrdinalIgnoreCase)
    {
        "prompt_tokens", "result_tokens", "generator_tokens", "beam_preview_tokens",
        "context_tokens", "working_memory_tokens", "longterm_memory_tokens", "private_memory_tokens",
        "process_memory_mib", "process_memory_bytes", "training_tokens", "training_files",
        "training_samples", "validation_tokens", "test_tokens", "epochs", "task_steps", "tool_calls",
        "training_environment_mib", "training_file_bytes", "training_total_bytes", "max_agents",
        "agent_working_memory_tokens", "agent_result_tokens", "cpu_hard_cap_percent",
        "available_ram_cap_percent", "gpu_usage_cap_percent", "tokenizer_vocabulary",
        "tokenizer_training_tokens"
    };
    private static readonly HashSet<string> PercentageFields = new(StringComparer.OrdinalIgnoreCase)
    {
        "cpu_hard_cap_percent", "available_ram_cap_percent", "gpu_usage_cap_percent"
    };

    /// <summary>Validates model profile limit staves and returns the total number of fields.</summary>
    public static int Validate(IReadOnlyList<SymphonySourceLine> body, string state, SymphonyResourceProfile? profile = null)
    {
        profile ??= SymphonyResourceProfile.Default;
        var staveCount = 0;
        var fieldCount = 0;
        var fields = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var expectedDirective = state == "authored" ? "voice" : "limits";

        foreach (var line in body)
        {
            if (line.Tokens.Count > 0 &&
                line.Tokens[0].Equals("limits", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(line.Stave, "profile_limits", StringComparison.OrdinalIgnoreCase))
                throw At(line, "limits declarations are only valid inside profile_limits");

            if (!string.Equals(line.Stave, "profile_limits", StringComparison.OrdinalIgnoreCase))
                continue;

            if (line.Tokens.Count == 0)
                continue;
            if (string.Equals(line.Tokens[0], "stave", StringComparison.OrdinalIgnoreCase))
            {
                staveCount++;
                continue;
            }
            if (string.Equals(line.Tokens[0], "endstave", StringComparison.OrdinalIgnoreCase))
                continue;

            if (!line.Tokens[0].Equals(expectedDirective, StringComparison.OrdinalIgnoreCase) ||
                line.Tokens.Count < 3 || (line.Tokens.Count - 1) % 2 != 0)
                throw At(line, $"{state} profile limits must use {expectedDirective} key/value pairs");

            for (var index = 1; index < line.Tokens.Count; index += 2)
            {
                var name = line.Tokens[index];
                var value = line.Tokens[index + 1];
                if (!KnownLimitFields.Contains(name) || !IsValidLimitValue(name, value, state, profile) || !fields.Add(name))
                    throw At(line, "profile limit field is unknown, invalid or duplicated");
                fieldCount++;
                if (fieldCount > MaximumLimitFields)
                    throw At(line, "profile limit field count exceeds 64");
            }
        }

        if (staveCount > 1)
            throw new FormatException("Symphony model may declare one profile_limits stave only.");
        if ((state == "authored" || state == "reserved") && (staveCount != 1 || fieldCount == 0))
            throw new FormatException($"Symphony model state '{state}' requires one non-empty profile_limits stave.");
        return fieldCount;
    }

    public static bool TryGetPositiveInteger(
        IReadOnlyList<SymphonySourceLine> body, string state, string name, out long value)
    {
        var expectedDirective = state == "authored" ? "voice" : "limits";
        foreach (var line in body)
        {
            if (!string.Equals(line.Stave, "profile_limits", StringComparison.OrdinalIgnoreCase) ||
                line.Tokens.Count < 3 || !line.Tokens[0].Equals(expectedDirective, StringComparison.OrdinalIgnoreCase))
                continue;

            for (var index = 1; index + 1 < line.Tokens.Count; index += 2)
            {
                if (line.Tokens[index].Equals(name, StringComparison.OrdinalIgnoreCase) &&
                    long.TryParse(line.Tokens[index + 1], out value))
                    return true;
            }
        }

        value = 0;
        return false;
    }

    private static bool IsValidLimitValue(string name, string value, string state, SymphonyResourceProfile profile)
    {
        if ((name.Equals("training_files", StringComparison.OrdinalIgnoreCase) ||
             name.Equals("training_samples", StringComparison.OrdinalIgnoreCase)) &&
            value.Equals("unlimited", StringComparison.OrdinalIgnoreCase))
            return state != "authored" || profile.AllowsUnlimited(name);

        if (value.Length is <= 0 or > 64 || !value.All(character => character is >= '0' and <= '9') ||
            !long.TryParse(value, out var parsed) || parsed <= 0 ||
            (PercentageFields.Contains(name) && parsed > 100))
            return false;

        return state != "authored" ||
               parsed <= profile.Maximum(name);
    }

    private static FormatException At(SymphonySourceLine line, string message) =>
        new($"Symphony source line {line.Line}: {message}.");
}
