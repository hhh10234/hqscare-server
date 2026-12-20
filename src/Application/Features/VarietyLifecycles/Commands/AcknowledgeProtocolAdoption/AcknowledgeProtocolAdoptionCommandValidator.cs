using FluentValidation;
using HQSCare.Application.Features.VarietyLifecycles.Validation;

namespace HQSCare.Application.Features.VarietyLifecycles.Commands.AcknowledgeProtocolAdoption;

public sealed class AcknowledgeProtocolAdoptionCommandValidator : AbstractValidator<AcknowledgeProtocolAdoptionCommand>
{
    public AcknowledgeProtocolAdoptionCommandValidator()
    {
        RuleFor(x => x.VarietyLifecycleId)
            .NotEmpty().WithErrorCode(VarietyLifecycleValidationCodes.IdRequired);

        When(x => x.MemberOrchardId.HasValue, () =>
        {
            RuleFor(x => x.MemberOrchardId!.Value)
                .NotEqual(Guid.Empty)
                .WithErrorCode(VarietyLifecycleValidationCodes.AdoptionOrchardIdInvalid);
        });
    }
}
