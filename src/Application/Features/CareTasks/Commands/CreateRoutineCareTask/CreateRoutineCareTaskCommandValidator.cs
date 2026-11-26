using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.CareTasks.Commands.CreateRoutineCareTask;

public sealed class CreateRoutineCareTaskCommandValidator : AbstractValidator<CreateRoutineCareTaskCommand>
{
    public CreateRoutineCareTaskCommandValidator()
    {
        RuleFor(x => x.TargetScope)
            .IsInEnum()
            .WithErrorCode(CareTaskValidationCodes.TargetScopeInvalid);

        When(x => x.TargetScope == CareTaskTargetScope.Zone, () =>
        {
            RuleFor(x => x.TargetZoneId)
                .Must(id => id.HasValue && id.Value != Guid.Empty)
                .WithErrorCode(CareTaskValidationCodes.TargetZoneIdRequired);
        });

        When(x => x.TargetScope == CareTaskTargetScope.Row, () =>
        {
            RuleFor(x => x.TargetRowId)
                .Must(id => id.HasValue && id.Value != Guid.Empty)
                .WithErrorCode(CareTaskValidationCodes.TargetRowIdRequired);
        });

        When(x => x.TargetScope == CareTaskTargetScope.Plant, () =>
        {
            RuleFor(x => x.TargetPlantId)
                .Must(id => id.HasValue && id.Value != Guid.Empty)
                .WithErrorCode(CareTaskValidationCodes.TargetPlantIdRequired);
        });

        When(x => x.TargetScope == CareTaskTargetScope.SpecificPlants, () =>
        {
            RuleFor(x => x.TargetZoneId)
                .Must(id => id.HasValue && id.Value != Guid.Empty)
                .WithErrorCode(CareTaskValidationCodes.TargetZoneIdRequired);

            RuleFor(x => x.SpecificPlantIds)
                .NotEmpty()
                .WithErrorCode(CareTaskValidationCodes.SpecificPlantIdsRequired);

            RuleFor(x => x.SpecificPlantIds)
                .Must(ids => ids == null || ids.Distinct().Count() == ids.Count)
                .WithErrorCode(CareTaskValidationCodes.SpecificPlantIdsDuplicate);
        });

        RuleFor(x => x.ExecutionDate)
            .NotEmpty()
            .WithErrorCode(CareTaskValidationCodes.ExecutionDateRequired);

        RuleFor(x => x.ExecutionMethod)
            .IsInEnum()
            .WithErrorCode(CareTaskValidationCodes.ExecutionMethodInvalid);

        RuleFor(x => x.CropSeasonId)
            .NotEmpty()
            .WithErrorCode(CareTaskValidationCodes.CropSeasonIdRequired);

        RuleFor(x => x.CropSeasonStageId)
            .NotEmpty()
            .WithErrorCode(CareTaskValidationCodes.CropSeasonStageIdRequired);

        RuleFor(x => x.WorkInstructions)
            .MaximumLength(2000)
            .WithErrorCode(CareTaskValidationCodes.WorkInstructionsTooLong);

        RuleFor(x => x.Notes)
            .MaximumLength(1000)
            .WithErrorCode(CareTaskValidationCodes.NotesTooLong);

        When(x => x.PlannedResources != null, () =>
        {
            RuleForEach(x => x.PlannedResources)
                .NotNull()
                .WithErrorCode(CareTaskValidationCodes.PlannedResourcesElementRequired);

            RuleForEach(x => x.PlannedResources)
                .Must(r => r == null || r.InventoryItemId != Guid.Empty)
                .WithErrorCode(CareTaskValidationCodes.PlannedResourcesItemIdRequired);

            RuleForEach(x => x.PlannedResources)
                .Must(r => r == null || (r.PlannedQuantity > 0m && r.PlannedQuantity <= 99_999_999_999_999.9999m && (r.PlannedQuantity * 10000m == decimal.Truncate(r.PlannedQuantity * 10000m))))
                .WithErrorCode(CareTaskValidationCodes.PlannedResourcesInvalidQuantity);

            RuleFor(x => x.PlannedResources)
                .Must(list => list == null || list.Where(r => r != null).Select(r => r.InventoryItemId).Distinct().Count() == list.Count(r => r != null))
                .WithErrorCode(CareTaskValidationCodes.PlannedResourcesDuplicateItem);
        });
    }
}
