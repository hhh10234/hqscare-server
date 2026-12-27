using FluentValidation;
using HQSCare.Application.Features.VarietyLifecycles.Commands.CreateVarietyLifecycle;
using HQSCare.Application.Features.VarietyLifecycles.Commands.UpdateVarietyLifecycle;
using HQSCare.Application.Features.VarietyLifecycles.Validation;

namespace HQSCare.Application.Features.VarietyLifecycles.Queries.PreviewProtocol;

public sealed class PreviewProtocolQueryValidator : AbstractValidator<PreviewProtocolQuery>
{
    public PreviewProtocolQueryValidator()
    {
        RuleFor(x => x.Request)
            .Cascade(CascadeMode.Stop)
            .NotNull()
            .WithErrorCode(VarietyLifecycleValidationCodes.PreviewProposalRequired)
            .Must(request => request.TargetLifecycleId.HasValue
                ? request.Update is not null && request.Create is null
                : request.Create is not null && request.Update is null)
            .WithErrorCode(VarietyLifecycleValidationCodes.PreviewProposalRequired);

        When(x => x.Request is not null, () =>
        {
            RuleFor(x => x.CreateCommand!).SetValidator(new CreateVarietyLifecycleCommandValidator())
                .WithErrorCode(VarietyLifecycleValidationCodes.PreviewProposalRequired)
                .OverridePropertyName("create");

            RuleFor(x => x.UpdateCommand!).SetValidator(new UpdateVarietyLifecycleCommandValidator())
                .WithErrorCode(VarietyLifecycleValidationCodes.PreviewProposalRequired)
                .OverridePropertyName("update");
        });
    }
}
