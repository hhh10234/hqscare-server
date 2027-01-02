using System.Reflection;
using System.Text.Json;
using HQSCare.Application.Features.InventoryItems.Commands.RecordMaterialStockReceipt;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Application.UnitTests.Features.InputCoordination;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.InventoryItems;

[TestFixture]
public class MaterialStockReceiptCommandTests
{
    private static readonly byte[] DefaultRowVersion = [1, 2, 3, 4, 5, 6, 7, 8];
    private static readonly byte[] StaleRowVersion = [8, 7, 6, 5, 4, 3, 2, 1];
    private static readonly DateTimeOffset _clockNow = new(2026, 11, 8, 16, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset _receivedAt = new(2026, 11, 8, 14, 30, 0, TimeSpan.FromHours(7));

    private FakeMemberOrchardRepository _orchards = null!;
    private FakeInventoryItemRepository _items = null!;
    private CountingUnitRepository _units = null!;
    private FakeChangeHistoryRepository _history = null!;
    private FakeCurrentUser _currentUser = null!;
    private FakeClientIpProvider _clientIpProvider = null!;
    private FakeTimeProvider _clock = null!;

    private Guid _owner;
    private MemberOrchard _orchard = null!;
    private InventoryItem _material = null!;
    private RecordMaterialStockReceiptCommandHandler _handler = null!;

    [SetUp]
    public void SetUp()
    {
        _owner = Guid.NewGuid();
        _orchards = new FakeMemberOrchardRepository();
        _items = new FakeInventoryItemRepository();
        _units = new CountingUnitRepository();
        _history = new FakeChangeHistoryRepository();
        _currentUser = new FakeCurrentUser(_owner);
        _clientIpProvider = new FakeClientIpProvider("192.168.1.100");
        _clock = new FakeTimeProvider(_clockNow);

        _orchard = MemberOrchard.Create("Main Orchard", "Ben Tre", ownerId: _owner);
        _orchards.Orchards.Add(_orchard);

        _material = WithVersion(Valid(InventoryItem.CreateConsumableMaterial(
            _orchard.Id,
            "NPK Fertilizer",
            Guid.NewGuid(),
            conversionFactor: 1.0m)));
        _items.Items.Add(_material);

        _handler = new RecordMaterialStockReceiptCommandHandler(
            _orchards,
            _items,
            _units,
            _history,
            _currentUser,
            _clientIpProvider,
            _clock,
            new ConsumptionUnitResolver());
    }

    private static T Valid<T>(Result<T> result)
    {
        Assert.That(result.IsSuccess, Is.True, "Result was expected to succeed.");
        return result.Value;
    }

    private static InventoryItem WithVersion(InventoryItem item, byte[]? version = null)
    {
        typeof(InventoryItem).GetProperty(nameof(InventoryItem.RowVersion), BindingFlags.Public | BindingFlags.Instance)!
            .SetValue(item, (version ?? DefaultRowVersion).ToArray());
        return item;
    }

    private RecordMaterialStockReceiptCommand CreateCommand(
        Guid? orchardId = null,
        Guid? itemId = null,
        DateTimeOffset? receivedAt = null,
        decimal? packageQuantity = 10m,
        decimal? packagePrice = 50_000m,
        MovementSourceType? sourceType = MovementSourceType.PrivatePurchase,
        string? note = "Valid receipt note",
        Guid? packageUnitId = null,
        decimal? quantityPerPackage = null,
        byte[]? rowVersion = null) =>
        new(
            orchardId ?? _orchard.Id,
            itemId ?? _material.Id,
            receivedAt ?? _receivedAt,
            packageQuantity,
            packagePrice,
            sourceType,
            note,
            packageUnitId,
            quantityPerPackage,
            rowVersion ?? DefaultRowVersion.ToArray());

    private (InventoryItem Item, Unit StockUnit, Unit Bag25, Unit Bag50) AddMaterialWithDefaultBag()
    {
        var kg = Unit.Create("KG", "Kilogram");
        var bag25 = Unit.Create("BAG25", "Bag 25 kg");
        var bag50 = Unit.Create("BAG50", "Bag 50 kg");
        _units.Units.AddRange([kg, bag25, bag50]);

        var item = WithVersion(Valid(InventoryItem.CreateConsumableMaterial(
            _orchard.Id,
            "Urea",
            kg.Id,
            25m,
            null,
            bag25.Id)));
        _items.Items.Add(item);

        return (item, kg, bag25, bag50);
    }

    // --- Failure branch tests ---

    [Test]
    public async Task Handle_WhenOrchardNotFound_ReturnsOrchardNotFound_AndDoesNotQueryItem()
    {
        var unknownOrchardId = Guid.NewGuid();
        var command = CreateCommand(orchardId: unknownOrchardId);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFoundCode));
            Assert.That(_orchards.GetByIdCallCount, Is.EqualTo(1));
            Assert.That(_items.GetForUpdateCallCount, Is.EqualTo(0));
            Assert.That(_history.Histories, Is.Empty);
            Assert.That(_material.OnHandQuantity, Is.EqualTo(0m));
            Assert.That(_material.Movements, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_WhenOrchardOwnerDoesNotMatchCurrentUser_ReturnsOrchardNotFound_AndDoesNotQueryItem()
    {
        var otherOwner = Guid.NewGuid();
        var otherOrchard = MemberOrchard.Create("Other Orchard", "Ben Tre", ownerId: otherOwner);
        _orchards.Orchards.Add(otherOrchard);

        var command = CreateCommand(orchardId: otherOrchard.Id);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFoundCode));
            Assert.That(_orchards.GetByIdCallCount, Is.EqualTo(1));
            Assert.That(_items.GetForUpdateCallCount, Is.EqualTo(0));
            Assert.That(_history.Histories, Is.Empty);
            Assert.That(_material.OnHandQuantity, Is.EqualTo(0m));
            Assert.That(_material.Movements, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_WhenItemNotFound_ReturnsItemNotFound()
    {
        var unknownItemId = Guid.NewGuid();
        var command = CreateCommand(itemId: unknownItemId);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(InventoryItemErrors.NotFoundCode));
            Assert.That(_orchards.GetByIdCallCount, Is.EqualTo(1));
            Assert.That(_items.GetForUpdateCallCount, Is.EqualTo(1));
            Assert.That(_history.Histories, Is.Empty);
            Assert.That(_material.OnHandQuantity, Is.EqualTo(0m));
            Assert.That(_material.Movements, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_WhenItemBelongsToAnotherOrchard_ReturnsItemNotFound_BeforeCheckingVersionOrStatusOrType()
    {
        var otherOrchard = MemberOrchard.Create("Second Orchard", "Ben Tre", ownerId: _owner);
        _orchards.Orchards.Add(otherOrchard);

        // Foreign item that is also retired, reusable tool, and has stale version
        var foreignTool = WithVersion(Valid(InventoryItem.CreateReusableTool(
            otherOrchard.Id,
            "Shears",
            Guid.NewGuid())), StaleRowVersion);
        _items.Items.Add(foreignTool);

        var command = CreateCommand(orchardId: _orchard.Id, itemId: foreignTool.Id, rowVersion: DefaultRowVersion);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(InventoryItemErrors.NotFoundCode));
            Assert.That(_history.Histories, Is.Empty);
            Assert.That(foreignTool.Movements, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_WhenRowVersionMismatch_ReturnsConcurrencyConflict_AndNoMutation()
    {
        var command = CreateCommand(rowVersion: StaleRowVersion);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CommonErrors.ConcurrencyConflict.Code));
            Assert.That(_items.LastOriginalRowVersion, Is.EqualTo(StaleRowVersion));
            Assert.That(_material.OnHandQuantity, Is.EqualTo(0m));
            Assert.That(_material.WeightedAverageCost, Is.Null);
            Assert.That(_material.Movements, Is.Empty);
            Assert.That(_history.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_WhenItemIsReusableTool_ReturnsInvalidItemType()
    {
        var tool = WithVersion(Valid(InventoryItem.CreateReusableTool(
            _orchard.Id,
            "Pruning Shears",
            Guid.NewGuid())));
        _items.Items.Add(tool);

        var command = CreateCommand(itemId: tool.Id);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(InventoryItemErrors.InvalidItemType.Code));
            Assert.That(tool.Movements, Is.Empty);
            Assert.That(_history.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_WhenItemIsRetired_ReturnsItemRetired()
    {
        var retireResult = _material.Retire();
        Assert.That(retireResult.IsSuccess, Is.True);

        var command = CreateCommand();

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(InventoryItemErrors.ItemRetired.Code));
            Assert.That(_material.OnHandQuantity, Is.EqualTo(0m));
            Assert.That(_material.Movements, Is.Empty);
            Assert.That(_history.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_WhenPreflightValidationFails_ReturnsReceiptValueOutOfRange_AndNoChanges()
    {
        // Conversion factor 0.0001, quantity 0.0001 -> stock quantity = 0.00000001 which loses scale 4 precision
        typeof(InventoryItem).GetProperty(nameof(InventoryItem.ConversionFactor), BindingFlags.Public | BindingFlags.Instance)!
            .SetValue(_material, 0.0001m);

        var command = CreateCommand(packageQuantity: 0.0001m, packagePrice: 10_000m);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(InventoryItemErrors.ReceiptValueOutOfRange.Code));
            Assert.That(_material.OnHandQuantity, Is.EqualTo(0m));
            Assert.That(_material.WeightedAverageCost, Is.Null);
            Assert.That(_material.Movements, Is.Empty);
            Assert.That(_history.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_PackageUnitMissing_ReturnsUnitNotFound()
    {
        var (item, _, _, _) = AddMaterialWithDefaultBag();
        var command = CreateCommand(itemId: item.Id, packageUnitId: Guid.NewGuid(), quantityPerPackage: 50m);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(UnitErrors.NotFoundCode));
            Assert.That(_units.GetByIdCallCount, Is.EqualTo(1));
            Assert.That(item.Movements, Is.Empty);
            Assert.That(item.OnHandQuantity, Is.EqualTo(0m));
            Assert.That(item.WeightedAverageCost, Is.Null);
            Assert.That(_history.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_PackageUnitInactive_ReturnsPackageUnitInactive()
    {
        var (item, _, _, bag50) = AddMaterialWithDefaultBag();
        var retireResult = bag50.Retire();
        Assert.That(retireResult.IsSuccess, Is.True);

        var command = CreateCommand(itemId: item.Id, packageUnitId: bag50.Id, quantityPerPackage: 50m);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(InventoryItemErrors.PackageUnitInactive.Code));
            Assert.That(_units.GetByIdCallCount, Is.EqualTo(1));
            Assert.That(item.Movements, Is.Empty);
            Assert.That(item.OnHandQuantity, Is.EqualTo(0m));
            Assert.That(item.WeightedAverageCost, Is.Null);
            Assert.That(_history.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_OverrideUnitEqualsStockUnitNotOne_ReturnsInvalidPackageSize()
    {
        var (item, kg, _, _) = AddMaterialWithDefaultBag();
        var command = CreateCommand(itemId: item.Id, packageUnitId: kg.Id, quantityPerPackage: 50m);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(InventoryItemErrors.InvalidPackageSize.Code));
            Assert.That(item.Movements, Is.Empty);
            Assert.That(item.OnHandQuantity, Is.EqualTo(0m));
            Assert.That(item.WeightedAverageCost, Is.Null);
            Assert.That(_history.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_OverrideCausesPrecisionLoss_ReturnsReceiptValueOutOfRange()
    {
        var (item, _, _, bag50) = AddMaterialWithDefaultBag();
        var command = CreateCommand(
            itemId: item.Id,
            packageQuantity: 0.0001m,
            packagePrice: 1m,
            packageUnitId: bag50.Id,
            quantityPerPackage: 0.0003m);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(InventoryItemErrors.ReceiptValueOutOfRange.Code));
            Assert.That(item.Movements, Is.Empty);
            Assert.That(item.OnHandQuantity, Is.EqualTo(0m));
            Assert.That(item.WeightedAverageCost, Is.Null);
            Assert.That(_history.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_OtherOwner_ReturnsOrchardNotFoundWithoutUnitLookup()
    {
        var (item, _, _, _) = AddMaterialWithDefaultBag();
        var otherOrchard = MemberOrchard.Create("Other Orchard", "Ben Tre", ownerId: Guid.NewGuid());
        _orchards.Orchards.Add(otherOrchard);

        var command = CreateCommand(
            orchardId: otherOrchard.Id,
            itemId: item.Id,
            packageUnitId: Guid.NewGuid(),
            quantityPerPackage: 50m);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFoundCode));
            Assert.That(_units.GetByIdCallCount, Is.EqualTo(0));
            Assert.That(_items.GetForUpdateCallCount, Is.EqualTo(0));
            Assert.That(item.Movements, Is.Empty);
            Assert.That(item.OnHandQuantity, Is.EqualTo(0m));
            Assert.That(item.WeightedAverageCost, Is.Null);
            Assert.That(_history.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_RetiredItemWithPackageOverride_ReturnsItemRetiredWithoutUnitLookup()
    {
        var (item, _, _, bag50) = AddMaterialWithDefaultBag();
        var retireResult = item.Retire();
        Assert.That(retireResult.IsSuccess, Is.True);

        var command = CreateCommand(itemId: item.Id, packageUnitId: bag50.Id, quantityPerPackage: 50m);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(InventoryItemErrors.ItemRetired.Code));
            Assert.That(_units.GetByIdCallCount, Is.EqualTo(0));
            Assert.That(item.Movements, Is.Empty);
            Assert.That(item.OnHandQuantity, Is.EqualTo(0m));
            Assert.That(item.WeightedAverageCost, Is.Null);
            Assert.That(_history.Histories, Is.Empty);
        });
    }

    // --- Success tests ---

    [Test]
    public async Task Handle_Success_UpdatesStockQuantity_NormalizesUtc_RecordsMovementAndChangeHistory()
    {
        // PackageQuantity = 2, ConversionFactor = 24 -> stockQuantity = 48
        // PackagePrice = 120_000 -> unitPriceInStockUnit = 5_000
        typeof(InventoryItem).GetProperty(nameof(InventoryItem.ConversionFactor), BindingFlags.Public | BindingFlags.Instance)!
            .SetValue(_material, 24m);

        var command = CreateCommand(
            packageQuantity: 2m,
            packagePrice: 120_000m,
            receivedAt: _receivedAt,
            note: "  Receipt of 2 boxes of fertilizer  ");

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_material.OnHandQuantity, Is.EqualTo(48m));
            Assert.That(_material.WeightedAverageCost, Is.EqualTo(5_000m));

            // Verify movement
            Assert.That(_material.Movements, Has.Count.EqualTo(1));
            var movement = _material.Movements.Single();
            Assert.That(movement.MovementType, Is.EqualTo(MovementType.Receipt));
            Assert.That(movement.SourceType, Is.EqualTo(MovementSourceType.PrivatePurchase));
            Assert.That(movement.SourceReferenceId, Is.Null);
            Assert.That(movement.MovementDate, Is.EqualTo(_receivedAt.ToUniversalTime()));
            Assert.That(movement.Quantity, Is.EqualTo(48m));
            Assert.That(movement.PackageQuantity, Is.EqualTo(2m));
            Assert.That(movement.UnitPrice, Is.EqualTo(5_000m));
            Assert.That(movement.Amount, Is.EqualTo(240_000m));
            Assert.That(movement.Note, Is.EqualTo("Receipt of 2 boxes of fertilizer")); // Trimmed by Domain

            // Verify ChangeHistory
            Assert.That(_history.Histories, Has.Count.EqualTo(1));
            var history = _history.Histories.Single();
            Assert.That(history.EntityType, Is.EqualTo(nameof(InventoryItem)));
            Assert.That(history.EntityId, Is.EqualTo(_material.Id));
            Assert.That(history.Action, Is.EqualTo("Update"));
            Assert.That(history.ChangedFields, Is.EqualTo("OnHandQuantity,WeightedAverageCost"));
            Assert.That(history.ChangedBy, Is.EqualTo(_owner));
            Assert.That(history.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(history.ChangedAt, Is.EqualTo(_clockNow));
            Assert.That(history.Reason, Is.Null);

            // Verify snapshot JSON
            using var oldDoc = JsonDocument.Parse(history.OldValues!);
            Assert.That(oldDoc.RootElement.GetProperty("OnHandQuantity").GetDecimal(), Is.EqualTo(0m));
            Assert.That(oldDoc.RootElement.GetProperty("WeightedAverageCost").ValueKind, Is.EqualTo(JsonValueKind.Null));

            using var newDoc = JsonDocument.Parse(history.NewValues!);
            Assert.That(newDoc.RootElement.GetProperty("OnHandQuantity").GetDecimal(), Is.EqualTo(48m));
            Assert.That(newDoc.RootElement.GetProperty("WeightedAverageCost").GetDecimal(), Is.EqualTo(5_000m));
            Assert.That(newDoc.RootElement.GetProperty("ReceiptMovementId").GetGuid(), Is.EqualTo(movement.Id));
        });
    }

    [Test]
    public async Task Handle_ValidReceipt_StoresClientIpInColumnNotInSnapshots()
    {
        var command = CreateCommand();

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_history.Histories, Has.Count.EqualTo(1));

            var history = _history.Histories.Single();
            Assert.That(history.ClientIp, Is.EqualTo("192.168.1.100"));

            using var oldDoc = JsonDocument.Parse(history.OldValues!);
            Assert.That(oldDoc.RootElement.TryGetProperty("ClientIp", out _), Is.False);

            using var newDoc = JsonDocument.Parse(history.NewValues!);
            Assert.That(newDoc.RootElement.TryGetProperty("ClientIp", out _), Is.False);
        });
    }

    [Test]
    public async Task Handle_Success_WhenWacDoesNotChange_ChangedFieldsOmitsWac()
    {
        // First receipt: 10 @ 50_000 -> OnHand = 10, WAC = 50_000
        var firstResult = await _handler.Handle(CreateCommand(packageQuantity: 10m, packagePrice: 50_000m), CancellationToken.None);
        Assert.That(firstResult.IsSuccess, Is.True);
        _history.Histories.Clear();

        // Second receipt with exact same unit price: 10 @ 50_000 -> WAC remains 50_000
        var secondResult = await _handler.Handle(CreateCommand(packageQuantity: 10m, packagePrice: 50_000m), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(secondResult.IsSuccess, Is.True);
            Assert.That(_material.OnHandQuantity, Is.EqualTo(20m));
            Assert.That(_material.WeightedAverageCost, Is.EqualTo(50_000m));
            Assert.That(_history.Histories, Has.Count.EqualTo(1));
            Assert.That(_history.Histories.Single().ChangedFields, Is.EqualTo(nameof(InventoryItem.OnHandQuantity)));
        });
    }

    [Test]
    public async Task Handle_Success_WacCalculation_PriorNegativeStock_ResetsWacProspectively()
    {
        // Make stock negative via ConsumeMaterial
        var consumeResult = _material.ConsumeMaterial(5m, _receivedAt);
        Assert.That(consumeResult.IsSuccess, Is.True);
        Assert.That(_material.OnHandQuantity, Is.EqualTo(-5m));

        // Prior WAC was 30_000
        typeof(InventoryItem).GetProperty(nameof(InventoryItem.WeightedAverageCost), BindingFlags.Public | BindingFlags.Instance)!
            .SetValue(_material, 30_000m);

        // Receipt: 10 @ 60_000
        var command = CreateCommand(packageQuantity: 10m, packagePrice: 60_000m);
        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            // OnHand = -5 + 10 = 5
            Assert.That(_material.OnHandQuantity, Is.EqualTo(5m));
            // WAC prospectively resets to new unit price (60_000) per GBR-93
            Assert.That(_material.WeightedAverageCost, Is.EqualTo(60_000m));
        });
    }

    [Test]
    public async Task Handle_Success_WacCalculation_PriorPositiveStock_NullWac_SetsWacToNewUnitPrice()
    {
        // Create positive stock with null WAC via AdjustStock
        var adjustResult = _material.AdjustStock(10m, "Initial inventory count", _receivedAt);
        Assert.That(adjustResult.IsSuccess, Is.True);
        Assert.That(_material.OnHandQuantity, Is.EqualTo(10m));
        Assert.That(_material.WeightedAverageCost, Is.Null);

        // Receipt: 5 @ 40_000
        var command = CreateCommand(packageQuantity: 5m, packagePrice: 40_000m);
        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_material.OnHandQuantity, Is.EqualTo(15m));
            Assert.That(_material.WeightedAverageCost, Is.EqualTo(40_000m));
        });
    }

    [Test]
    public async Task Handle_Success_WacCalculation_PriorPositiveStock_KnownWac_CalculatesWeightedAverage()
    {
        // First receipt: 10 @ 40_000 -> OnHand = 10, WAC = 40_000
        var firstResult = await _handler.Handle(CreateCommand(packageQuantity: 10m, packagePrice: 40_000m), CancellationToken.None);
        Assert.That(firstResult.IsSuccess, Is.True);

        // Second receipt: 10 @ 60_000 -> numerator = (10*40000)+(10*60000) = 1_000_000; denom = 20 -> WAC = 50_000
        var secondResult = await _handler.Handle(CreateCommand(packageQuantity: 10m, packagePrice: 60_000m), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(secondResult.IsSuccess, Is.True);
            Assert.That(_material.OnHandQuantity, Is.EqualTo(20m));
            Assert.That(_material.WeightedAverageCost, Is.EqualTo(50_000m));
        });
    }

    [Test]
    public async Task Handle_Success_ReservationAndToolPoolsUnchanged()
    {
        var reserveResult = _material.ReserveMaterial(3m);
        Assert.That(reserveResult.IsSuccess, Is.True);
        Assert.That(_material.ReservedQuantity, Is.EqualTo(3m));

        var command = CreateCommand(packageQuantity: 10m, packagePrice: 50_000m);
        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_material.ReservedQuantity, Is.EqualTo(3m));
            Assert.That(_material.OnHandQuantity, Is.EqualTo(10m));
            Assert.That(_material.MaterialAvailableQuantity, Is.EqualTo(7m));
        });
    }

    [Test]
    public async Task Handle_ForwardsCancellationToken_ToAllRepositoriesAndHistory()
    {
        using var cts = new CancellationTokenSource();
        var ct = cts.Token;

        var command = CreateCommand();
        var result = await _handler.Handle(command, ct);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_orchards.LastCt, Is.EqualTo(ct));
            Assert.That(_items.LastCt, Is.EqualTo(ct));
            Assert.That(_history.LastCt, Is.EqualTo(ct));
        });
    }

    [Test]
    public async Task Handle_WithoutPackageFields_UsesItemDefaultFactor()
    {
        var (item, _, bag25, _) = AddMaterialWithDefaultBag();
        var command = CreateCommand(itemId: item.Id, packageQuantity: 2m, packagePrice: 500_000m);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(item.OnHandQuantity, Is.EqualTo(50m));
            Assert.That(item.WeightedAverageCost, Is.EqualTo(20_000m));
            Assert.That(item.Movements, Has.Count.EqualTo(1));
            var movement = item.Movements.Single();
            Assert.That(movement.Quantity, Is.EqualTo(50m));
            Assert.That(movement.UnitPrice, Is.EqualTo(20_000m));
            Assert.That(movement.Amount, Is.EqualTo(1_000_000m));
            Assert.That(movement.QuantityPerPackage, Is.EqualTo(25m));
            Assert.That(movement.PackageUnitId, Is.EqualTo(bag25.Id));
            Assert.That(_units.GetByIdCallCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task Handle_WithPackageOverride_ConvertsQuantityAndUnitPrice()
    {
        var (item, _, bag25, bag50) = AddMaterialWithDefaultBag();
        var command = CreateCommand(
            itemId: item.Id,
            packageQuantity: 2m,
            packagePrice: 600_000m,
            packageUnitId: bag50.Id,
            quantityPerPackage: 50m);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(item.OnHandQuantity, Is.EqualTo(100m));
            Assert.That(item.WeightedAverageCost, Is.EqualTo(12_000m));
            Assert.That(item.Movements, Has.Count.EqualTo(1));
            var movement = item.Movements.Single();
            Assert.That(movement.Quantity, Is.EqualTo(100m));
            Assert.That(movement.PackageQuantity, Is.EqualTo(2m));
            Assert.That(movement.UnitPrice, Is.EqualTo(12_000m));
            Assert.That(movement.Amount, Is.EqualTo(1_200_000m));
            Assert.That(movement.QuantityPerPackage, Is.EqualTo(50m));
            Assert.That(movement.PackageUnitId, Is.EqualTo(bag50.Id));
            Assert.That(item.ConversionFactor, Is.EqualTo(25m));
            Assert.That(item.PurchasePackageUnitId, Is.EqualTo(bag25.Id));
        });
    }

    [Test]
    public async Task Handle_WithPackageOverride_AfterPriorStock_AveragesWacPerStockUnit()
    {
        var (item, _, bag25, bag50) = AddMaterialWithDefaultBag();

        var firstResult = await _handler.Handle(
            CreateCommand(itemId: item.Id, packageQuantity: 2m, packagePrice: 500_000m),
            CancellationToken.None);

        var secondResult = await _handler.Handle(
            CreateCommand(
                itemId: item.Id,
                packageQuantity: 1m,
                packagePrice: 600_000m,
                packageUnitId: bag50.Id,
                quantityPerPackage: 50m),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(firstResult.IsSuccess, Is.True);
            Assert.That(secondResult.IsSuccess, Is.True);
            Assert.That(item.OnHandQuantity, Is.EqualTo(100m));
            Assert.That(item.WeightedAverageCost, Is.EqualTo(16_000m));
            Assert.That(item.Movements, Has.Count.EqualTo(2));
            Assert.That(item.Movements.ElementAt(0).QuantityPerPackage, Is.EqualTo(25m));
            Assert.That(item.Movements.ElementAt(0).PackageUnitId, Is.EqualTo(bag25.Id));
            Assert.That(item.Movements.ElementAt(1).QuantityPerPackage, Is.EqualTo(50m));
            Assert.That(item.Movements.ElementAt(1).PackageUnitId, Is.EqualTo(bag50.Id));
        });
    }

    [Test]
    public async Task Handle_Success_AuditSnapshotContainsPackageSize()
    {
        var (item, _, _, bag50) = AddMaterialWithDefaultBag();
        var command = CreateCommand(
            itemId: item.Id,
            packageQuantity: 2m,
            packagePrice: 600_000m,
            packageUnitId: bag50.Id,
            quantityPerPackage: 50m);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_history.Histories, Has.Count.EqualTo(1));

            var history = _history.Histories.Single();
            Assert.That(history.ChangedBy, Is.EqualTo(_owner));

            using var oldDoc = JsonDocument.Parse(history.OldValues!);
            Assert.That(oldDoc.RootElement.TryGetProperty("QuantityPerPackage", out _), Is.False);
            Assert.That(oldDoc.RootElement.TryGetProperty("PackageUnitId", out _), Is.False);

            using var newDoc = JsonDocument.Parse(history.NewValues!);
            Assert.That(newDoc.RootElement.GetProperty("QuantityPerPackage").GetDecimal(), Is.EqualTo(50m));
            Assert.That(newDoc.RootElement.GetProperty("PackageUnitId").GetGuid(), Is.EqualTo(bag50.Id));
        });
    }

    [Test]
    public async Task Handle_WithPackageOverride_ForwardsCancellationTokenToUnitRepository()
    {
        var (item, _, _, bag50) = AddMaterialWithDefaultBag();
        using var cts = new CancellationTokenSource();
        var ct = cts.Token;

        var command = CreateCommand(itemId: item.Id, packageUnitId: bag50.Id, quantityPerPackage: 50m);

        var result = await _handler.Handle(command, ct);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_units.LastCt, Is.EqualTo(ct));
            Assert.That(_orchards.LastCt, Is.EqualTo(ct));
            Assert.That(_items.LastCt, Is.EqualTo(ct));
            Assert.That(_history.LastCt, Is.EqualTo(ct));
        });
    }

    [Test]
    public void Handle_WhenHistoryRepositoryThrows_PropagatesException()
    {
        _history.ShouldThrowOnAdd = true;
        var command = CreateCommand();

        Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await _handler.Handle(command, CancellationToken.None));
    }

    // --- Test Doubles ---

    private sealed class FakeMemberOrchardRepository : IMemberOrchardRepository
    {
        public List<MemberOrchard> Orchards { get; } = [];
        public int GetByIdCallCount { get; private set; }
        public CancellationToken LastCt { get; private set; }

        public Task<MemberOrchard?> GetByIdAsync(Guid id, CancellationToken ct = default)
        {
            GetByIdCallCount++;
            LastCt = ct;
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(Orchards.FirstOrDefault(o => o.Id == id));
        }

        public Task<MemberOrchard?> GetForUpdateAsync(Guid id, byte[] originalRowVersion, CancellationToken ct = default) =>
            throw new NotImplementedException();

        public Task<bool> HasConflictingBoundaryAsync(
            Guid excludedOrchardId, NetTopologySuite.Geometries.Polygon candidateBoundary, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public void SetOriginalRowVersion(MemberOrchard orchard, byte[] rowVersion) =>
            throw new NotImplementedException();

        public Task<MemberOrchard?> GetByPlantIdAsync(Guid plantId, CancellationToken ct = default) =>
            throw new NotImplementedException();

        public Task<MemberOrchard?> GetByPlantPositionIdAsync(Guid plantPositionId, CancellationToken ct = default) =>
            throw new NotImplementedException();

        public Task<MemberOrchard?> GetByOwnerIdAsync(Guid ownerId, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(Orchards.FirstOrDefault(o => o.OwnerId == ownerId));
        }

        public Task AddAsync(MemberOrchard orchard, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            Orchards.Add(orchard);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeInventoryItemRepository : IInventoryItemRepository
    {
        public List<InventoryItem> Items { get; } = [];
        public int GetForUpdateCallCount { get; private set; }
        public byte[]? LastOriginalRowVersion { get; private set; }
        public CancellationToken LastCt { get; private set; }

        public Task<IReadOnlyList<InventoryItem>> GetByIdsAsync(IEnumerable<Guid> ids, CancellationToken ct = default)
        {
            var idSet = ids.ToHashSet();
            IReadOnlyList<InventoryItem> result = Items.Where(i => idSet.Contains(i.Id)).ToList();
            return Task.FromResult(result);
        }

        public Task<InventoryItem?> GetForUpdateAsync(Guid id, byte[] originalRowVersion, CancellationToken ct = default)
        {
            GetForUpdateCallCount++;
            LastOriginalRowVersion = originalRowVersion;
            LastCt = ct;
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(Items.FirstOrDefault(i => i.Id == id));
        }

        public Task<InventoryItem?> GetByIdAsync(Guid id, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(Items.FirstOrDefault(i => i.Id == id));
        }

        public Task<InventoryItem?> GetWithMovementsByIdAsync(Guid id, CancellationToken ct = default) =>
            GetByIdAsync(id, ct);

        public Task<bool> HasMovementsAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult(false);

        public Task<bool> ExistsForInputProductAsync(
            Guid memberOrchardId, Guid inputProductId, Guid? excludedItemId = null, CancellationToken ct = default) =>
            Task.FromResult(false);

        public Task<bool> HasReceiptMovementsAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult(false);

        public Task<bool> ExistsActiveWithNameAsync(
            Guid memberOrchardId, string normalizedName, Guid? excludedItemId = null, CancellationToken ct = default) =>
            Task.FromResult(false);

        public Task AddAsync(InventoryItem item, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            Items.Add(item);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeChangeHistoryRepository : IChangeHistoryRepository
    {
        public List<ChangeHistory> Histories { get; } = [];
        public CancellationToken LastCt { get; private set; }
        public bool ShouldThrowOnAdd { get; set; }

        public Task AddAsync(ChangeHistory history, CancellationToken ct = default)
        {
            LastCt = ct;
            ct.ThrowIfCancellationRequested();
            if (ShouldThrowOnAdd)
            {
                throw new InvalidOperationException("Simulated history database error.");
            }

            Histories.Add(history);
            return Task.CompletedTask;
        }

        public Task AddRangeAsync(IEnumerable<ChangeHistory> histories, CancellationToken ct = default)
        {
            Histories.AddRange(histories);
            return Task.CompletedTask;
        }
    }

    private sealed class CountingUnitRepository : IUnitRepository
    {
        public List<Unit> Units { get; } = [];
        public int GetByIdCallCount { get; private set; }
        public CancellationToken LastCt { get; private set; }

        public Task<Unit?> GetByIdAsync(Guid id, CancellationToken ct = default)
        {
            GetByIdCallCount++;
            LastCt = ct;
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(Units.FirstOrDefault(u => u.Id == id));
        }

        public Task<Unit?> GetByCodeAsync(string code, CancellationToken ct = default) =>
            throw new NotImplementedException();

        public Task<Unit?> GetByNameAsync(string name, Guid? excludedId = null, CancellationToken ct = default) =>
            throw new NotImplementedException();

        public Task<Unit?> GetForUpdateAsync(Guid id, byte[] originalRowVersion, CancellationToken ct = default) =>
            throw new NotImplementedException();

        public Task AddAsync(Unit unit, CancellationToken ct = default) =>
            throw new NotImplementedException();
    }
}
