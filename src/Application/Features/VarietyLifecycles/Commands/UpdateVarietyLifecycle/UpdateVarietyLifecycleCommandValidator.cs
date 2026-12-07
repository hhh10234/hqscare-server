using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.VarietyLifecycles.Commands.CreateVarietyLifecycle;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.VarietyLifecycles.Commands.UpdateVarietyLifecycle;

public sealed class UpdateVarietyLifecycleCommandValidator : AbstractValidator<UpdateVarietyLifecycleCommand>
{
    public UpdateVarietyLifecycleCommandValidator()
    {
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

        When(x => x.StandardCode is not null, () =>
        {
            RuleFor(x => x.StandardCode!)
                .NotEmpty().WithErrorCode(VarietyLifecycleValidationCodes.StandardCodeRequired)
                .Must(v => v.Trim().Length <= VarietyLifecycle.MaxStandardCodeLength)
                .WithErrorCode(VarietyLifecycleValidationCodes.StandardCodeTooLong);
        });

        When(x => x.StandardVersion is not null, () =>
        {
            RuleFor(x => x.StandardVersion!)
                .NotEmpty().WithErrorCode(VarietyLifecycleValidationCodes.StandardVersionRequired)
                .Must(v => v.Trim().Length <= VarietyLifecycle.MaxStandardVersionLength)
                .WithErrorCode(VarietyLifecycleValidationCodes.StandardVersionTooLong);
        });

        When(x => x.TechnicalReference is not null, () =>
        {
            RuleFor(x => x.TechnicalReference!)
                .Must(v => v.Trim().Length <= VarietyLifecycle.MaxTechnicalReferenceLength)
                .WithErrorCode(VarietyLifecycleValidationCodes.TechnicalReferenceTooLong);
        });

        RuleFor(x => x.ScopeType)
            .IsInEnum().WithErrorCode(VarietyLifecycleValidationCodes.ScopeTypeInvalid);

        When(x => x.ScopeType == ProtocolScopeType.DesignatedOrchards, () =>
        {
            RuleFor(x => x.DesignatedOrchardIds)
                .NotNull().WithErrorCode(VarietyLifecycleValidationCodes.DesignatedOrchardsRequired)
                .NotEmpty().WithErrorCode(VarietyLifecycleValidationCodes.DesignatedOrchardsRequired);

            RuleForEach(x => x.DesignatedOrchardIds)
                .NotEqual(Guid.Empty).WithErrorCode(VarietyLifecycleValidationCodes.DesignatedOrchardsInvalidId);
        });

        When(x => x.PublishImmediately, () =>
        {
            RuleFor(x => x.ApproverTechnicalTitle)
                .NotEmpty().WithErrorCode(VarietyLifecycleValidationCodes.ApproverTechnicalTitleRequired)
                .Must(v => v is null || v.Trim().Length <= VarietyLifecycle.MaxApproverTechnicalTitleLength)
                .WithErrorCode(VarietyLifecycleValidationCodes.ApproverTechnicalTitleTooLong);

            RuleFor(x => x.ApproverCredentialRef)
                .NotEmpty().WithErrorCode(VarietyLifecycleValidationCodes.ApproverCredentialRefRequired)
                .Must(v => v is null || v.Trim().Length <= VarietyLifecycle.MaxApproverCredentialRefLength)
                .WithErrorCode(VarietyLifecycleValidationCodes.ApproverCredentialRefTooLong);
        });

        When(x => x.ChangeSummary is not null, () =>
        {
            RuleFor(x => x.ChangeSummary!)
                .Must(v => v.Trim().Length <= VarietyLifecycle.MaxChangeSummaryLength)
                .WithErrorCode(VarietyLifecycleValidationCodes.ChangeSummaryTooLong);
        });

        RuleFor(x => x.Stages)
            .NotNull().WithErrorCode(VarietyLifecycleValidationCodes.StagesRequired)
            .NotEmpty().WithErrorCode(VarietyLifecycleValidationCodes.StagesRequired);

        When(x => x.Stages is not null, () =>
        {
            RuleFor(x => x.Stages!)
                .Must(stages => stages.All(s => s is not null))
                .WithErrorCode(VarietyLifecycleValidationCodes.StagesElementRequired);

            RuleFor(x => x.Stages!)
                .Must(stages => stages.Any(s => s is not null && s.SeasonalStages is not null && s.SeasonalStages.Count > 0))
                .WithErrorCode(VarietyLifecycleValidationCodes.SeasonalStagesRequired);

            RuleFor(x => x.Stages!)
                .Must(stages =>
                {
                    var validOrders = stages
                        .Where(s => s is not null && s.StageOrder.HasValue)
                        .Select(s => s.StageOrder!.Value)
                        .ToList();
                    return validOrders.Count == validOrders.Distinct().Count();
                })
                .WithErrorCode(VarietyLifecycleValidationCodes.StageOrderDuplicate);

            RuleForEach(x => x.Stages)
                .Where(s => s is not null)
                .SetValidator(new LifecycleStageInputValidator())
                .WithErrorCode(VarietyLifecycleValidationCodes.StagesElementRequired);
        });
    }
}
