using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.CareTasks.Queries.GetCareTasksPaged;

public sealed class GetCareTasksPagedQueryValidator : AbstractValidator<GetCareTasksPagedQuery>
{
    public GetCareTasksPagedQueryValidator()
    {
        RuleFor(x => x.MemberOrchardId)
            .NotEmpty()
            .WithErrorCode(CareTaskValidationCodes.MemberOrchardIdRequired)
            .WithMessage("Member orchard identifier is required.");

        RuleFor(x => x.PageNumber)
            .GreaterThanOrEqualTo(1)
            .WithErrorCode(CareTaskValidationCodes.PageNumberOutOfRange)
            .WithMessage("Page number must be at least 1.");

        RuleFor(x => x.PageSize)
            .InclusiveBetween(1, 100)
            .WithErrorCode(CareTaskValidationCodes.PageSizeOutOfRange)
            .WithMessage("Page size must be between 1 and 100.");

        RuleFor(x => x.PageNumber)
            .Must((query, number) => ((long)number - 1) * query.PageSize <= int.MaxValue)
            .WithErrorCode(CareTaskValidationCodes.PageNumberOutOfRange)
            .WithMessage("Page offset exceeds the supported range.")
            .When(x => x.PageNumber >= 1 && x.PageSize >= 1);

        RuleFor(x => x.Status)
            .IsInEnum()
            .WithErrorCode(CareTaskValidationCodes.StatusInvalidValue)
            .WithMessage("Care task status is invalid.")
            .When(x => x.Status.HasValue);

        RuleFor(x => x.TaskType)
            .IsInEnum()
            .WithErrorCode(CareTaskValidationCodes.TaskTypeInvalidValue)
            .WithMessage("Care task type is invalid.")
            .When(x => x.TaskType.HasValue);

        RuleFor(x => x.FromDate)
            .Must((query, fromDate) => !fromDate.HasValue || !query.ToDate.HasValue || fromDate.Value <= query.ToDate.Value)
            .WithErrorCode(CareTaskValidationCodes.FromDateGreaterThanToDate)
            .WithMessage("From date must be earlier than or equal to to date.")
            .When(x => x.FromDate.HasValue && x.ToDate.HasValue);
    }
}
