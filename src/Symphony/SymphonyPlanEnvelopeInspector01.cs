using System.Buffers.Binary;
using System.Text;

namespace Symphony.Language;

/// <summary>
/// Reads the bounded SYMP1 v2 envelope, required records and the declared
/// score-name, tier and reserved-state payload schemas. It never executes a plan.
/// </summary>
public static class SymphonyPlanEnvelopeInspector01
{
    public const int HeaderBytes = 32;
    public const int MaximumArtifactBytes = 1_048_576;
    public const int MaximumRecords = 4_096;

    private static ReadOnlySpan<byte> Magic => "SYMP1\0\0\0"u8;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public static SymphonyPlanEnvelopeInfo Inspect(ReadOnlySpan<byte> artifact)
    {
        if (artifact.Length is < HeaderBytes or > MaximumArtifactBytes)
            throw new FormatException("SYMP1 artifact is outside its permitted byte bounds.");
        if (!artifact[..8].SequenceEqual(Magic))
            throw new FormatException("SYMP1 artifact magic is invalid.");

        var header = artifact[..HeaderBytes];
        var version = BinaryPrimitives.ReadUInt32LittleEndian(header[8..]);
        var languageId = BinaryPrimitives.ReadUInt16LittleEndian(header[12..]);
        var role = BinaryPrimitives.ReadUInt16LittleEndian(header[14..]);
        var recordCount = BinaryPrimitives.ReadUInt32LittleEndian(header[16..]);
        var bodyBytes = BinaryPrimitives.ReadUInt32LittleEndian(header[20..]);
        var expectedCrc = BinaryPrimitives.ReadUInt32LittleEndian(header[24..]);
        var reserved = BinaryPrimitives.ReadUInt32LittleEndian(header[28..]);

        if (version != 2 || languageId != 0x000F || role is < 1 or > 3 || reserved != 0)
            throw new FormatException("SYMP1 artifact header fields are unsupported or nonzero-reserved.");
        if (recordCount is < 1 or > MaximumRecords || bodyBytes != artifact.Length - HeaderBytes)
            throw new FormatException("SYMP1 record count or body length is invalid.");
        if (ComputeHeaderCrc(header) != expectedCrc)
            throw new FormatException("SYMP1 header CRC32 does not match.");

        var counts = new uint[22];
        var payloads = new List<PayloadRange>(checked((int)recordCount));
        var offset = HeaderBytes;
        for (var index = 0u; index < recordCount; index++)
        {
            if (artifact.Length - offset < 8)
                throw new FormatException("SYMP1 record header is truncated.");

            var recordHeader = artifact.Slice(offset, 8);
            var type = BinaryPrimitives.ReadUInt16LittleEndian(recordHeader);
            var flags = BinaryPrimitives.ReadUInt16LittleEndian(recordHeader[2..]);
            var payloadBytes = BinaryPrimitives.ReadUInt32LittleEndian(recordHeader[4..]);
            offset += 8;

            if (type is < 1 or > 21 || flags != 0 || payloadBytes > artifact.Length - offset)
                throw new FormatException("SYMP1 record type, flags or payload length is invalid.");

            counts[type]++;
            payloads.Add(new PayloadRange(type, offset, checked((int)payloadBytes)));
            offset = checked(offset + (int)payloadBytes);
        }

        if (offset != artifact.Length)
            throw new FormatException("SYMP1 artifact contains trailing or undeclared record bytes.");

        ValidateRequiredRecordPresence(role, counts);
        ValidatePayloadSchemas(role, payloads, artifact);

        return new SymphonyPlanEnvelopeInfo(role, recordCount, bodyBytes, Array.AsReadOnly(counts));
    }

    private static void ValidateRequiredRecordPresence(ushort role, IReadOnlyList<uint> counts)
    {
        if (role == 3)
        {
            ValidateReservedModelProfile(counts);
            return;
        }

        RequireExactlyOne(counts, 1, "score");
        RequireExactlyOne(counts, 3, "token profile");
        RequireExactlyOne(counts, 10, "output");
        RequireExactlyOne(counts, 11, "cadence");

        if (role == 1)
        {
            RequireNone(counts, 12, "reserved-state");
            RequireExactlyOne(counts, 2, "model tier");
            RequireExactlyOne(counts, 6, "model practice plan");
            RequireExactlyOne(counts, 13, "tokenizer");
            RequireAtLeastOne(counts, 14, "parameter tensor");
            RequireAtLeastOne(counts, 15, "equation");
            RequireExactlyOne(counts, 16, "training objective");
            RequireExactlyOne(counts, 17, "optimizer");
            RequireAtLeastOne(counts, 18, "persistent memory store");
            RequireExactlyOne(counts, 19, "sampler");
            RequireExactlyOne(counts, 20, "checkpoint policy");
            return;
        }

        RequireAtLeastOne(counts, 4, "agent voice");
        RequireAtLeastOne(counts, 5, "agent memory policy");
        RequireExactlyOne(counts, 6, "agent practice plan");
        RequireExactlyOne(counts, 7, "shared model binding");
        RequireAtLeastOne(counts, 18, "persistent memory store");
        RequireNone(counts, 2, "model tier");
        RequireNone(counts, 12, "reserved-state");
    }

