using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

[TestFixture]
public class SeasonProductionSummaryEntityTests
{
    private static readonly Guid _seasonId = Guid.NewGuid();
    private static readonly Guid _userId = Guid.NewGuid();
    private static readonly Guid _gradeId = Guid.NewGuid();
    private static readonly DateOnly _pubDate = new(2026, 10, 24);
    private static readonly DateTimeOffset _pubTime = DateTimeOffset.UtcNow;

    [Test]
    public void Create_ValidParameters_ShouldFreezeSummaryAndChildGrades()
    {
        var result = SeasonProductionSummary.Create(
            _seasonId,
            totalYield: 15_000.5000m,
            _pubDate,
            _pubTime,
            _userId,
            summaryGrades: [(_gradeId, "Loai 1", 10_000m), (Guid.NewGuid(), "Loai 2", 5_000.5000m)],
            hasHarvestRecords: true);

        Assert.That(result.IsSuccess, Is.True);
        var summary = result.Value;

        Assert.Multiple(() =>
        {
            Assert.That(summary.TotalYield, Is.EqualTo(15_000.5000m));
            Assert.That(summary.IsPublished, Is.True);
            Assert.That(summary.SummaryGrades, Has.Count.EqualTo(2));
            Assert.That(summary.SummaryGrades.First().GradeName, Is.EqualTo("Loai 1"));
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
            summaryGrades: [],
            hasHarvestRecords: false);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(SeasonProductionSummaryErrors.NoHarvestRecordsCode));
    }
}
