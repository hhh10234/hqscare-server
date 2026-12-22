using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.CareSchedule.Common;
using HQSCare.Application.Features.CareSchedule.Validation;

namespace HQSCare.Application.Features.CareSchedule.Queries.GetCareSchedule;

public sealed class GetCareScheduleQueryValidator : PaginatedQueryValidator<GetCareScheduleQuery>
{
    private static readonly HashSet<string> _validStatuses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Scheduled",
        "InProgress",
        "Completed",
        "Verified",
        "Cancelled",
        "Planned"
    };

    private static readonly HashSet<string> _validOperationalStates = new(StringComparer.OrdinalIgnoreCase)
    {
        CareScheduleOperationalState.WaitingVerification,
        CareScheduleOperationalState.Overdue,
        CareScheduleOperationalState.Due,
        CareScheduleOperationalState.Normal
    };

    public GetCareScheduleQueryValidator()
    {
        RuleFor(x => x.OrchardId)
            .Must(id => id != Guid.Empty)
            .WithErrorCode(CommonValidationCodes.OrchardIdInvalid)
            .WithMessage("Orchard identifier cannot be an empty GUID.")
            .When(x => x.OrchardId.HasValue);

        RuleFor(x => x.CropSeasonId)
            .Must(id => id != Guid.Empty)
            .WithErrorCode(CommonValidationCodes.CropSeasonIdInvalid)
            .WithMessage("Crop season identifier cannot be an empty GUID.")
            .When(x => x.CropSeasonId.HasValue);

        RuleFor(x => x.ZoneId)
            .Must(id => id != Guid.Empty)
            .WithErrorCode(CommonValidationCodes.ZoneIdInvalid)
            .WithMessage("Zone identifier cannot be an empty GUID.")
            .When(x => x.ZoneId.HasValue);

        RuleFor(x => x.StageId)
            .Must(id => id != Guid.Empty)
            .WithErrorCode(CommonValidationCodes.StageIdInvalid)
            .WithMessage("Stage identifier cannot be an empty GUID.")
            .When(x => x.StageId.HasValue);

        RuleFor(x => x)
            .Must(q => !q.FromDate.HasValue || !q.ToDate.HasValue || q.FromDate.Value <= q.ToDate.Value)
            .WithName("dateRange")
            .OverridePropertyName("dateRange")
            .WithErrorCode(CareScheduleValidationCodes.DateRangeInvalid)
            .WithMessage("From date cannot be later than to date.")
            .When(x => x.FromDate.HasValue && x.ToDate.HasValue);

        RuleFor(x => x.CareType)
            .Must(BeValidCareType)
            .WithErrorCode(CareScheduleValidationCodes.CareTypeInvalid)
            .WithMessage("Care type must be Recurring or OneTime.")
            .When(x => x.CareType is not null);

        RuleFor(x => x.Status)
            .Must(raw => BeValidCommaList(raw, _validStatuses))
            .WithErrorCode(CareScheduleValidationCodes.StatusInvalid)
            .WithMessage("Status filter contains empty or unsupported values.")
            .When(x => x.Status is not null);

        RuleFor(x => x.OperationalState)
            .Must(raw => BeValidCommaList(raw, _validOperationalStates))
            .WithErrorCode(CareScheduleValidationCodes.OperationalStateInvalid)
            .WithMessage("Operational state filter contains empty or unsupported values.")
            .When(x => x.OperationalState is not null);
    }

    private static bool BeValidCareType(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var trimmed = raw.Trim();
        return string.Equals(trimmed, "Recurring", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(trimmed, "OneTime", StringComparison.OrdinalIgnoreCase);
    }

    private static bool BeValidCommaList(string? raw, HashSet<string> allowedValues)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var tokens = raw.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        return tokens.Length > 0 && tokens.All(allowedValues.Contains);
    }
}
