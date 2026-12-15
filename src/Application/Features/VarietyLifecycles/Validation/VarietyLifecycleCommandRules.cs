using System.Linq.Expressions;
using FluentValidation;
using HQSCare.Application.Features.VarietyLifecycles.Contracts;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.VarietyLifecycles.Validation;

internal static class VarietyLifecycleCommandRules
{
    public static void Register<TCommand>(
        AbstractValidator<TCommand> validator,
        (Expression<Func<TCommand, string?>> Property, Func<TCommand, string?> Read) standardCode,
        (Expression<Func<TCommand, string?>> Property, Func<TCommand, string?> Read) standardVersion,
        (Expression<Func<TCommand, string?>> Property, Func<TCommand, string?> Read) technicalReference,
        (Expression<Func<TCommand, ProtocolScopeType>> Property, Func<TCommand, ProtocolScopeType> Read) scopeType,
        Expression<Func<TCommand, List<Guid>?>> designatedOrchardIds,
        Func<TCommand, bool> publishImmediately,
        Expression<Func<TCommand, string?>> approverTechnicalTitle,
        Expression<Func<TCommand, string?>> approverCredentialRef,
        (Expression<Func<TCommand, string?>> Property, Func<TCommand, string?> Read) changeSummary,
        (Expression<Func<TCommand, List<CreateLifecycleStageInput>?>> Property,
            Func<TCommand, List<CreateLifecycleStageInput>?> Read) stages)
    {
        AddOptionalText(validator, standardCode, VarietyLifecycle.MaxStandardCodeLength,
            VarietyLifecycleValidationCodes.StandardCodeTooLong, VarietyLifecycleValidationCodes.StandardCodeRequired);
        AddOptionalText(validator, standardVersion, VarietyLifecycle.MaxStandardVersionLength,
            VarietyLifecycleValidationCodes.StandardVersionTooLong, VarietyLifecycleValidationCodes.StandardVersionRequired);
        AddOptionalText(validator, technicalReference, VarietyLifecycle.MaxTechnicalReferenceLength,
            VarietyLifecycleValidationCodes.TechnicalReferenceTooLong);

        validator.RuleFor(scopeType.Property).IsInEnum().WithErrorCode(VarietyLifecycleValidationCodes.ScopeTypeInvalid);
        validator.When(x => scopeType.Read(x) == ProtocolScopeType.DesignatedOrchards, () =>
        {
            validator.RuleFor(designatedOrchardIds)
                .NotNull().WithErrorCode(VarietyLifecycleValidationCodes.DesignatedOrchardsRequired)
                .NotEmpty().WithErrorCode(VarietyLifecycleValidationCodes.DesignatedOrchardsRequired);
            validator.RuleForEach(CollectionElements(designatedOrchardIds))
                .NotEqual(Guid.Empty).WithErrorCode(VarietyLifecycleValidationCodes.DesignatedOrchardsInvalidId);
        });

        validator.When(publishImmediately, () =>
        {
            validator.RuleFor(approverTechnicalTitle)
                .NotEmpty().WithErrorCode(VarietyLifecycleValidationCodes.ApproverTechnicalTitleRequired)
                .Must(v => v is null || v.Trim().Length <= VarietyLifecycle.MaxApproverTechnicalTitleLength)
                .WithErrorCode(VarietyLifecycleValidationCodes.ApproverTechnicalTitleTooLong);
            validator.RuleFor(approverCredentialRef)
                .NotEmpty().WithErrorCode(VarietyLifecycleValidationCodes.ApproverCredentialRefRequired)
                .Must(v => v is null || v.Trim().Length <= VarietyLifecycle.MaxApproverCredentialRefLength)
                .WithErrorCode(VarietyLifecycleValidationCodes.ApproverCredentialRefTooLong);
        });

        AddOptionalText(validator, changeSummary, VarietyLifecycle.MaxChangeSummaryLength,
            VarietyLifecycleValidationCodes.ChangeSummaryTooLong);

        validator.RuleFor(stages.Property)
            .NotNull().WithErrorCode(VarietyLifecycleValidationCodes.StagesRequired)
            .NotEmpty().WithErrorCode(VarietyLifecycleValidationCodes.StagesRequired);

        validator.When(x => stages.Read(x) is not null, () =>
        {
            validator.RuleFor(stages.Property)
                .Must(list => list!.All(s => s is not null))
                .WithErrorCode(VarietyLifecycleValidationCodes.StagesElementRequired);

            validator.RuleFor(stages.Property)
                .Must(list => list!.Any(s => s is not null && s.SeasonalStages is not null && s.SeasonalStages.Count > 0))
                .WithErrorCode(VarietyLifecycleValidationCodes.SeasonalStagesRequired);

            validator.RuleFor(stages.Property)
                .Must(list =>
                {
                    var validOrders = list!
                        .Where(s => s is not null && s.StageOrder.HasValue)
                        .Select(s => s.StageOrder!.Value)
                        .ToList();
                    return validOrders.Count == validOrders.Distinct().Count();
                })
                .WithErrorCode(VarietyLifecycleValidationCodes.StageOrderDuplicate);

            validator.RuleForEach(CollectionElements(stages.Property))
                .Where(s => s is not null)
                .SetValidator(new LifecycleStageInputValidator())
                .WithErrorCode(VarietyLifecycleValidationCodes.StagesElementRequired);
        });
    }

    private static void AddOptionalText<TCommand>(
        AbstractValidator<TCommand> validator,
        (Expression<Func<TCommand, string?>> Property, Func<TCommand, string?> Read) property,
        int maximumLength, string tooLongCode, string? requiredCode = null)
    {
        validator.When(x => property.Read(x) is not null, () =>
        {
            var rule = validator.RuleFor(property.Property);
            if (requiredCode is not null)
            {
                rule.NotEmpty().WithErrorCode(requiredCode);
            }

            rule.Must(value => value!.Trim().Length <= maximumLength).WithErrorCode(tooLongCode);
        });
    }

    private static Expression<Func<TCommand, IEnumerable<TElement>>> CollectionElements<TCommand, TElement>(
        Expression<Func<TCommand, List<TElement>?>> collection) =>
        Expression.Lambda<Func<TCommand, IEnumerable<TElement>>>(collection.Body, collection.Parameters);
}
