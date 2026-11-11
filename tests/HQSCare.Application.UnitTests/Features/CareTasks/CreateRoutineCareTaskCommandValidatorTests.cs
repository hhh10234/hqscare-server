using FluentValidation.TestHelper;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.CareTasks.Commands.CreateRoutineCareTask;
using HQSCare.Application.Features.CareTasks.DTOs;
using HQSCare.Domain.Enums;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.CareTasks;

[TestFixture]
public class CreateRoutineCareTaskCommandValidatorTests
{
    private CreateRoutineCareTaskCommandValidator _validator = null!;

    [SetUp]
    public void SetUp()
    {
        _validator = new CreateRoutineCareTaskCommandValidator();
    }

    [Test]
    public void WhenCommandIsValid_ShouldPassValidation()
    {
        var command = new CreateRoutineCareTaskCommand(
            CareTaskTargetScope.Zone,
            TargetZoneId: Guid.NewGuid(),
            TargetRowId: null,
            TargetPlantId: null,
            SpecificPlantIds: null,
            ExecutionDate: new DateOnly(2026, 11, 10),
            ExecutionMethod: CareTaskExecutionMethod.Personal,
            CropSeasonId: Guid.NewGuid(),
            CropSeasonStageId: Guid.NewGuid(),
            ExpectedCareId: null,
            WorkInstructions: "Standard instructions",
            Notes: "Some notes",
            PlannedResources: null);

        var result = _validator.TestValidate(command);
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void WhenTargetScopeIsInvalid_ShouldFailWithTargetScopeInvalid()
    {
        var command = new CreateRoutineCareTaskCommand(
            (CareTaskTargetScope)999,
            TargetZoneId: Guid.NewGuid(),
            TargetRowId: null,
            TargetPlantId: null,
            SpecificPlantIds: null,
            ExecutionDate: new DateOnly(2026, 11, 10),
            ExecutionMethod: CareTaskExecutionMethod.Personal,
            CropSeasonId: Guid.NewGuid(),
            CropSeasonStageId: Guid.NewGuid(),
            ExpectedCareId: null,
            WorkInstructions: null,
            Notes: null,
            PlannedResources: null);

        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.TargetScope)
            .WithErrorCode(CareTaskValidationCodes.TargetScopeInvalid);
    }

