using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Orchards.Common;

namespace HQSCare.Application.Features.CareTasks.Commands.CancelCareTask;

public sealed class CancelCareTaskCommandValidator : AbstractValidator<CancelCareTaskCommand>
{
    public CancelCareTaskCommandValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty()
            .WithErrorCode(CareTaskValidationCodes.IdRequired);

        RuleFor(x => x.RowVersion)
            .NotEmpty()
            .WithErrorCode(CareTaskValidationCodes.RowVersionRequired)
            .Must(RowVersionHelper.IsValidRowVersion)
            .WithErrorCode(CareTaskValidationCodes.RowVersionInvalid);

        RuleFor(x => x.CancellationReason)
            .NotEmpty()
            .WithErrorCode(CareTaskValidationCodes.CancellationReasonRequired)
            .MaximumLength(500)
            .WithErrorCode(CareTaskValidationCodes.CancellationReasonTooLong);
    }
}
