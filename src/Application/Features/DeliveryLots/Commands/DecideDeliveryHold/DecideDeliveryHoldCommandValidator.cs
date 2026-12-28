using FluentValidation;
using HQSCare.Application.Features.DeliveryLots.Validation;

namespace HQSCare.Application.Features.DeliveryLots.Commands.DecideDeliveryHold;

public sealed class DecideDeliveryHoldCommandValidator : AbstractValidator<DecideDeliveryHoldCommand>
{
    public DecideDeliveryHoldCommandValidator()
    {
        RuleFor(c => c.CropSeasonId).NotEmpty().WithErrorCode(DeliveryHoldValidationCodes.FieldRequired);
        RuleFor(c => c.Decision).NotNull().WithErrorCode(DeliveryHoldValidationCodes.FieldRequired);
        RuleFor(c => c.Decision.RequestId).NotEmpty().WithErrorCode(DeliveryHoldValidationCodes.FieldRequired)
            .When(c => c.Decision is not null);
        RuleFor(c => c.Decision).Must(d => d.ReleaseReference is null
            ? d.AssignedVerifierId.GetValueOrDefault() != Guid.Empty && !string.IsNullOrWhiteSpace(d.Reason) && d.Reason.Length <= 500
            : d.AssignedVerifierId is null && d.Reason is null && !string.IsNullOrWhiteSpace(d.ReleaseReference)
                && d.ReleaseReference.Length <= 500)
            .WithErrorCode(DeliveryHoldValidationCodes.DecisionInvalid)
            .When(c => c.Decision is not null);
    }
}
