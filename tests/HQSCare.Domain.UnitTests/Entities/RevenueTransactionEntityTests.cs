using System.Globalization;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

[TestFixture]
public class RevenueTransactionEntityTests
{
    private static readonly GeometryFactory _geometryFactory = new(new PrecisionModel(), 4326);
    private static readonly Guid _orchardId = Guid.NewGuid();
    private static readonly Guid _varietyId = Guid.NewGuid();
    private static readonly DateOnly _transactionDate = new(2026, 10, 22);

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
        var zone = Zone.Create(orchardId, "Z01", "Khu 1", CreatePolygon());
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
    public void Create_ValidParameters_ShouldSucceed()
    {
        var (_, _, zone, season) = CreateValidCropSeasonContext();

        var result = RevenueTransaction.Create(
            season.Id,
            zone.Id,
            RevenueSource.CooperativeContract,
            amount: 50_000_000.00m,
            transactionDate: _transactionDate,
            cropSeason: season,
            quantity: 2500m,
            unitPrice: 20_000m,
            reference: "HD-HTX-001");

        Assert.That(result.IsSuccess, Is.True);
        var tx = result.Value;

        Assert.Multiple(() =>
        {
            Assert.That(tx.Amount, Is.EqualTo(50_000_000.00m));
            Assert.That(tx.Source, Is.EqualTo(RevenueSource.CooperativeContract));
            Assert.That(tx.Reference, Is.EqualTo("HD-HTX-001"));
        });
    }

