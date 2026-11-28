using System.Text.Json;
using HQSCare.Application.Features.Orchards.Queries.GetOrchardSpatialSummary;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Orchards;

[TestFixture]
public sealed class SpatialSummaryFruitTypeIdTests
{
    [TestCase(null)]
    [TestCase("MANGO")]
    public void UnboundedSummary_WithFruitTypeId_PreservesPlantFiltersOnly(string? legacyCode)
    {
        var fruitTypeId = Guid.NewGuid();
        var summary = OrchardSpatialSummaryCalculator.BuildUnboundedSummary(
            Guid.NewGuid(), "Orchard", null, null, legacyCode, fruitTypeId);
        var metrics = summary.FilteredPlantMetrics.MatchingPlantsLifecycleBreakdown;

        Assert.Multiple(() =>
        {
            Assert.That(summary.FilterApplied.FruitTypeId, Is.EqualTo(fruitTypeId));
            Assert.That(metrics.DeadPlantsLocateCriteria.FruitTypeId, Is.EqualTo(fruitTypeId));
            Assert.That(metrics.DeadPlantsLocateCriteria.FruitType, Is.EqualTo(legacyCode));
            Assert.That(metrics.RemovedPlantsLocateCriteria.FruitTypeId, Is.EqualTo(fruitTypeId));
            Assert.That(metrics.EndedPlantsLocateCriteria.FruitTypeId, Is.EqualTo(fruitTypeId));
            Assert.That(summary.PhysicalMetrics.EmptyPositionsLocateCriteria.FruitTypeId, Is.Null);
            Assert.That(summary.FruitTypeBreakdown, Is.Empty);
        });
    }

    [Test]
    public void UnboundedSummary_WithLegacyCodeOnly_OmitsFruitTypeIdFromJson()
    {
        var summary = OrchardSpatialSummaryCalculator.BuildUnboundedSummary(
            Guid.NewGuid(), "Orchard", null, null, "MANGO");
        var json = JsonSerializer.Serialize(summary, JsonSerializerOptions.Web);

        Assert.That(json, Does.Not.Contain("\"fruitTypeId\""));
    }
}
