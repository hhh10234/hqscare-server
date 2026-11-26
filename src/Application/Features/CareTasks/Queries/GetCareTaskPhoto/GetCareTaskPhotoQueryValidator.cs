using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.CareTasks.Queries.GetCareTaskPhoto;

public sealed class GetCareTaskPhotoQueryValidator : AbstractValidator<GetCareTaskPhotoQuery>
{
    public GetCareTaskPhotoQueryValidator()
    {
        RuleFor(x => x.TaskId)
            .NotEmpty()
            .WithErrorCode(CareTaskValidationCodes.TaskIdRequired)
            .WithMessage("Care task identifier is required.");

        RuleFor(x => x.PhotoId)
            .NotEmpty()
            .WithErrorCode(CareTaskValidationCodes.PhotoIdRequired)
            .WithMessage("Photo identifier is required.");
    }
}
