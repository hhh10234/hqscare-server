using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Orchards.Common;

namespace HQSCare.Application.Features.CareTasks.Commands.UpdateCareTaskNotes;

public sealed class UpdateCareTaskNotesCommandValidator : AbstractValidator<UpdateCareTaskNotesCommand>
{
    public UpdateCareTaskNotesCommandValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty()
            .WithErrorCode(CareTaskValidationCodes.IdRequired);

        RuleFor(x => x.RowVersion)
            .NotEmpty()
            .WithErrorCode(CareTaskValidationCodes.RowVersionRequired)
            .Must(RowVersionHelper.IsValidRowVersion)
            .WithErrorCode(CareTaskValidationCodes.RowVersionInvalid);

        RuleFor(x => x.Notes)
            .MaximumLength(1000)
            .WithErrorCode(CareTaskValidationCodes.NotesTooLong);
    }
}
