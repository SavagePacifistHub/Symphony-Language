using System.Buffers.Binary;
using System.Text;

namespace Symphony.Language;

/// <summary>
/// Small lexical bridge from Symphony's bounded ASCII declaration syntax to
/// SYMT1. It deliberately performs no semantic validation and no file I/O.
/// A general semantic parser and SYMP1 lowering component are still pending.
/// </summary>
public static class SymphonyLex01
{
    public const int MaxSourceBytes = 65_536;
    public const int MaxLineBytes = 4_096;
    public const int MaxLines = 4_096;
    public const int MaxTokensPerLine = 256;
    public const int MaxTokenBytes = 128;
    public const int HeaderBytes = 32;
    public const int MaxArtifactBytes = 1_048_576;

    private const ushort LanguageId = 0x000F;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    /// <summary>Tokenizes one UTF-8 Symphony source into the bounded SYMT1 interchange form.</summary>
    public static byte[] Encode(ReadOnlySpan<byte> source)
    {
        var records = Tokenize(source, out var bodyBytes);
        var result = new byte[checked(HeaderBytes + bodyBytes)];
        "SYMT1\0\0\0"u8.CopyTo(result);
        BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(8), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(result.AsSpan(12), LanguageId);
        BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(16), (uint)records.Count);
        BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(20), (uint)bodyBytes);
        var offset = HeaderBytes;
        foreach (var record in records)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(result.AsSpan(offset), checked((ushort)record.Line));
            BinaryPrimitives.WriteUInt16LittleEndian(result.AsSpan(offset + 2), checked((ushort)record.Tokens.Count));
            offset += 4;
            foreach (var token in record.Tokens)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(result.AsSpan(offset), checked((ushort)token.Length));
                offset += 2;
                offset += Encoding.ASCII.GetBytes(token.AsSpan(), result.AsSpan(offset));
            }
        }
        BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(24), Crc32.Compute(result.AsSpan(0, HeaderBytes)));
        return result;
    }

    // Shared canonical scanner: semantic parsing no longer serializes and decodes SYMT1.
    internal static List<SymphonySourceLine> Tokenize(ReadOnlySpan<byte> source, out int bodyBytes)
    {
        if (source.Length is 0 or > MaxSourceBytes)
            throw new FormatException("Symphony source is empty or exceeds its byte limit.");

        string text;
        try
        {
            text = StrictUtf8.GetString(source);
        }
        catch (DecoderFallbackException exception)
        {
            throw new FormatException("Symphony source must be strict UTF-8.", exception);
        }

        if (text.Length > 0 && text[0] == '\uFEFF')
            throw new FormatException("A UTF-8 BOM is not part of canonical Symphony source.");

        text = text.Replace("\r\n", "\n", StringComparison.Ordinal)
                   .Replace('\r', '\n');
        var lines = text.Split('\n');
        if (lines.Length > 1 && lines[^1].Length == 0)
            lines = lines[..^1];
        if (lines.Length > MaxLines)
            throw new FormatException("Symphony source exceeds its line limit.");

        var records = new List<SymphonySourceLine>(lines.Length);
        bodyBytes = 0;
        var headerRecordCount = 5;
        for (var index = 0; index < lines.Length; index++)
        {
            var line = lines[index];
            if (StrictUtf8.GetByteCount(line) > MaxLineBytes)
                throw AtLine(index, "line exceeds its byte limit");

            var comment = line.IndexOf('#');
            if (comment >= 0)
                line = line[..comment];
            var trimmed = line.Trim(' ', '\t');
            if (trimmed.Length == 0)
                continue;

            var tokens = trimmed.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length > MaxTokensPerLine)
                throw AtLine(index, "line contains too many tokens");
            if (records.Count == ushort.MaxValue)
                throw AtLine(index, "record count overflow");

            // A standalone forge splits the domain declaration into one more header record.
            if (records.Count == 0 && tokens.Length == 1
                && string.Equals(tokens[0], "forge", StringComparison.OrdinalIgnoreCase))
                headerRecordCount = 6;

            // Header identifiers and enum values are case-insensitive. Keep
            // the score symbol's spelling, then normalize body keywords only.
            if (records.Count < headerRecordCount)
            {
                for (var tokenIndex = 0; tokenIndex < tokens.Length; tokenIndex++)
                    tokens[tokenIndex] = tokens[tokenIndex].ToLowerInvariant();
            }
            else
            {
                tokens[0] = tokens[0].ToLowerInvariant();
            }

            bodyBytes += 4;
            foreach (var token in tokens)
            {
                ValidateToken(token, index);
                bodyBytes += 2 + token.Length;
            }
            records.Add(new SymphonySourceLine(index + 1, Array.AsReadOnly(tokens), null));
            if (bodyBytes > MaxArtifactBytes - HeaderBytes)
                throw AtLine(index, "token stream exceeds its artifact limit");
        }

        if (records.Count == 0)
            throw new FormatException("Symphony source contains no declarations.");
        return records;
    }

    private static void ValidateToken(string token, int lineIndex)
    {
        if (token.Length == 0 || token.Length > MaxTokenBytes)
            throw AtLine(lineIndex, "token is empty or exceeds its byte limit");

        foreach (var character in token)
        {
            if (character is < '!' or > '~' or '#')
                throw AtLine(lineIndex, "token contains a character outside the Symphony lexical alphabet");
        }
    }

    private static FormatException AtLine(int zeroBasedLine, string message) =>
        new($"Symphony line {zeroBasedLine + 1}: {message}.");

    private static class Crc32
    {
        private static readonly uint[] Table = CreateTable();

        public static uint Compute(ReadOnlySpan<byte> bytes)
        {
            var crc = 0xFFFFFFFFu;
            foreach (var value in bytes)
                crc = Table[(crc ^ value) & 0xFF] ^ (crc >> 8);
            return ~crc;
        }

        private static uint[] CreateTable()
        {
            var table = new uint[256];
            for (uint index = 0; index < table.Length; index++)
            {
                var value = index;
                for (var bit = 0; bit < 8; bit++)
                    value = (value & 1) == 0 ? value >> 1 : 0xEDB88320u ^ (value >> 1);
                table[index] = value;
            }
            return table;
        }
    }
}
