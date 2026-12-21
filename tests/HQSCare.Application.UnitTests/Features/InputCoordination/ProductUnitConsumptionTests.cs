using HQSCare.Application.Features.InputCoordination.Common;
using HQSCare.Application.Features.InputProducts.Common;
using HQSCare.Application.Features.InventoryItems.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.InputCoordination;

[TestFixture]
public sealed class ProductUnitConsumptionTests
{
    private readonly Guid _product = Guid.NewGuid();
    private readonly Guid _kg = Guid.NewGuid();
    private readonly Guid _bag = Guid.NewGuid();
    private readonly Guid _large = Guid.NewGuid();
    private static readonly DateOnly Today = new(2026, 12, 21);

    private IReadOnlyList<ProductUnitChoice> Links =>
    [
        new(_kg, true, false, 1m, false),
        new(_bag, false, true, 25m, false),
        new(_large, false, true, 50m, true)
    ];

    private static CareTask ScheduledTask(Guid orchardId)
    {
        var geometry = new GeometryFactory(new PrecisionModel(), 4326);
        var zone = Zone.Create(orchardId, "North", geometry.CreatePolygon([
            new Coordinate(106, 10), new Coordinate(106.1, 10), new Coordinate(106.1, 10.1),
            new Coordinate(106, 10.1), new Coordinate(106, 10)
        ]));
        var varietyId = Guid.NewGuid();
        var baseline = VarietyLifecycle.Create(orchardId, varietyId, Today, 1);
        Assert.That(baseline.IsSuccess, Is.True);
        var lifecycle = baseline.Value.AddLifecycleStage(10, "Growth");
        Assert.That(lifecycle.IsSuccess, Is.True);
        var stage = lifecycle.Value.AddSeasonalStage(10, "Flowering");
        Assert.That(stage.IsSuccess, Is.True);
        Assert.That(stage.Value.AddCareAction("Feeding", CareActionRecurrence.Recurring, 7, null).IsSuccess, Is.True);
        var created = CropSeason.Create(zone.Id, varietyId, lifecycle.Value.Id, baseline.Value.Id, stage.Value.Id,
            "Winter", Today, baselineLifecycle: baseline.Value, zone: zone);
        Assert.That(created.IsSuccess, Is.True);
        var season = created.Value;
        Assert.That(season.ApplyCarePlan(baseline.Value, Today).IsSuccess, Is.True);
        season.ActivateInitialStage();
        var initial = season.Stages.Single();
        var task = CareTask.CreateRoutine(orchardId, season.Id, initial.Id, CareTaskTargetScope.Zone,
            Today.AddDays(2), cropSeason: season, cropSeasonStage: initial, targetZoneId: zone.Id,
            targetZone: zone, workInstructions: "Apply feed");
        Assert.That(task.IsSuccess, Is.True);
        return task.Value;
    }

    private InputCampaign Draft(Guid unit)
    {
        var result = InputCampaign.Create("Winter", InputCampaignMode.DemandCollection, "Supplier", Today.AddDays(1));
        Assert.That(result.IsSuccess, Is.True);
        var campaign = result.Value;
        Assert.That(campaign.AddItem(_product, unit, 100m).IsSuccess, Is.True);
        return campaign;
    }

    private InventoryItem Stock(Guid? product, Guid unit)
    {
        var result = InventoryItem.CreateConsumableMaterial(Guid.NewGuid(), "Feed", unit, 50m, product, _large);
        Assert.That(result.IsSuccess, Is.True);
        return result.Value;
    }