    private static void ValidateReservedModelProfile(IReadOnlyList<uint> counts)
    {
        RequireExactlyOne(counts, 1, "reserved model score");
        RequireExactlyOne(counts, 2, "reserved model tier");
        RequireExactlyOne(counts, 12, "reserved model state");

        for (var recordType = 3; recordType <= 21; recordType++)
        {
            if (recordType != 12 && counts[recordType] != 0)
                throw new FormatException("Reserved model plans cannot contain executable profile records.");
        }
    }

    private static void ValidatePayloadSchemas(
        ushort role, IReadOnlyList<PayloadRange> payloads, ReadOnlySpan<byte> artifact)
    {
        var name = FindPayload(1, payloads, artifact);
        ValidateUtf8Name(name, 64, "score name");

        if (role is 1 or 3)
        {
            var tier = FindPayload(2, payloads, artifact);
            if (tier.Length != 1 || tier[0] is < 1 or > 5)
                throw new FormatException("SYMP1 tier payload must contain one registered tier id.");
        }

        if (role == 3)
        {
            var reason = ReadLengthPrefixedUtf8(FindPayload(12, payloads, artifact), 128, "reserved-state reason");
            if (reason.Length == 0 || !reason.All(character =>
                    character is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '_'))
                throw new FormatException("SYMP1 reserved-state reason must be one ASCII identifier token.");
        }
    }

    private static ReadOnlySpan<byte> FindPayload(
        ushort type, IReadOnlyList<PayloadRange> payloads, ReadOnlySpan<byte> artifact)
    {
        foreach (var payload in payloads)
        {
            if (payload.Type == type)
                return artifact.Slice(payload.Offset, payload.Length);
        }

        throw new FormatException($"SYMP1 payload type {type} is missing.");
    }

    private static void ValidateUtf8Name(ReadOnlySpan<byte> payload, int maximumBytes, string field)
    {
        var name = ReadLengthPrefixedUtf8(payload, maximumBytes, field);
        if (name is "." or ".." || name.Any(character => char.IsControl(character) || char.IsWhiteSpace(character) ||
                character is '/' or '\\' or ':'))
            throw new FormatException($"SYMP1 {field} contains a path, whitespace or control character.");
    }

    private static string ReadLengthPrefixedUtf8(ReadOnlySpan<byte> payload, int maximumBytes, string field)
    {
        if (payload.Length < 2)
            throw new FormatException($"SYMP1 {field} payload is truncated.");
        var nameBytes = BinaryPrimitives.ReadUInt16LittleEndian(payload);
        if (nameBytes is 0 || nameBytes > maximumBytes || payload.Length != 2 + nameBytes)
            throw new FormatException($"SYMP1 {field} length is invalid.");
        try
        {
            return StrictUtf8.GetString(payload[2..]);
        }
        catch (DecoderFallbackException exception)
        {
            throw new FormatException($"SYMP1 {field} must be strict UTF-8.", exception);
        }
    }

    private static void RequireExactlyOne(IReadOnlyList<uint> counts, int recordType, string name)
    {
        if (counts[recordType] != 1)
            throw new FormatException($"SYMP1 profile requires exactly one {name} record.");
    }

    private static void RequireAtLeastOne(IReadOnlyList<uint> counts, int recordType, string name)
    {
        if (counts[recordType] == 0)
            throw new FormatException($"SYMP1 profile requires at least one {name} record.");
    }

    private static void RequireNone(IReadOnlyList<uint> counts, int recordType, string name)
    {
        if (counts[recordType] != 0)
            throw new FormatException($"SYMP1 profile cannot contain a {name} record.");
    }

    internal static uint ComputeHeaderCrc(ReadOnlySpan<byte> header)
    {
        Span<byte> copy = stackalloc byte[HeaderBytes];
        header.CopyTo(copy);
        copy[24..28].Clear();
        var crc = 0xFFFFFFFFu;
        foreach (var value in copy)
        {
            crc ^= value;
            for (var bit = 0; bit < 8; bit++)
                crc = (crc & 1) == 0 ? crc >> 1 : 0xEDB88320u ^ (crc >> 1);
        }
        return ~crc;
    }

    private readonly record struct PayloadRange(ushort Type, int Offset, int Length);
}

public sealed record SymphonyPlanEnvelopeInfo(
    ushort Role,
    uint RecordCount,
    uint BodyBytes,
    IReadOnlyList<uint> RecordCountsByType);