    [Test]
    public void WhenScopeIsZoneAndZoneIdMissing_ShouldFailWithTargetZoneIdRequired()
    {
        var command = new CreateRoutineCareTaskCommand(
            CareTaskTargetScope.Zone,
            TargetZoneId: null,
            TargetRowId: null,
            TargetPlantId: null,
            SpecificPlantIds: null,
            ExecutionDate: new DateOnly(2026, 11, 10),
            ExecutionMethod: CareTaskExecutionMethod.Personal,
            CropSeasonId: Guid.NewGuid(),
            CropSeasonStageId: Guid.NewGuid(),
            ExpectedCareId: null,
            WorkInstructions: null,
            Notes: null,
            PlannedResources: null);

        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.TargetZoneId)
            .WithErrorCode(CareTaskValidationCodes.TargetZoneIdRequired);
    }

    [Test]
    public void WhenScopeIsRowAndRowIdMissing_ShouldFailWithTargetRowIdRequired()
    {
        var command = new CreateRoutineCareTaskCommand(
            CareTaskTargetScope.Row,
            TargetZoneId: null,
            TargetRowId: null,
            TargetPlantId: null,
            SpecificPlantIds: null,
            ExecutionDate: new DateOnly(2026, 11, 10),
            ExecutionMethod: CareTaskExecutionMethod.Personal,
            CropSeasonId: Guid.NewGuid(),
            CropSeasonStageId: Guid.NewGuid(),
            ExpectedCareId: null,
            WorkInstructions: null,
            Notes: null,
            PlannedResources: null);

        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.TargetRowId)
            .WithErrorCode(CareTaskValidationCodes.TargetRowIdRequired);
    }

    [Test]
    public void WhenScopeIsPlantAndPlantIdMissing_ShouldFailWithTargetPlantIdRequired()
    {
        var command = new CreateRoutineCareTaskCommand(
            CareTaskTargetScope.Plant,
            TargetZoneId: null,
            TargetRowId: null,
            TargetPlantId: null,
            SpecificPlantIds: null,
            ExecutionDate: new DateOnly(2026, 11, 10),
            ExecutionMethod: CareTaskExecutionMethod.Personal,
            CropSeasonId: Guid.NewGuid(),
            CropSeasonStageId: Guid.NewGuid(),
            ExpectedCareId: null,
            WorkInstructions: null,
            Notes: null,
            PlannedResources: null);

        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.TargetPlantId)
            .WithErrorCode(CareTaskValidationCodes.TargetPlantIdRequired);
    }

    [Test]
    public void WhenScopeIsSpecificPlantsAndZoneOrPlantsMissing_ShouldFail()
    {
        var command = new CreateRoutineCareTaskCommand(
            CareTaskTargetScope.SpecificPlants,
            TargetZoneId: null,
            TargetRowId: null,
            TargetPlantId: null,
            SpecificPlantIds: null,
            ExecutionDate: new DateOnly(2026, 11, 10),
            ExecutionMethod: CareTaskExecutionMethod.Personal,
            CropSeasonId: Guid.NewGuid(),
            CropSeasonStageId: Guid.NewGuid(),
            ExpectedCareId: null,
            WorkInstructions: null,
            Notes: null,
            PlannedResources: null);

        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.TargetZoneId)
            .WithErrorCode(CareTaskValidationCodes.TargetZoneIdRequired);
        result.ShouldHaveValidationErrorFor(x => x.SpecificPlantIds)
            .WithErrorCode(CareTaskValidationCodes.SpecificPlantIdsRequired);
    }

    [Test]
    public void WhenSpecificPlantsHasDuplicates_ShouldFailWithDuplicateItem()
    {
        var plantId = Guid.NewGuid();
        var command = new CreateRoutineCareTaskCommand(
            CareTaskTargetScope.SpecificPlants,
            TargetZoneId: Guid.NewGuid(),
            TargetRowId: null,
            TargetPlantId: null,
            SpecificPlantIds: [plantId, plantId],
            ExecutionDate: new DateOnly(2026, 11, 10),
            ExecutionMethod: CareTaskExecutionMethod.Personal,
            CropSeasonId: Guid.NewGuid(),
            CropSeasonStageId: Guid.NewGuid(),
            ExpectedCareId: null,
            WorkInstructions: null,
            Notes: null,
            PlannedResources: null);

        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.SpecificPlantIds)
            .WithErrorCode(CareTaskValidationCodes.SpecificPlantIdsDuplicate);
    }

    [Test]
    public void WhenExecutionDateIsDefault_ShouldFailWithExecutionDateRequired()
    {
        var command = new CreateRoutineCareTaskCommand(
            CareTaskTargetScope.Zone,
            TargetZoneId: Guid.NewGuid(),
            TargetRowId: null,
            TargetPlantId: null,
            SpecificPlantIds: null,
            ExecutionDate: default,
            ExecutionMethod: CareTaskExecutionMethod.Personal,
            CropSeasonId: Guid.NewGuid(),
            CropSeasonStageId: Guid.NewGuid(),
            ExpectedCareId: null,
            WorkInstructions: null,
            Notes: null,
            PlannedResources: null);

        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.ExecutionDate)
            .WithErrorCode(CareTaskValidationCodes.ExecutionDateRequired);
    }

    [Test]
    public void WhenExecutionMethodIsInvalid_ShouldFailWithExecutionMethodInvalid()
    {
        var command = new CreateRoutineCareTaskCommand(
            CareTaskTargetScope.Zone,
            TargetZoneId: Guid.NewGuid(),
            TargetRowId: null,
            TargetPlantId: null,
            SpecificPlantIds: null,
            ExecutionDate: new DateOnly(2026, 11, 10),
            ExecutionMethod: (CareTaskExecutionMethod)999,
            CropSeasonId: Guid.NewGuid(),
            CropSeasonStageId: Guid.NewGuid(),
            ExpectedCareId: null,
            WorkInstructions: null,
            Notes: null,
            PlannedResources: null);

        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.ExecutionMethod)
            .WithErrorCode(CareTaskValidationCodes.ExecutionMethodInvalid);
    }

    [Test]
    public void WhenCropSeasonIdIsEmpty_ShouldFailWithCropSeasonIdRequired()
    {
        var command = new CreateRoutineCareTaskCommand(
            CareTaskTargetScope.Zone,
            TargetZoneId: Guid.NewGuid(),
            TargetRowId: null,
            TargetPlantId: null,
            SpecificPlantIds: null,
            ExecutionDate: new DateOnly(2026, 11, 10),
            ExecutionMethod: CareTaskExecutionMethod.Personal,
            CropSeasonId: Guid.Empty,
            CropSeasonStageId: Guid.NewGuid(),
            ExpectedCareId: null,
            WorkInstructions: null,
            Notes: null,
            PlannedResources: null);

        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.CropSeasonId)
            .WithErrorCode(CareTaskValidationCodes.CropSeasonIdRequired);
    }

    [Test]
    public void WhenCropSeasonStageIdIsEmpty_ShouldFailWithCropSeasonStageIdRequired()
    {
        var command = new CreateRoutineCareTaskCommand(
            CareTaskTargetScope.Zone,
            TargetZoneId: Guid.NewGuid(),
            TargetRowId: null,
            TargetPlantId: null,
            SpecificPlantIds: null,
            ExecutionDate: new DateOnly(2026, 11, 10),
            ExecutionMethod: CareTaskExecutionMethod.Personal,
            CropSeasonId: Guid.NewGuid(),
            CropSeasonStageId: Guid.Empty,
            ExpectedCareId: null,
            WorkInstructions: null,
            Notes: null,
            PlannedResources: null);

        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.CropSeasonStageId)
            .WithErrorCode(CareTaskValidationCodes.CropSeasonStageIdRequired);
    }

    [Test]
    public void WhenWorkInstructionsTooLong_ShouldFailWithWorkInstructionsTooLong()
    {
        var command = new CreateRoutineCareTaskCommand(
            CareTaskTargetScope.Zone,
            TargetZoneId: Guid.NewGuid(),
            TargetRowId: null,
            TargetPlantId: null,
            SpecificPlantIds: null,
            ExecutionDate: new DateOnly(2026, 11, 10),
            ExecutionMethod: CareTaskExecutionMethod.Personal,
            CropSeasonId: Guid.NewGuid(),
            CropSeasonStageId: Guid.NewGuid(),
            ExpectedCareId: null,
            WorkInstructions: new string('a', 2001),
            Notes: null,
            PlannedResources: null);

        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.WorkInstructions)
            .WithErrorCode(CareTaskValidationCodes.WorkInstructionsTooLong);
    }

    [Test]
    public void WhenNotesTooLong_ShouldFailWithNotesTooLong()
    {
        var command = new CreateRoutineCareTaskCommand(
            CareTaskTargetScope.Zone,
            TargetZoneId: Guid.NewGuid(),
            TargetRowId: null,
            TargetPlantId: null,
            SpecificPlantIds: null,
            ExecutionDate: new DateOnly(2026, 11, 10),
            ExecutionMethod: CareTaskExecutionMethod.Personal,
            CropSeasonId: Guid.NewGuid(),
            CropSeasonStageId: Guid.NewGuid(),
            ExpectedCareId: null,
            WorkInstructions: null,
            Notes: new string('a', 1001),
            PlannedResources: null);

        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.Notes)
            .WithErrorCode(CareTaskValidationCodes.NotesTooLong);
    }

    [Test]
    public void WhenPlannedResourcesHasInvalidElement_ShouldFailWithAppropriateCodes()
    {
        var itemId = Guid.NewGuid();
        var command = new CreateRoutineCareTaskCommand(
            CareTaskTargetScope.Zone,
            TargetZoneId: Guid.NewGuid(),
            TargetRowId: null,
            TargetPlantId: null,
            SpecificPlantIds: null,
            ExecutionDate: new DateOnly(2026, 11, 10),
            ExecutionMethod: CareTaskExecutionMethod.Personal,
            CropSeasonId: Guid.NewGuid(),
            CropSeasonStageId: Guid.NewGuid(),
            ExpectedCareId: null,
            WorkInstructions: null,
            Notes: null,
            PlannedResources:
            [
                new PlannedResourceInputDto { InventoryItemId = Guid.Empty, PlannedQuantity = 0m },
                new PlannedResourceInputDto { InventoryItemId = itemId, PlannedQuantity = 10m },
                new PlannedResourceInputDto { InventoryItemId = itemId, PlannedQuantity = 5m }
            ]);

        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.PlannedResources)
            .WithErrorCode(CareTaskValidationCodes.PlannedResourcesDuplicateItem);
    }

    [Test]
    public void WhenPlannedQuantityHasMoreThanFourDecimals_ShouldFailWithInvalidQuantity()
    {
        var command = new CreateRoutineCareTaskCommand(
            CareTaskTargetScope.Zone,
            TargetZoneId: Guid.NewGuid(),
            TargetRowId: null,
            TargetPlantId: null,
            SpecificPlantIds: null,
            ExecutionDate: new DateOnly(2026, 11, 10),
            ExecutionMethod: CareTaskExecutionMethod.Personal,
            CropSeasonId: Guid.NewGuid(),
            CropSeasonStageId: Guid.NewGuid(),
            ExpectedCareId: null,
            WorkInstructions: null,
            Notes: null,
            PlannedResources:
            [
                new PlannedResourceInputDto { InventoryItemId = Guid.NewGuid(), PlannedQuantity = 1.12345m }
            ]);

        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor("PlannedResources[0]")
            .WithErrorCode(CareTaskValidationCodes.PlannedResourcesInvalidQuantity);
    }

    [Test]
    public void WhenPlannedQuantityExceedsMaxBounds_ShouldFailWithInvalidQuantity()
    {
        var command = new CreateRoutineCareTaskCommand(
            CareTaskTargetScope.Zone,
            TargetZoneId: Guid.NewGuid(),
            TargetRowId: null,
            TargetPlantId: null,
            SpecificPlantIds: null,
            ExecutionDate: new DateOnly(2026, 11, 10),
            ExecutionMethod: CareTaskExecutionMethod.Personal,
            CropSeasonId: Guid.NewGuid(),
            CropSeasonStageId: Guid.NewGuid(),
            ExpectedCareId: null,
            WorkInstructions: null,
            Notes: null,
            PlannedResources:
            [
                new PlannedResourceInputDto { InventoryItemId = Guid.NewGuid(), PlannedQuantity = 100_000_000_000_000m }
            ]);

        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor("PlannedResources[0]")
            .WithErrorCode(CareTaskValidationCodes.PlannedResourcesInvalidQuantity);
    }

    [Test]
    public void WhenPlannedQuantityIsFourDecimalsAndWithinBounds_ShouldPass()
    {
        var command = new CreateRoutineCareTaskCommand(
            CareTaskTargetScope.Zone,
            TargetZoneId: Guid.NewGuid(),
            TargetRowId: null,
            TargetPlantId: null,
            SpecificPlantIds: null,
            ExecutionDate: new DateOnly(2026, 11, 10),
            ExecutionMethod: CareTaskExecutionMethod.Personal,
            CropSeasonId: Guid.NewGuid(),
            CropSeasonStageId: Guid.NewGuid(),
            ExpectedCareId: null,
            WorkInstructions: null,
            Notes: null,
            PlannedResources:
            [
                new PlannedResourceInputDto { InventoryItemId = Guid.NewGuid(), PlannedQuantity = 99_999_999_999_999.9999m }
            ]);

        var result = _validator.TestValidate(command);
        result.ShouldNotHaveValidationErrorFor("PlannedResources[0]");
    }
}
