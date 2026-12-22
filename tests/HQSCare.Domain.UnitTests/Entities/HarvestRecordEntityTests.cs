using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

[TestFixture]
public class HarvestRecordEntityTests
{
    private static readonly GeometryFactory _geometryFactory = new(new PrecisionModel(), 4326);
    private static readonly Guid _orchardId = Guid.NewGuid();
    private static readonly Guid _varietyId = Guid.NewGuid();
    private static readonly Guid _unitId = Guid.NewGuid();
    private static readonly DateOnly _harvestDate = new(2026, 10, 20);

    private static Polygon CreatePolygon()
    {
        return _geometryFactory.CreatePolygon([
            new Coordinate(106.1, 10.1),
            new Coordinate(106.2, 10.1),
            new Coordinate(106.2, 10.2),
            new Coordinate(106.1, 10.2),
            new Coordinate(106.1, 10.1)
        ]);
    }

    private static (Guid orchardId, Guid varietyId, Zone zone, CropSeason season) CreateValidCropSeasonContext(
        Guid? specifiedOrchardId = null,
        Guid? specifiedVarietyId = null)
    {
        var orchardId = specifiedOrchardId ?? _orchardId;
        var varietyId = specifiedVarietyId ?? _varietyId;
        var baseline = VarietyLifecycle.Create(orchardId, varietyId, new DateOnly(2026, 1, 1), 1).Value;
        var lStage = baseline.AddLifecycleStage(10, "Kinh doanh").Value;
        var sStage = lStage.AddSeasonalStage(10, "Thu hoạch").Value;
        var zone = Zone.Create(orchardId, "Khu 1", CreatePolygon());
        var seasonResult = CropSeason.Create(
            zone.Id,
            varietyId,
            lStage.Id,
            baseline.Id,
            sStage.Id,
            "Mùa vụ 2026",
            new DateOnly(2026, 1, 1),
            baselineLifecycle: baseline,
            zone: zone);
        return (orchardId, varietyId, zone, seasonResult.Value);
    }

    [Test]
    public void Create_CompetingValidationErrors_PreservesOrderAndEnumeration()
    {
        var (orchardId, varietyId, zone, season) = CreateValidCropSeasonContext();
        var grade = HarvestGrade.Create(orchardId, varietyId, "Grade", 1).Value;
        var enumerations = 0;

        IEnumerable<(HarvestGrade Grade, decimal Quantity)> Breakdowns(bool scaleErrorFirst)
        {
            enumerations++;
            yield return (grade, scaleErrorFirst ? 1.00001m : 0m);
            yield return (grade, scaleErrorFirst ? 0m : 1.00001m);
        }

        var contextFailure = HarvestRecord.Create(
            Guid.Empty, zone.Id, _unitId, "invalid", _harvestDate, 100m, season, -1m, Breakdowns(true));
        var unitFailure = HarvestRecord.Create(
            season.Id, zone.Id, _unitId, "invalid", _harvestDate, 100m, season, -1m, Breakdowns(true));
        var discardedFailure = HarvestRecord.Create(
            season.Id, zone.Id, _unitId, "KG", _harvestDate, 100m, season, -1.00001m, Breakdowns(true));

        Assert.Multiple(() =>
        {
            Assert.That(contextFailure.Error.Code, Is.EqualTo(HarvestRecordErrors.CropSeasonIdRequired.Code));
            Assert.That(unitFailure.Error.Code, Is.EqualTo(HarvestRecordErrors.InvalidMassUnitCode));
            Assert.That(discardedFailure.Error.Code, Is.EqualTo(HarvestRecordErrors.DiscardedQuantityMustBeNonNegativeCode));
            Assert.That(enumerations, Is.Zero);
        });

        var scaleFailure = HarvestRecord.Create(
            season.Id, zone.Id, _unitId, "KG", _harvestDate, 100m, season, null, Breakdowns(true));
        var zeroFailure = HarvestRecord.Create(
            season.Id, zone.Id, _unitId, "KG", _harvestDate, 100m, season, null, Breakdowns(false));

        Assert.Multiple(() =>
        {
            Assert.That(scaleFailure.Error.Code, Is.EqualTo(HarvestRecordErrors.GradeQuantityScaleExceededCode));
            Assert.That(zeroFailure.Error.Code, Is.EqualTo(HarvestRecordErrors.GradeQuantityMustBePositiveCode));
            Assert.That(enumerations, Is.EqualTo(2));
        });
    }

