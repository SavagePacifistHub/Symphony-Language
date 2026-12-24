using System.Buffers.Binary;

namespace Symphony.Language;

/// <summary>
/// Bounded SYH1 request binding for Symphony inspection. It only accepts
/// operation 2 and never executes model or agent plans.
/// </summary>
public static class SymphonyInspectionProtocol01
{
    public const int RequestHeaderBytes = 16;
    public const int ResponseHeaderBytes = 16;
    public const int MaximumPayloadBytes = SymphonyPlanEnvelopeInspector01.MaximumArtifactBytes;

    private static ReadOnlySpan<byte> RequestMagic => "SYH1"u8;
    private static ReadOnlySpan<byte> ResponseMagic => "SYR1"u8;

    /// <summary>Validates an SYH1 inspect request and returns its fixed SYR1 status record.</summary>
    public static byte[] HandleInspectionRequest(ReadOnlySpan<byte> request)
    {
        uint operation = (uint)(request.Length > 4 ? request[4] : 0);
        var accepted = false;

        if (request.Length >= RequestHeaderBytes
            && request[..4].SequenceEqual(RequestMagic)
            && request[4] == 2
            && request[5..8].IndexOfAnyExcept((byte)0) < 0
            && BinaryPrimitives.ReadUInt32LittleEndian(request[12..16]) == 0)
        {
            var payloadBytes = BinaryPrimitives.ReadUInt32LittleEndian(request[8..12]);
            var declaredTotalBytes = (ulong)RequestHeaderBytes + payloadBytes;
            if (payloadBytes is >= SymphonyPlanEnvelopeInspector01.HeaderBytes and <= MaximumPayloadBytes
                && declaredTotalBytes == (ulong)request.Length)
            {
                try
                {
                    _ = SymphonyPlanEnvelopeInspector01.Inspect(request[RequestHeaderBytes..]);
                    accepted = true;
                }
                catch (FormatException)
                {
                    accepted = false;
                }
            }
        }

        var response = new byte[ResponseHeaderBytes];
        ResponseMagic.CopyTo(response);
        BinaryPrimitives.WriteUInt32LittleEndian(response.AsSpan(4), accepted ? 0u : 1u);
        BinaryPrimitives.WriteUInt32LittleEndian(response.AsSpan(8), operation);
        BinaryPrimitives.WriteUInt32LittleEndian(response.AsSpan(12), 0);
        return response;
    }
}
