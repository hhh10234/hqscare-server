using FluentValidation;
using HQSCare.Domain.Entities;
using HQSCare.Application.Features.VarietyLifecycles.Validation;

namespace HQSCare.Application.Features.VarietyLifecycles.Commands.CreateVarietyLifecycle;

public sealed class CreateVarietyLifecycleCommandValidator : AbstractValidator<CreateVarietyLifecycleCommand>
{
    public CreateVarietyLifecycleCommandValidator()
    {
        RuleFor(x => x.ExcludedOrchardIds)
            .Must(ids => ids is null || ids.Count <= 500 && !ids.Contains(Guid.Empty) && ids.Distinct().Count() == ids.Count)
            .WithErrorCode(VarietyLifecycleValidationCodes.ExcludedOrchardsInvalid);

        RuleFor(x => x.VarietyId)
            .NotNull().WithErrorCode(VarietyLifecycleValidationCodes.VarietyIdRequired)
            .NotEqual(Guid.Empty).WithErrorCode(VarietyLifecycleValidationCodes.VarietyIdRequired);

        RuleFor(x => x.EffectiveDate)
            .NotNull().WithErrorCode(VarietyLifecycleValidationCodes.EffectiveDateRequired);

        RuleFor(x => x.ProtocolCode)
            .NotEmpty().WithErrorCode(VarietyLifecycleValidationCodes.ProtocolCodeRequired)
            .Must(v => v is null || v.Trim().Length <= VarietyLifecycle.MaxProtocolCodeLength)
            .WithErrorCode(VarietyLifecycleValidationCodes.ProtocolCodeTooLong);

        RuleFor(x => x.ProtocolName)
            .NotEmpty().WithErrorCode(VarietyLifecycleValidationCodes.ProtocolNameRequired)
            .Must(v => v is null || v.Trim().Length <= VarietyLifecycle.MaxProtocolNameLength)
            .WithErrorCode(VarietyLifecycleValidationCodes.ProtocolNameTooLong);

        VarietyLifecycleCommandRules.Register(this,
            (x => x.StandardCode, static x => x.StandardCode),
            (x => x.StandardVersion, static x => x.StandardVersion),
            (x => x.TechnicalReference, static x => x.TechnicalReference),
            (x => x.ScopeType, static x => x.ScopeType),
            x => x.DesignatedOrchardIds, x => x.PublishImmediately,
            x => x.ApproverTechnicalTitle, x => x.ApproverCredentialRef,
            (x => x.ChangeSummary, static x => x.ChangeSummary),
            (x => x.Stages, static x => x.Stages));
    }
}
