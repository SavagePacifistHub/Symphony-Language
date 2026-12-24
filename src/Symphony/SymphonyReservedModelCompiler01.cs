using System.Buffers.Binary;
using System.Text;

namespace Symphony.Language;

/// <summary>Validates and lowers non-runnable reserved model scores to SYMP1 role 3.</summary>
public static class SymphonyReservedModelCompiler01
{
    private const int MaximumReasonBytes = 128;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    /// <summary>Compiles a reserved model score to a metadata-only SYMP1 artifact.</summary>
    public static byte[] Compile(ReadOnlySpan<byte> source, SymphonyResourceProfile? profile = null)
    {
        var syntax = SymphonySourceParser01.Parse(source, profile);
        if (syntax.Role != "model" || syntax.State != "reserved")
            throw new FormatException("The reserved model compiler accepts only role model in state reserved.");
        var profileLimitCount = SymphonyModelProfileLimits01.Validate(syntax.Body, syntax.State, profile);
        string text;
        try
        {
            text = StrictUtf8.GetString(source);
        }
        catch (DecoderFallbackException exception)
        {
            throw new FormatException("Symphony source must be strict UTF-8.", exception);
        }

        var records = ReadRecords(text);
        var index = ValidateHeader(records);
        var (tierId, reason) = ValidateReservedBody(records, index, profileLimitCount);
        var scoreName = records[index - 1].Tokens[1];

        using var body = new MemoryStream();
        WriteRecord(body, 1, EncodeLengthPrefixed(Encoding.UTF8.GetBytes(scoreName)));
        WriteRecord(body, 2, [tierId]);
        WriteRecord(body, 12, EncodeLengthPrefixed(Encoding.ASCII.GetBytes(reason)));

        var artifact = new byte[checked(SymphonyPlanEnvelopeInspector01.HeaderBytes + (int)body.Length)];
        var header = artifact.AsSpan(0, SymphonyPlanEnvelopeInspector01.HeaderBytes);
        "SYMP1\0\0\0"u8.CopyTo(header);
        BinaryPrimitives.WriteUInt32LittleEndian(header[8..], 2);
        BinaryPrimitives.WriteUInt16LittleEndian(header[12..], 0x000F);
        BinaryPrimitives.WriteUInt16LittleEndian(header[14..], 3);
        BinaryPrimitives.WriteUInt32LittleEndian(header[16..], 3);
        BinaryPrimitives.WriteUInt32LittleEndian(header[20..], checked((uint)body.Length));
        body.GetBuffer().AsSpan(0, checked((int)body.Length)).CopyTo(artifact.AsSpan(SymphonyPlanEnvelopeInspector01.HeaderBytes));
        BinaryPrimitives.WriteUInt32LittleEndian(header[24..], SymphonyPlanEnvelopeInspector01.ComputeHeaderCrc(header));

        _ = SymphonyPlanEnvelopeInspector01.Inspect(artifact);
        return artifact;
    }

