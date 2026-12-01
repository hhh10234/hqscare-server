using System.Globalization;
using System.Text;

namespace HQSCare.Application.Features.CropSeasons.DTOs;

public sealed record PagedAdjustmentsDto
{
    public IReadOnlyList<CarePlanAdjustmentDto> Items { get; init; } = [];
    public string? NextCursor { get; init; }
    public bool HasMore { get; init; }
}

public sealed record AdjustmentHistoryCursor(DateOnly EffectiveDate, Guid AdjustmentId)
{
    private const string DateFormat = "yyyy-MM-dd";
    private const int MaxEncodedTokenLength = 128;

    public static string Encode(DateOnly effectiveDate, Guid adjustmentId)
    {
        if (effectiveDate == default)
        {
            throw new ArgumentException("Effective date cannot be default.", nameof(effectiveDate));
        }

        if (adjustmentId == Guid.Empty)
        {
            throw new ArgumentException("Adjustment identifier cannot be empty.", nameof(adjustmentId));
        }

        var payload = string.Create(
            CultureInfo.InvariantCulture,
            $"{effectiveDate.ToString(DateFormat, CultureInfo.InvariantCulture)}|{adjustmentId:D}");

        return Convert.ToBase64String(Encoding.UTF8.GetBytes(payload));
    }

    public static bool TryDecode(string? token, out AdjustmentHistoryCursor? cursor)
    {
        cursor = null;

        if (string.IsNullOrWhiteSpace(token) ||
            token.Length > MaxEncodedTokenLength ||
            token.Any(char.IsWhiteSpace))
        {
            return false;
        }

        Span<byte> buffer = stackalloc byte[MaxEncodedTokenLength];
        if (!Convert.TryFromBase64String(token, buffer, out var bytesWritten))
        {
            return false;
        }

        var payload = Encoding.UTF8.GetString(buffer[..bytesWritten]);
        var separatorIndex = payload.IndexOf('|');
        if (separatorIndex <= 0 || payload.IndexOf('|', separatorIndex + 1) >= 0)
        {
            return false;
        }

        var dateSpan = payload.AsSpan(0, separatorIndex);
        var idSpan = payload.AsSpan(separatorIndex + 1);

        if (!DateOnly.TryParseExact(
                dateSpan,
                DateFormat,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var effectiveDate) ||
            effectiveDate == default)
        {
            return false;
        }

        if (!Guid.TryParseExact(idSpan, "D", out var adjustmentId) ||
            adjustmentId == Guid.Empty)
        {
            return false;
        }

        // Reject non-canonical encodings (e.g., uppercase hex or non-zero padding bits)
        if (!string.Equals(Encode(effectiveDate, adjustmentId), token, StringComparison.Ordinal))
        {
            return false;
        }

        cursor = new AdjustmentHistoryCursor(effectiveDate, adjustmentId);
        return true;
    }
}
