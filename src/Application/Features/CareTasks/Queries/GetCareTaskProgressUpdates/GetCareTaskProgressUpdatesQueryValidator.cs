using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.CareTasks.Queries.GetCareTaskProgressUpdates;

public sealed class GetCareTaskProgressUpdatesQueryValidator : PaginatedQueryValidator<GetCareTaskProgressUpdatesQuery>
{
    public GetCareTaskProgressUpdatesQueryValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty()
            .WithErrorCode(CareTaskValidationCodes.IdRequired)
            .WithMessage("Care task identifier is required.");
    }
}
