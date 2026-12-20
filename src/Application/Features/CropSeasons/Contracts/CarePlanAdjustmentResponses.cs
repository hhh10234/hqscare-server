using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using System.Globalization;
using System.Text;

namespace HQSCare.Application.Features.CropSeasons.Contracts;

public sealed record AdjustCarePlanResponse
{
    private readonly Func<string>? _rowVersionProvider;
    private readonly string _newRowVersion = string.Empty;

    public Guid AdjustmentId { get; init; }
    public Guid CropSeasonId { get; init; }
    public Guid CareActionId { get; init; }
    public Guid TargetStageId { get; init; }
    public string BaselineRuleSnapshot { get; init; } = "{}";
    public string OriginalRule { get; init; } = string.Empty;
    public string AdjustedRule { get; init; } = string.Empty;
    public string Reason { get; init; } = string.Empty;
    public DateOnly EffectiveDate { get; init; }
    public int? NewCycleIntervalDays { get; init; }
    public DateOnly? NewOneTimeDate { get; init; }
    public string Status { get; init; } = string.Empty;
    public CarePlanDeviationClassification DeviationClassification { get; init; }
    public CarePlanAdjustmentApprovalStatus ApprovalStatus { get; init; }
    public PhiDecisionResponse PhiDecision { get; init; } = new(true, false, []);
    public DateTimeOffset? AppliedAt { get; init; }
    public DateOnly? AppliedExpectedDate { get; init; }
    public DateOnly? AnchorVerifiedDate { get; init; }

    public string NewRowVersion
    {
        get => _rowVersionProvider is null ? _newRowVersion : _rowVersionProvider();
        init => _newRowVersion = value;
    }

    public AdjustCarePlanResponse()
    {
    }

    public AdjustCarePlanResponse(Func<string> rowVersionProvider)
    {
        _rowVersionProvider = rowVersionProvider;
    }
}

public sealed record CarePlanAdjustmentResponse
{
    public Guid AdjustmentId { get; init; }
    public Guid CareActionId { get; init; }
    public Guid TargetStageId { get; init; }
    public string BaselineRuleSnapshot { get; init; } = "{}";
    public string OriginalRule { get; init; } = string.Empty;
    public string AdjustedRule { get; init; } = string.Empty;
    public string Reason { get; init; } = string.Empty;
    public DateOnly EffectiveDate { get; init; }
    public int? NewCycleIntervalDays { get; init; }
    public DateOnly? NewOneTimeDate { get; init; }
    public string Status { get; init; } = string.Empty;
    public CarePlanDeviationClassification DeviationClassification { get; init; }
    public CarePlanAdjustmentApprovalStatus ApprovalStatus { get; init; }
    public PhiDecisionResponse PhiDecision { get; init; } = new(true, false, []);
    public DateTimeOffset? AppliedAt { get; init; }
    public DateOnly? AppliedExpectedDate { get; init; }
    public DateOnly? AnchorVerifiedDate { get; init; }
    public string? ReviewerCredentialRef { get; init; }
    public DateTimeOffset? ReviewedAt { get; init; }
    public string? ReviewDecisionNote { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
}

public sealed record PagedAdjustmentsResponse
{
    public IReadOnlyList<CarePlanAdjustmentResponse> Items { get; init; } = [];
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

public enum PhiDecisionReasonCode
{
    PhiShorteningForbidden = 1,
    PhiEvidenceInsufficient = 2
}

public sealed record PhiDecisionResponse(bool CanSubmit, bool CanApprove, IReadOnlyList<PhiDecisionReasonCode> ReasonCodes)
{
    public static PhiDecisionResponse From(Error error, bool canApprove) => error == CropSeasonErrors.PhiShorteningForbidden
        ? new(false, false, [PhiDecisionReasonCode.PhiShorteningForbidden])
        : error == CropSeasonErrors.PhiEvidenceInsufficient
            ? new(false, false, [PhiDecisionReasonCode.PhiEvidenceInsufficient])
            : new(true, canApprove, []);
}
