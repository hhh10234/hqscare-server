using FluentValidation;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Domain.Entities;
using HQSCare.Application.Features.VarietyLifecycles.Validation;

namespace HQSCare.Application.Features.VarietyLifecycles.Commands.UpdateVarietyLifecycle;

public sealed class UpdateVarietyLifecycleCommandValidator : AbstractValidator<UpdateVarietyLifecycleCommand>
{
    public UpdateVarietyLifecycleCommandValidator()
    {
        RuleFor(x => x.ExcludedOrchardIds)
            .Must(ids => ids is null || ids.Count <= 500 && !ids.Contains(Guid.Empty) && ids.Distinct().Count() == ids.Count)
            .WithErrorCode(VarietyLifecycleValidationCodes.ExcludedOrchardsInvalid);

        RuleFor(x => x.Id)
            .NotEmpty().WithErrorCode(VarietyLifecycleValidationCodes.IdRequired);

        RuleFor(x => x.EffectiveDate)
            .NotNull().WithErrorCode(VarietyLifecycleValidationCodes.EffectiveDateRequired);

        RuleFor(x => x.RowVersion)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithErrorCode(VarietyLifecycleValidationCodes.RowVersionRequired)
            .Must(rv => RowVersionHelper.TryParse(rv, out _)).WithErrorCode(VarietyLifecycleValidationCodes.RowVersionInvalid);

        When(x => x.Reason is not null, () =>
        {
            RuleFor(x => x.Reason!)
                .Must(r => r.Trim().Length <= 500).WithErrorCode(VarietyLifecycleValidationCodes.ReasonTooLong);
        });

        When(x => x.ProtocolName is not null, () =>
        {
            RuleFor(x => x.ProtocolName!)
                .NotEmpty().WithErrorCode(VarietyLifecycleValidationCodes.ProtocolNameRequired)
                .Must(v => v.Trim().Length <= VarietyLifecycle.MaxProtocolNameLength)
                .WithErrorCode(VarietyLifecycleValidationCodes.ProtocolNameTooLong);
        });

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
