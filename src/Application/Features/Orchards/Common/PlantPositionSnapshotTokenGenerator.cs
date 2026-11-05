using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using NetTopologySuite.Geometries;

namespace HQSCare.Application.Features.Orchards.Common;

public sealed record ExistingPositionSnapshotItem(
    Guid Id,
    int Code,
    double X,
    double Y,
    string RowVersion);

public sealed record CandidatePositionSnapshotItem(
    int Code,
    double X,
    double Y,
    string Action,
    Guid? ExistingId);

public static class PlantPositionSnapshotTokenGenerator
{
    public const string AlgorithmVersion = "1.0";
    public const int TokenLength = 43;

    public static string GenerateToken(
        Guid orchardId,
        Guid zoneId,
        Guid rowId,
        string mode,
        int count,
        LineString rowLineGeometry,
        byte[] zoneRowVersion,
        byte[] plantingRowRowVersion,
        IReadOnlyList<ExistingPositionSnapshotItem> existingPositions,
        IReadOnlyList<CandidatePositionSnapshotItem> candidatePositions,
        IReadOnlyList<Guid> surplusPositionIds,
        CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        var scope = $"{orchardId:D}:{zoneId:D}:{rowId:D}";
        var modeStr = mode;
        var countStr = count.ToString(CultureInfo.InvariantCulture);

        var inputFingerprint = ComputeInputFingerprint(
            mode,
            rowLineGeometry,
            zoneRowVersion,
            plantingRowRowVersion,
            existingPositions,
            ct);

        var candidateFingerprint = ComputeCandidateFingerprint(
            candidatePositions,
            surplusPositionIds,
            ct);

        var canonicalPayload = $"{scope}:|:{modeStr}:|:{countStr}:|:{AlgorithmVersion}:|:{inputFingerprint}:|:{candidateFingerprint}";
        var payloadBytes = Encoding.UTF8.GetBytes(canonicalPayload);
        var hash = SHA256.HashData(payloadBytes);

        return Base64UrlEncode(hash);
    }

    public static string GenerateToken(
        Guid orchardId,
        Guid zoneId,
        Guid rowId,
        string mode,
        int count,
        LineString rowLineGeometry,
        byte[] zoneRowVersion,
        byte[] plantingRowRowVersion,
        IReadOnlyList<HQSCare.Domain.Entities.PlantPosition> existingPositions,
        IReadOnlyList<CalculatedCandidatePosition> candidatePositions,
        IReadOnlyList<Guid> surplusPositionIds,
        CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        var existingItems = existingPositions
            .Select(p => new ExistingPositionSnapshotItem(
                p.Id,
                p.PositionCode,
                p.Coordinates.X,
                p.Coordinates.Y,
                Convert.ToBase64String(p.RowVersion)))
            .ToList();

        var candidateItems = candidatePositions
            .Select(p => new CandidatePositionSnapshotItem(
                p.PositionCode,
                p.Coordinates.X,
                p.Coordinates.Y,
                p.ExpectedAction,
                p.ExistingPositionId))
            .ToList();

        return GenerateToken(
            orchardId,
            zoneId,
            rowId,
            mode,
            count,
            rowLineGeometry,
            zoneRowVersion,
            plantingRowRowVersion,
            existingItems,
            candidateItems,
            surplusPositionIds,
            ct);
    }

