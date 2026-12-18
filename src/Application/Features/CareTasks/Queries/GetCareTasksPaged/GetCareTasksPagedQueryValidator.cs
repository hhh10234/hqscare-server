using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.CareTasks.Queries.GetCareTasksPaged;

public sealed class GetCareTasksPagedQueryValidator : PaginatedQueryValidator<GetCareTasksPagedQuery>
{
    public GetCareTasksPagedQueryValidator()
    {
        RuleFor(x => x.MemberOrchardId)
            .NotEmpty()
            .WithErrorCode(CareTaskValidationCodes.MemberOrchardIdRequired)
            .WithMessage("Member orchard identifier is required.");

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
