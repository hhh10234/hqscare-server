using System.IO.Compression;
using System.Text.Json;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;

namespace HQSCare.Application.Features.Orchards.Common;

public sealed record OrchardLayoutSnapshotPayload(
    GeoJsonPolygon? Boundary,
    double? BoundaryAreaSquareMeters,
    IReadOnlyList<VersionedZoneDetailResponse> Zones);

public static class OrchardLayoutSnapshotSerializer
{
    public const int MaxDecompressedPayloadBytes = 32 * 1024 * 1024;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static byte[] Compress(OrchardLayoutSnapshotPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);

        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            JsonSerializer.Serialize(gzip, payload, JsonOptions);
        }

        return output.ToArray();
    }

    public static Result<OrchardLayoutSnapshotPayload> Decompress(byte[] compressedPayload)
    {
        ArgumentNullException.ThrowIfNull(compressedPayload);
        if (compressedPayload.Length == 0)
        {
            return Result.Failure<OrchardLayoutSnapshotPayload>(ZoneErrors.MapReadLimitExceeded);
        }

        using var input = new MemoryStream(compressedPayload);
        using var gzip = new GZipStream(input, CompressionMode.Decompress);
        using var output = new MemoryStream();

        var buffer = new byte[16 * 1024];
        var totalRead = 0;
        int bytesRead;
        while ((bytesRead = gzip.Read(buffer, 0, buffer.Length)) > 0)
        {
            totalRead += bytesRead;
            if (totalRead > MaxDecompressedPayloadBytes)
            {
                return Result.Failure<OrchardLayoutSnapshotPayload>(ZoneErrors.MapReadLimitExceeded);
            }

            output.Write(buffer, 0, bytesRead);
        }

        output.Position = 0;
        var payload = JsonSerializer.Deserialize<OrchardLayoutSnapshotPayload>(output, JsonOptions);
        if (payload is null)
        {
            return Result.Failure<OrchardLayoutSnapshotPayload>(ZoneErrors.MapReadLimitExceeded);
        }

        return Result.Success(payload);
    }
}
