using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

[TestFixture]
public sealed class PlantTests
{
    private static readonly DateOnly _today = new(2026, 11, 6);

    [TestCase(-1)]
    [TestCase(1)]
    public void UpdateInformation_WhenInitialEffectiveDateMatches_SynchronizesBothDates(int offset)
    {
        var original = new DateOnly(2026, 10, 1);
        var plant = Plant.Create(Guid.NewGuid(), Guid.NewGuid(), original, _today).Value;
        var id = plant.Id;
        var position = plant.PlantPositionId;
        var variety = Guid.NewGuid();
        var result = plant.UpdateInformation(variety, original.AddDays(offset), " trimmed ", _today);
        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(plant.Id, Is.EqualTo(id));
            Assert.That(plant.PlantPositionId, Is.EqualTo(position));
            Assert.That(plant.VarietyId, Is.EqualTo(variety));
            Assert.That(plant.StatusEffectiveDate, Is.EqualTo(original.AddDays(offset)));
            Assert.That(plant.Notes, Is.EqualTo("trimmed"));
            Assert.That(plant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
        });
    }

    [TestCase(9, true)]
    [TestCase(10, true)]
    [TestCase(11, false)]
    public void UpdateInformation_LegacyEffectiveDateIsPreservedAndBoundsPlantingDate(int day, bool succeeds)
    {
        var effective = new DateOnly(2026, 10, 10);
        var plant = Plant.CreateHistorical(Guid.NewGuid(), Guid.NewGuid(), new(2026, 10, 1),
            PlantLifecycleStatus.Active, effective, _today).Value;
        var result = plant.UpdateInformation(plant.VarietyId, new(2026, 10, day), null, _today);
        Assert.That(result.IsSuccess, Is.EqualTo(succeeds));
        Assert.That(plant.StatusEffectiveDate, Is.EqualTo(effective));
        if (!succeeds)
        {
            Assert.That(result.Error, Is.EqualTo(PlantErrors.StatusEffectiveDateBeforePlantingDate));
            Assert.That(plant.PlantingDate, Is.EqualTo(new DateOnly(2026, 10, 1)));
        }
    }

    [Test]
    public void UpdateInformation_FutureDate_DoesNotMutate()
    {
        var plant = Plant.Create(Guid.NewGuid(), Guid.NewGuid(), _today, _today, "old").Value;
        var variety = plant.VarietyId;
        var result = plant.UpdateInformation(Guid.NewGuid(), _today.AddDays(1), "new", _today);
        Assert.That(result.Error, Is.EqualTo(PlantErrors.PlantingDateInFuture));
        Assert.That(plant.VarietyId, Is.EqualTo(variety));
        Assert.That(plant.Notes, Is.EqualTo("old"));
    }

    [TestCase(PlantLifecycleStatus.Dead)]
    [TestCase(PlantLifecycleStatus.Removed)]
    [TestCase(PlantLifecycleStatus.Ended)]
    public void UpdateInformation_TerminalPlant_RejectsNoOp(PlantLifecycleStatus status)
    {
        var plant = Plant.CreateHistorical(Guid.NewGuid(), Guid.NewGuid(), _today, status, _today, _today, "Reason").Value;
        var result = plant.UpdateInformation(plant.VarietyId, plant.PlantingDate, plant.Notes, _today);
        Assert.That(result.Error, Is.EqualTo(PlantErrors.CannotChangeTerminalPlant));
    }

    [Test]
    public void UpdateInformation_InvalidInternalArguments_ThrowWithoutMutation()
    {
        var plant = Plant.Create(Guid.NewGuid(), Guid.NewGuid(), _today, _today).Value;
        Assert.That(() => plant.UpdateInformation(Guid.Empty, _today, null, _today), Throws.ArgumentException);
        Assert.That(() => plant.UpdateInformation(plant.VarietyId, _today, new string('x', 501), _today), Throws.ArgumentException);
    }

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
    public void UpdateInformation_WhenReplacementPlant_AndPredecessorEffectiveDateMissing_ThrowsInvalidOperationException()
    {
        var positionId = Guid.NewGuid();
        var oldPlant = Plant.Create(positionId, Guid.NewGuid(), new DateOnly(2026, 10, 1), _today).Value;
        oldPlant.EndPlant(PlantLifecycleStatus.Removed, new DateOnly(2026, 10, 15), "Dead tree", _today);
        var (_, newPlant) = Plant.ReplacePlant(oldPlant, Guid.NewGuid(), new DateOnly(2026, 10, 16), _today).Value;

        Assert.That(
            () => newPlant.UpdateInformation(newPlant.VarietyId, new DateOnly(2026, 10, 17), null, _today),
            Throws.InvalidOperationException.With.Message.Contains("A replacement plant requires its predecessor's effective date"));
    }

    [TestCase(14, false)]
    [TestCase(15, true)]
    [TestCase(16, true)]
    public void UpdateInformation_WhenReplacementPlant_EnforcesPredecessorEffectiveDateChronology(int plantingDay, bool succeeds)
    {
        var positionId = Guid.NewGuid();
        var predecessorEffectiveDate = new DateOnly(2026, 10, 15);
        var oldPlant = Plant.Create(positionId, Guid.NewGuid(), new DateOnly(2026, 10, 1), _today).Value;
        oldPlant.EndPlant(PlantLifecycleStatus.Removed, predecessorEffectiveDate, "Old tree", _today);
        var (_, newPlant) = Plant.ReplacePlant(oldPlant, Guid.NewGuid(), new DateOnly(2026, 10, 20), _today).Value;

        var result = newPlant.UpdateInformation(
            newPlant.VarietyId,
            new DateOnly(2026, 10, plantingDay),
            null,
            _today,
            predecessorEffectiveDate);

        Assert.That(result.IsSuccess, Is.EqualTo(succeeds));
        if (succeeds)
        {
            Assert.That(newPlant.PlantingDate, Is.EqualTo(new DateOnly(2026, 10, plantingDay)));
            Assert.That(newPlant.StatusEffectiveDate, Is.EqualTo(new DateOnly(2026, 10, plantingDay)));
        }
        else
        {
            Assert.That(result.Error, Is.EqualTo(PlantErrors.ReplacementPlantingDateBeforeOldPlantEffectiveDate));
            Assert.That(newPlant.PlantingDate, Is.EqualTo(new DateOnly(2026, 10, 20)));
        }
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
