using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.OperationalCostSummaries.Queries.GetOperationalCostSummary;

internal sealed class GetOperationalCostSummaryQueryValidator : AbstractValidator<GetOperationalCostSummaryQuery>
{
    public static readonly DateOnly MinDate = new(2000, 1, 1);
    public static readonly DateOnly MaxDate = new(2100, 12, 31);

    public GetOperationalCostSummaryQueryValidator()
    {
        RuleFor(x => x.OrchardId).NotEmpty()
            .WithErrorCode(OperationalCostSummaryValidationCodes.OrchardIdRequired)
            .WithMessage("Orchard identifier is required.");

        RuleFor(x => x.Scope).NotNull()
            .WithErrorCode(OperationalCostSummaryValidationCodes.ScopeRequired)
            .WithMessage("Cost summary scope is required.");

        RuleFor(x => x.Scope)
            .Must(v => Enum.IsDefined(v!.Value))
            .When(x => x.Scope.HasValue)
            .WithErrorCode(OperationalCostSummaryValidationCodes.ScopeInvalidValue)
            .WithMessage("Cost summary scope is not a supported value.");

        RuleFor(x => x.TargetId)
            .Must(v => v!.Value != Guid.Empty)
            .When(x => x.TargetId.HasValue)
            .WithErrorCode(OperationalCostSummaryValidationCodes.TargetIdInvalidValue)
            .WithMessage("Target identifier must not be an empty GUID.");

        RuleFor(x => x.FromDate).NotNull()
            .WithErrorCode(OperationalCostSummaryValidationCodes.FromDateRequired)
            .WithMessage("Start date is required.");

        RuleFor(x => x.ToDate).NotNull()
            .WithErrorCode(OperationalCostSummaryValidationCodes.ToDateRequired)
            .WithMessage("End date is required.");

        RuleFor(x => x.FromDate)
            .Must(v => v!.Value >= MinDate && v.Value <= MaxDate)
            .When(x => x.FromDate.HasValue)
            .WithErrorCode(OperationalCostSummaryValidationCodes.FromDateOutOfRange)
            .WithMessage("Start date must be between 2000-01-01 and 2100-12-31.");

        RuleFor(x => x.ToDate)
            .Must(v => v!.Value >= MinDate && v.Value <= MaxDate)
            .When(x => x.ToDate.HasValue)
            .WithErrorCode(OperationalCostSummaryValidationCodes.ToDateOutOfRange)
            .WithMessage("End date must be between 2000-01-01 and 2100-12-31.");

        RuleFor(x => x.ToDate)
            .Must((query, value) => value!.Value >= query.FromDate!.Value)
            .When(BothDatesInRange)
            .WithErrorCode(OperationalCostSummaryValidationCodes.ToDateBeforeFromDate)
            .WithMessage("End date must not be before the start date.");

        RuleFor(x => x.PageNumber).GreaterThanOrEqualTo(1)
            .WithErrorCode(CommonValidationCodes.PageNumberOutOfRange)
            .WithMessage("Page number must be at least 1.");

        RuleFor(x => x.PageSize).InclusiveBetween(1, 100)
            .WithErrorCode(CommonValidationCodes.PageSizeOutOfRange)
            .WithMessage("Page size must be between 1 and 100.");

        RuleFor(x => x.PageNumber)
            .Must((query, number) => ((long)number - 1) * query.PageSize <= int.MaxValue)
            .When(x => x.PageNumber >= 1 && x.PageSize >= 1)
            .WithErrorCode(CommonValidationCodes.PageNumberOutOfRange)
            .WithMessage("Page offset exceeds the supported range.");
    }

    private static bool BothDatesInRange(GetOperationalCostSummaryQuery query) =>
        query.FromDate is { } from && from >= MinDate && from <= MaxDate &&
        query.ToDate is { } to && to >= MinDate && to <= MaxDate;
}
