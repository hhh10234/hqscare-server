using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

[TestFixture]
public class SeasonProductionSummaryEntityTests
{
    private static readonly Guid _seasonId = Guid.NewGuid();
    private static readonly Guid _userId = Guid.NewGuid();
    private static readonly DateOnly _pubDate = new(2026, 10, 24);
    private static readonly DateTimeOffset _pubTime = DateTimeOffset.UtcNow;

    [Test]
    public void Create_ValidParameters_ShouldFreezeSummary()
    {
        var result = SeasonProductionSummary.Create(
            _seasonId,
            totalYield: 15_000.5000m,
            _pubDate,
            _pubTime,
            _userId,
            hasHarvestRecords: true);

        Assert.That(result.IsSuccess, Is.True);
        var summary = result.Value;

        Assert.Multiple(() =>
        {
            Assert.That(summary.TotalYield, Is.EqualTo(15_000.5000m));
            Assert.That(summary.IsPublished, Is.True);
        });
    }

    [Test]
    public void Create_NoHarvestRecords_ShouldReturnNoHarvestRecords()
    {
        var result = SeasonProductionSummary.Create(
            _seasonId,
            totalYield: 5000m,
            _pubDate,
            _pubTime,
            _userId,
            hasHarvestRecords: false);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(SeasonProductionSummaryErrors.NoHarvestRecordsCode));
    }

    [Test]
    public void Create_EmptyCropSeasonId_ShouldReturnError()
    {
        var result = SeasonProductionSummary.Create(
            Guid.Empty,
            totalYield: 5000m,
            _pubDate,
            _pubTime,
            _userId,
            hasHarvestRecords: true);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(SeasonProductionSummaryErrors.CropSeasonIdRequiredCode));
    }

    [Test]
    public void Create_EmptyUserId_ShouldReturnError()
    {
        var result = SeasonProductionSummary.Create(
            _seasonId,
            totalYield: 5000m,
            _pubDate,
            _pubTime,
            Guid.Empty,
            hasHarvestRecords: true);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(SeasonProductionSummaryErrors.PublishedByUserIdRequiredCode));
    }

    [TestCase(0)]
    [TestCase(-100)]
    public void Create_NonPositiveYield_ShouldReturnError(decimal yield)
    {
        var result = SeasonProductionSummary.Create(
            _seasonId,
            totalYield: yield,
            _pubDate,
            _pubTime,
            _userId,
            hasHarvestRecords: true);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(SeasonProductionSummaryErrors.TotalYieldMustBePositiveCode));
    }

    [Test]
    public void Create_YieldScaleExceeded_ShouldReturnError()
    {
        var result = SeasonProductionSummary.Create(
            _seasonId,
            totalYield: 100.12345m,
            _pubDate,
            _pubTime,
            _userId,
            hasHarvestRecords: true);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(SeasonProductionSummaryErrors.TotalYieldScaleExceededCode));
    }
}
