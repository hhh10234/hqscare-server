using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.MemberOrchards.Commands.UpdateMemberOrchardStatus;

internal sealed class UpdateMemberOrchardStatusCommandValidator : AbstractValidator<UpdateMemberOrchardStatusCommand>
{
    public UpdateMemberOrchardStatusCommandValidator()
    {
        RuleFor(x => x.Reason)
            .NotEmpty()
            .WithErrorCode(MemberOrchardValidationCodes.ReasonRequired)
            .WithMessage("A reason is required when deactivating an orchard.")
            .When(x => x.IsActive == false);

        RuleFor(x => x.Reason)
            .Must(reason => reason is null || reason.Trim().Length <= ChangeHistory.MaxReasonLength)
            .WithErrorCode(MemberOrchardValidationCodes.ReasonTooLong)
            .WithMessage("Reason cannot exceed 500 characters.");

        RuleFor(x => x.Id)
            .NotEmpty()
            .WithErrorCode(MemberOrchardValidationCodes.IdRequired)
            .WithMessage("Orchard identifier is required.");

        RuleFor(x => x.RowVersion)
            .NotEmpty()
            .WithErrorCode(MemberOrchardValidationCodes.RowVersionRequired)
            .WithMessage("Row version is required.");

        RuleFor(x => x.RowVersion)
            .Must(value => value is null || value.Length == 0 || value.Length == 8)
            .WithErrorCode(MemberOrchardValidationCodes.RowVersionInvalidFormat)
            .WithMessage("Row version must contain exactly eight bytes.");

        RuleFor(x => x.IsActive)
            .NotNull()
            .WithErrorCode(MemberOrchardValidationCodes.IsActiveRequired)
            .WithMessage("Active status is required.");
    }
}
