using FluentValidation;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Findings.Contracts;
using HQSCare.Application.Features.Findings.Validation;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.Findings.Commands.ChangeFinding;

public sealed record ChangeFindingCommand(Guid OrchardId, Guid Id, string RowVersion, string Reason, CorrectFindingRequest? Correction)
    : ICommand<Result>;

internal sealed class ChangeFindingCommandValidator : AbstractValidator<ChangeFindingCommand>
{
    public ChangeFindingCommandValidator()
    {
        RuleFor(x => x.OrchardId).NotEmpty().WithErrorCode(CommonValidationCodes.OrchardIdInvalid);
        RuleFor(x => x.Id).NotEmpty().WithErrorCode(CommonValidationCodes.FindingIdInvalid);
        RuleFor(x => x.RowVersion).Cascade(CascadeMode.Stop).NotEmpty().WithErrorCode(FindingValidationCodes.RowVersionInvalidFormat)
            .Must(RowVersionHelper.IsValidRowVersion).WithErrorCode(FindingValidationCodes.RowVersionInvalidFormat);
        RuleFor(x => x.Reason).Cascade(CascadeMode.Stop).NotEmpty().WithErrorCode(FindingValidationCodes.ChangeReasonInvalid)
            .Must(reason => reason?.Trim().Length is > 0 and <= ChangeHistory.MaxReasonLength)
            .WithErrorCode(FindingValidationCodes.ChangeReasonInvalid);
        When(x => x.Correction is not null, () =>
        {
            RuleFor(x => x.Correction!.Description).Must(v => v?.Trim().Length is > 0 and <= Finding.MaxDescriptionLength)
                .WithErrorCode(FindingValidationCodes.DescriptionRequired);
            RuleFor(x => x.Correction!.Notes).Must(v => v is null || v.Trim().Length <= Finding.MaxNotesLength)
                .WithErrorCode(FindingValidationCodes.NotesTooLong);
        });
    }
}
