using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.ParityGaps;

public sealed partial class SliceU3PlantsLifecycleSeasonDomainParityGapTests
{
    // UT-PIU-001
    [TestCase(-1)]
    [TestCase(1)]
    public void Plant_UpdateInformation_WhenInitialEffectiveDateMatches_UpdatesPlantingDateAndSynchronizesBothDates(int offset)
    {
        var originalDate = new DateOnly(2026, 10, 1);
        var expectedDate = originalDate.AddDays(offset);
        var plant = CreateActivePlant(originalDate, _piuToday);
        var newVarietyId = Guid.NewGuid();

        var result = plant.UpdateInformation(newVarietyId, expectedDate, " trimmed ", _piuToday);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(plant.VarietyId, Is.EqualTo(newVarietyId));
            Assert.That(plant.PlantingDate, Is.EqualTo(expectedDate));
            Assert.That(plant.StatusEffectiveDate, Is.EqualTo(expectedDate));
            Assert.That(plant.Notes, Is.EqualTo("trimmed"));
            Assert.That(plant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
        });
    }

    // UT-PIU-002
    [Test]
    public void Plant_UpdateInformation_NotesBoundary_Accepts500CharsAndNormalizesWhitespaceToNull()
    {
        var plantingDate = new DateOnly(2026, 10, 1);
        var maxNotes = new string('a', 500);

        var plantMax = CreateActivePlant(plantingDate, _piuToday);
        var maxResult = plantMax.UpdateInformation(plantMax.VarietyId, plantingDate, maxNotes, _piuToday);

        var plantBlank = CreateActivePlant(plantingDate, _piuToday, "existing notes");
        var blankResult = plantBlank.UpdateInformation(plantBlank.VarietyId, plantingDate, "   ", _piuToday);

        Assert.Multiple(() =>
        {
            Assert.That(maxResult.IsSuccess, Is.True);
            Assert.That(plantMax.Notes, Is.EqualTo(maxNotes));
            Assert.That(plantMax.Notes, Has.Length.EqualTo(500));

            Assert.That(blankResult.IsSuccess, Is.True);
            Assert.That(plantBlank.Notes, Is.Null);
        });
    }

    // UT-PIU-002 (exception boundaries)
    [Test]
    public void Plant_UpdateInformation_NotesOver500OrEmptyVariety_ThrowsArgumentExceptionWithoutMutation()
    {
        var plantingDate = new DateOnly(2026, 10, 1);

        var plantLongNotes = CreateActivePlant(plantingDate, _piuToday, "old");
        var originalVariety1 = plantLongNotes.VarietyId;
        Assert.That(
            () => plantLongNotes.UpdateInformation(Guid.NewGuid(), plantingDate.AddDays(1), new string('a', 501), _piuToday),
            Throws.ArgumentException);

        var plantEmptyVariety = CreateActivePlant(plantingDate, _piuToday, "old");
        var originalVariety2 = plantEmptyVariety.VarietyId;
        Assert.That(
            () => plantEmptyVariety.UpdateInformation(Guid.Empty, plantingDate.AddDays(1), "new", _piuToday),
            Throws.ArgumentException);

        Assert.Multiple(() =>
        {
            Assert.That(plantLongNotes.VarietyId, Is.EqualTo(originalVariety1));
            Assert.That(plantLongNotes.PlantingDate, Is.EqualTo(plantingDate));
            Assert.That(plantLongNotes.Notes, Is.EqualTo("old"));

            Assert.That(plantEmptyVariety.VarietyId, Is.EqualTo(originalVariety2));
            Assert.That(plantEmptyVariety.PlantingDate, Is.EqualTo(plantingDate));
            Assert.That(plantEmptyVariety.Notes, Is.EqualTo("old"));
        });
    }

    // UT-PIU-003
    [Test]
    public void Plant_UpdateInformation_FuturePlantingDate_ReturnsFailureWithoutMutatingPlantingDate()
    {
        var plantingDate = new DateOnly(2026, 10, 1);
        var plant = CreateActivePlant(plantingDate, _piuToday, "old");
        var originalVariety = plant.VarietyId;

        var result = plant.UpdateInformation(Guid.NewGuid(), _piuToday.AddDays(1), "new", _piuToday);

        Assert.That(result.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.EqualTo(PlantErrors.PlantingDateInFuture));
            Assert.That(plant.VarietyId, Is.EqualTo(originalVariety));
            Assert.That(plant.PlantingDate, Is.EqualTo(plantingDate));
            Assert.That(plant.StatusEffectiveDate, Is.EqualTo(plantingDate));
            Assert.That(plant.Notes, Is.EqualTo("old"));
        });
    }

    // UT-CPS-001
    [Test]
    public void Plant_EndPlant_ToDead_SetsStatusEffectiveDateReasonAndIsTerminal()
    {
        var plantingDate = new DateOnly(2026, 5, 1);
        var effectiveDate = new DateOnly(2026, 10, 15);
        var plant = CreateActivePlant(plantingDate, _cpsToday);

        var result = plant.EndPlant(PlantLifecycleStatus.Dead, effectiveDate, "Severe frost kill", _cpsToday);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(plant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Dead));
            Assert.That(plant.StatusEffectiveDate, Is.EqualTo(effectiveDate));
            Assert.That(plant.StatusReason, Is.EqualTo("Severe frost kill"));
            Assert.That(plant.IsTerminal, Is.True);
        });
    }

    // UT-CPS-003
    [TestCase(PlantLifecycleStatus.Removed, false)]
    [TestCase(PlantLifecycleStatus.Dead, false)]
    [TestCase(PlantLifecycleStatus.Dead, true)]
    [TestCase(PlantLifecycleStatus.Removed, true)]
    [TestCase(PlantLifecycleStatus.Ended, true)]
    public void Plant_EndPlant_WhenAlreadyTerminal_ReturnsCannotChangeTerminalPlantWithoutMutation(
        PlantLifecycleStatus initialStatus,
        bool viaHistorical)
    {
        var plantingDate = new DateOnly(2026, 1, 1);
        var originalEffectiveDate = new DateOnly(2026, 6, 1);
        const string originalReason = "Original terminal reason";

        Plant plant;
        if (viaHistorical)
        {
            plant = Plant.CreateHistorical(
                Guid.NewGuid(),
                Guid.NewGuid(),
                plantingDate,
                initialStatus,
                originalEffectiveDate,
                _cpsToday,
                originalReason).Value;
        }
        else
        {
            plant = CreateActivePlant(plantingDate, _cpsToday);
            var endInitial = plant.EndPlant(initialStatus, originalEffectiveDate, originalReason, _cpsToday);
            Assert.That(endInitial.IsSuccess, Is.True);
        }

        var result = plant.EndPlant(PlantLifecycleStatus.Dead, _cpsToday, "Died later", _cpsToday);

        Assert.That(result.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.EqualTo(PlantErrors.CannotChangeTerminalPlant));
            Assert.That(plant.LifecycleStatus, Is.EqualTo(initialStatus));
            Assert.That(plant.StatusEffectiveDate, Is.EqualTo(originalEffectiveDate));
            Assert.That(plant.StatusReason, Is.EqualTo(originalReason));
            Assert.That(plant.IsTerminal, Is.True);
        });
    }

    // UT-CPS-004
    [TestCase((PlantLifecycleStatus)99)]
    [TestCase(PlantLifecycleStatus.Active)]
    public void Plant_EndPlant_WhenStatusIsInvalidOrActive_FailsWithoutMutatingEntity(PlantLifecycleStatus invalidStatus)
    {
        var plantingDate = new DateOnly(2026, 5, 1);
        var plant = CreateActivePlant(plantingDate, _cpsToday);

        var result = plant.EndPlant(invalidStatus, new DateOnly(2026, 6, 1), "Invalid", _cpsToday);

        Assert.That(result.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.EqualTo(PlantErrors.InvalidTerminalStatus));
            Assert.That(plant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
            Assert.That(plant.StatusEffectiveDate, Is.EqualTo(plantingDate));
            Assert.That(plant.StatusReason, Is.Null);
            Assert.That(plant.IsTerminal, Is.False);
        });
    }

    // UT-CPS-005
    [Test]
    public void Plant_EndPlant_EffectiveDateBoundaries_EnforcesPlantingDateAndToday()
    {
        var plantingDate = new DateOnly(2026, 5, 10);
        var today = new DateOnly(2026, 10, 29);

        var onPlantingPlant = CreateActivePlant(plantingDate, today);
        var onPlantingResult = onPlantingPlant.EndPlant(PlantLifecycleStatus.Dead, plantingDate, "Died on planting day", today);

        var onTodayPlant = CreateActivePlant(plantingDate, today);
        var onTodayResult = onTodayPlant.EndPlant(PlantLifecycleStatus.Removed, today, "Removed today", today);

        var beforePlantingPlant = CreateActivePlant(plantingDate, today);
        var beforePlantingResult = beforePlantingPlant.EndPlant(
            PlantLifecycleStatus.Dead, plantingDate.AddDays(-1), "Too early", today);

        var futurePlant = CreateActivePlant(plantingDate, today);
        var futureResult = futurePlant.EndPlant(
            PlantLifecycleStatus.Dead, today.AddDays(1), "In future", today);

        Assert.Multiple(() =>
        {
            Assert.That(onPlantingResult.IsSuccess, Is.True);
            Assert.That(onPlantingPlant.StatusEffectiveDate, Is.EqualTo(plantingDate));
            Assert.That(onPlantingPlant.IsTerminal, Is.True);

            Assert.That(onTodayResult.IsSuccess, Is.True);
            Assert.That(onTodayPlant.StatusEffectiveDate, Is.EqualTo(today));
            Assert.That(onTodayPlant.IsTerminal, Is.True);

            Assert.That(beforePlantingResult.IsFailure, Is.True);
            Assert.That(beforePlantingResult.Error, Is.EqualTo(PlantErrors.StatusEffectiveDateBeforePlantingDate));
            Assert.That(beforePlantingPlant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));

            Assert.That(futureResult.IsFailure, Is.True);
            Assert.That(futureResult.Error, Is.EqualTo(PlantErrors.StatusEffectiveDateInFuture));
            Assert.That(futurePlant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
        });
    }

    // UT-CPS-006
    [Test]
    public void Plant_EndPlant_StatusReasonBoundaries_ValidatesRequiredTrimmed500AndThrowsAt501()
    {
        var plantingDate = new DateOnly(2026, 5, 10);
        var effectiveDate = new DateOnly(2026, 10, 15);
        var exact500 = new string('a', 500);

        var nullPlant = CreateActivePlant(plantingDate, _cpsToday);
        var nullResult = nullPlant.EndPlant(PlantLifecycleStatus.Dead, effectiveDate, null!, _cpsToday);

        var emptyPlant = CreateActivePlant(plantingDate, _cpsToday);
        var emptyResult = emptyPlant.EndPlant(PlantLifecycleStatus.Dead, effectiveDate, string.Empty, _cpsToday);

        var whitespacePlant = CreateActivePlant(plantingDate, _cpsToday);
        var whitespaceResult = whitespacePlant.EndPlant(PlantLifecycleStatus.Dead, effectiveDate, "   ", _cpsToday);

        var exactPlant = CreateActivePlant(plantingDate, _cpsToday);
        var exactResult = exactPlant.EndPlant(PlantLifecycleStatus.Dead, effectiveDate, "  " + exact500 + "  ", _cpsToday);

        var tooLongPlant = CreateActivePlant(plantingDate, _cpsToday);

        Assert.Multiple(() =>
        {
            Assert.That(nullResult.IsFailure, Is.True);
            Assert.That(nullResult.Error, Is.EqualTo(PlantErrors.StatusReasonRequired));
            Assert.That(nullPlant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));

            Assert.That(emptyResult.IsFailure, Is.True);
            Assert.That(emptyResult.Error, Is.EqualTo(PlantErrors.StatusReasonRequired));
            Assert.That(emptyPlant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));

            Assert.That(whitespaceResult.IsFailure, Is.True);
            Assert.That(whitespaceResult.Error, Is.EqualTo(PlantErrors.StatusReasonRequired));
            Assert.That(whitespacePlant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));

            Assert.That(exactResult.IsSuccess, Is.True);
            Assert.That(exactPlant.StatusReason, Is.EqualTo(exact500));
            Assert.That(exactPlant.IsTerminal, Is.True);

            Assert.That(
                () => tooLongPlant.EndPlant(PlantLifecycleStatus.Dead, effectiveDate, new string('a', 501), _cpsToday),
                Throws.TypeOf<ArgumentException>().With.Message.Contains("Status reason cannot exceed 500 characters."));
            Assert.That(tooLongPlant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
            Assert.That(tooLongPlant.StatusReason, Is.Null);
        });
    }

    // UT-RPL-002
    [Test]
    public void Plant_ReplacePlant_WhenOldPlantIsTerminal_LeavesOldPlantUntouchedAndCreatesActiveNewPlant()
    {
        var oldEndDate = new DateOnly(2026, 3, 1);
        var replaceDate = new DateOnly(2026, 5, 1);
        var newVarietyId = Guid.NewGuid();
        var oldPlant = Plant.CreateHistorical(
            Guid.NewGuid(),
            Guid.NewGuid(),
            new DateOnly(2025, 1, 1),
            PlantLifecycleStatus.Dead,
            oldEndDate,
            _rplToday,
            "Severe drought").Value;

        var result = Plant.ReplacePlant(
            oldPlant,
            newVarietyId,
            replaceDate,
            _rplToday,
            newPlantNotes: "Replanting dead tree");

        Assert.That(result.IsSuccess, Is.True);
        var (endedOldPlant, newPlant) = result.Value;
        Assert.Multiple(() =>
        {
            Assert.That(endedOldPlant, Is.Null);
            Assert.That(oldPlant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Dead));
            Assert.That(oldPlant.StatusEffectiveDate, Is.EqualTo(oldEndDate));
            Assert.That(oldPlant.StatusReason, Is.EqualTo("Severe drought"));

            Assert.That(newPlant, Is.Not.Null);
            Assert.That(newPlant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
            Assert.That(newPlant.IsTerminal, Is.False);
            Assert.That(newPlant.PlantPositionId, Is.EqualTo(oldPlant.PlantPositionId));
            Assert.That(newPlant.VarietyId, Is.EqualTo(newVarietyId));
            Assert.That(newPlant.PlantingDate, Is.EqualTo(replaceDate));
            Assert.That(newPlant.StatusEffectiveDate, Is.EqualTo(replaceDate));
            Assert.That(newPlant.ReplacesPlantId, Is.EqualTo(oldPlant.Id));
            Assert.That(newPlant.Notes, Is.EqualTo("Replanting dead tree"));
        });
    }

    // UT-RPL-003
    [TestCase((PlantLifecycleStatus)99)]
    [TestCase(PlantLifecycleStatus.Active)]
    public void Plant_ReplacePlant_WhenOldPlantTerminalStatusIsInvalidOrActive_FailsWithoutMutation(
        PlantLifecycleStatus invalidTerminalStatus)
    {
        var plantingDate = new DateOnly(2026, 5, 10);
        var oldPlant = CreateActivePlant(plantingDate, _rplToday);

        var result = Plant.ReplacePlant(
            oldPlant,
            Guid.NewGuid(),
            new DateOnly(2026, 6, 1),
            _rplToday,
            oldPlantTerminalStatus: invalidTerminalStatus,
            oldPlantStatusReason: "Valid replacement reason");

        Assert.That(result.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.EqualTo(PlantErrors.InvalidReplacementTerminalStatus));
            Assert.That(oldPlant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
            Assert.That(oldPlant.StatusEffectiveDate, Is.EqualTo(plantingDate));
            Assert.That(oldPlant.StatusReason, Is.Null);
            Assert.That(oldPlant.IsTerminal, Is.False);
        });
    }

    // UT-RPL-004
    [Test]
    public void Plant_ReplacePlant_ChronologyBoundaries_EnforcesActiveAndTerminalPredecessorDates()
    {
        var activePlantingDate = new DateOnly(2026, 5, 10);
        var endedEffectiveDate = new DateOnly(2026, 6, 1);

        // (a) Active old plant, newPlantingDate before old planting date
        var activeOldA = CreateActivePlant(activePlantingDate, _rplToday);
        var resultA = Plant.ReplacePlant(
            activeOldA, Guid.NewGuid(), new DateOnly(2026, 5, 9), _rplToday,
            PlantLifecycleStatus.Removed, "Valid replacement reason");

        // (b) Active old plant, newPlantingDate equal to old planting date
        var activeOldB = CreateActivePlant(activePlantingDate, _rplToday);
        var resultB = Plant.ReplacePlant(
            activeOldB, Guid.NewGuid(), new DateOnly(2026, 5, 10), _rplToday,
            PlantLifecycleStatus.Removed, "Valid replacement reason");

        // (c) Ended old plant, newPlantingDate before old ended effective date
        var endedOldC = Plant.CreateHistorical(
            Guid.NewGuid(), Guid.NewGuid(), new DateOnly(2026, 1, 1),
            PlantLifecycleStatus.Dead, endedEffectiveDate, _rplToday, "Drought").Value;
        var resultC = Plant.ReplacePlant(endedOldC, Guid.NewGuid(), new DateOnly(2026, 5, 31), _rplToday);

        // (d) Ended old plant, newPlantingDate equal to old ended effective date
        var endedOldD = Plant.CreateHistorical(
            Guid.NewGuid(), Guid.NewGuid(), new DateOnly(2026, 1, 1),
            PlantLifecycleStatus.Dead, endedEffectiveDate, _rplToday, "Drought").Value;
        var resultD = Plant.ReplacePlant(endedOldD, Guid.NewGuid(), new DateOnly(2026, 6, 1), _rplToday);

        // (e) Active old plant, newPlantingDate in future relative to today
        var activeOldE = CreateActivePlant(activePlantingDate, _rplToday);
        var resultE = Plant.ReplacePlant(
            activeOldE, Guid.NewGuid(), new DateOnly(2026, 10, 21), _rplToday,
            PlantLifecycleStatus.Removed, "Valid replacement reason");

        Assert.Multiple(() =>
        {
            Assert.That(resultA.IsFailure, Is.True);
            Assert.That(resultA.Error, Is.EqualTo(PlantErrors.StatusEffectiveDateBeforePlantingDate));
            Assert.That(activeOldA.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));

            Assert.That(resultB.IsSuccess, Is.True);
            Assert.That(resultB.Value.endedOldPlant, Is.SameAs(activeOldB));
            Assert.That(resultB.Value.newPlant.PlantingDate, Is.EqualTo(new DateOnly(2026, 5, 10)));

            Assert.That(resultC.IsFailure, Is.True);
            Assert.That(resultC.Error, Is.EqualTo(PlantErrors.ReplacementPlantingDateBeforeOldPlantEffectiveDate));

            Assert.That(resultD.IsSuccess, Is.True);
            Assert.That(resultD.Value.endedOldPlant, Is.Null);
            Assert.That(resultD.Value.newPlant.PlantingDate, Is.EqualTo(new DateOnly(2026, 6, 1)));

            Assert.That(resultE.IsFailure, Is.True);
            Assert.That(resultE.Error, Is.EqualTo(PlantErrors.PlantingDateInFuture));
            Assert.That(activeOldE.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
        });
    }

    // UT-RPL-005
    [Test]
    public void Plant_ReplacePlant_ActiveOldPlantReasonBoundaries_ValidatesRequiredTrimmed500AndThrowsAt501()
    {
        var plantingDate = new DateOnly(2026, 5, 10);
        var replaceDate = new DateOnly(2026, 6, 15);
        var exact500 = new string('a', 500);

        var nullOld = CreateActivePlant(plantingDate, _rplToday);
        var nullResult = Plant.ReplacePlant(nullOld, Guid.NewGuid(), replaceDate, _rplToday, PlantLifecycleStatus.Removed, null);

        var emptyOld = CreateActivePlant(plantingDate, _rplToday);
        var emptyResult = Plant.ReplacePlant(emptyOld, Guid.NewGuid(), replaceDate, _rplToday, PlantLifecycleStatus.Removed, string.Empty);

        var wsOld = CreateActivePlant(plantingDate, _rplToday);
        var wsResult = Plant.ReplacePlant(wsOld, Guid.NewGuid(), replaceDate, _rplToday, PlantLifecycleStatus.Removed, "   ");

        var exactOld = CreateActivePlant(plantingDate, _rplToday);
        var exactResult = Plant.ReplacePlant(
            exactOld, Guid.NewGuid(), replaceDate, _rplToday, PlantLifecycleStatus.Removed, "  " + exact500 + "  ");

        var tooLongOld = CreateActivePlant(plantingDate, _rplToday);

        Assert.Multiple(() =>
        {
            Assert.That(nullResult.IsFailure, Is.True);
            Assert.That(nullResult.Error, Is.EqualTo(PlantErrors.StatusReasonRequired));
            Assert.That(nullOld.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));

            Assert.That(emptyResult.IsFailure, Is.True);
            Assert.That(emptyResult.Error, Is.EqualTo(PlantErrors.StatusReasonRequired));
            Assert.That(emptyOld.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));

            Assert.That(wsResult.IsFailure, Is.True);
            Assert.That(wsResult.Error, Is.EqualTo(PlantErrors.StatusReasonRequired));
            Assert.That(wsOld.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));

            Assert.That(exactResult.IsSuccess, Is.True);
            Assert.That(exactResult.Value.endedOldPlant, Is.Not.Null);
            Assert.That(exactResult.Value.endedOldPlant!.StatusReason, Is.EqualTo(exact500));

            Assert.That(
                () => Plant.ReplacePlant(
                    tooLongOld, Guid.NewGuid(), replaceDate, _rplToday, PlantLifecycleStatus.Removed, new string('a', 501)),
                Throws.TypeOf<ArgumentException>().With.Message.Contains("Status reason cannot exceed 500 characters."));
            Assert.That(tooLongOld.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
            Assert.That(tooLongOld.StatusReason, Is.Null);
        });
    }
}
