using System.Globalization;
using System.Text.Json;

namespace Symphony.Language;

/// <summary>Independent public validation ceilings; profiles describe budgets, not runtime allocation.</summary>
public sealed class SymphonyResourceProfile
{
    public const int MaximumProfileBytes = 65_536;
    private static readonly Dictionary<string, long?> PublicDefaults = new(StringComparer.OrdinalIgnoreCase)
    {
        ["message_tokens"] = 131072L,
        ["prompt_tokens"] = 32768L,
        ["result_tokens"] = 16384L,
        ["generator_tokens"] = 16384L,
        ["beam_preview_tokens"] = 512L,
        ["context_tokens"] = 65536L,
        ["working_memory_tokens"] = 131072L,
        ["longterm_memory_tokens"] = 2000000L,
        ["private_memory_tokens"] = 262144L,
        ["process_memory_mib"] = 12288L,
        ["process_memory_bytes"] = 12884901888L,
        ["training_tokens"] = 1000000000L,
        ["training_files"] = 50000L,
        ["training_samples"] = 5000000L,
        ["validation_tokens"] = 10000000L,
        ["test_tokens"] = 5000000L,
        ["epochs"] = 12L,
        ["task_steps"] = 128L,
        ["tool_calls"] = 64L,
        ["training_environment_mib"] = 8192L,
        ["training_file_bytes"] = 16777216L,
        ["training_total_bytes"] = 34359738368L,
        ["max_agents"] = 64L,
        ["agent_working_memory_tokens"] = 65536L,
        ["agent_result_tokens"] = 16384L,
        ["cpu_hard_cap_percent"] = 85L,
        ["available_ram_cap_percent"] = 80L,
        ["gpu_usage_cap_percent"] = 90L,
        ["tokenizer_vocabulary"] = 65536L,
        ["tokenizer_training_tokens"] = 20000000L,
    };
    private readonly Dictionary<string, long?> limits;
    private SymphonyResourceProfile(Dictionary<string, long?> values) => limits = values;
    public static SymphonyResourceProfile Default { get; } =
        new(new Dictionary<string, long?>(PublicDefaults, StringComparer.OrdinalIgnoreCase));
    public long Maximum(string field) => limits[field] ?? long.MaxValue;
    public bool AllowsUnlimited(string field) => limits[field] is null;
    public static bool IsUnlimitedField(string field) =>
        field.Equals("training_files", StringComparison.OrdinalIgnoreCase) ||
        field.Equals("training_samples", StringComparison.OrdinalIgnoreCase);
    public static bool IsPercentage(string field) =>
        field.Equals("cpu_hard_cap_percent", StringComparison.OrdinalIgnoreCase) ||
        field.Equals("available_ram_cap_percent", StringComparison.OrdinalIgnoreCase) ||
        field.Equals("gpu_usage_cap_percent", StringComparison.OrdinalIgnoreCase);

    public static SymphonyResourceProfile Parse(ReadOnlySpan<byte> input)
    {
        if (input.Length is < 1 or > MaximumProfileBytes)
            throw new FormatException("Public profile size is outside its permitted bounds.");
        try
        {
            using var json = JsonDocument.Parse(input.ToArray(), new JsonDocumentOptions { MaxDepth = 4 });
            if (json.RootElement.ValueKind != JsonValueKind.Object)
                throw new FormatException("Public profile must be a JSON object.");
            var rootNames = new HashSet<string>(StringComparer.Ordinal);
            JsonElement fields = default;
            foreach (var property in json.RootElement.EnumerateObject())
            {
                if (!rootNames.Add(property.Name))
                    throw new FormatException("Duplicate public profile field.");
                if (property.Name == "schema")
                {
                    if (property.Value.ValueKind != JsonValueKind.Number ||
                        !property.Value.TryGetInt32(out var schema) || schema != 1)
                        throw new FormatException("Public profile schema must be 1.");
                }
                else if (property.Name == "limits") fields = property.Value;
                else throw new FormatException("Unknown public profile property.");
            }
            if (!rootNames.Contains("schema") || fields.ValueKind != JsonValueKind.Object)
                throw new FormatException("Public profile requires schema and limits.");
            var values = new Dictionary<string, long?>(PublicDefaults, StringComparer.OrdinalIgnoreCase);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var property in fields.EnumerateObject())
            {
                if (!PublicDefaults.ContainsKey(property.Name) || !seen.Add(property.Name))
                    throw new FormatException("Public profile limit is unknown or duplicated.");
                if (IsUnlimitedField(property.Name) && property.Value.ValueKind == JsonValueKind.String &&
                    property.Value.GetString() == "unlimited")
                    values[property.Name] = null;
                else
                {
                    if (property.Value.ValueKind != JsonValueKind.Number ||
                        !property.Value.TryGetInt64(out var number) || number <= 0 ||
                        (IsPercentage(property.Name) && number > 100))
                        throw new FormatException($"Invalid value for public profile limit '{property.Name}'.");
                    values[property.Name] = number;
                }
            }
            // The two caps can be independently tightened, but neither conversion may overflow.
            if (values["process_memory_mib"] > long.MaxValue / 1_048_576)
                throw new FormatException("Public process memory in MiB exceeds the representable byte range.");
            return new SymphonyResourceProfile(values);
        }
        catch (JsonException exception)
        {
            throw new FormatException("Public profile must be valid JSON.", exception);
        }
    }

    public byte[] Encode() => SymphonyJson.Encode(w=>
    {
        w.WriteStartObject(); w.WriteNumber("schema",1); w.WriteStartObject("limits");
        foreach(var (name,value) in limits)
        {
            if(value.HasValue) w.WriteNumber(name,value.Value);
            else w.WriteString(name,"unlimited");
        }
        w.WriteEndObject();w.WriteEndObject();
    },true);
}