    public static bool IsValidToken(string? token)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length != TokenLength)
        {
            return false;
        }

        foreach (var c in token)
        {
            var isValidChar = (c >= 'A' && c <= 'Z')
                || (c >= 'a' && c <= 'z')
                || (c >= '0' && c <= '9')
                || c == '-'
                || c == '_';

            if (!isValidChar)
            {
                return false;
            }
        }

        return true;
    }

    private static string ComputeInputFingerprint(
        string mode,
        LineString rowLineGeometry,
        byte[] zoneRowVersion,
        byte[] plantingRowRowVersion,
        IReadOnlyList<ExistingPositionSnapshotItem> existingPositions,
        CancellationToken ct = default)
    {
        var sb = new StringBuilder();

        // WKT with G17 invariant coordinates
        sb.Append("LINESTRING(");
        for (var i = 0; i < rowLineGeometry.Coordinates.Length; i++)
        {
            ct.ThrowIfCancellationRequested();
            if (i > 0)
            {
                sb.Append(", ");
            }
            var c = rowLineGeometry.Coordinates[i];
            sb.Append(c.X.ToString("G17", CultureInfo.InvariantCulture));
            sb.Append(' ');
            sb.Append(c.Y.ToString("G17", CultureInfo.InvariantCulture));
        }
        sb.Append("):|:");

        sb.Append(Convert.ToBase64String(zoneRowVersion));
        sb.Append(":|:");
        sb.Append(Convert.ToBase64String(plantingRowRowVersion));
        sb.Append(":|:");

        // Existing positions JSON sorted by code
        var sortedExisting = existingPositions.OrderBy(p => p.Code).ToList();
        sb.Append('[');
        for (var i = 0; i < sortedExisting.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            if (i > 0)
            {
                sb.Append(',');
            }
            var p = sortedExisting[i];
            sb.Append("{\"id\":\"").Append(p.Id.ToString("D")).Append("\",");
            sb.Append("\"code\":").Append(p.Code.ToString(CultureInfo.InvariantCulture)).Append(',');
            sb.Append("\"x\":").Append(p.X.ToString("G17", CultureInfo.InvariantCulture)).Append(',');
            sb.Append("\"y\":").Append(p.Y.ToString("G17", CultureInfo.InvariantCulture)).Append(',');
            sb.Append("\"v\":\"").Append(p.RowVersion).Append("\"}");
        }
        sb.Append(']');

        if (string.Equals(mode, "Append", StringComparison.OrdinalIgnoreCase) && sortedExisting.Count > 0)
        {
            var last = sortedExisting[^1];
            sb.Append(":|:");
            sb.Append(last.Code.ToString(CultureInfo.InvariantCulture)).Append(':');
            sb.Append(last.X.ToString("G17", CultureInfo.InvariantCulture)).Append(':');
            sb.Append(last.Y.ToString("G17", CultureInfo.InvariantCulture));
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()))).ToLowerInvariant();
    }

    private static string ComputeCandidateFingerprint(
        IReadOnlyList<CandidatePositionSnapshotItem> candidatePositions,
        IReadOnlyList<Guid> surplusPositionIds,
        CancellationToken ct = default)
    {
        var sb = new StringBuilder();

        var sortedCandidates = candidatePositions.OrderBy(p => p.Code).ToList();
        sb.Append('[');
        for (var i = 0; i < sortedCandidates.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            if (i > 0)
            {
                sb.Append(',');
            }
            var p = sortedCandidates[i];
            sb.Append("{\"code\":").Append(p.Code.ToString(CultureInfo.InvariantCulture)).Append(',');
            sb.Append("\"x\":").Append(p.X.ToString("G17", CultureInfo.InvariantCulture)).Append(',');
            sb.Append("\"y\":").Append(p.Y.ToString("G17", CultureInfo.InvariantCulture)).Append(',');
            sb.Append("\"action\":\"").Append(p.Action).Append("\",");
            sb.Append("\"existingId\":");
            if (p.ExistingId.HasValue)
            {
                sb.Append('\"').Append(p.ExistingId.Value.ToString("D")).Append('\"');
            }
            else
            {
                sb.Append("null");
            }
            sb.Append('}');
        }
        sb.Append(']');

        sb.Append(":|:[");
        for (var i = 0; i < surplusPositionIds.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            if (i > 0)
            {
                sb.Append(',');
            }
            sb.Append('\"').Append(surplusPositionIds[i].ToString("D")).Append('\"');
        }
        sb.Append(']');

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()))).ToLowerInvariant();
    }

    public static string Base64UrlEncode(byte[] bytes)
    {
        var base64 = Convert.ToBase64String(bytes);
        return base64.TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }
}