    private static List<SourceRecord> ReadRecords(string text)
    {
        text = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        var lines = text.Split('\n');
        var records = new List<SourceRecord>();
        for (var index = 0; index < lines.Length; index++)
        {
            var line = lines[index];
            var comment = line.IndexOf('#');
            if (comment >= 0) line = line[..comment];
            var trimmed = line.Trim(' ', '\t');
            if (trimmed.Length == 0) continue;
            records.Add(new SourceRecord(index + 1,
                trimmed.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries)));
        }
        return records;
    }

    private static int ValidateHeader(IReadOnlyList<SourceRecord> records)
    {
        var index = 0;
        if (index < records.Count && IsRecord(records[index], "forge", "domain", "symph"))
        {
            index++;
        }
        else if (index + 1 < records.Count && IsRecord(records[index], "forge") &&
                 IsRecord(records[index + 1], "domain", "symph"))
        {
            index += 2;
        }
        else
        {
            throw At(records.Count > 0 ? records[0] : new SourceRecord(1, []), "Forge/domain header is invalid");
        }

        RequireRecord(records, ref index, "comp", "15");
        if (index >= records.Count || records[index].Tokens.Length != 2 ||
            !EqualsToken(records[index].Tokens[0], "vers") || records[index].Tokens[1].Length != 1 ||
            records[index].Tokens[1][0] is < '1' or > '9')
            throw At(index < records.Count ? records[index] : new SourceRecord(1, []), "source version must be one digit from 1 to 9");
        index++;
        RequireRecord(records, ref index, "role", "model");
        RequireRecord(records, ref index, "state", "reserved");

        if (index >= records.Count || records[index].Tokens.Length != 2 || !EqualsToken(records[index].Tokens[0], "score"))
            throw At(index < records.Count ? records[index] : new SourceRecord(1, []), "reserved model score name is missing");
        var name = records[index].Tokens[1];
        if (Encoding.UTF8.GetByteCount(name) is < 1 or > 64 || name is "." or ".." ||
            name.Any(character => char.IsControl(character) || char.IsWhiteSpace(character) || character is '/' or '\\' or ':'))
            throw At(records[index], "score name is invalid");
        return index + 1;
    }

    private static (byte TierId, string Reason) ValidateReservedBody(
        IReadOnlyList<SourceRecord> records, int index, int profileLimitCount)
    {
        byte? tierId = null;
        string? reason = null;
        var staveOpen = false;
        var limitsStaveSeen = false;
        var ended = false;

        for (; index < records.Count; index++)
        {
            var record = records[index];
            var parts = record.Tokens;
            if (ended) throw At(record, "declaration appears after end");

            if (!staveOpen && parts[0].Equals("tier", StringComparison.OrdinalIgnoreCase))
            {
                if (parts.Length != 2 || tierId is not null)
                    throw At(record, "tier is malformed or duplicated");
                tierId = parts[1].ToLowerInvariant() switch
                {
                    "strongest" => 1,
                    "strong" => 2,
                    "medium" => 3,
                    "weak" => 4,
                    "very_light" => 5,
                    _ => throw At(record, "tier is unsupported")
                };
                continue;
            }

            if (!staveOpen && parts[0].Equals("reserved_state", StringComparison.OrdinalIgnoreCase))
            {
                if (parts.Length != 2 || reason is not null || parts[1].Length > MaximumReasonBytes ||
                    !parts[1].All(IsIdentifierCharacter))
                    throw At(record, "reserved_state must be one identifier token and appear once");
                reason = parts[1];
                continue;
            }

            if (!staveOpen && parts[0].Equals("stave", StringComparison.OrdinalIgnoreCase))
            {
                if (parts.Length != 2 || !parts[1].Equals("profile_limits", StringComparison.OrdinalIgnoreCase) ||
                    limitsStaveSeen)
                    throw At(record, "reserved models may declare one profile_limits stave only");
                limitsStaveSeen = true;
                staveOpen = true;
                continue;
            }

            if (staveOpen && parts.Length == 1 && parts[0].Equals("endstave", StringComparison.OrdinalIgnoreCase))
            {
                staveOpen = false;
                continue;
            }

            if (!staveOpen && parts.Length == 1 && parts[0].Equals("end", StringComparison.OrdinalIgnoreCase))
            {
                ended = true;
                continue;
            }

            if (staveOpen)
            {
                continue;
            }

            throw At(record, "reserved models cannot contain executable declarations");
        }

        if (staveOpen || !limitsStaveSeen || !ended || tierId is null || reason is null || profileLimitCount == 0)
            throw new FormatException("Reserved model score is missing its tier, reason, profile limits or final end.");
        return (tierId.Value, reason);
    }

    private static byte[] EncodeLengthPrefixed(ReadOnlySpan<byte> value)
    {
        var payload = new byte[checked(2 + value.Length)];
        BinaryPrimitives.WriteUInt16LittleEndian(payload, checked((ushort)value.Length));
        value.CopyTo(payload.AsSpan(2));
        return payload;
    }

    private static void WriteRecord(Stream body, ushort type, ReadOnlySpan<byte> payload)
    {
        Span<byte> header = stackalloc byte[8];
        BinaryPrimitives.WriteUInt16LittleEndian(header, type);
        BinaryPrimitives.WriteUInt16LittleEndian(header[2..], 0);
        BinaryPrimitives.WriteUInt32LittleEndian(header[4..], checked((uint)payload.Length));
        body.Write(header);
        body.Write(payload);
    }

    private static bool IsIdentifierCharacter(char character) =>
        character is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '_';

    private static bool EqualsToken(string actual, string expected) =>
        actual.Equals(expected, StringComparison.OrdinalIgnoreCase);

    private static bool IsRecord(SourceRecord record, params string[] expected) =>
        record.Tokens.Length == expected.Length &&
        record.Tokens.Zip(expected).All(pair => EqualsToken(pair.First, pair.Second));

    private static void RequireRecord(IReadOnlyList<SourceRecord> records, ref int index, params string[] expected)
    {
        if (index >= records.Count || !IsRecord(records[index], expected))
            throw At(index < records.Count ? records[index] : new SourceRecord(1, []),
                $"expected '{string.Join(' ', expected)}' in the reserved model header");
        index++;
    }

    private static FormatException At(SourceRecord record, string message) =>
        new($"Symphony reserved model line {record.Line}: {message}.");

    private sealed record SourceRecord(int Line, string[] Tokens);
}