    [Test]
    public void Correct_RemovedRetiredGradeCannotBeReadded_AndRejectedCorrectionPreservesWinningState()
    {
        var (orchardId, varietyId, zone, season) = CreateValidCropSeasonContext();
        var retired = HarvestGrade.Create(orchardId, varietyId, "Grade to remove", 1).Value;
        var retained = HarvestGrade.Create(orchardId, varietyId, "Grade to keep", 2).Value;
        var record = HarvestRecord.Create(
            season.Id, zone.Id, _unitId, "KG", _harvestDate, 100m, season, null, [(retired, 20m), (retained, 30m)]).Value;
        var retainedId = record.GradeQuantities.Single(line => line.HarvestGradeId == retained.Id).Id;
        retired.Retire();

        var removal = record.Correct(_unitId, "KG", 90m, 5m, [(retained, 35m)], " Remove retired grade ", season);
        Assert.That(removal.IsSuccess, Is.True);
        var snapshot = removal.Value;

        var invalidUnit = record.Correct(_unitId, "invalid", 80m, -1m, [(retired, 20m)], "Reject unit", season);
        var invalidDiscarded = record.Correct(_unitId, "KG", 80m, -1m, [(retired, 20m)], "Reject discard", season);
        var readd = record.Correct(_unitId, "KG", 80m, null, [(retained, 40m), (retired, 20m)], "Reject re-add", season);

        Assert.Multiple(() =>
        {
            Assert.That(invalidUnit.Error.Code, Is.EqualTo(HarvestRecordErrors.InvalidMassUnitCode));
            Assert.That(invalidDiscarded.Error.Code, Is.EqualTo(HarvestRecordErrors.DiscardedQuantityMustBeNonNegativeCode));
            Assert.That(readd.Error.Code, Is.EqualTo(HarvestRecordErrors.RetiredGradeNotAllowedForNewSelectionCode));
            Assert.That(record.CorrectionReason, Is.EqualTo("Remove retired grade"));
            Assert.That(record.EnteredQuantity, Is.EqualTo(90m));
            Assert.That(record.TotalHarvestedQuantity, Is.EqualTo(90m));
            Assert.That(record.EstimatedDiscardedQuantity, Is.EqualTo(5m));
            var retainedLine = record.GradeQuantities.Single();
            Assert.That((retainedLine.Id, retainedLine.HarvestGradeId, retainedLine.Quantity),
                Is.EqualTo((retainedId, retained.Id, 35m)));
            Assert.That(snapshot.RemovedGrades.Single().HarvestGradeId, Is.EqualTo(retired.Id));
            Assert.That(snapshot.ModifiedGrades.Single().NewQuantity, Is.EqualTo(35m));
        });
    }

    [Test]
    public void Create_ValidParameters_ShouldComputeTotalHarvestedAndAttachGrades()
    {
        var (orchardId, varietyId, zone, season) = CreateValidCropSeasonContext();
        var grade1 = HarvestGrade.Create(orchardId, varietyId, "Grade A", 1).Value;
        var grade2 = HarvestGrade.Create(orchardId, varietyId, "Grade B", 2).Value;

        var result = HarvestRecord.Create(
            season.Id,
            zone.Id,
            _unitId,
            "KG",
            _harvestDate,
            enteredQuantity: 500m,
            cropSeason: season,
            estimatedDiscardedQuantity: 20m,
            gradeBreakdowns: [(grade1, 300m), (grade2, 180m)]);

        Assert.That(result.IsSuccess, Is.True);
        var record = result.Value;

        Assert.Multiple(() =>
        {
            Assert.That(record.EnteredQuantity, Is.EqualTo(500m));
            Assert.That(record.TotalHarvestedQuantity, Is.EqualTo(500m));
            Assert.That(record.EstimatedDiscardedQuantity, Is.EqualTo(20m));
            Assert.That(record.GradeQuantities, Has.Count.EqualTo(2));
        });
    }

