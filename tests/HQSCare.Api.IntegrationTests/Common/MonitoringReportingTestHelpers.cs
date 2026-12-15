#if !NAME_KEY_DROP
using HQSCare.Application.Common.Helpers;
#endif
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using NetTopologySuite.Geometries;

namespace HQSCare.Api.IntegrationTests.Common;

internal static class MonitoringReportingTestHelpers
{
    private static readonly GeometryFactory GeometryFactory = new(new PrecisionModel(), 4326);

    public static Polygon CreatePolygon(double minX, double minY, double maxX, double maxY) =>
        GeometryFactory.CreatePolygon([
            new Coordinate(minX, minY),
            new Coordinate(maxX, minY),
            new Coordinate(maxX, maxY),
            new Coordinate(minX, maxY),
            new Coordinate(minX, minY)
        ]);

    public static async Task<(MemberOrchard Orchard, Zone Zone, Variety Variety, CropSeason Season, CareAction CareAction, Unit Unit)> SeedOrchardHierarchyAsync(
        ApplicationDbContext db,
        Guid ownerId,
        string prefix = "T",
        CareEnforcementLevel enforcementLevel = CareEnforcementLevel.Recommended)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var orchardName = prefix.StartsWith('!') ? $"{prefix} {suffix}" : $"Vườn {prefix} {suffix}";
        var orchard = MemberOrchard.Create(
            orchardName,
            "Tiền Giang",
            approximateArea: 5000m,
            contactInformation: "0901234567",
            ownerId: ownerId);
        db.MemberOrchards.Add(orchard);

        var fruitType = FruitType.Create($"Fruit {suffix}");
        db.FruitTypes.Add(fruitType);

        var variety = Variety.Create(fruitType.Id, "Cat Hoa Loc");
        db.Varieties.Add(variety);

        var zone = Zone.Create(orchard.Id, $"Khu {suffix}", CreatePolygon(106.1, 10.1, 106.2, 10.2));
        db.Zones.Add(zone);
#if !NAME_KEY_DROP
        var cleanPrefix = prefix.Replace("!", "", StringComparison.Ordinal);
        db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = $"VO_{cleanPrefix}_{suffix}".Trim().ToUpperInvariant();
        db.Entry(fruitType).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT_{suffix}"[..10]);
        db.Entry(variety).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VR_{suffix}"[..10]);
        db.Entry(zone).Property<string>("ZoneCode").CurrentValue = ($"ZN_{suffix}"[..10]).Trim().ToUpperInvariant();
#endif

        var unit = Unit.Create($"U_{suffix}"[..8], "Kilogram", "KG");
        db.Units.Add(unit);

        var lifecycle = VarietyLifecycle.Create(orchard.Id, variety.Id, today, version: 1).Value;
        var lStage = lifecycle.AddLifecycleStage(10, "Kinh doanh").Value;
        var sStage = lStage.AddSeasonalStage(10, "Ra hoa").Value;
        var careAction = sStage.AddCareAction("Phun thuốc sâu", CareActionRecurrence.Recurring, 7, null, enforcementLevel: enforcementLevel).Value;

        db.VarietyLifecycles.Add(lifecycle);
        await db.SaveChangesAsync();

        var season = CropSeason.Create(
            zone.Id,
            variety.Id,
            lStage.Id,
            lifecycle.Id,
            sStage.Id,
            $"Mùa vụ {prefix} {suffix}",
            today.AddDays(-30),
            baselineLifecycle: lifecycle,
            zone: zone).Value;

        season.ApplyCarePlan(lifecycle, today.AddDays(-30));

        db.CropSeasons.Add(season);
        await db.SaveChangesAsync();

        return (orchard, zone, variety, season, careAction, unit);
    }
}
