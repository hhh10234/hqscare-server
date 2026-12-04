using System.Text.Json;
using HQSCare.Application.Features.Orchards.Queries.GetOrchardSpatialSummary;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Orchards;

[TestFixture]
public sealed class SpatialSummaryFruitTypeIdTests
{
    [Test]
    public void UnboundedSummary_WithFruitTypeId_PreservesPlantFiltersOnly()
    {
        var fruitTypeId = Guid.NewGuid();
        var summary = OrchardSpatialSummaryCalculator.BuildUnboundedSummary(
            Guid.NewGuid(), "Orchard", null, null, fruitTypeId);
        var metrics = summary.FilteredPlantMetrics.MatchingPlantsLifecycleBreakdown;

        Assert.Multiple(() =>
        {
            Assert.That(summary.FilterApplied.FruitTypeId, Is.EqualTo(fruitTypeId));
            Assert.That(metrics.DeadPlantsLocateCriteria.FruitTypeId, Is.EqualTo(fruitTypeId));
            Assert.That(metrics.RemovedPlantsLocateCriteria.FruitTypeId, Is.EqualTo(fruitTypeId));
            Assert.That(metrics.EndedPlantsLocateCriteria.FruitTypeId, Is.EqualTo(fruitTypeId));
            Assert.That(summary.PhysicalMetrics.EmptyPositionsLocateCriteria.FruitTypeId, Is.Null);
            Assert.That(summary.FruitTypeBreakdown, Is.Empty);
        });
    }

    [Test]
    public void UnboundedSummary_WithoutPlantFilters_UsesNullableGuidAndOmitsLegacyKey()
    {
        var summary = OrchardSpatialSummaryCalculator.BuildUnboundedSummary(
            Guid.NewGuid(), "Orchard", null, null);
        var json = JsonSerializer.Serialize(summary, JsonSerializerOptions.Web);

        using var document = JsonDocument.Parse(json);
        var filters = document.RootElement.GetProperty("filterApplied");
        Assert.Multiple(() =>
        {
            Assert.That(filters.GetProperty("fruitTypeId").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(json, Does.Not.Contain("\"fruitType\""));
        });
    }
}
