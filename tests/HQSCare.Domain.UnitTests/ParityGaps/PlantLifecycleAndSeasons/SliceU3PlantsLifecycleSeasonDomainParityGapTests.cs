using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.ParityGaps;

[TestFixture]
public sealed partial class SliceU3PlantsLifecycleSeasonDomainParityGapTests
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
        Zone.Create(orchardId, "Zone 1", _geometryFactory.CreatePolygon(_zoneCoordinates));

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
}
