using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.ParityGaps;

[TestFixture]
public sealed class SliceU3PlantsLifecycleSeasonDomainParityGapTests
{
    private static readonly DateOnly _piuToday = new(2026, 11, 6);
    private static readonly DateOnly _cpsToday = new(2026, 10, 29);
    private static readonly DateOnly _rplToday = new(2026, 10, 20);
    private static readonly DateOnly _csnToday = new(2026, 11, 15);
    private static readonly GeometryFactory _geometryFactory = new(new PrecisionModel(), 4326);
    private static readonly Coordinate[] _zoneCoordinates =
    [
        new(106.0, 10.0),
        new(106.1, 10.0),
        new(106.1, 10.1),
        new(106.0, 10.1),
        new(106.0, 10.0)
    ];

    private static Plant CreateActivePlant(DateOnly plantingDate, DateOnly today, string? notes = null) =>
        Plant.Create(Guid.NewGuid(), Guid.NewGuid(), plantingDate, today, notes).Value;

    private static Zone CreateZone(Guid orchardId) =>
        Zone.Create(orchardId, "ZN-01", "Zone 1", _geometryFactory.CreatePolygon(_zoneCoordinates));

    private static (
        VarietyLifecycle Baseline,
        LifecycleStage LifecycleStage,
        SeasonalStage SeasonalStage1,
        SeasonalStage SeasonalStage2,
        CareAction RecurringAction,
        CareAction OneTimeAction) CreateCropSeasonBaseline(Guid orchardId, Guid varietyId)
    {
        var baseline = VarietyLifecycle.Create(orchardId, varietyId, new DateOnly(2026, 1, 1), version: 1).Value;
        var lifecycleStage = baseline.AddLifecycleStage(10, "Productive tree").Value;
        var seasonalStage1 = lifecycleStage.AddSeasonalStage(10, "Flowering").Value;
        var recurringAction = seasonalStage1.AddCareAction("Watering", CareActionRecurrence.Recurring, 7, null).Value;
        var oneTimeAction = seasonalStage1.AddCareAction("Fertilizing", CareActionRecurrence.OneTime, null, "Before bloom").Value;

        var seasonalStage2 = lifecycleStage.AddSeasonalStage(20, "Fruit development").Value;
        seasonalStage2.AddCareAction("Weeding", CareActionRecurrence.Recurring, 14, null);

        return (baseline, lifecycleStage, seasonalStage1, seasonalStage2, recurringAction, oneTimeAction);
    }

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