    [Test]
    public void Publish_FreezesSelectedPackageAndPreservesStockQuantitiesThroughUsage()
    {
        var campaign = Draft(_bag);
        var item = campaign.CampaignItems.Single();
        var catalog = new Dictionary<Guid, IReadOnlyList<ProductUnitChoice>> { [_product] = Links };
        Assert.That(CampaignUnitRules.Validate(campaign, catalog).IsSuccess, Is.True);
        Assert.That(item.StockUnitIdSnapshot, Is.Null);
        Assert.That(CampaignUnitRules.Validate(campaign, catalog, Today).IsSuccess, Is.True);
        catalog[_product] = [];
        Assert.That(CampaignUnitRules.Validate(campaign, catalog, Today).IsFailure, Is.True);
        Assert.That(item.StockUnitIdSnapshot, Is.EqualTo(_kg));
        Assert.That(item.ConversionFactorSnapshot, Is.EqualTo(25m));
        Assert.That(item.RecordPurchase(3m, 100m).IsSuccess, Is.True);
        Assert.That(item.CanReceiveInto(Stock(null, _kg)), Is.False);
        Assert.That(item.CanReceiveInto(Stock(Guid.NewGuid(), _kg)), Is.False);
        Assert.That(item.CanReceiveInto(Stock(_product, Guid.NewGuid())), Is.False);
        var stock = Stock(_product, _kg);
        var now = new DateTimeOffset(2026, 12, 23, 8, 0, 0, TimeSpan.Zero);
        Assert.That(item.ReceiveInto(stock, 2m, now, Guid.NewGuid()).IsSuccess, Is.True);
        var first = stock.Movements.Single();
        Assert.That(first.Amount, Is.EqualTo(200m));
        Assert.That(first.PackageUnitId, Is.Null);
        Assert.That(first.QuantityPerPackage, Is.Null);
        Assert.That(first.Quantity, Is.EqualTo(50m));
        Assert.That(stock.WeightedAverageCost, Is.EqualTo(4m));
        Assert.That(MaterialStockReceiptRules.ValidateAmounts(stock, 1m, 300m, 50m).IsSuccess, Is.True);
        Assert.That(stock.RecordStockReceipt(1m, 300m, now, quantityPerPackage: 50m, packageUnitId: _large).IsSuccess, Is.True);
        Assert.That(stock.Movements.Last().PackageUnitId, Is.EqualTo(_large));
        Assert.That(stock.WeightedAverageCost, Is.EqualTo(5m));
        Assert.That(stock.OnHandQuantity, Is.EqualTo(100m));
        var cancelled = ScheduledTask(stock.MemberOrchardId);
        Assert.That(cancelled.AddPlannedResource(stock, 4m, now).IsSuccess, Is.True);
        Assert.That(cancelled.Cancel("Weather", now, [stock]).IsSuccess, Is.True);
        Assert.That(stock.ReservedQuantity, Is.Zero);

        var task = ScheduledTask(stock.MemberOrchardId);
        Assert.That(task.AddPlannedResource(stock, 5m, now).IsSuccess, Is.True);
        Assert.That(task.UpdatePlannedResourceQuantity(stock, 8m, now).IsSuccess, Is.True);
        Assert.That(stock.MaterialAvailableQuantity, Is.EqualTo(92m));
        Assert.That(task.Start(now).IsSuccess, Is.True);
        Assert.That(task.ReportCompletion(now.AddHours(1), [Guid.NewGuid()], "Complete").IsSuccess, Is.True);
        var owner = Guid.NewGuid();
        var usage = TaskResourceVerificationInput.ForMaterial(stock, 6m);
        Assert.That(task.Verify(Guid.NewGuid(), owner, now.AddHours(2), [usage]).IsFailure, Is.True);
        Assert.That(stock.OnHandQuantity, Is.EqualTo(100m));
        Assert.That(stock.ReservedQuantity, Is.EqualTo(8m));
        Assert.That(task.Verify(owner, owner, now.AddHours(2), [usage], Today.AddDays(2)).IsSuccess, Is.True);
        Assert.That(task.Verify(owner, owner, now.AddHours(3), [usage], Today.AddDays(2)).IsFailure, Is.True);
        Assert.That(stock.ReservedQuantity, Is.Zero);
        Assert.That(stock.OnHandQuantity, Is.EqualTo(94m));
        Assert.That(item.ConversionFactorSnapshot, Is.EqualTo(25m));
    }

    [Test]
    public void Publish_InvalidSecondLineLeavesDraftUntouched()
    {
        var campaign = Draft(_bag);
        var other = Guid.NewGuid();
        Assert.That(campaign.AddItem(other, _kg, 1m).IsSuccess, Is.True);
        var catalog = new Dictionary<Guid, IReadOnlyList<ProductUnitChoice>> { [_product] = Links, [other] = Links };
        Assert.That(CampaignUnitRules.Validate(campaign, catalog, Today).IsFailure, Is.True);
        Assert.That(campaign.Status, Is.EqualTo(InputCampaignStatus.Draft));
        Assert.That(campaign.CampaignItems.All(x => x.StockUnitIdSnapshot is null), Is.True);
    }

