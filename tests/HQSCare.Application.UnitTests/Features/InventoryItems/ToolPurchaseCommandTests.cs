using System.Reflection;
using System.Text.Json;
using HQSCare.Application.Features.InventoryItems.Commands.RecordToolPurchase;
using HQSCare.Application.Features.InventoryItems.Common;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.InventoryItems;

[TestFixture]
public class ToolPurchaseCommandTests
{
    private static readonly byte[] DefaultRowVersion = [1, 2, 3, 4, 5, 6, 7, 8];
    private static readonly byte[] StaleRowVersion = [8, 7, 6, 5, 4, 3, 2, 1];
    private static readonly DateTimeOffset _clockNow = new(2026, 11, 8, 16, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset _purchasedAt = new(2026, 11, 8, 14, 30, 0, TimeSpan.FromHours(7));

    private FakeMemberOrchardRepository _orchards = null!;
    private FakeInventoryItemRepository _items = null!;
    private FakeChangeHistoryRepository _history = null!;
    private FakeCurrentUser _currentUser = null!;
    private FakeClientIpProvider _clientIpProvider = null!;
    private FakeTimeProvider _clock = null!;

    private Guid _owner;
    private MemberOrchard _orchard = null!;
    private InventoryItem _tool = null!;
    private RecordToolPurchaseCommandHandler _handler = null!;

    [SetUp]
    public void SetUp()
    {
        _owner = Guid.NewGuid();
        _orchards = new FakeMemberOrchardRepository();
        _items = new FakeInventoryItemRepository();
        _history = new FakeChangeHistoryRepository();
        _currentUser = new FakeCurrentUser(_owner);
        _clientIpProvider = new FakeClientIpProvider("192.168.1.100");
        _clock = new FakeTimeProvider(_clockNow);

        _orchard = MemberOrchard.Create("Main Orchard", "Ben Tre", ownerId: _owner);
        _orchards.Orchards.Add(_orchard);

        _tool = WithVersion(Valid(InventoryItem.CreateReusableTool(
            _orchard.Id,
            "Pruning Shears",
            Guid.NewGuid())));
        _items.Items.Add(_tool);

        _handler = new RecordToolPurchaseCommandHandler(
            _orchards,
            _items,
            _history,
            _currentUser,
            _clientIpProvider,
            _clock);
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

    private static void SetProperty<T>(object target, string propertyName, T value)
    {
        typeof(InventoryItem).GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance)!
            .SetValue(target, value);
    }

    private RecordToolPurchaseCommand CreateCommand(
        Guid? orchardId = null,
        Guid? itemId = null,
        DateTimeOffset? purchasedAt = null,
        int? quantity = 5,
        decimal? amount = 100000m,
        string? note = "Valid tool purchase note",
        byte[]? rowVersion = null) =>
        new(
            orchardId ?? _orchard.Id,
            itemId ?? _tool.Id,
            purchasedAt ?? _purchasedAt,
            quantity,
            amount,
            note,
            rowVersion ?? DefaultRowVersion.ToArray());

    // --- Failure branch tests ---

    [Test]
    public async Task Handle_WhenOrchardNotFound_ReturnsOrchardNotFound_AndDoesNotQueryItemOrWriteHistory()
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
            Assert.That(_tool.AvailableQuantity, Is.EqualTo(0m));
            Assert.That(_tool.Movements, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_WhenOrchardOwnerDoesNotMatchCurrentUser_ReturnsOrchardNotFound_AndDoesNotQueryItemOrWriteHistory()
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
            Assert.That(_tool.AvailableQuantity, Is.EqualTo(0m));
            Assert.That(_tool.Movements, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_WhenItemNotFound_ReturnsItemNotFound_AndDoesNotWriteHistory()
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
            Assert.That(_tool.AvailableQuantity, Is.EqualTo(0m));
            Assert.That(_tool.Movements, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_WhenItemBelongsToDifferentOrchard_ReturnsItemNotFound_AndDoesNotWriteHistory()
    {
        var otherOrchard = MemberOrchard.Create("Other Orchard Same Owner", "Ben Tre", ownerId: _owner);
        _orchards.Orchards.Add(otherOrchard);
        var command = CreateCommand(orchardId: otherOrchard.Id, itemId: _tool.Id);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(InventoryItemErrors.NotFoundCode));
            Assert.That(_orchards.GetByIdCallCount, Is.EqualTo(1));
            Assert.That(_items.GetForUpdateCallCount, Is.EqualTo(1));
            Assert.That(_history.Histories, Is.Empty);
            Assert.That(_tool.AvailableQuantity, Is.EqualTo(0m));
            Assert.That(_tool.Movements, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_WhenRowVersionStale_ReturnsConcurrencyConflict_AndDoesNotMutateItemOrWriteHistory()
    {
        var command = CreateCommand(rowVersion: StaleRowVersion);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CommonErrors.ConcurrencyConflict.Code));
            Assert.That(_items.LastOriginalRowVersion, Is.EqualTo(StaleRowVersion));
            Assert.That(_history.Histories, Is.Empty);
            Assert.That(_tool.AvailableQuantity, Is.EqualTo(0m));
            Assert.That(_tool.Movements, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_WhenItemNotReusableTool_ReturnsInvalidItemType_AndDoesNotMutateItemOrWriteHistory()
    {
        var material = WithVersion(Valid(InventoryItem.CreateConsumableMaterial(
            _orchard.Id,
            "NPK Fertilizer",
            Guid.NewGuid(),
            conversionFactor: 1.0m)));
        _items.Items.Add(material);

        var command = CreateCommand(itemId: material.Id);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.InvalidItemType));
            Assert.That(_history.Histories, Is.Empty);
            Assert.That(material.AvailableQuantity, Is.EqualTo(0m));
            Assert.That(material.Movements, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_WhenItemRetired_ReturnsItemRetired_AndDoesNotMutateItemOrWriteHistory()
    {
        _tool.Retire();
        var command = CreateCommand();

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.ItemRetired));
            Assert.That(_history.Histories, Is.Empty);
            Assert.That(_tool.AvailableQuantity, Is.EqualTo(0m));
            Assert.That(_tool.Movements, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_WhenDerivedRangeValidationFails_ReturnsOutOfRange_AndDoesNotMutateItemOrWriteHistory()
    {
        var command = CreateCommand(quantity: 1, amount: ToolPurchaseRules.MaxAmount);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.ToolPurchaseValueOutOfRange));
            Assert.That(_history.Histories, Is.Empty);
            Assert.That(_tool.AvailableQuantity, Is.EqualTo(0m));
            Assert.That(_tool.Movements, Is.Empty);
        });
    }

    [Test]
    public void Handle_WhenQuantityNull_ThrowsInvalidOperationException()
    {
        var command = CreateCommand() with { Quantity = null };
        Assert.That(async () => await _handler.Handle(command, CancellationToken.None),
            Throws.InvalidOperationException.With.Message.EqualTo("Quantity is required."));
    }

    [Test]
    public void Handle_WhenAmountNull_ThrowsInvalidOperationException()
    {
        var command = CreateCommand() with { Amount = null };
        Assert.That(async () => await _handler.Handle(command, CancellationToken.None),
            Throws.InvalidOperationException.With.Message.EqualTo("Amount is required."));
    }

    [Test]
    public void Handle_WhenPurchasedAtNull_ThrowsInvalidOperationException()
    {
        var command = CreateCommand() with { PurchasedAt = null };
        Assert.That(async () => await _handler.Handle(command, CancellationToken.None),
            Throws.InvalidOperationException.With.Message.EqualTo("Purchase timestamp is required."));
    }

    // --- Success branch tests ---

    [Test]
    public async Task Handle_WhenValid_Succeeds_IncreasesAvailable_AddsMovement_AndWritesChangeHistory()
    {
        const int quantity = 5;
        const decimal amount = 100000m;
        var command = CreateCommand(quantity: quantity, amount: amount, note: "Tool purchase note");

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_tool.AvailableQuantity, Is.EqualTo(5m));
            Assert.That(_tool.Movements, Has.Count.EqualTo(1));

            var movement = _tool.Movements.Single();
            Assert.That(movement.MovementType, Is.EqualTo(MovementType.ToolPurchase));
            Assert.That(movement.Quantity, Is.EqualTo(5m));
            Assert.That(movement.UnitPrice, Is.EqualTo(20000m));
            Assert.That(movement.Amount, Is.EqualTo(100000m));
            Assert.That(movement.SourceType, Is.EqualTo(MovementSourceType.PrivatePurchase));
            Assert.That(movement.SourceReferenceId, Is.Null);
            Assert.That(movement.MovementDate, Is.EqualTo(_purchasedAt.ToUniversalTime()));
            Assert.That(movement.Note, Is.EqualTo("Tool purchase note"));

            Assert.That(_history.Histories, Has.Count.EqualTo(1));
            var history = _history.Histories.Single();
            Assert.That(history.EntityType, Is.EqualTo(nameof(InventoryItem)));
            Assert.That(history.EntityId, Is.EqualTo(_tool.Id));
            Assert.That(history.Action, Is.EqualTo("Update"));
            Assert.That(history.ChangedFields, Is.EqualTo(nameof(InventoryItem.AvailableQuantity)));
            Assert.That(history.ChangedBy, Is.EqualTo(_owner));
            Assert.That(history.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(history.ChangedAt, Is.EqualTo(_clockNow));
            Assert.That(history.ClientIp, Is.EqualTo("192.168.1.100"));
            Assert.That(history.Reason, Is.Null);

            var oldDoc = JsonDocument.Parse(history.OldValues!);
            Assert.That(oldDoc.RootElement.GetProperty(nameof(InventoryItem.AvailableQuantity)).GetDecimal(), Is.EqualTo(0m));

            var newDoc = JsonDocument.Parse(history.NewValues!);
            Assert.That(newDoc.RootElement.GetProperty(nameof(InventoryItem.AvailableQuantity)).GetDecimal(), Is.EqualTo(5m));
            Assert.That(newDoc.RootElement.GetProperty("ToolPurchaseMovementId").GetGuid(), Is.EqualTo(movement.Id));
            Assert.That(newDoc.RootElement.GetProperty("Quantity").GetInt32(), Is.EqualTo(quantity));
            Assert.That(newDoc.RootElement.GetProperty("Amount").GetDecimal(), Is.EqualTo(amount));
            Assert.That(newDoc.RootElement.GetProperty("PurchasedAt").GetDateTimeOffset(), Is.EqualTo(_purchasedAt.ToUniversalTime()));
            Assert.That(newDoc.RootElement.GetProperty("SourceType").GetString(), Is.EqualTo(nameof(MovementSourceType.PrivatePurchase)));

            Assert.That(newDoc.RootElement.TryGetProperty("ClientIp", out _), Is.False, "Client IP must not be in snapshot JSON.");
        });
    }

    [Test]
    public async Task Handle_WhenValidZeroAmount_Succeeds_WithZeroPriceAndZeroMovementAmount()
    {
        const int quantity = 3;
        const decimal amount = 0m;
        var command = CreateCommand(quantity: quantity, amount: amount);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_tool.AvailableQuantity, Is.EqualTo(3m));
            Assert.That(_tool.Movements, Has.Count.EqualTo(1));

            var movement = _tool.Movements.Single();
            Assert.That(movement.Quantity, Is.EqualTo(3m));
            Assert.That(movement.UnitPrice, Is.EqualTo(0m));
            Assert.That(movement.Amount, Is.EqualTo(0m));
        });
    }

    [Test]
    public async Task Handle_WhenBackdatedWithNonUtcOffset_PreservesMovementDateInUtc_AndSetsServerChangedAt()
    {
        var offsetPurchasedAt = new DateTimeOffset(2025, 6, 15, 10, 0, 0, TimeSpan.FromHours(7));
        var command = CreateCommand(purchasedAt: offsetPurchasedAt);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            var movement = _tool.Movements.Single();
            Assert.That(movement.MovementDate, Is.EqualTo(offsetPurchasedAt.ToUniversalTime()));
            Assert.That(movement.MovementDate.Offset, Is.EqualTo(TimeSpan.Zero));

            var history = _history.Histories.Single();
            Assert.That(history.ChangedAt, Is.EqualTo(_clockNow));
        });
    }

    [Test]
    public async Task Handle_PreservesAllOtherPools_Wac_AndExistingMovements_AndExistingHistory()
    {
        SetProperty(_tool, nameof(InventoryItem.AvailableQuantity), 10m);
        SetProperty(_tool, nameof(InventoryItem.ReservedQuantity), 2m);
        SetProperty(_tool, nameof(InventoryItem.DamagedQuantity), 1m);
        SetProperty(_tool, nameof(InventoryItem.LostQuantity), 1m);
        SetProperty(_tool, nameof(InventoryItem.RetiredQuantity), 3m);

        _tool.RecordToolPurchase(2, 50000m, _purchasedAt.AddDays(-1));
        var initialMovementId = _tool.Movements.First().Id;
        var initialMovementCount = _tool.Movements.Count;

        var initialHistory = ChangeHistory.Create(
            nameof(InventoryItem),
            _tool.Id,
            "Create",
            "Initial creation",
            null,
            "{}",
            null,
            _owner,
            ActorType.User,
            _clockNow.AddDays(-2));
        _history.Histories.Add(initialHistory);

        const int newQuantity = 4;
        const decimal newAmount = 80000m;
        var command = CreateCommand(quantity: newQuantity, amount: newAmount);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_tool.AvailableQuantity, Is.EqualTo(16m));

            Assert.That(_tool.OnHandQuantity, Is.EqualTo(0m));
            Assert.That(_tool.WeightedAverageCost, Is.Null);
            Assert.That(_tool.ReservedQuantity, Is.EqualTo(2m));
            Assert.That(_tool.DamagedQuantity, Is.EqualTo(1m));
            Assert.That(_tool.LostQuantity, Is.EqualTo(1m));
            Assert.That(_tool.RetiredQuantity, Is.EqualTo(3m));

            Assert.That(_tool.Movements, Has.Count.EqualTo(initialMovementCount + 1));
            Assert.That(_tool.Movements.First().Id, Is.EqualTo(initialMovementId));
            Assert.That(_tool.Movements.Last().Quantity, Is.EqualTo(4m));

            Assert.That(_history.Histories, Has.Count.EqualTo(2));
            Assert.That(_history.Histories.First(), Is.SameAs(initialHistory));
        });
    }

    [Test]
    public async Task Handle_CancellationForwarded_PassesCancellationTokenToRepositories()
    {
        using var cts = new CancellationTokenSource();
        var token = cts.Token;
        var command = CreateCommand();

        var result = await _handler.Handle(command, token);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_orchards.LastCt, Is.EqualTo(token));
            Assert.That(_items.LastCt, Is.EqualTo(token));
            Assert.That(_history.LastCt, Is.EqualTo(token));
        });
    }

    // --- Private Test Doubles ---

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

        public Task AddAsync(ChangeHistory history, CancellationToken ct = default)
        {
            LastCt = ct;
            ct.ThrowIfCancellationRequested();
            Histories.Add(history);
            return Task.CompletedTask;
        }

        public Task AddRangeAsync(IEnumerable<ChangeHistory> histories, CancellationToken ct = default)
        {
            Histories.AddRange(histories);
            return Task.CompletedTask;
        }
    }
}
