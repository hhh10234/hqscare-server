using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.CareTasks.Queries.GetExecutedCareTasks;

internal sealed class GetExecutedCareTasksQueryValidator : AbstractValidator<GetExecutedCareTasksQuery>
{
    public static readonly DateOnly MinDate = new(2000, 1, 1);
    public static readonly DateOnly MaxDate = new(2100, 12, 31);

    public GetExecutedCareTasksQueryValidator()
    {
        RuleFor(x => x.OrchardId)
            .NotEmpty()
            .WithErrorCode(CareTaskValidationCodes.OrchardIdRequired)
            .WithMessage("Orchard identifier is required.");

        RuleFor(x => x.Status)
            .Must(s => s is null || s == CareTaskStatus.Completed || s == CareTaskStatus.Verified)
            .WithErrorCode(CareTaskValidationCodes.StatusInvalidValue)
            .WithMessage("Status must be Completed or Verified.");

        RuleFor(x => x.PageNumber)
            .GreaterThanOrEqualTo(1)
            .WithErrorCode(CommonValidationCodes.PageNumberOutOfRange)
            .WithMessage("Page number must be at least 1.");

        RuleFor(x => x.PageSize)
            .InclusiveBetween(1, 100)
            .WithErrorCode(CommonValidationCodes.PageSizeOutOfRange)
            .WithMessage("Page size must be between 1 and 100.");

        RuleFor(x => x.PageNumber)
            .Must((q, n) => ((long)n - 1) * q.PageSize <= int.MaxValue)
            .WithErrorCode(CommonValidationCodes.PageNumberOutOfRange)
            .WithMessage("Page offset exceeds the supported range.")
            .When(x => x.PageNumber >= 1 && x.PageSize >= 1);

        RuleFor(x => x.FromDate)
            .Must(v => !v.HasValue || (v.Value >= MinDate && v.Value <= MaxDate))
            .WithErrorCode(CareTaskValidationCodes.FromDateOutOfRange)
            .WithMessage("Start date must be between 2000-01-01 and 2100-12-31.");

        RuleFor(x => x.ToDate)
            .Must(v => !v.HasValue || (v.Value >= MinDate && v.Value <= MaxDate))
            .WithErrorCode(CareTaskValidationCodes.ToDateOutOfRange)
            .WithMessage("End date must be between 2000-01-01 and 2100-12-31.");

        RuleFor(x => x.FromDate)
            .Must((q, v) => v!.Value <= q.ToDate!.Value)
            .WithErrorCode(CareTaskValidationCodes.FromDateGreaterThanToDate)
            .WithMessage("From date must be earlier than or equal to to date.")
            .When(BothDatesInRange);
    }

    private static bool BothDatesInRange(GetExecutedCareTasksQuery q) =>
        q.FromDate is { } from && from >= MinDate && from <= MaxDate &&
        q.ToDate is { } to && to >= MinDate && to <= MaxDate;
}