    [Test]
    public void PendingOnly_LegacyLocalReceiptUsesExistingPackageAndAllowsZeroPrice()
    {
        var campaign = Draft(_large);
        var pending = new ProductUnitChoice(_large, false, false, null, false);
        var catalog = new Dictionary<Guid, IReadOnlyList<ProductUnitChoice>> { [_product] = [pending] };
        Assert.That(CampaignUnitRules.Validate(campaign, catalog, Today).IsSuccess, Is.True);
        var item = campaign.CampaignItems.Single();
        Assert.That(item.ConversionFactorSnapshot, Is.Null);
        Assert.That(item.RecordPurchase(1m, 0m).IsSuccess, Is.True);
        var stock = Stock(null, _kg);
        Assert.That(item.ReceiveInto(stock, 1m, DateTimeOffset.UnixEpoch, Guid.NewGuid()).IsSuccess, Is.True);
        Assert.That(stock.OnHandQuantity, Is.EqualTo(50m));
        Assert.That(stock.Movements.Single().Amount, Is.Zero);
        Assert.That(stock.Movements.Single().PackageUnitId, Is.Null);
    }

    [Test]
    public async Task Resolver_DistinguishesLocalLegacyAndMissingProductResults()
    {
        var resolver = new ConsumptionUnitResolver();
        var local = await InventoryProductUnitRules.CheckAsync(resolver, null, _kg, null, 1m, true, CancellationToken.None);
        Assert.That(local.IsSuccess, Is.True);
        Assert.That(resolver.Calls, Is.Zero);
        var legacy = await InventoryProductUnitRules.CheckAsync(resolver, _product, _kg, null, 1m, true, CancellationToken.None);
        Assert.That(legacy.IsSuccess, Is.True);
        Assert.That(resolver.Calls, Is.EqualTo(1));
        resolver.OmitProduct = true;
        var missing = await InventoryProductUnitRules.CheckAsync(resolver, _product, _kg, null, 1m, true, CancellationToken.None);
        Assert.That(missing.IsFailure, Is.True);
        Assert.That(CampaignUnitRules.Validate(Draft(_bag),
            new Dictionary<Guid, IReadOnlyList<ProductUnitChoice>>()).IsFailure, Is.True);
    }

    [Test]
    public void Receipt_InvalidPrecisionAndOverflowLeaveStockUntouched()
    {
        var stock = Stock(_product, _kg);
        var campaign = Draft(_bag);
        var catalog = new Dictionary<Guid, IReadOnlyList<ProductUnitChoice>>
        {
            [_product] = [new(_kg, true, false, 1m, false), new(_bag, false, true, 1.5m, false)]
        };
        Assert.That(CampaignUnitRules.Validate(campaign, catalog, Today).IsSuccess, Is.True);
        var item = campaign.CampaignItems.Single();
        Assert.That(item.RecordPurchase(2m, 10m).IsSuccess, Is.True);
        var now = DateTimeOffset.UnixEpoch;
        Assert.That(item.ReceiveInto(stock, 0.0001m, now, Guid.NewGuid()).IsFailure, Is.True);
        Assert.That(item.ReceiveInto(stock, MaterialStockReceiptRules.MaxDecimal184, now, Guid.NewGuid()).IsFailure, Is.True);
        Assert.That(stock.OnHandQuantity, Is.Zero);
        Assert.That(stock.Movements, Is.Empty);
    }

    [Test]
    public void ConfiguredReceipt_RequiresExactPurchaseAndStockUnits()
    {
        Assert.That(InventoryProductUnitRules.Matches(Links, _kg, _bag, 25m), Is.True);
        Assert.That(InventoryProductUnitRules.Matches(Links, _kg, _bag, 50m), Is.False);
        Assert.That(InventoryProductUnitRules.Matches(Links, _kg, _kg, 1m), Is.False);
        Assert.That(InventoryProductUnitRules.Matches(Links, _kg, null, 1m), Is.False);
        Assert.That(InventoryProductUnitRules.Matches(Links, _bag, _large, 50m), Is.False);
        Assert.That(InventoryProductUnitRules.Matches([], _kg, null, 1m), Is.True);
        Assert.That(InventoryProductUnitRules.Matches(Links, _kg, null, 1m, receipt: false), Is.True);
        Assert.That(InventoryProductUnitRules.Matches([new(_kg, true, true, 1m, false)], _kg, _kg, 1m), Is.True);
    }
}

internal sealed class ConsumptionUnitResolver : IProductUnitResolver
{
    public int Calls { get; private set; }

    public bool OmitProduct { get; set; }

    public Task<IReadOnlyDictionary<Guid, IReadOnlyList<ProductUnitChoice>>> LoadAsync(
        IReadOnlyCollection<Guid> productIds, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Calls++;
        Dictionary<Guid, IReadOnlyList<ProductUnitChoice>> result = OmitProduct
            ? []
            : productIds.ToDictionary(id => id, _ => (IReadOnlyList<ProductUnitChoice>)[]);
        return Task.FromResult<IReadOnlyDictionary<Guid, IReadOnlyList<ProductUnitChoice>>>(result);
    }
}
