using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

[TestFixture]
public sealed class PlantTests
{
    private static readonly DateOnly _today = new(2026, 11, 6);

    [Test]
    public void Create_WhenActive_InitializesNeverUsedPositionPlant()
    {
        var positionId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var plantingDate = new DateOnly(2026, 11, 1);

        var result = Plant.Create(positionId, varietyId, plantingDate, _today, "Initial tree");

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            var plant = result.Value;
            Assert.That(plant.PlantPositionId, Is.EqualTo(positionId));
            Assert.That(plant.VarietyId, Is.EqualTo(varietyId));
            Assert.That(plant.PlantingDate, Is.EqualTo(plantingDate));
            Assert.That(plant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
            Assert.That(plant.StatusEffectiveDate, Is.EqualTo(plantingDate));
            Assert.That(plant.StatusReason, Is.Null);
            Assert.That(plant.Notes, Is.EqualTo("Initial tree"));
            Assert.That(plant.ReplacesPlantId, Is.Null);
            Assert.That(plant.IsTerminal, Is.False);
        });
    }

    [Test]
    public void CreateHistorical_WhenDeadStatus_InitializesTerminalPlant()
    {
        var positionId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var plantingDate = new DateOnly(2026, 10, 1);
        var effectiveDate = new DateOnly(2026, 10, 20);

        var result = Plant.CreateHistorical(
            positionId,
            varietyId,
            plantingDate,
            PlantLifecycleStatus.Dead,
            effectiveDate,
            _today,
            "Frost damage",
            "Survey record");

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            var plant = result.Value;
            Assert.That(plant.PlantPositionId, Is.EqualTo(positionId));
            Assert.That(plant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Dead));
            Assert.That(plant.StatusEffectiveDate, Is.EqualTo(effectiveDate));
            Assert.That(plant.StatusReason, Is.EqualTo("Frost damage"));
            Assert.That(plant.Notes, Is.EqualTo("Survey record"));
            Assert.That(plant.ReplacesPlantId, Is.Null);
            Assert.That(plant.IsTerminal, Is.True);
        });
    }

    [Test]
    public void CreateHistorical_WhenStatusEffectiveDatePrecedesPlantingDate_Fails()
    {
        var positionId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var plantingDate = new DateOnly(2026, 10, 20);
        var effectiveDate = new DateOnly(2026, 10, 10);

        var result = Plant.CreateHistorical(
            positionId,
            varietyId,
            plantingDate,
            PlantLifecycleStatus.Removed,
            effectiveDate,
            _today,
            "Old tree removed");

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(PlantErrors.StatusEffectiveDateBeforePlantingDate));
        });
    }

    [Test]
    public void CreateHistorical_WhenStatusEffectiveDateInFuture_Fails()
    {
        var positionId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var plantingDate = new DateOnly(2026, 11, 1);
        var effectiveDate = _today.AddDays(1);

        var result = Plant.CreateHistorical(
            positionId,
            varietyId,
            plantingDate,
            PlantLifecycleStatus.Ended,
            effectiveDate,
            _today,
            "Future end");

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(PlantErrors.StatusEffectiveDateInFuture));
        });
    }

    [Test]
    public void DomainErrors_Catalog_ExposesExpectedErrorCodes()
    {
        Assert.Multiple(() =>
        {
            Assert.That(PlantErrors.PositionRequiresReplacementCode, Is.EqualTo("Plant.PositionRequiresReplacement"));
            Assert.That(PlantErrors.AllPositionsOccupiedCode, Is.EqualTo("Plant.AllPositionsOccupied"));
            Assert.That(PlantErrors.OccupiedPositionsConfirmationRequiredCode, Is.EqualTo("Plant.OccupiedPositionsConfirmationRequired"));
            Assert.That(PlantErrors.StaleConfirmationSnapshotCode, Is.EqualTo("Plant.StaleConfirmationSnapshot"));
            Assert.That(PlantErrors.BatchSizeExceededCode, Is.EqualTo("Plant.BatchSizeExceeded"));
            Assert.That(PlantErrors.RowHasNoPositionsCode, Is.EqualTo("Plant.RowHasNoPositions"));
            Assert.That(PlantErrors.ActivePlantAlreadyExistsAtPositionCode, Is.EqualTo("Plant.ActivePlantAlreadyExistsAtPosition"));
        });
    }
}
