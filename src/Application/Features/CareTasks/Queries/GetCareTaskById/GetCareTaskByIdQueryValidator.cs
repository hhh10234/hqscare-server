using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.CareTasks.Queries.GetCareTaskById;

public sealed class GetCareTaskByIdQueryValidator : AbstractValidator<GetCareTaskByIdQuery>
{
    public GetCareTaskByIdQueryValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty()
            .WithErrorCode(CareTaskValidationCodes.IdRequired)
            .WithMessage("Care task identifier is required.");
    }
}
