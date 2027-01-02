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
    public void Create_ValidParameters_ShouldComputeTotalHarvested()
    {
        var (orchardId, varietyId, zone, season) = CreateValidCropSeasonContext();

        var result = HarvestRecord.Create(
            season.Id,
            zone.Id,
            _unitId,
            "KG",
            _harvestDate,
            enteredQuantity: 500m,
            cropSeason: season,
            estimatedDiscardedQuantity: 20m);

        Assert.That(result.IsSuccess, Is.True);
        var record = result.Value;

        Assert.Multiple(() =>
        {
            Assert.That(record.EnteredQuantity, Is.EqualTo(500m));
            Assert.That(record.TotalHarvestedQuantity, Is.EqualTo(500m));
            Assert.That(record.EstimatedDiscardedQuantity, Is.EqualTo(20m));
        });
    }

    [Test]
    public void Create_ExceedsTotalHarvested_ShouldReturnError()
    {
        var (orchardId, varietyId, zone, season) = CreateValidCropSeasonContext();

        var result = HarvestRecord.Create(
            season.Id,
            zone.Id,
            _unitId,
            "KG",
            _harvestDate,
            enteredQuantity: 100m,
            cropSeason: season,
            estimatedDiscardedQuantity: 100.0001m);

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
        var record = HarvestRecord.Create(
            season.Id,
            zone.Id,
            _unitId,
            "KG",
            _harvestDate,
            enteredQuantity: 100m,
            cropSeason: season).Value;

        var result = record.Correct(
            _unitId,
            "KG",
            enteredQuantity: 120m,
            estimatedDiscardedQuantity: 10m,
            correctionReason: "  ",
            cropSeason: season);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(HarvestRecordErrors.CorrectionReasonRequiredCode));
        Assert.That(record.EnteredQuantity, Is.EqualTo(100m), "Entity state must remain unmutated on validation failure.");
    }

    [Test]
    public void Correct_ValidCorrection_ShouldEmitComprehensiveSnapshot_AndPreserveStateOnFailure()
    {
        var (orchardId, varietyId, zone, season) = CreateValidCropSeasonContext();

        var record = HarvestRecord.Create(
            season.Id,
            zone.Id,
            _unitId,
            "KG",
            _harvestDate,
            enteredQuantity: 100m,
            cropSeason: season,
            estimatedDiscardedQuantity: 10m).Value;

        var correctResult = record.Correct(
            _unitId,
            "KG",
            enteredQuantity: 110m,
            estimatedDiscardedQuantity: 5m,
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
            Assert.That(snapshot.OldScalars.EstimatedDiscardedQuantity, Is.EqualTo(10m));
            Assert.That(snapshot.NewScalars.EstimatedDiscardedQuantity, Is.EqualTo(5m));
        });

        // Now attempt an invalid correction: should fail and preserve state
        var invalidResult = record.Correct(
            _unitId,
            "KG",
            enteredQuantity: 110m,
            estimatedDiscardedQuantity: 111m, // exceeds total
            correctionReason: "Over budget",
            cropSeason: season);

        Assert.That(invalidResult.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(record.EnteredQuantity, Is.EqualTo(110m));
            Assert.That(record.EstimatedDiscardedQuantity, Is.EqualTo(5m));
        });
    }

    [Test]
    public void Create_BoundaryValidQuantities_ShouldSucceed()
    {
        var (orchardId, varietyId, zone, season) = CreateValidCropSeasonContext();

        // Minimum valid quantity: 0.0001 KG
        var minResult = HarvestRecord.Create(
            season.Id,
            zone.Id,
            _unitId,
            "KG",
            _harvestDate,
            enteredQuantity: 0.0001m,
            cropSeason: season,
            estimatedDiscardedQuantity: null);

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
            estimatedDiscardedQuantity: null);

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
            estimatedDiscardedQuantity: null);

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
            estimatedDiscardedQuantity: null);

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
            estimatedDiscardedQuantity: null);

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
            estimatedDiscardedQuantity: null);

        Assert.That(maxTanResult.IsSuccess, Is.True);
        Assert.That(maxTanResult.Value.TotalHarvestedQuantity, Is.EqualTo(99_999_999_999_999.9000m));
    }

    [Test]
    public void Create_NumericGuards_ShouldFailClosed()
    {
        var (orchardId, varietyId, zone, season) = CreateValidCropSeasonContext();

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

        // 9. DiscardedQuantity exceeds total harvested, compared in KG
        var failDiscExceed = HarvestRecord.Create(
            season.Id, zone.Id, _unitId, "TA", _harvestDate, 1m, season, estimatedDiscardedQuantity: 100.0001m);
        Assert.That(failDiscExceed.IsFailure, Is.True);
        Assert.That(failDiscExceed.Error.Code, Is.EqualTo(HarvestRecordErrors.ExceedsTotalHarvestedCode));
        var allDiscarded = HarvestRecord.Create(
            season.Id, zone.Id, _unitId, "TA", _harvestDate, 1m, season, estimatedDiscardedQuantity: 100m);
        Assert.That(allDiscarded.IsSuccess, Is.True);
    }

    [Test]
    public void Correct_NumericGuards_ShouldFailClosedAndPreserveState()
    {
        var (orchardId, varietyId, zone, season) = CreateValidCropSeasonContext();

        var record = HarvestRecord.Create(
            season.Id,
            zone.Id,
            _unitId,
            "KG",
            _harvestDate,
            enteredQuantity: 100m,
            cropSeason: season,
            estimatedDiscardedQuantity: 10m).Value;

        void AssertRecordStatePreserved()
        {
            Assert.Multiple(() =>
            {
                Assert.That(record.EnteredQuantity, Is.EqualTo(100m));
                Assert.That(record.TotalHarvestedQuantity, Is.EqualTo(100.0000m));
                Assert.That(record.EstimatedDiscardedQuantity, Is.EqualTo(10m));
                Assert.That(record.CorrectionReason, Is.Null);
            });
        }

        // 1. EnteredQuantity decimal.MaxValue
        var failMax = record.Correct(_unitId, "KG", decimal.MaxValue, 10m, "Reason", season);
        Assert.That(failMax.IsFailure, Is.True);
        Assert.That(failMax.Error.Code, Is.EqualTo(HarvestRecordErrors.EnteredQuantityExceedsAllowedRangeCode));
        AssertRecordStatePreserved();

        // 2. EnteredQuantity exceeds range
        var failRange = record.Correct(_unitId, "KG", 100_000_000_000_000m, 10m, "Reason", season);
        Assert.That(failRange.IsFailure, Is.True);
        Assert.That(failRange.Error.Code, Is.EqualTo(HarvestRecordErrors.EnteredQuantityExceedsAllowedRangeCode));
        AssertRecordStatePreserved();

        // 3. EnteredQuantity overflow on TAN
        var failTanOverflow = record.Correct(_unitId, "TAN", 100_000_000_000m, 10m, "Reason", season);
        Assert.That(failTanOverflow.IsFailure, Is.True);
        Assert.That(failTanOverflow.Error.Code, Is.EqualTo(HarvestRecordErrors.NormalizedQuantityOverflowCode));
        AssertRecordStatePreserved();

        // 4. EnteredQuantity scale > 4
        var failScale = record.Correct(_unitId, "KG", 100.12345m, 10m, "Reason", season);
        Assert.That(failScale.IsFailure, Is.True);
        Assert.That(failScale.Error.Code, Is.EqualTo(HarvestRecordErrors.EnteredQuantityScaleExceededCode));
        AssertRecordStatePreserved();

        // 5. EnteredQuantity <= 0
        var failNonPos = record.Correct(_unitId, "KG", -5m, 10m, "Reason", season);
        Assert.That(failNonPos.IsFailure, Is.True);
        Assert.That(failNonPos.Error.Code, Is.EqualTo(HarvestRecordErrors.EnteredQuantityMustBePositiveCode));
        AssertRecordStatePreserved();

        // 6. DiscardedQuantity negative
        var failDiscNeg = record.Correct(_unitId, "KG", 100m, -1m, "Reason", season);
        Assert.That(failDiscNeg.IsFailure, Is.True);
        Assert.That(failDiscNeg.Error.Code, Is.EqualTo(HarvestRecordErrors.DiscardedQuantityMustBeNonNegativeCode));
        AssertRecordStatePreserved();

        // 7. DiscardedQuantity scale > 4
        var failDiscScale = record.Correct(_unitId, "KG", 100m, 10.12345m, "Reason", season);
        Assert.That(failDiscScale.IsFailure, Is.True);
        Assert.That(failDiscScale.Error.Code, Is.EqualTo(HarvestRecordErrors.DiscardedQuantityScaleExceededCode));
        AssertRecordStatePreserved();

        // 8. DiscardedQuantity exceeds range
        var failDiscRange = record.Correct(_unitId, "KG", 100m, 100_000_000_000_000m, "Reason", season);
        Assert.That(failDiscRange.IsFailure, Is.True);
        Assert.That(failDiscRange.Error.Code, Is.EqualTo(HarvestRecordErrors.DiscardedQuantityExceedsAllowedRangeCode));
        AssertRecordStatePreserved();

        // 9. DiscardedQuantity exceeds total harvested
        var failTotalExceed = record.Correct(_unitId, "KG", 100m, 100.0001m, "Reason", season);
        Assert.That(failTotalExceed.IsFailure, Is.True);
        Assert.That(failTotalExceed.Error.Code, Is.EqualTo(HarvestRecordErrors.ExceedsTotalHarvestedCode));
        AssertRecordStatePreserved();
    }

    [Test]
    public void Correct_SequentialCorrections_ShouldKeepSnapshotsIndependent()
    {
        var (orchardId, varietyId, zone, season) = CreateValidCropSeasonContext();

        var record = HarvestRecord.Create(
            season.Id,
            zone.Id,
            _unitId,
            "KG",
            _harvestDate,
            enteredQuantity: 100m,
            cropSeason: season,
            estimatedDiscardedQuantity: null).Value;

        // First correction: 100 -> 110
        var result1 = record.Correct(
            _unitId,
            "KG",
            110m,
            null,
            "Lần chỉnh 1",
            season);
        Assert.That(result1.IsSuccess, Is.True);
        var snapshot1 = result1.Value;

        // Second correction: 110 -> 125
        var result2 = record.Correct(
            _unitId,
            "KG",
            125m,
            null,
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

            Assert.That(snapshot2.CorrectionReason, Is.EqualTo("Lần chỉnh 2"));
            Assert.That(snapshot2.OldScalars.EnteredQuantity, Is.EqualTo(110m));
            Assert.That(snapshot2.NewScalars.EnteredQuantity, Is.EqualTo(125m));

            Assert.That(record.EnteredQuantity, Is.EqualTo(125m));
            Assert.That(record.TotalHarvestedQuantity, Is.EqualTo(125.0000m));
        });
    }

    [Test]
    public void Correct_FailClosedContextAndStatePreservation()
    {
        var (orchardId, varietyId, zone, season) = CreateValidCropSeasonContext();

        var record = HarvestRecord.Create(
            season.Id,
            zone.Id,
            _unitId,
            "KG",
            _harvestDate,
            enteredQuantity: 100m,
            cropSeason: season,
            estimatedDiscardedQuantity: 10m).Value;

        // 1. Fail: Empty correction reason
        var failReason = record.Correct(_unitId, "KG", 120m, 10m, "", season);
        Assert.That(failReason.IsFailure, Is.True);

        // 2. Fail: MeasurementUnitId empty
        var failUnit = record.Correct(Guid.Empty, "KG", 120m, 10m, "Reason", season);
        Assert.That(failUnit.IsFailure, Is.True);

        // 3. Fail: CropSeason mismatch
        var (_, _, _, otherSeason) = CreateValidCropSeasonContext();
        var failSeason = record.Correct(_unitId, "KG", 120m, 10m, "Reason", otherSeason);
        Assert.That(failSeason.IsFailure, Is.True);

        // Assert all record state is strictly preserved
        Assert.Multiple(() =>
        {
            Assert.That(record.EnteredQuantity, Is.EqualTo(100m));
            Assert.That(record.TotalHarvestedQuantity, Is.EqualTo(100.0000m));
            Assert.That(record.EstimatedDiscardedQuantity, Is.EqualTo(10m));
        });
    }

    [Test]
    public void Correct_ClosedSeason_WithReason_ShouldSucceed()
    {
        var (orchardId, varietyId, zone, season) = CreateValidCropSeasonContext();

        var record = HarvestRecord.Create(
            season.Id,
            zone.Id,
            _unitId,
            "KG",
            _harvestDate,
            enteredQuantity: 100m,
            cropSeason: season,
            estimatedDiscardedQuantity: null).Value;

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
            "Điều chỉnh sau khi đóng mùa vụ",
            season);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(record.TotalHarvestedQuantity, Is.EqualTo(120.0000m));
    }
}