    [Test]
    public void Create_ExceedsTotalHarvested_ShouldReturnError()
    {
        var (orchardId, varietyId, zone, season) = CreateValidCropSeasonContext();
        var grade = HarvestGrade.Create(orchardId, varietyId, "Grade A", 1).Value;

        var result = HarvestRecord.Create(
            season.Id,
            zone.Id,
            _unitId,
            "KG",
            _harvestDate,
            enteredQuantity: 100m,
            cropSeason: season,
            estimatedDiscardedQuantity: 10m,
            gradeBreakdowns: [(grade, 95m)]);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(HarvestRecordErrors.ExceedsTotalHarvestedCode));
    }

    [Test]
    public void Create_NegativeDiscardedQuantity_ShouldReturnDiscardedQuantityMustBeNonNegative()
    {
        var (_, _, zone, season) = CreateValidCropSeasonContext();
        var result = HarvestRecord.Create(
            season.Id,
            zone.Id,
            _unitId,
            "KG",
            _harvestDate,
            enteredQuantity: 100m,
            cropSeason: season,
            estimatedDiscardedQuantity: -5m);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(HarvestRecordErrors.DiscardedQuantityMustBeNonNegativeCode));
    }

    [Test]
    public void Create_RetiredGrade_ShouldReturnRetiredGradeNotAllowedForNewSelection()
    {
        var (orchardId, varietyId, zone, season) = CreateValidCropSeasonContext();
        var grade = HarvestGrade.Create(orchardId, varietyId, "Old Grade", 1).Value;
        grade.Retire();

        var result = HarvestRecord.Create(
            season.Id,
            zone.Id,
            _unitId,
            "KG",
            _harvestDate,
            enteredQuantity: 100m,
            cropSeason: season,
            gradeBreakdowns: [(grade, 50m)]);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(HarvestRecordErrors.RetiredGradeNotAllowedForNewSelectionCode));
    }

    [Test]
    public void Create_FailClosed_NullCropSeason_ShouldReturnCropSeasonRequired()
    {
        var result = HarvestRecord.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            _unitId,
            "KG",
            _harvestDate,
            enteredQuantity: 100m,
            cropSeason: null!);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(HarvestRecordErrors.CropSeasonRequiredCode));
    }

    [Test]
    public void Create_FailClosed_CropSeasonIdMismatch_ShouldReturnCropSeasonIdMismatch()
    {
        var (_, _, zone, season) = CreateValidCropSeasonContext();
        var result = HarvestRecord.Create(
            Guid.NewGuid(), // different ID
            zone.Id,
            _unitId,
            "KG",
            _harvestDate,
            enteredQuantity: 100m,
            cropSeason: season);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(HarvestRecordErrors.CropSeasonIdMismatchCode));
    }

    [Test]
    public void Create_FailClosed_ZoneMismatch_ShouldReturnZoneMismatchCropSeason()
    {
        var (_, _, _, season) = CreateValidCropSeasonContext();
        var differentZoneId = Guid.NewGuid();
        var result = HarvestRecord.Create(
            season.Id,
            differentZoneId,
            _unitId,
            "KG",
            _harvestDate,
            enteredQuantity: 100m,
            cropSeason: season);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(HarvestRecordErrors.ZoneMismatchCropSeasonCode));
    }

    [Test]
    public void Create_FailClosed_CrossOrchardGrade_ShouldReturnGradeCrossOrchardNotAllowed()
    {
        var (_, varietyId, zone, season) = CreateValidCropSeasonContext();
        var otherOrchardId = Guid.NewGuid();
        var otherGrade = HarvestGrade.Create(otherOrchardId, varietyId, "Other Grade", 1).Value;

        var result = HarvestRecord.Create(
            season.Id,
            zone.Id,
            _unitId,
            "KG",
            _harvestDate,
            enteredQuantity: 100m,
            cropSeason: season,
            gradeBreakdowns: [(otherGrade, 50m)]);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(HarvestRecordErrors.GradeCrossOrchardNotAllowedCode));
    }

    [Test]
    public void Create_FailClosed_VarietyMismatch_ShouldReturnGradeVarietyMismatch()
    {
        var (orchardId, _, zone, season) = CreateValidCropSeasonContext();
        var otherVarietyId = Guid.NewGuid();
        var otherVarietyGrade = HarvestGrade.Create(orchardId, otherVarietyId, "Other Variety Grade", 1).Value;

        var result = HarvestRecord.Create(
            season.Id,
            zone.Id,
            _unitId,
            "KG",
            _harvestDate,
            enteredQuantity: 100m,
            cropSeason: season,
            gradeBreakdowns: [(otherVarietyGrade, 50m)]);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(HarvestRecordErrors.GradeVarietyMismatchCode));
    }

    [Test]
    public void Create_ClosedSeason_ShouldReturnSeasonClosed()
    {
        var (_, _, zone, season) = CreateValidCropSeasonContext();
        var closeResult = season.CloseSeason(_harvestDate, allTasksFinishedOrCancelled: true);
        Assert.That(closeResult.IsSuccess, Is.True);

        var result = HarvestRecord.Create(
            season.Id,
            zone.Id,
            _unitId,
            "KG",
            _harvestDate,
            enteredQuantity: 100m,
            cropSeason: season);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(HarvestRecordErrors.SeasonClosedCode));
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.Conflict));
        });
    }

    [Test]
    public void Create_HarvestDateBeforeSeasonStart_ShouldReturnHarvestDateBeforeSeasonStart()
    {
        var (_, _, zone, season) = CreateValidCropSeasonContext();
        var harvestDate = season.StartDate.AddDays(-1);

        var result = HarvestRecord.Create(
            season.Id,
            zone.Id,
            _unitId,
            "KG",
            harvestDate,
            enteredQuantity: 100m,
            cropSeason: season);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(HarvestRecordErrors.HarvestDateBeforeSeasonStartCode));
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.Validation));
        });
    }

    [Test]
    public void Create_HarvestDateEqualsSeasonStart_ShouldSucceed()
    {
        var (_, _, zone, season) = CreateValidCropSeasonContext();
        var harvestDate = season.StartDate;

        var result = HarvestRecord.Create(
            season.Id,
            zone.Id,
            _unitId,
            "KG",
            harvestDate,
            enteredQuantity: 100m,
            cropSeason: season);

        Assert.That(result.IsSuccess, Is.True);
        if (result.IsSuccess)
        {
            Assert.That(result.Value.HarvestDate, Is.EqualTo(season.StartDate));
        }
    }

    [Test]
    public void Correct_MissingCorrectionReason_ShouldReturnCorrectionReasonRequired()
    {
        var (orchardId, varietyId, zone, season) = CreateValidCropSeasonContext();
        var grade = HarvestGrade.Create(orchardId, varietyId, "Grade A", 1).Value;
        var record = HarvestRecord.Create(
            season.Id,
            zone.Id,
            _unitId,
            "KG",
            _harvestDate,
            enteredQuantity: 100m,
            cropSeason: season,
            gradeBreakdowns: [(grade, 80m)]).Value;

        var result = record.Correct(
            _unitId,
            "KG",
            enteredQuantity: 120m,
            estimatedDiscardedQuantity: 10m,
            gradeBreakdowns: [(grade, 90m)],
            correctionReason: "  ",
            cropSeason: season);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(HarvestRecordErrors.CorrectionReasonRequiredCode));
        Assert.That(record.EnteredQuantity, Is.EqualTo(100m), "Entity state must remain unmutated on validation failure.");
    }

    [Test]
    public void Correct_PreservesExistingRetiredGrade_WhileRejectingNewRetiredGrade()
    {
        var (orchardId, varietyId, zone, season) = CreateValidCropSeasonContext();
        var activeGrade = HarvestGrade.Create(orchardId, varietyId, "Grade Active", 1).Value;
        var record = HarvestRecord.Create(
            season.Id,
            zone.Id,
            _unitId,
            "KG",
            _harvestDate,
            enteredQuantity: 100m,
            cropSeason: season,
            gradeBreakdowns: [(activeGrade, 80m)]).Value;

        activeGrade.Retire();

        var newRetiredGrade = HarvestGrade.Create(orchardId, varietyId, "Grade Another Retired", 2).Value;
        newRetiredGrade.Retire();

        var rejectNewRetiredResult = record.Correct(
            _unitId,
            "KG",
            enteredQuantity: 100m,
            estimatedDiscardedQuantity: null,
            gradeBreakdowns: [(activeGrade, 50m), (newRetiredGrade, 30m)],
            correctionReason: "Adding retired grade",
            cropSeason: season);

        Assert.That(rejectNewRetiredResult.IsFailure, Is.True);
        Assert.That(rejectNewRetiredResult.Error.Code, Is.EqualTo(HarvestRecordErrors.RetiredGradeNotAllowedForNewSelectionCode));

        var allowExistingRetiredResult = record.Correct(
            _unitId,
            "KG",
            enteredQuantity: 100m,
            estimatedDiscardedQuantity: null,
            gradeBreakdowns: [(activeGrade, 85m)],
            correctionReason: "Adjusting existing retired grade",
            cropSeason: season);

        Assert.That(allowExistingRetiredResult.IsSuccess, Is.True);
        Assert.That(record.GradeQuantities.First().Quantity, Is.EqualTo(85m));
    }

    [Test]
    public void Correct_ValidCorrection_ShouldEmitComprehensiveSnapshot_AndPreserveStateOnFailure()
    {
        var (orchardId, varietyId, zone, season) = CreateValidCropSeasonContext();
        var grade1 = HarvestGrade.Create(orchardId, varietyId, "Grade 1", 1).Value;
        var grade2 = HarvestGrade.Create(orchardId, varietyId, "Grade 2", 2).Value;
        var grade3 = HarvestGrade.Create(orchardId, varietyId, "Grade 3", 3).Value;

        var record = HarvestRecord.Create(
            season.Id,
            zone.Id,
            _unitId,
            "KG",
            _harvestDate,
            enteredQuantity: 100m,
            cropSeason: season,
            estimatedDiscardedQuantity: 10m,
            gradeBreakdowns: [(grade1, 50m), (grade2, 40m)]).Value;

        // Perform valid correction: modify grade1, remove grade2, add grade3
        var correctResult = record.Correct(
            _unitId,
            "KG",
            enteredQuantity: 110m,
            estimatedDiscardedQuantity: 5m,
            gradeBreakdowns: [(grade1, 60m), (grade3, 40m)],
            correctionReason: "Cân chỉnh phân loại thực tế",
            cropSeason: season);

        Assert.That(correctResult.IsSuccess, Is.True);
        var snapshot = correctResult.Value;

        Assert.Multiple(() =>
        {
            Assert.That(snapshot.HarvestRecordId, Is.EqualTo(record.Id));
            Assert.That(snapshot.CorrectionReason, Is.EqualTo("Cân chỉnh phân loại thực tế"));
            Assert.That(snapshot.OldScalars.EnteredQuantity, Is.EqualTo(100m));
            Assert.That(snapshot.NewScalars.EnteredQuantity, Is.EqualTo(110m));
            Assert.That(snapshot.ModifiedGrades, Has.Count.EqualTo(1));
            Assert.That(snapshot.ModifiedGrades[0].HarvestGradeId, Is.EqualTo(grade1.Id));
            Assert.That(snapshot.ModifiedGrades[0].OldQuantity, Is.EqualTo(50m));
            Assert.That(snapshot.ModifiedGrades[0].NewQuantity, Is.EqualTo(60m));
            Assert.That(snapshot.RemovedGrades, Has.Count.EqualTo(1));
            Assert.That(snapshot.RemovedGrades[0].HarvestGradeId, Is.EqualTo(grade2.Id));
            Assert.That(snapshot.AddedGrades, Has.Count.EqualTo(1));
            Assert.That(snapshot.AddedGrades[0].HarvestGradeId, Is.EqualTo(grade3.Id));
        });

        // Now attempt an invalid correction: should fail and preserve state
        var invalidResult = record.Correct(
            _unitId,
            "KG",
            enteredQuantity: 110m,
            estimatedDiscardedQuantity: 5m,
            gradeBreakdowns: [(grade1, 200m)], // exceeds total
            correctionReason: "Over budget",
            cropSeason: season);

        Assert.That(invalidResult.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(record.EnteredQuantity, Is.EqualTo(110m));
            Assert.That(record.GradeQuantities.First(g => g.HarvestGradeId == grade1.Id).Quantity, Is.EqualTo(60m));
        });
    }

    [Test]
    public void Create_BoundaryValidQuantities_ShouldSucceed()
    {
        var (orchardId, varietyId, zone, season) = CreateValidCropSeasonContext();
        var grade = HarvestGrade.Create(orchardId, varietyId, "Grade Min", 1).Value;

        // Minimum valid quantity: 0.0001 KG
        var minResult = HarvestRecord.Create(
            season.Id,
            zone.Id,
            _unitId,
            "KG",
            _harvestDate,
            enteredQuantity: 0.0001m,
            cropSeason: season,
            estimatedDiscardedQuantity: null,
            gradeBreakdowns: [(grade, 0.0001m)]);

        Assert.That(minResult.IsSuccess, Is.True);
        Assert.That(minResult.Value.TotalHarvestedQuantity, Is.EqualTo(0.0001m));

        // Valid TA boundary (1 TA = 100 KG)
        var taResult = HarvestRecord.Create(
            season.Id,
            zone.Id,
            _unitId,
            "TA",
            _harvestDate,
            enteredQuantity: 1m,
            cropSeason: season,
            estimatedDiscardedQuantity: null,
            gradeBreakdowns: [(grade, 100m)]);

        Assert.That(taResult.IsSuccess, Is.True);
        Assert.That(taResult.Value.TotalHarvestedQuantity, Is.EqualTo(100.0000m));

        // Minimum TAN boundary (0.0001 TAN = 0.1000 KG)
        var minTanResult = HarvestRecord.Create(
            season.Id,
            zone.Id,
            _unitId,
            "TAN",
            _harvestDate,
            enteredQuantity: 0.0001m,
            cropSeason: season,
            estimatedDiscardedQuantity: null,
            gradeBreakdowns: [(grade, 0.1000m)]);

        Assert.That(minTanResult.IsSuccess, Is.True);
        Assert.That(minTanResult.Value.TotalHarvestedQuantity, Is.EqualTo(0.1000m));

        // Maximum valid quantity: KG (99999999999999.9999m)
        var maxKgResult = HarvestRecord.Create(
            season.Id,
            zone.Id,
            _unitId,
            "KG",
            _harvestDate,
            enteredQuantity: 99_999_999_999_999.9999m,
            cropSeason: season,
            estimatedDiscardedQuantity: null,
            gradeBreakdowns: [(grade, 99_999_999_999_999.9999m)]);

        Assert.That(maxKgResult.IsSuccess, Is.True);
        Assert.That(maxKgResult.Value.TotalHarvestedQuantity, Is.EqualTo(99_999_999_999_999.9999m));

        // Maximum valid quantity: TA (999999999999.9999m TA = 99999999999999.9900m KG)
        var maxTaResult = HarvestRecord.Create(
            season.Id,
            zone.Id,
            _unitId,
            "TA",
            _harvestDate,
            enteredQuantity: 999_999_999_999.9999m,
            cropSeason: season,
            estimatedDiscardedQuantity: null,
            gradeBreakdowns: [(grade, 99_999_999_999_999.9900m)]);

        Assert.That(maxTaResult.IsSuccess, Is.True);
        Assert.That(maxTaResult.Value.TotalHarvestedQuantity, Is.EqualTo(99_999_999_999_999.9900m));

        // Maximum valid quantity: TAN (99999999999.9999m TAN = 99999999999999.9000m KG)
        var maxTanResult = HarvestRecord.Create(
            season.Id,
            zone.Id,
            _unitId,
            "TAN",
            _harvestDate,
            enteredQuantity: 99_999_999_999.9999m,
            cropSeason: season,
            estimatedDiscardedQuantity: null,
            gradeBreakdowns: [(grade, 99_999_999_999_999.9000m)]);

        Assert.That(maxTanResult.IsSuccess, Is.True);
        Assert.That(maxTanResult.Value.TotalHarvestedQuantity, Is.EqualTo(99_999_999_999_999.9000m));
    }

    [Test]
    public void Create_NumericGuards_ShouldFailClosed()
    {
        var (orchardId, varietyId, zone, season) = CreateValidCropSeasonContext();
        var grade = HarvestGrade.Create(orchardId, varietyId, "Grade A", 1).Value;

        // 1. EnteredQuantity = decimal.MaxValue
        var failDecimalMax = HarvestRecord.Create(
            season.Id, zone.Id, _unitId, "KG", _harvestDate, decimal.MaxValue, season);
        Assert.That(failDecimalMax.IsFailure, Is.True);
        Assert.That(failDecimalMax.Error.Code, Is.EqualTo(HarvestRecordErrors.EnteredQuantityExceedsAllowedRangeCode));

        // 2. EnteredQuantity exceeds allowed range for KG
        var failRangeKg = HarvestRecord.Create(
            season.Id, zone.Id, _unitId, "KG", _harvestDate, 100_000_000_000_000m, season);
        Assert.That(failRangeKg.IsFailure, Is.True);
        Assert.That(failRangeKg.Error.Code, Is.EqualTo(HarvestRecordErrors.EnteredQuantityExceedsAllowedRangeCode));

        // 3. EnteredQuantity overflow on TAN conversion
        var failOverflowTan = HarvestRecord.Create(
            season.Id, zone.Id, _unitId, "TAN", _harvestDate, 100_000_000_000m, season);
        Assert.That(failOverflowTan.IsFailure, Is.True);
        Assert.That(failOverflowTan.Error.Code, Is.EqualTo(HarvestRecordErrors.NormalizedQuantityOverflowCode));

        // 4. EnteredQuantity scale > 4
        var failScale = HarvestRecord.Create(
            season.Id, zone.Id, _unitId, "KG", _harvestDate, 10.12345m, season);
        Assert.That(failScale.IsFailure, Is.True);
        Assert.That(failScale.Error.Code, Is.EqualTo(HarvestRecordErrors.EnteredQuantityScaleExceededCode));

        // 5. EnteredQuantity <= 0
        var failNonPos = HarvestRecord.Create(
            season.Id, zone.Id, _unitId, "KG", _harvestDate, -5m, season);
        Assert.That(failNonPos.IsFailure, Is.True);
        Assert.That(failNonPos.Error.Code, Is.EqualTo(HarvestRecordErrors.EnteredQuantityMustBePositiveCode));

        // 6. DiscardedQuantity negative
        var failDiscNeg = HarvestRecord.Create(
            season.Id, zone.Id, _unitId, "KG", _harvestDate, 100m, season, estimatedDiscardedQuantity: -1m);
        Assert.That(failDiscNeg.IsFailure, Is.True);
        Assert.That(failDiscNeg.Error.Code, Is.EqualTo(HarvestRecordErrors.DiscardedQuantityMustBeNonNegativeCode));

        // 7. DiscardedQuantity scale > 4
        var failDiscScale = HarvestRecord.Create(
            season.Id, zone.Id, _unitId, "KG", _harvestDate, 100m, season, estimatedDiscardedQuantity: 5.12345m);
        Assert.That(failDiscScale.IsFailure, Is.True);
        Assert.That(failDiscScale.Error.Code, Is.EqualTo(HarvestRecordErrors.DiscardedQuantityScaleExceededCode));

        // 8. DiscardedQuantity exceeds allowed range
        var failDiscRange = HarvestRecord.Create(
            season.Id, zone.Id, _unitId, "KG", _harvestDate, 100m, season, estimatedDiscardedQuantity: 100_000_000_000_000m);
        Assert.That(failDiscRange.IsFailure, Is.True);
        Assert.That(failDiscRange.Error.Code, Is.EqualTo(HarvestRecordErrors.DiscardedQuantityExceedsAllowedRangeCode));

        // 9. Grade quantity <= 0
        var failGradeZero = HarvestRecord.Create(
            season.Id, zone.Id, _unitId, "KG", _harvestDate, 100m, season, gradeBreakdowns: [(grade, 0m)]);
        Assert.That(failGradeZero.IsFailure, Is.True);
        Assert.That(failGradeZero.Error.Code, Is.EqualTo(HarvestRecordErrors.GradeQuantityMustBePositiveCode));

        // 10. Grade quantity scale > 4
        var failGradeScale = HarvestRecord.Create(
            season.Id, zone.Id, _unitId, "KG", _harvestDate, 100m, season, gradeBreakdowns: [(grade, 50.12345m)]);
        Assert.That(failGradeScale.IsFailure, Is.True);
        Assert.That(failGradeScale.Error.Code, Is.EqualTo(HarvestRecordErrors.GradeQuantityScaleExceededCode));

        // 11. Grade quantity exceeds allowed range
        var failGradeRange = HarvestRecord.Create(
            season.Id, zone.Id, _unitId, "KG", _harvestDate, 100m, season, gradeBreakdowns: [(grade, 100_000_000_000_000m)]);
        Assert.That(failGradeRange.IsFailure, Is.True);
        Assert.That(failGradeRange.Error.Code, Is.EqualTo(HarvestRecordErrors.GradeQuantityExceedsAllowedRangeCode));

        // 12. Grade sum exceeds total harvested
        var failGradeExceed = HarvestRecord.Create(
            season.Id, zone.Id, _unitId, "KG", _harvestDate, 100m, season, gradeBreakdowns: [(grade, 110m)]);
        Assert.That(failGradeExceed.IsFailure, Is.True);
        Assert.That(failGradeExceed.Error.Code, Is.EqualTo(HarvestRecordErrors.ExceedsTotalHarvestedCode));
    }

    [Test]
    public void Correct_NumericGuards_ShouldFailClosedAndPreserveState()
    {
        var (orchardId, varietyId, zone, season) = CreateValidCropSeasonContext();
        var grade = HarvestGrade.Create(orchardId, varietyId, "Grade 1", 1).Value;

        var record = HarvestRecord.Create(
            season.Id,
            zone.Id,
            _unitId,
            "KG",
            _harvestDate,
            enteredQuantity: 100m,
            cropSeason: season,
            estimatedDiscardedQuantity: 10m,
            gradeBreakdowns: [(grade, 80m)]).Value;

        void AssertRecordStatePreserved()
        {
            Assert.Multiple(() =>
            {
                Assert.That(record.EnteredQuantity, Is.EqualTo(100m));
                Assert.That(record.TotalHarvestedQuantity, Is.EqualTo(100.0000m));
                Assert.That(record.EstimatedDiscardedQuantity, Is.EqualTo(10m));
                Assert.That(record.GradeQuantities, Has.Count.EqualTo(1));
                Assert.That(record.GradeQuantities.First().Quantity, Is.EqualTo(80m));
                Assert.That(record.CorrectionReason, Is.Null);
            });
        }

        // 1. EnteredQuantity decimal.MaxValue
        var failMax = record.Correct(_unitId, "KG", decimal.MaxValue, 10m, [(grade, 80m)], "Reason", season);
        Assert.That(failMax.IsFailure, Is.True);
        Assert.That(failMax.Error.Code, Is.EqualTo(HarvestRecordErrors.EnteredQuantityExceedsAllowedRangeCode));
        AssertRecordStatePreserved();

        // 2. EnteredQuantity exceeds range
        var failRange = record.Correct(_unitId, "KG", 100_000_000_000_000m, 10m, [(grade, 80m)], "Reason", season);
        Assert.That(failRange.IsFailure, Is.True);
        Assert.That(failRange.Error.Code, Is.EqualTo(HarvestRecordErrors.EnteredQuantityExceedsAllowedRangeCode));
        AssertRecordStatePreserved();

        // 3. EnteredQuantity overflow on TAN
        var failTanOverflow = record.Correct(_unitId, "TAN", 100_000_000_000m, 10m, [(grade, 80m)], "Reason", season);
        Assert.That(failTanOverflow.IsFailure, Is.True);
        Assert.That(failTanOverflow.Error.Code, Is.EqualTo(HarvestRecordErrors.NormalizedQuantityOverflowCode));
        AssertRecordStatePreserved();

        // 4. EnteredQuantity scale > 4
        var failScale = record.Correct(_unitId, "KG", 100.12345m, 10m, [(grade, 80m)], "Reason", season);
        Assert.That(failScale.IsFailure, Is.True);
        Assert.That(failScale.Error.Code, Is.EqualTo(HarvestRecordErrors.EnteredQuantityScaleExceededCode));
        AssertRecordStatePreserved();

        // 5. EnteredQuantity <= 0
        var failNonPos = record.Correct(_unitId, "KG", -5m, 10m, [(grade, 80m)], "Reason", season);
        Assert.That(failNonPos.IsFailure, Is.True);
        Assert.That(failNonPos.Error.Code, Is.EqualTo(HarvestRecordErrors.EnteredQuantityMustBePositiveCode));
        AssertRecordStatePreserved();

        // 6. DiscardedQuantity negative
        var failDiscNeg = record.Correct(_unitId, "KG", 100m, -1m, [(grade, 80m)], "Reason", season);
        Assert.That(failDiscNeg.IsFailure, Is.True);
        Assert.That(failDiscNeg.Error.Code, Is.EqualTo(HarvestRecordErrors.DiscardedQuantityMustBeNonNegativeCode));
        AssertRecordStatePreserved();

        // 7. DiscardedQuantity scale > 4
        var failDiscScale = record.Correct(_unitId, "KG", 100m, 10.12345m, [(grade, 80m)], "Reason", season);
        Assert.That(failDiscScale.IsFailure, Is.True);
        Assert.That(failDiscScale.Error.Code, Is.EqualTo(HarvestRecordErrors.DiscardedQuantityScaleExceededCode));
        AssertRecordStatePreserved();

        // 8. DiscardedQuantity exceeds range
        var failDiscRange = record.Correct(_unitId, "KG", 100m, 100_000_000_000_000m, [(grade, 80m)], "Reason", season);
        Assert.That(failDiscRange.IsFailure, Is.True);
        Assert.That(failDiscRange.Error.Code, Is.EqualTo(HarvestRecordErrors.DiscardedQuantityExceedsAllowedRangeCode));
        AssertRecordStatePreserved();

        // 9. Grade quantity <= 0
        var failGradeZero = record.Correct(_unitId, "KG", 100m, 10m, [(grade, 0m)], "Reason", season);
        Assert.That(failGradeZero.IsFailure, Is.True);
        Assert.That(failGradeZero.Error.Code, Is.EqualTo(HarvestRecordErrors.GradeQuantityMustBePositiveCode));
        AssertRecordStatePreserved();

        // 10. Grade quantity scale > 4
        var failGradeScale = record.Correct(_unitId, "KG", 100m, 10m, [(grade, 80.12345m)], "Reason", season);
        Assert.That(failGradeScale.IsFailure, Is.True);
        Assert.That(failGradeScale.Error.Code, Is.EqualTo(HarvestRecordErrors.GradeQuantityScaleExceededCode));
        AssertRecordStatePreserved();

        // 11. Grade quantity exceeds range
        var failGradeRange = record.Correct(_unitId, "KG", 100m, 10m, [(grade, 100_000_000_000_000m)], "Reason", season);
        Assert.That(failGradeRange.IsFailure, Is.True);
        Assert.That(failGradeRange.Error.Code, Is.EqualTo(HarvestRecordErrors.GradeQuantityExceedsAllowedRangeCode));
        AssertRecordStatePreserved();

        // 12. Total grades + discarded exceeds total harvested
        var failTotalExceed = record.Correct(_unitId, "KG", 100m, 10m, [(grade, 95m)], "Reason", season);
        Assert.That(failTotalExceed.IsFailure, Is.True);
        Assert.That(failTotalExceed.Error.Code, Is.EqualTo(HarvestRecordErrors.ExceedsTotalHarvestedCode));
        AssertRecordStatePreserved();
    }

    [Test]
    public void Correct_SequentialCorrections_ShouldKeepSnapshotsIndependent()
    {
        var (orchardId, varietyId, zone, season) = CreateValidCropSeasonContext();
        var grade1 = HarvestGrade.Create(orchardId, varietyId, "Grade 1", 1).Value;

        var record = HarvestRecord.Create(
            season.Id,
            zone.Id,
            _unitId,
            "KG",
            _harvestDate,
            enteredQuantity: 100m,
            cropSeason: season,
            estimatedDiscardedQuantity: null,
            gradeBreakdowns: [(grade1, 80m)]).Value;

        // First correction: 100 -> 110 (grade 80 -> 90)
        var result1 = record.Correct(
            _unitId,
            "KG",
            110m,
            null,
            [(grade1, 90m)],
            "Lần chỉnh 1",
            season);
        Assert.That(result1.IsSuccess, Is.True);
        var snapshot1 = result1.Value;

        // Second correction: 110 -> 125 (grade 90 -> 100)
        var result2 = record.Correct(
            _unitId,
            "KG",
            125m,
            null,
            [(grade1, 100m)],
            "Lần chỉnh 2",
            season);
        Assert.That(result2.IsSuccess, Is.True);
        var snapshot2 = result2.Value;

        // Verify that snapshot1 remains independent and was not mutated by correction 2
        Assert.Multiple(() =>
        {
            Assert.That(snapshot1.CorrectionReason, Is.EqualTo("Lần chỉnh 1"));
            Assert.That(snapshot1.OldScalars.EnteredQuantity, Is.EqualTo(100m));
            Assert.That(snapshot1.NewScalars.EnteredQuantity, Is.EqualTo(110m));
            Assert.That(snapshot1.ModifiedGrades, Has.Count.EqualTo(1));
            Assert.That(snapshot1.ModifiedGrades[0].HarvestGradeId, Is.EqualTo(grade1.Id));
            Assert.That(snapshot1.ModifiedGrades[0].OldQuantity, Is.EqualTo(80m));
            Assert.That(snapshot1.ModifiedGrades[0].NewQuantity, Is.EqualTo(90m));

            Assert.That(snapshot2.CorrectionReason, Is.EqualTo("Lần chỉnh 2"));
            Assert.That(snapshot2.OldScalars.EnteredQuantity, Is.EqualTo(110m));
            Assert.That(snapshot2.NewScalars.EnteredQuantity, Is.EqualTo(125m));
            Assert.That(snapshot2.ModifiedGrades, Has.Count.EqualTo(1));
            Assert.That(snapshot2.ModifiedGrades[0].HarvestGradeId, Is.EqualTo(grade1.Id));
            Assert.That(snapshot2.ModifiedGrades[0].OldQuantity, Is.EqualTo(90m));
            Assert.That(snapshot2.ModifiedGrades[0].NewQuantity, Is.EqualTo(100m));

            Assert.That(record.EnteredQuantity, Is.EqualTo(125m));
            Assert.That(record.TotalHarvestedQuantity, Is.EqualTo(125.0000m));
            Assert.That(record.GradeQuantities.First().Quantity, Is.EqualTo(100m));
        });
    }

    [Test]
    public void Correct_FailClosedContextAndStatePreservation()
    {
        var (orchardId, varietyId, zone, season) = CreateValidCropSeasonContext();
        var grade = HarvestGrade.Create(orchardId, varietyId, "Grade 1", 1).Value;

        var record = HarvestRecord.Create(
            season.Id,
            zone.Id,
            _unitId,
            "KG",
            _harvestDate,
            enteredQuantity: 100m,
            cropSeason: season,
            estimatedDiscardedQuantity: 10m,
            gradeBreakdowns: [(grade, 80m)]).Value;

        // 1. Fail: Empty correction reason
        var failReason = record.Correct(_unitId, "KG", 120m, 10m, [(grade, 80m)], "", season);
        Assert.That(failReason.IsFailure, Is.True);

        // 2. Fail: MeasurementUnitId empty
        var failUnit = record.Correct(Guid.Empty, "KG", 120m, 10m, [(grade, 80m)], "Reason", season);
        Assert.That(failUnit.IsFailure, Is.True);

        // 3. Fail: CropSeason mismatch
        var (_, _, _, otherSeason) = CreateValidCropSeasonContext();
        var failSeason = record.Correct(_unitId, "KG", 120m, 10m, [(grade, 80m)], "Reason", otherSeason);
        Assert.That(failSeason.IsFailure, Is.True);

        // Assert all record state is strictly preserved
        Assert.Multiple(() =>
        {
            Assert.That(record.EnteredQuantity, Is.EqualTo(100m));
            Assert.That(record.TotalHarvestedQuantity, Is.EqualTo(100.0000m));
            Assert.That(record.EstimatedDiscardedQuantity, Is.EqualTo(10m));
            Assert.That(record.GradeQuantities, Has.Count.EqualTo(1));
            Assert.That(record.GradeQuantities.First().Quantity, Is.EqualTo(80m));
        });
    }

    [Test]
    public void Correct_ClosedSeason_WithReason_ShouldSucceed()
    {
        var (orchardId, varietyId, zone, season) = CreateValidCropSeasonContext();
        var grade = HarvestGrade.Create(orchardId, varietyId, "Grade 1", 1).Value;

        var record = HarvestRecord.Create(
            season.Id,
            zone.Id,
            _unitId,
            "KG",
            _harvestDate,
            enteredQuantity: 100m,
            cropSeason: season,
            estimatedDiscardedQuantity: null,
            gradeBreakdowns: [(grade, 80m)]).Value;

        // Close season and assert prerequisite
        var closeResult = season.CloseSeason(_harvestDate, allTasksFinishedOrCancelled: true);
        Assert.That(closeResult.IsSuccess, Is.True, "Season close prerequisite must succeed.");
        Assert.That(season.Status, Is.EqualTo(CropSeasonStatus.Closed), "Season status must be Closed.");

        // Correct on closed season with reason must succeed
        var result = record.Correct(
            _unitId,
            "KG",
            120m,
            null,
            [(grade, 95m)],
            "Điều chỉnh sau khi đóng mùa vụ",
            season);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(record.TotalHarvestedQuantity, Is.EqualTo(120.0000m));
    }
}
