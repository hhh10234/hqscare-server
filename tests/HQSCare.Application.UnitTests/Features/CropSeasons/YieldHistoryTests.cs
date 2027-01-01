using System.Globalization;
using HQSCare.Application.Features.CropSeasons.Common;
using HQSCare.Application.Features.CropSeasons.Contracts;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.CropSeasons;

// GBR-153: an estimate starts from up to three earlier seasons of the same zone and variety.
[TestFixture]
public sealed class YieldHistoryTests
{
    private static PreviousSeasonYieldResponse Season(decimal kg, DateOnly from, int days) => new(Guid.NewGuid(), "Season", kg, from, from.AddDays(days));

    [Test]
    public void Build_AveragesTheThreeLatestSeasons()
    {
        var day = new DateOnly(2026, 1, 10);
        var history = YieldHistory.Build(new DateOnly(2026, 6, 1),
            [Season(3_000m, day, 20), Season(4_000m, day.AddYears(-1), 20), Season(3_200m, day.AddYears(-2), 20), Season(90_000m, day.AddYears(-3), 20)]);
        Assert.Multiple(() =>
        {
            Assert.That(history.AverageKg, Is.EqualTo(3_400m));
            Assert.That(history.Seasons, Has.Count.EqualTo(3));
            Assert.That(history.MarginPercent, Is.EqualTo(25m));
        });
    }

    [TestCase("2026-06-01", "2027-01-10", "2027-01-30")]
    [TestCase("2025-12-20", "2026-01-10", "2026-01-30")]
    [TestCase("2027-08-01", "2028-01-10", "2028-01-30")]
    public void Build_MovesTheLastHarvestPeriodIntoThisSeason(string start, string from, string to)
    {
        var history = YieldHistory.Build(Day(start), [Season(3_000m, new DateOnly(2026, 1, 10), 20)]);
        Assert.That((history.SuggestedHarvestFrom, history.SuggestedHarvestTo), Is.EqualTo((Day(from), Day(to))));
    }

    [Test]
    public void Build_NoEarlierSeason_SuggestsNothing() =>
        Assert.That(YieldHistory.Build(new DateOnly(2026, 6, 1), []), Has.Property("AverageKg").Null.And.Property("SuggestedHarvestFrom").Null);

    private static DateOnly Day(string iso) => DateOnly.Parse(iso, CultureInfo.InvariantCulture);
}
