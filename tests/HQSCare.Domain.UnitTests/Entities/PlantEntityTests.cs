using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

[TestFixture]
public class PlantEntityTests
{
    private static readonly DateOnly Today = new(2026, 10, 22);

    [Test]
    public void Plant_Create_WithValidParameters_ShouldInitializeActivePlant()
    {
        var positionId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var plantingDate = new DateOnly(2026, 10, 15);

        var result = Plant.Create(positionId, varietyId, plantingDate, Today, "Planting notes");

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            var plant = result.Value;
            Assert.That(plant.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(plant.PlantPositionId, Is.EqualTo(positionId));
            Assert.That(plant.VarietyId, Is.EqualTo(varietyId));
            Assert.That(plant.PlantingDate, Is.EqualTo(plantingDate));
            Assert.That(plant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
            Assert.That(plant.StatusEffectiveDate, Is.EqualTo(plantingDate));
            Assert.That(plant.StatusReason, Is.Null);
            Assert.That(plant.Notes, Is.EqualTo("Planting notes"));
            Assert.That(plant.IsTerminal, Is.False);
        });
    }

    [Test]
    public void Plant_Create_WithFuturePlantingDate_ShouldFail()
    {
        var positionId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var futureDate = Today.AddDays(1);

        var result = Plant.Create(positionId, varietyId, futureDate, Today);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(PlantErrors.PlantingDateInFuture));
        });
    }

    [Test]
    public void Plant_CreateHistorical_WithValidDatesAndStatus_ShouldSucceed()
    {
        var positionId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var plantingDate = new DateOnly(2025, 5, 1);
        var effectiveDate = new DateOnly(2026, 1, 15);

        var result = Plant.CreateHistorical(
            positionId,
            varietyId,
            plantingDate,
            PlantLifecycleStatus.Dead,
            effectiveDate,
            Today,
            "Root disease");

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            var plant = result.Value;
            Assert.That(plant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Dead));
            Assert.That(plant.PlantingDate, Is.EqualTo(plantingDate));
            Assert.That(plant.StatusEffectiveDate, Is.EqualTo(effectiveDate));
            Assert.That(plant.StatusReason, Is.EqualTo("Root disease"));
            Assert.That(plant.IsTerminal, Is.True);
        });
    }

    [Test]
    public void Plant_CreateHistorical_ThreeDateInvariants_ShouldBeEnforcedIndependently()
    {
        var positionId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();

        // Invariant 1: PlantingDate <= today
        var fail1 = Plant.CreateHistorical(
            positionId, varietyId,
            Today.AddDays(1), PlantLifecycleStatus.Active, Today.AddDays(1), Today);

        // Invariant 2: PlantingDate <= StatusEffectiveDate
        var fail2 = Plant.CreateHistorical(
            positionId, varietyId,
            new DateOnly(2026, 5, 10), PlantLifecycleStatus.Dead, new DateOnly(2026, 5, 1), Today, "Died early");

        // Invariant 3: StatusEffectiveDate <= today
        var fail3 = Plant.CreateHistorical(
            positionId, varietyId,
            new DateOnly(2026, 5, 1), PlantLifecycleStatus.Dead, Today.AddDays(2), Today, "Future death");

        Assert.Multiple(() =>
        {
            Assert.That(fail1.IsFailure, Is.True);
            Assert.That(fail1.Error, Is.EqualTo(PlantErrors.PlantingDateInFuture));

            Assert.That(fail2.IsFailure, Is.True);
            Assert.That(fail2.Error, Is.EqualTo(PlantErrors.StatusEffectiveDateBeforePlantingDate));

            Assert.That(fail3.IsFailure, Is.True);
            Assert.That(fail3.Error, Is.EqualTo(PlantErrors.StatusEffectiveDateInFuture));
        });
    }

    [Test]
    public void Plant_CreateHistorical_NonActiveWithoutReason_ShouldFail()
    {
        var positionId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var date = new DateOnly(2026, 5, 1);

        var failDead = Plant.CreateHistorical(positionId, varietyId, date, PlantLifecycleStatus.Dead, date, Today, null);
        var failRemoved = Plant.CreateHistorical(positionId, varietyId, date, PlantLifecycleStatus.Removed, date, Today, "   ");
        var failEnded = Plant.CreateHistorical(positionId, varietyId, date, PlantLifecycleStatus.Ended, date, Today, "");

        Assert.Multiple(() =>
        {
            Assert.That(failDead.IsFailure, Is.True);
            Assert.That(failDead.Error, Is.EqualTo(PlantErrors.StatusReasonRequired));
            Assert.That(failRemoved.IsFailure, Is.True);
            Assert.That(failRemoved.Error, Is.EqualTo(PlantErrors.StatusReasonRequired));
            Assert.That(failEnded.IsFailure, Is.True);
            Assert.That(failEnded.Error, Is.EqualTo(PlantErrors.StatusReasonRequired));
        });
    }

    [Test]
    public void Plant_ChangeStatus_FromActive_ShouldSucceedAndBecomeTerminal()
    {
        var plant = Plant.Create(Guid.NewGuid(), Guid.NewGuid(), new DateOnly(2026, 1, 1), Today).Value;
        var endDate = new DateOnly(2026, 6, 1);

        var result = plant.ChangeStatus(PlantLifecycleStatus.Removed, endDate, "Replaced for low yield", Today);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(plant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Removed));
            Assert.That(plant.StatusEffectiveDate, Is.EqualTo(endDate));
            Assert.That(plant.StatusReason, Is.EqualTo("Replaced for low yield"));
            Assert.That(plant.IsTerminal, Is.True);
        });

        // Terminal plant cannot be ended again
        var secondEnd = plant.ChangeStatus(PlantLifecycleStatus.Dead, Today, "Died later", Today);
        Assert.Multiple(() =>
        {
            Assert.That(secondEnd.IsFailure, Is.True);
            Assert.That(secondEnd.Error, Is.EqualTo(PlantErrors.CannotChangeTerminalPlant));
        });
    }

    [Test]
    public void Plant_ChangeStatus_WhenEffectiveDateBeforePlantingDate_ReturnsConflictAndKeepsActive()
    {
        var plantingDate = new DateOnly(2026, 3, 1);
        var plant = Plant.Create(Guid.NewGuid(), Guid.NewGuid(), plantingDate, Today).Value;

        var result = plant.ChangeStatus(PlantLifecycleStatus.Dead, plantingDate.AddDays(-1), "Frost", Today);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(PlantErrors.StatusDateBeforePlanting));
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.Conflict));
            Assert.That(plant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
            Assert.That(plant.StatusEffectiveDate, Is.EqualTo(plantingDate));
        });
    }

    [Test]
    public void Plant_ChangeStatus_WhenEffectiveDateEqualsPlantingDate_Succeeds()
    {
        var plantingDate = new DateOnly(2026, 3, 1);
        var plant = Plant.Create(Guid.NewGuid(), Guid.NewGuid(), plantingDate, Today).Value;

        var result = plant.ChangeStatus(PlantLifecycleStatus.Ended, plantingDate, "Ended on planting day", Today);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(plant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Ended));
        });
    }

    [Test]
    public void Plant_ReplacePlant_Branch1_ActiveOldPlant_ShouldEndOldPlantAndCreateNewPlant()
    {
        var oldPlant = Plant.Create(Guid.NewGuid(), Guid.NewGuid(), new DateOnly(2025, 1, 1), Today).Value;
        var newVarietyId = Guid.NewGuid();
        var replaceDate = new DateOnly(2026, 5, 1);

        var result = Plant.ReplacePlant(
            oldPlant,
            newVarietyId,
            replaceDate,
            Today,
            PlantLifecycleStatus.Removed,
            "Replaced due to age",
            "New disease-resistant tree");

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            var (endedOld, newPlant) = result.Value;

            Assert.That(endedOld, Is.Not.Null);
            Assert.That(endedOld!.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Removed));
            Assert.That(endedOld.StatusEffectiveDate, Is.EqualTo(replaceDate));
            Assert.That(endedOld.StatusReason, Is.EqualTo("Replaced due to age"));

            Assert.That(newPlant, Is.Not.Null);
            Assert.That(newPlant.PlantPositionId, Is.EqualTo(oldPlant.PlantPositionId));
            Assert.That(newPlant.VarietyId, Is.EqualTo(newVarietyId));
            Assert.That(newPlant.PlantingDate, Is.EqualTo(replaceDate));
            Assert.That(newPlant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
            Assert.That(newPlant.ReplacesPlantId, Is.EqualTo(oldPlant.Id));
            Assert.That(newPlant.Notes, Is.EqualTo("New disease-resistant tree"));
        });
    }

    [Test]
    public void Plant_ReplacePlant_Branch2_AlreadyTerminalOldPlant_ShouldNotTouchOldPlant()
    {
        var oldEndDate = new DateOnly(2026, 3, 1);
        var oldPlant = Plant.CreateHistorical(
            Guid.NewGuid(),
            Guid.NewGuid(),
            new DateOnly(2025, 1, 1),
            PlantLifecycleStatus.Dead,
            oldEndDate,
            Today,
            "Severe drought").Value;

        var newVarietyId = Guid.NewGuid();
        var replaceDate = new DateOnly(2026, 5, 1);

        var result = Plant.ReplacePlant(
            oldPlant,
            newVarietyId,
            replaceDate,
            Today,
            newPlantNotes: "Replanting dead tree");

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            var (endedOld, newPlant) = result.Value;

            // Old plant was not touched/ended again
            Assert.That(endedOld, Is.Null);
            Assert.That(oldPlant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Dead));
            Assert.That(oldPlant.StatusEffectiveDate, Is.EqualTo(oldEndDate));
            Assert.That(oldPlant.StatusReason, Is.EqualTo("Severe drought"));

            // New plant is created and linked
            Assert.That(newPlant, Is.Not.Null);
            Assert.That(newPlant.PlantPositionId, Is.EqualTo(oldPlant.PlantPositionId));
            Assert.That(newPlant.PlantingDate, Is.EqualTo(replaceDate));
            Assert.That(newPlant.ReplacesPlantId, Is.EqualTo(oldPlant.Id));
        });
    }

    [Test]
    public void Plant_ReplacePlant_NewDateBeforeOldPlantEffectiveDate_ShouldFail()
    {
        var oldEndDate = new DateOnly(2026, 6, 1);
        var oldPlant = Plant.CreateHistorical(
            Guid.NewGuid(),
            Guid.NewGuid(),
            new DateOnly(2025, 1, 1),
            PlantLifecycleStatus.Dead,
            oldEndDate,
            Today,
            "Lightning").Value;

        var invalidReplaceDate = new DateOnly(2026, 5, 1); // before old plant ended!

        var result = Plant.ReplacePlant(oldPlant, Guid.NewGuid(), invalidReplaceDate, Today);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(PlantErrors.ReplacementPlantingDateBeforeOldPlantEffectiveDate));
        });
    }

    [Test]
    public void Plant_F2_LifecycleStatusValidation_AtEntryPoints_ShouldEnforceAllowedSets()
    {
        var positionId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var date = new DateOnly(2026, 5, 1);

        // 1. CreateHistorical with undefined enum status must fail
        var failUndefinedHistorical = Plant.CreateHistorical(
            positionId, varietyId, date, (PlantLifecycleStatus)99, date, Today, "Invalid enum");
        Assert.Multiple(() =>
        {
            Assert.That(failUndefinedHistorical.IsFailure, Is.True);
            Assert.That(failUndefinedHistorical.Error, Is.EqualTo(PlantErrors.InvalidLifecycleStatus));
        });

        // 2. ChangeStatus with undefined enum status must fail
        var activePlant1 = Plant.Create(positionId, varietyId, date, Today).Value;
        var failUndefinedEnd = activePlant1.ChangeStatus((PlantLifecycleStatus)99, date, "Invalid terminal", Today);
        Assert.Multiple(() =>
        {
            Assert.That(failUndefinedEnd.IsFailure, Is.True);
            Assert.That(failUndefinedEnd.Error, Is.EqualTo(PlantErrors.InvalidTerminalStatus));
        });

        // 3. ChangeStatus with Active status must fail
        var activePlant2 = Plant.Create(positionId, varietyId, date, Today).Value;
        var failActiveEnd = activePlant2.ChangeStatus(PlantLifecycleStatus.Active, date, "Active status", Today);
        Assert.Multiple(() =>
        {
            Assert.That(failActiveEnd.IsFailure, Is.True);
            Assert.That(failActiveEnd.Error, Is.EqualTo(PlantErrors.InvalidTerminalStatus));
        });

        // 4. Standalone ChangeStatus permits Dead
        var activePlant3 = Plant.Create(positionId, varietyId, date, Today).Value;
        var successDeadEnd = activePlant3.ChangeStatus(PlantLifecycleStatus.Dead, date, "Severe frost kill", Today);
        Assert.Multiple(() =>
        {
            Assert.That(successDeadEnd.IsSuccess, Is.True);
            Assert.That(activePlant3.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Dead));
        });

        // 5. ReplacePlant Branch 1 (Active old plant) rejects Dead
        var activeOldPlant = Plant.Create(positionId, varietyId, new DateOnly(2025, 1, 1), Today).Value;
        var failReplaceDead = Plant.ReplacePlant(
            activeOldPlant,
            Guid.NewGuid(),
            date,
            Today,
            oldPlantTerminalStatus: PlantLifecycleStatus.Dead,
            oldPlantStatusReason: "Trying to mark dead on replace");
        Assert.Multiple(() =>
        {
            Assert.That(failReplaceDead.IsFailure, Is.True);
            Assert.That(failReplaceDead.Error, Is.EqualTo(PlantErrors.InvalidReplacementTerminalStatus));
        });

        // 6. ReplacePlant Branch 1 permits Ended
        var activeOldPlant2 = Plant.Create(positionId, varietyId, new DateOnly(2025, 1, 1), Today).Value;
        var successReplaceEnded = Plant.ReplacePlant(
            activeOldPlant2,
            Guid.NewGuid(),
            date,
            Today,
            oldPlantTerminalStatus: PlantLifecycleStatus.Ended,
            oldPlantStatusReason: "Cycle ended normally");
        Assert.Multiple(() =>
        {
            Assert.That(successReplaceEnded.IsSuccess, Is.True);
            Assert.That(activeOldPlant2.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Ended));
        });
    }

    [Test]
    public void Plant_F3_AtomicStateMutation_WhenReplacementFails_ShouldNeverMutateOldPlant()
    {
        var positionId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var originalPlantingDate = new DateOnly(2025, 1, 1);
        var replaceDate = new DateOnly(2026, 5, 1);

        // Helper to check untouched state
        static void AssertOldPlantUntouched(Plant plant, DateOnly plantingDate)
        {
            Assert.Multiple(() =>
            {
                Assert.That(plant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
                Assert.That(plant.StatusEffectiveDate, Is.EqualTo(plantingDate));
                Assert.That(plant.StatusReason, Is.Null);
                Assert.That(plant.IsTerminal, Is.False);
            });
        }

        // Scenario A: Invalid varietyId throws ArgumentException
        var oldPlantA = Plant.Create(positionId, varietyId, originalPlantingDate, Today).Value;
        Assert.Throws<ArgumentException>(() => Plant.ReplacePlant(
            oldPlantA,
            Guid.Empty,
            replaceDate,
            Today,
            PlantLifecycleStatus.Removed,
            "Valid reason"));
        AssertOldPlantUntouched(oldPlantA, originalPlantingDate);

        // Scenario B: Excessive newPlantNotes throws ArgumentException
        var oldPlantB = Plant.Create(positionId, varietyId, originalPlantingDate, Today).Value;
        var longNotes = new string('x', 501);
        Assert.Throws<ArgumentException>(() => Plant.ReplacePlant(
            oldPlantB,
            varietyId,
            replaceDate,
            Today,
            PlantLifecycleStatus.Removed,
            "Valid reason",
            newPlantNotes: longNotes));
        AssertOldPlantUntouched(oldPlantB, originalPlantingDate);

        // Scenario C: Future newPlantingDate fails Result
        var oldPlantC = Plant.Create(positionId, varietyId, originalPlantingDate, Today).Value;
        var failFuture = Plant.ReplacePlant(
            oldPlantC,
            varietyId,
            Today.AddDays(5),
            Today,
            PlantLifecycleStatus.Removed,
            "Valid reason");
        Assert.That(failFuture.IsFailure, Is.True);
        AssertOldPlantUntouched(oldPlantC, originalPlantingDate);

        // Scenario D: Dead status in Branch 1 fails Result
        var oldPlantD = Plant.Create(positionId, varietyId, originalPlantingDate, Today).Value;
        var failDead = Plant.ReplacePlant(
            oldPlantD,
            varietyId,
            replaceDate,
            Today,
            PlantLifecycleStatus.Dead,
            "Dead not allowed on active replace");
        Assert.That(failDead.IsFailure, Is.True);
        AssertOldPlantUntouched(oldPlantD, originalPlantingDate);

        // Scenario E: Missing reason in Branch 1 fails Result
        var oldPlantE = Plant.Create(positionId, varietyId, originalPlantingDate, Today).Value;
        var failNoReason = Plant.ReplacePlant(
            oldPlantE,
            varietyId,
            replaceDate,
            Today,
            PlantLifecycleStatus.Removed,
            "   ");
        Assert.That(failNoReason.IsFailure, Is.True);
        AssertOldPlantUntouched(oldPlantE, originalPlantingDate);

        // Scenario F: newPlantingDate before old plant planting date fails Result
        var oldPlantF = Plant.Create(positionId, varietyId, originalPlantingDate, Today).Value;
        var failDateBefore = Plant.ReplacePlant(
            oldPlantF,
            varietyId,
            originalPlantingDate.AddDays(-10),
            Today,
            PlantLifecycleStatus.Removed,
            "Valid reason");
        Assert.That(failDateBefore.IsFailure, Is.True);
        AssertOldPlantUntouched(oldPlantF, originalPlantingDate);
    }

    [Test]
    public void Plant_F4_ReplacementLinkIntegrity_FactoriesShouldNotAcceptBypassLink()
    {
        var positionA = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var date = new DateOnly(2026, 5, 1);

        // 1. Plant.Create always sets ReplacesPlantId to null
        var plantCreate = Plant.Create(positionA, varietyId, date, Today).Value;
        Assert.That(plantCreate.ReplacesPlantId, Is.Null);

        // 2. Plant.CreateHistorical always sets ReplacesPlantId to null
        var plantHistorical = Plant.CreateHistorical(
            positionA, varietyId, date, PlantLifecycleStatus.Active, date, Today).Value;
        Assert.That(plantHistorical.ReplacesPlantId, Is.Null);

        // 3. Replacement link is exclusively established through ReplacePlant with position and date invariants
        var oldPlant = Plant.Create(positionA, varietyId, new DateOnly(2025, 1, 1), Today).Value;
        var replaceResult = Plant.ReplacePlant(
            oldPlant,
            varietyId,
            date,
            Today,
            PlantLifecycleStatus.Removed,
            "Normal replacement");

        Assert.Multiple(() =>
        {
            Assert.That(replaceResult.IsSuccess, Is.True);
            var (endedOld, newPlant) = replaceResult.Value;
            Assert.That(newPlant.ReplacesPlantId, Is.EqualTo(oldPlant.Id));
            Assert.That(newPlant.PlantPositionId, Is.EqualTo(positionA));
            Assert.That(newPlant.PlantingDate, Is.GreaterThanOrEqualTo(endedOld!.StatusEffectiveDate));
        });
    }
}
