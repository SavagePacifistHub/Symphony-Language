using System.Globalization;
using System.Text.Json;

namespace Symphony.Language;

/// <summary>Machine-readable metadata for a validated source. No inference or training.</summary>
public static class SymphonySourceAnalysis
{
    public static byte[] Encode(SymphonySourceDocument source)
    {
        var declarations = source.Body.GroupBy(line => line.Tokens[0], StringComparer.OrdinalIgnoreCase)
            .OrderBy(group => group.Key, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.Count());
        var limits = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in source.Body.Where(line =>
            string.Equals(line.Stave, "profile_limits", StringComparison.OrdinalIgnoreCase) &&
            line.Tokens[0] is "voice" or "limits"))
            for (var index = 1; index + 1 < line.Tokens.Count; index += 2)
            {
                var value = line.Tokens[index + 1];
                limits.Add(line.Tokens[index], long.TryParse(value, NumberStyles.None,
                    CultureInfo.InvariantCulture, out var number) ? (object)number : value);
            }
        var tokens = source.Body.FirstOrDefault(line => line.Stave is null && line.Tokens[0] == "tokens");
        var model = source.Body.FirstOrDefault(line => line.Stave is null && line.Tokens[0] == "model");
        var payload = new
        {
            version = source.Version, role = source.Role, state = source.State, score = source.ScoreName,
            runnable = false,
            model = model?.Tokens[1],
            tokenProfile = tokens is null ? null : new { name = tokens.Tokens[1],
                vocabulary = long.Parse(tokens.Tokens[2], CultureInfo.InvariantCulture) },
            staves = source.Body.Where(line => line.Tokens[0] == "stave").Select(line => line.Tokens[1]).ToArray(),
            declarations, limits
        };
        return JsonSerializer.SerializeToUtf8Bytes(payload, new JsonSerializerOptions { WriteIndented = true });
    }
}