    [TestCase(0)]
    [TestCase(-50000)]
    public void Create_NonPositiveAmount_ShouldReturnAmountMustBeGreaterThanZero(decimal amount)
    {
        var (_, _, zone, season) = CreateValidCropSeasonContext();

        var result = RevenueTransaction.Create(
            season.Id,
            zone.Id,
            RevenueSource.Retail,
            amount: amount,
            transactionDate: _transactionDate,
            cropSeason: season);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(RevenueTransactionErrors.AmountMustBeGreaterThanZeroCode));
    }

    [Test]
    public void Create_AmountScaleExceeded_ShouldReturnAmountScaleExceeded()
    {
        var (_, _, zone, season) = CreateValidCropSeasonContext();

        var result = RevenueTransaction.Create(
            season.Id,
            zone.Id,
            RevenueSource.Retail,
            amount: 1000.123m,
            transactionDate: _transactionDate,
            cropSeason: season);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(RevenueTransactionErrors.AmountScaleExceededCode));
    }

    [Test]
    public void Create_AmountExceedsAllowedRange_ShouldReturnAmountExceedsAllowedRange()
    {
        var (_, _, zone, season) = CreateValidCropSeasonContext();

        var result = RevenueTransaction.Create(
            season.Id,
            zone.Id,
            RevenueSource.Retail,
            amount: 10_000_000_000_000_000.00m, // 10 quadrillion > MaxAllowedAmount
            transactionDate: _transactionDate,
            cropSeason: season);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(RevenueTransactionErrors.AmountExceedsAllowedRangeCode));
    }

    [Test]
    public void Create_UnitPriceExceedsAllowedRange_ShouldReturnUnitPriceExceedsAllowedRange()
    {
        var (_, _, zone, season) = CreateValidCropSeasonContext();

        var result = RevenueTransaction.Create(
            season.Id,
            zone.Id,
            RevenueSource.Retail,
            amount: 1000m,
            transactionDate: _transactionDate,
            cropSeason: season,
            unitPrice: 10_000_000_000_000_000.00m);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(RevenueTransactionErrors.UnitPriceExceedsAllowedRangeCode));
    }

    [Test]
    public void Create_ValidIndependentFields_WhenQuantityTimesUnitPriceExceedsMoneyRange_ShouldSucceed()
    {
        var (_, _, zone, season) = CreateValidCropSeasonContext();

        var result = RevenueTransaction.Create(
            season.Id,
            zone.Id,
            RevenueSource.Retail,
            amount: 1000m,
            transactionDate: _transactionDate,
            cropSeason: season,
            quantity: 50_000_000m,
            unitPrice: 500_000_000_000m);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.Amount, Is.EqualTo(1000m));
        Assert.That(result.Value.Quantity, Is.EqualTo(50_000_000m));
        Assert.That(result.Value.UnitPrice, Is.EqualTo(500_000_000_000m));
    }

    [TestCase("0.01")]
    [TestCase("9999999999999999.99")]
    public void Create_ValidDecimal18_2_Boundaries_ShouldSucceed(string boundaryAmountStr)
    {
        var boundaryAmount = decimal.Parse(boundaryAmountStr, CultureInfo.InvariantCulture);
        var (_, _, zone, season) = CreateValidCropSeasonContext();

        var result = RevenueTransaction.Create(
            season.Id,
            zone.Id,
            RevenueSource.Retail,
            amount: boundaryAmount,
            transactionDate: _transactionDate,
            cropSeason: season,
            unitPrice: boundaryAmount);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.Amount, Is.EqualTo(boundaryAmount));
        Assert.That(result.Value.UnitPrice, Is.EqualTo(boundaryAmount));
    }

    [Test]
    public void Create_UndefinedRevenueSource_ShouldReturnInvalidRevenueSource()
    {
        var (_, _, zone, season) = CreateValidCropSeasonContext();

        var result = RevenueTransaction.Create(
            season.Id,
            zone.Id,
            (RevenueSource)999,
            amount: 1000m,
            transactionDate: _transactionDate,
            cropSeason: season);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(RevenueTransactionErrors.InvalidRevenueSourceCode));
    }

    [Test]
    public void Create_DefaultTransactionDate_ShouldReturnTransactionDateRequired()
    {
        var (_, _, zone, season) = CreateValidCropSeasonContext();

        var result = RevenueTransaction.Create(
            season.Id,
            zone.Id,
            RevenueSource.Retail,
            amount: 1000m,
            transactionDate: default,
            cropSeason: season);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(RevenueTransactionErrors.TransactionDateRequiredCode));
    }

    [Test]
    public void Create_FailClosed_NullCropSeason_ShouldReturnCropSeasonRequired()
    {
        var result = RevenueTransaction.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            RevenueSource.Retail,
            amount: 1000m,
            transactionDate: _transactionDate,
            cropSeason: null!);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(RevenueTransactionErrors.CropSeasonRequiredCode));
    }

    [Test]
    public void Create_FailClosed_CropSeasonIdMismatch_ShouldReturnCropSeasonIdMismatch()
    {
        var (_, _, zone, season) = CreateValidCropSeasonContext();

        var result = RevenueTransaction.Create(
            Guid.NewGuid(), // different ID
            zone.Id,
            RevenueSource.Retail,
            amount: 1000m,
            transactionDate: _transactionDate,
            cropSeason: season);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(RevenueTransactionErrors.CropSeasonIdMismatchCode));
    }

    [Test]
    public void Create_FailClosed_ZoneMismatch_ShouldReturnZoneMismatchCropSeason()
    {
        var (_, _, _, season) = CreateValidCropSeasonContext();

        var result = RevenueTransaction.Create(
            season.Id,
            Guid.NewGuid(), // different zone ID
            RevenueSource.Retail,
            amount: 1000m,
            transactionDate: _transactionDate,
            cropSeason: season);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(RevenueTransactionErrors.ZoneMismatchCropSeasonCode));
    }

    [Test]
    public void Create_ClosedSeason_ShouldSucceed()
    {
        var (_, _, zone, season) = CreateValidCropSeasonContext();
        var closeResult = season.CloseSeason(_transactionDate, allTasksFinishedOrCancelled: true);
        Assert.That(closeResult.IsSuccess, Is.True);

        var result = RevenueTransaction.Create(
            season.Id,
            zone.Id,
            RevenueSource.Retail,
            amount: 1000m,
            transactionDate: _transactionDate,
            cropSeason: season);

        Assert.That(result.IsSuccess, Is.True);
    }

    [Test]
    public void Create_FailClosed_HarvestGradeIdWithoutNavigation_ShouldReturnHarvestGradeRequired()
    {
        var (_, _, zone, season) = CreateValidCropSeasonContext();

        var result = RevenueTransaction.Create(
            season.Id,
            zone.Id,
            RevenueSource.Retail,
            amount: 1000m,
            transactionDate: _transactionDate,
            cropSeason: season,
            harvestGradeId: Guid.NewGuid(),
            harvestGrade: null);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(RevenueTransactionErrors.HarvestGradeRequiredCode));
    }

    [Test]
    public void Create_FailClosed_HarvestGradeIdMismatch_ShouldReturnHarvestGradeIdMismatch()
    {
        var (orchardId, varietyId, zone, season) = CreateValidCropSeasonContext();
        var grade = HarvestGrade.Create(orchardId, varietyId, "Grade A", 1).Value;

        var result = RevenueTransaction.Create(
            season.Id,
            zone.Id,
            RevenueSource.Retail,
            amount: 1000m,
            transactionDate: _transactionDate,
            cropSeason: season,
            harvestGradeId: Guid.NewGuid(), // mismatched
            harvestGrade: grade);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(RevenueTransactionErrors.HarvestGradeIdMismatchCode));
    }

    [Test]
    public void Create_FailClosed_RetiredHarvestGrade_ShouldReturnGradeRetiredOrNotFound()
    {
        var (orchardId, varietyId, zone, season) = CreateValidCropSeasonContext();
        var grade = HarvestGrade.Create(orchardId, varietyId, "Grade A", 1).Value;
        grade.Retire();

        var result = RevenueTransaction.Create(
            season.Id,
            zone.Id,
            RevenueSource.Retail,
            amount: 1000m,
            transactionDate: _transactionDate,
            cropSeason: season,
            harvestGradeId: grade.Id,
            harvestGrade: grade);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(RevenueTransactionErrors.GradeRetiredOrNotFoundCode));
    }
}
