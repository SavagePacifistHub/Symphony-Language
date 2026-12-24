using System.Globalization;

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
        return SymphonyJson.Encode(w=>
        {
            w.WriteStartObject();
            w.WriteNumber("version",source.Version);w.WriteString("role",source.Role);w.WriteString("state",source.State);w.WriteString("score",source.ScoreName);
            w.WriteBoolean("runnable",false);w.WriteString("model",model?.Tokens[1]);
            if(tokens is null) w.WriteNull("tokenProfile");
            else {w.WriteStartObject("tokenProfile");w.WriteString("name",tokens.Tokens[1]);w.WriteNumber("vocabulary",long.Parse(tokens.Tokens[2],CultureInfo.InvariantCulture));w.WriteEndObject();}
            w.WriteStartArray("staves");foreach(var line in source.Body.Where(line=>line.Tokens[0]=="stave")) w.WriteStringValue(line.Tokens[1]);w.WriteEndArray();
            w.WriteStartObject("declarations");foreach(var (name,count) in declarations) w.WriteNumber(name,count);w.WriteEndObject();
            w.WriteStartObject("limits");foreach(var (name,value) in limits) {if(value is long n) w.WriteNumber(name,n);else w.WriteString(name,(string)value);}w.WriteEndObject();
            if(source.Neural is { } spec)
            {
                w.WriteStartObject("neural");w.WriteNumber("inputWidth",spec.InputWidth);w.WriteNumber("outputWidth",spec.OutputWidth);w.WriteNumber("parameters",spec.Parameters);
                w.WriteBoolean("trainable",true);w.WriteString("backend",SymphonyCpuMath.Backend);w.WriteEndObject();
            }
            w.WriteEndObject();
        },true);
    }
}
