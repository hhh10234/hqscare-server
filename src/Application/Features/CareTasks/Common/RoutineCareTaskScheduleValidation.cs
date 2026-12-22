using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Enums;


namespace HQSCare.Application.Features.CareTasks.Common;

internal static class RoutineCareTaskScheduleValidation
{
    public static void AddRules<T>(AbstractValidator<T> validator)
        where T : IRoutineCareTaskScheduleInput
    {
        validator.RuleFor(x => x.TargetScope)
            .IsInEnum()
            .WithErrorCode(CareTaskValidationCodes.TargetScopeInvalid);

        validator.When(x => x.TargetScope == CareTaskTargetScope.Zone, () =>
        {
            validator.RuleFor(x => x.TargetZoneId)
                .Must(id => id.HasValue && id.Value != Guid.Empty)
                .WithErrorCode(CareTaskValidationCodes.TargetZoneIdRequired);
        });

        validator.When(x => x.TargetScope == CareTaskTargetScope.Row, () =>
        {
            validator.RuleFor(x => x.TargetRowId)
                .Must(id => id.HasValue && id.Value != Guid.Empty)
                .WithErrorCode(CareTaskValidationCodes.TargetRowIdRequired);
        });

        validator.When(x => x.TargetScope == CareTaskTargetScope.Plant, () =>
        {
            validator.RuleFor(x => x.TargetPlantId)
                .Must(id => id.HasValue && id.Value != Guid.Empty)
                .WithErrorCode(CareTaskValidationCodes.TargetPlantIdRequired);
        });

        validator.When(x => x.TargetScope == CareTaskTargetScope.SpecificPlants, () =>
        {
            validator.RuleFor(x => x.TargetZoneId)
                .Must(id => id.HasValue && id.Value != Guid.Empty)
                .WithErrorCode(CareTaskValidationCodes.TargetZoneIdRequired);

            validator.RuleFor(x => x.SpecificPlantIds)
                .NotEmpty()
                .WithErrorCode(CareTaskValidationCodes.SpecificPlantIdsRequired);

            validator.RuleFor(x => x.SpecificPlantIds)
                .Must(ids => ids == null || ids.Distinct().Count() == ids.Count)
                .WithErrorCode(CareTaskValidationCodes.SpecificPlantIdsDuplicate);
        });

        validator.RuleFor(x => x.ExecutionDate)
            .NotEmpty()
            .WithErrorCode(CareTaskValidationCodes.ExecutionDateRequired);

        validator.RuleFor(x => x.ExecutionMethod)
            .IsInEnum()
            .WithErrorCode(CareTaskValidationCodes.ExecutionMethodInvalid);

        validator.RuleFor(x => x.WorkInstructions)
            .MaximumLength(2000)
            .WithErrorCode(CareTaskValidationCodes.WorkInstructionsTooLong);

        validator.RuleFor(x => x.Notes)
            .MaximumLength(1000)
            .WithErrorCode(CareTaskValidationCodes.NotesTooLong);

        validator.When(x => x.PlannedResources != null, () =>
        {
            validator.RuleForEach(x => x.PlannedResources)
                .NotNull()
                .WithErrorCode(CareTaskValidationCodes.PlannedResourcesElementRequired);

            validator.RuleForEach(x => x.PlannedResources)
                .Must(r => r == null || r.InventoryItemId != Guid.Empty)
                .WithErrorCode(CareTaskValidationCodes.PlannedResourcesItemIdRequired);

            validator.RuleForEach(x => x.PlannedResources)
                .Must(r => r == null || (r.PlannedQuantity > 0m && r.PlannedQuantity <= 99_999_999_999_999.9999m && (r.PlannedQuantity * 10000m == decimal.Truncate(r.PlannedQuantity * 10000m))))
                .WithErrorCode(CareTaskValidationCodes.PlannedResourcesInvalidQuantity);

            validator.RuleFor(x => x.PlannedResources)
                .Must(list => list == null || list.Where(r => r != null).Select(r => r.InventoryItemId).Distinct().Count() == list.Count(r => r != null))
                .WithErrorCode(CareTaskValidationCodes.PlannedResourcesDuplicateItem);
        });
    }
}