    // UT-CSN-005 (trimming, distinct generated stage IDs, default ExpectedReviewDate)
    [Test]
    public void CropSeason_CreateAndApplyCarePlan_TrimsNameGeneratesDistinctStageIdsAndDefaultsExpectedReviewDate()
    {
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var (baseline, lStage, sStage1, sStage2, _, oneTimeAction) = CreateCropSeasonBaseline(orchardId, varietyId);
        var zone = CreateZone(orchardId);
        var startDate = _csnToday;

        var openEndedSeason = CropSeason.Create(
            zone.Id,
            varietyId,
            lStage.Id,
            baseline.Id,
            sStage1.Id,
            "  Spring Mango Season 2026  ",
            startDate,
            endDate: null,
            baselineLifecycle: baseline,
            zone: zone).Value;

        var openEndedPlanResult = openEndedSeason.ApplyCarePlan(
            baseline,
            startDate.AddDays(1),
            new Dictionary<Guid, DateOnly> { [oneTimeAction.Id] = startDate.AddDays(5) });

        var boundedEndDate = startDate.AddDays(120);
        var boundedSeason = CropSeason.Create(
            zone.Id,
            varietyId,
            lStage.Id,
            baseline.Id,
            sStage1.Id,
            "  Bounded Season  ",
            startDate,
            endDate: boundedEndDate,
            baselineLifecycle: baseline,
            zone: zone).Value;

        var boundedPlanResult = boundedSeason.ApplyCarePlan(
            baseline,
            startDate.AddDays(1),
            new Dictionary<Guid, DateOnly> { [oneTimeAction.Id] = startDate.AddDays(5) });

        Assert.That(openEndedPlanResult.IsSuccess, Is.True);
        Assert.That(boundedPlanResult.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(openEndedSeason.SeasonName, Is.EqualTo("Spring Mango Season 2026"));
            Assert.That(openEndedSeason.Status, Is.EqualTo(CropSeasonStatus.Active));
            Assert.That(openEndedSeason.Stages, Has.Count.EqualTo(2));

            var openStage1 = openEndedSeason.Stages.First(s => s.SeasonalStageId == sStage1.Id);
            var openStage2 = openEndedSeason.Stages.First(s => s.SeasonalStageId == sStage2.Id);
            Assert.That(openStage1.Id, Is.Not.EqualTo(sStage1.Id));
            Assert.That(openStage2.Id, Is.Not.EqualTo(sStage2.Id));
            Assert.That(openStage1.Id, Is.Not.EqualTo(openStage2.Id));
            Assert.That(openStage1.ExpectedReviewDate, Is.EqualTo(startDate.AddDays(30)));
            Assert.That(openStage2.ExpectedReviewDate, Is.EqualTo(startDate.AddDays(30)));

            Assert.That(boundedSeason.SeasonName, Is.EqualTo("Bounded Season"));
            var boundedStage1 = boundedSeason.Stages.First(s => s.SeasonalStageId == sStage1.Id);
            var boundedStage2 = boundedSeason.Stages.First(s => s.SeasonalStageId == sStage2.Id);
            Assert.That(boundedStage1.ExpectedReviewDate, Is.EqualTo(boundedEndDate));
            Assert.That(boundedStage2.ExpectedReviewDate, Is.EqualTo(boundedEndDate));
        });
    }

    // UT-CSN-005 (OneTime/review bounds & Closed status precedence)
    [Test]
    public void CropSeason_ApplyCarePlan_EnforcesDateBoundsAndClosedStatusPrecedenceBeforeCarePlanCheck()
    {
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var (baseline, lStage, sStage1, sStage2, _, oneTimeAction) = CreateCropSeasonBaseline(orchardId, varietyId);
        var zone = CreateZone(orchardId);
        var startDate = new DateOnly(2026, 11, 15);
        var endDate = new DateOnly(2027, 5, 15);

        CropSeason CreateBoundedSeason() => CropSeason.Create(
            zone.Id, varietyId, lStage.Id, baseline.Id, sStage1.Id,
            "Mango Season", startDate, endDate, baseline, zone).Value;

        var oneTimeBefore = CreateBoundedSeason();
        var oneTimeBeforeResult = oneTimeBefore.ApplyCarePlan(
            baseline, startDate,
            new Dictionary<Guid, DateOnly> { [oneTimeAction.Id] = startDate.AddDays(-1) });

        var oneTimeAfter = CreateBoundedSeason();
        var oneTimeAfterResult = oneTimeAfter.ApplyCarePlan(
            baseline, startDate,
            new Dictionary<Guid, DateOnly> { [oneTimeAction.Id] = endDate.AddDays(1) });

        var reviewBefore = CreateBoundedSeason();
        var reviewBeforeResult = reviewBefore.ApplyCarePlan(
            baseline, startDate,
            new Dictionary<Guid, DateOnly> { [oneTimeAction.Id] = startDate },
            new Dictionary<Guid, DateOnly> { [sStage1.Id] = startDate.AddDays(-1) });

        var reviewAfter = CreateBoundedSeason();
        var reviewAfterResult = reviewAfter.ApplyCarePlan(
            baseline, startDate,
            new Dictionary<Guid, DateOnly> { [oneTimeAction.Id] = endDate },
            new Dictionary<Guid, DateOnly> { [sStage2.Id] = endDate.AddDays(1) });

        var boundarySeason = CreateBoundedSeason();
        var boundaryResult = boundarySeason.ApplyCarePlan(
            baseline, startDate,
            new Dictionary<Guid, DateOnly> { [oneTimeAction.Id] = startDate },
            new Dictionary<Guid, DateOnly> { [sStage1.Id] = startDate, [sStage2.Id] = endDate });

        // Closed unapplied season returns SeasonNotActive
        var closedUnapplied = CreateBoundedSeason();
        Assert.That(closedUnapplied.CloseSeason(endDate, allTasksFinishedOrCancelled: true).IsSuccess, Is.True);
        var closedUnappliedResult = closedUnapplied.ApplyCarePlan(
            baseline, startDate,
            new Dictionary<Guid, DateOnly> { [oneTimeAction.Id] = startDate });

        // Closed applied season ALSO returns SeasonNotActive (Domain checks Status != Active before CarePlan != null)
        var closedApplied = CreateBoundedSeason();
        Assert.That(closedApplied.ApplyCarePlan(
            baseline, startDate,
            new Dictionary<Guid, DateOnly> { [oneTimeAction.Id] = startDate }).IsSuccess, Is.True);
        Assert.That(closedApplied.CloseSeason(endDate, allTasksFinishedOrCancelled: true).IsSuccess, Is.True);
        var closedAppliedResult = closedApplied.ApplyCarePlan(
            baseline, startDate,
            new Dictionary<Guid, DateOnly> { [oneTimeAction.Id] = startDate });

        Assert.Multiple(() =>
        {
            Assert.That(oneTimeBeforeResult.IsFailure, Is.True);
            Assert.That(oneTimeBeforeResult.Error, Is.EqualTo(CropSeasonErrors.InvalidDates));
            Assert.That(oneTimeBefore.CarePlan, Is.Null);
            Assert.That(oneTimeBefore.Stages, Is.Empty);

            Assert.That(oneTimeAfterResult.IsFailure, Is.True);
            Assert.That(oneTimeAfterResult.Error, Is.EqualTo(CropSeasonErrors.InvalidDates));
            Assert.That(oneTimeAfter.CarePlan, Is.Null);
            Assert.That(oneTimeAfter.Stages, Is.Empty);

            Assert.That(reviewBeforeResult.IsFailure, Is.True);
            Assert.That(reviewBeforeResult.Error, Is.EqualTo(CropSeasonErrors.InvalidDates));
            Assert.That(reviewBefore.CarePlan, Is.Null);
            Assert.That(reviewBefore.Stages, Is.Empty);

            Assert.That(reviewAfterResult.IsFailure, Is.True);
            Assert.That(reviewAfterResult.Error, Is.EqualTo(CropSeasonErrors.InvalidDates));
            Assert.That(reviewAfter.CarePlan, Is.Null);
            Assert.That(reviewAfter.Stages, Is.Empty);

            Assert.That(boundaryResult.IsSuccess, Is.True);

            Assert.That(closedUnappliedResult.IsFailure, Is.True);
            Assert.That(closedUnappliedResult.Error, Is.EqualTo(CropSeasonErrors.SeasonNotActive));
            Assert.That(closedUnapplied.CarePlan, Is.Null);
            Assert.That(closedUnapplied.Stages, Is.Empty);

            Assert.That(closedAppliedResult.IsFailure, Is.True);
            Assert.That(closedAppliedResult.Error, Is.EqualTo(CropSeasonErrors.SeasonNotActive));
        });
    }
}
