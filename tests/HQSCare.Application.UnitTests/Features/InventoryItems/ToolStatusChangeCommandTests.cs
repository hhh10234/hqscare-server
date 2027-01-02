using System.Reflection;
using System.Text.Json;
using HQSCare.Application.Features.InventoryItems.Commands.RecordToolStatusChange;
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
public class ToolStatusChangeCommandTests
{
    private static readonly byte[] DefaultRowVersion = [1, 2, 3, 4, 5, 6, 7, 8];
    private static readonly byte[] StaleRowVersion = [8, 7, 6, 5, 4, 3, 2, 1];
    private static readonly DateTimeOffset _clockNow = new(2026, 11, 10, 3, 0, 0, TimeSpan.Zero);

    private FakeMemberOrchardRepository _orchards = null!;
    private FakeInventoryItemRepository _items = null!;
    private FakeChangeHistoryRepository _history = null!;
    private FakeCurrentUser _currentUser = null!;
    private FakeClientIpProvider _clientIpProvider = null!;
    private FakeTimeProvider _clock = null!;

    private Guid _owner;
    private MemberOrchard _orchard = null!;
    private InventoryItem _tool = null!;
    private RecordToolStatusChangeCommandHandler _handler = null!;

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

        SetProperty(_tool, nameof(InventoryItem.AvailableQuantity), 10m);
        SetProperty(_tool, nameof(InventoryItem.DamagedQuantity), 3m);
        SetProperty(_tool, nameof(InventoryItem.LostQuantity), 2m);
        SetProperty(_tool, nameof(InventoryItem.RetiredQuantity), 1m);
        SetProperty(_tool, nameof(InventoryItem.ReservedQuantity), 4m);

        _items.Items.Add(_tool);

        _handler = new RecordToolStatusChangeCommandHandler(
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

    private RecordToolStatusChangeCommand CreateCommand(
        Guid? orchardId = null,
        Guid? itemId = null,
        int? quantity = 2,
        ToolStatusTransitionPool? from = ToolStatusTransitionPool.Available,
        ToolStatusTransitionPool? to = ToolStatusTransitionPool.Damaged,
        string? note = null,
        byte[]? rowVersion = null) =>
        new(
            orchardId ?? _orchard.Id,
            itemId ?? _tool.Id,
            quantity,
            from,
            to,
            note,
            rowVersion ?? DefaultRowVersion.ToArray());

    private void AssertNothingWritten()
    {
        Assert.Multiple(() =>
        {
            Assert.That(_history.Histories, Is.Empty);
            Assert.That(_tool.Movements, Is.Empty);
            Assert.That(_tool.AvailableQuantity, Is.EqualTo(10m));
            Assert.That(_tool.DamagedQuantity, Is.EqualTo(3m));
            Assert.That(_tool.LostQuantity, Is.EqualTo(2m));
            Assert.That(_tool.RetiredQuantity, Is.EqualTo(1m));
            Assert.That(_tool.ReservedQuantity, Is.EqualTo(4m));
        });
    }

    // --- Failure Branch Tests ---

    [Test]
    public async Task Handle_WhenOrchardNotFound_ReturnsOrchardNotFound_AndDoesNotQueryItem()
    {
        var unknownOrchardId = Guid.NewGuid();
        var command = CreateCommand(orchardId: unknownOrchardId);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(MemberOrchardErrors.NotFound(unknownOrchardId)));
            Assert.That(_items.GetForUpdateCallCount, Is.EqualTo(0));
            AssertNothingWritten();
        });
    }

    [Test]
    public async Task Handle_WhenOrchardOwnedByAnotherUser_ReturnsOrchardNotFound_AndDoesNotQueryItem()
    {
        var otherOrchard = MemberOrchard.Create("Other Orchard", "Tien Giang", ownerId: Guid.NewGuid());
        _orchards.Orchards.Add(otherOrchard);
        var command = CreateCommand(orchardId: otherOrchard.Id);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(MemberOrchardErrors.NotFound(otherOrchard.Id)));
            Assert.That(_items.GetForUpdateCallCount, Is.EqualTo(0));
            AssertNothingWritten();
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
            Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.NotFound(unknownItemId)));
            AssertNothingWritten();
        });
    }

    [Test]
    public async Task Handle_WhenItemBelongsToAnotherOrchard_ReturnsItemNotFound()
    {
        var anotherOrchard = MemberOrchard.Create("Other Orchard", "Tien Giang", ownerId: _owner);
        _orchards.Orchards.Add(anotherOrchard);

        var toolOfAnother = WithVersion(Valid(InventoryItem.CreateReusableTool(
            anotherOrchard.Id,
            "Shears 2",
            Guid.NewGuid())));
        _items.Items.Add(toolOfAnother);

        var command = CreateCommand(orchardId: _orchard.Id, itemId: toolOfAnother.Id);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.NotFound(toolOfAnother.Id)));
            AssertNothingWritten();
        });
    }

    [Test]
    public async Task Handle_WhenRowVersionStale_ReturnsConcurrencyConflict_BeforeTypeCheck()
    {
        var material = WithVersion(Valid(InventoryItem.CreateConsumableMaterial(
            _orchard.Id,
            "NPK Fertilizer",
            Guid.NewGuid())));
        _items.Items.Add(material);

        var command = CreateCommand(itemId: material.Id, rowVersion: StaleRowVersion);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(CommonErrors.ConcurrencyConflict));
            AssertNothingWritten();
        });
    }

    [Test]
    public async Task Handle_WhenItemIsConsumableMaterial_ReturnsInvalidItemType()
    {
        var material = WithVersion(Valid(InventoryItem.CreateConsumableMaterial(
            _orchard.Id,
            "NPK Fertilizer",
            Guid.NewGuid())));
        _items.Items.Add(material);

        var command = CreateCommand(itemId: material.Id, rowVersion: DefaultRowVersion);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.InvalidItemType));
            AssertNothingWritten();
        });
    }

    [Test]
    public async Task Handle_WhenToolRetired_ReturnsItemRetired()
    {
        var retireResult = _tool.Retire();
        Assert.That(retireResult.IsSuccess, Is.True);

        var command = CreateCommand();

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.ItemRetired));
            Assert.That(_history.Histories, Is.Empty);
            Assert.That(_tool.Movements, Is.Empty);
            Assert.That(_tool.AvailableQuantity, Is.EqualTo(10m));
            Assert.That(_tool.DamagedQuantity, Is.EqualTo(3m));
            Assert.That(_tool.LostQuantity, Is.EqualTo(2m));
            Assert.That(_tool.RetiredQuantity, Is.EqualTo(1m));
            Assert.That(_tool.ReservedQuantity, Is.EqualTo(4m));
        });
    }

    [Test]
    public async Task Handle_WhenValueOutOfRange_ReturnsToolStatusValueOutOfRange_AndDoesNotMutate()
    {
        SetProperty(_tool, nameof(InventoryItem.DamagedQuantity), ToolStatusChangeRules.MaxDecimal184 - 1m);
        var command = CreateCommand(quantity: 2, from: ToolStatusTransitionPool.Available, to: ToolStatusTransitionPool.Damaged);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.ToolStatusValueOutOfRange));
            Assert.That(_history.Histories, Is.Empty);
            Assert.That(_tool.Movements, Is.Empty);
            Assert.That(_tool.AvailableQuantity, Is.EqualTo(10m));
            Assert.That(_tool.DamagedQuantity, Is.EqualTo(ToolStatusChangeRules.MaxDecimal184 - 1m));
            Assert.That(_tool.LostQuantity, Is.EqualTo(2m));
            Assert.That(_tool.RetiredQuantity, Is.EqualTo(1m));
            Assert.That(_tool.ReservedQuantity, Is.EqualTo(4m));
        });
    }

    [TestCase(ToolStatusTransitionPool.Damaged, ToolStatusTransitionPool.Lost)]
    [TestCase(ToolStatusTransitionPool.Lost, ToolStatusTransitionPool.Damaged)]
    [TestCase(ToolStatusTransitionPool.Retired, ToolStatusTransitionPool.Available)]
    [TestCase(ToolStatusTransitionPool.Retired, ToolStatusTransitionPool.Damaged)]
    [TestCase(ToolStatusTransitionPool.Available, ToolStatusTransitionPool.Available)]
    public async Task Handle_WhenTransitionNotAllowed_ReturnsInvalidTransition(
        ToolStatusTransitionPool from,
        ToolStatusTransitionPool to)
    {
        var command = CreateCommand(from: from, to: to, quantity: 1);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.InvalidTransition));
            AssertNothingWritten();
        });
    }

    [Test]
    public async Task Handle_WhenSourcePoolInsufficient_ReturnsInsufficientSourcePool()
    {
        var command = CreateCommand(quantity: 3, from: ToolStatusTransitionPool.Lost, to: ToolStatusTransitionPool.Available);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.InsufficientSourcePool));
            AssertNothingWritten();
        });
    }

    [Test]
    public void Handle_WhenQuantityNull_ThrowsInvalidOperationException()
    {
        Assert.ThrowsAsync<InvalidOperationException>(() =>
            _handler.Handle(CreateCommand(quantity: null), CancellationToken.None));
    }

    [Test]
    public void Handle_WhenFromStatusNull_ThrowsInvalidOperationException()
    {
        Assert.ThrowsAsync<InvalidOperationException>(() =>
            _handler.Handle(CreateCommand(from: null), CancellationToken.None));
    }

    [Test]
    public void Handle_WhenToStatusNull_ThrowsInvalidOperationException()
    {
        Assert.ThrowsAsync<InvalidOperationException>(() =>
            _handler.Handle(CreateCommand(to: null), CancellationToken.None));
    }

    // --- Success Branch Tests ---

    private static readonly (ToolStatusTransitionPool From, ToolStatusTransitionPool To)[] AllowedTransitionCases =
    [
        (ToolStatusTransitionPool.Available, ToolStatusTransitionPool.Damaged),
        (ToolStatusTransitionPool.Available, ToolStatusTransitionPool.Lost),
        (ToolStatusTransitionPool.Available, ToolStatusTransitionPool.Retired),
        (ToolStatusTransitionPool.Damaged, ToolStatusTransitionPool.Available),
        (ToolStatusTransitionPool.Damaged, ToolStatusTransitionPool.Retired),
        (ToolStatusTransitionPool.Lost, ToolStatusTransitionPool.Available),
        (ToolStatusTransitionPool.Lost, ToolStatusTransitionPool.Retired)
    ];

    [TestCaseSource(nameof(AllowedTransitionCases))]
    public async Task Handle_EachAllowedPair_MovesQuantityBetweenPools(
        (ToolStatusTransitionPool From, ToolStatusTransitionPool To) transition)
    {
        var command = CreateCommand(quantity: 1, from: transition.From, to: transition.To);

        decimal expectedAvailable = 10m + (transition.To == ToolStatusTransitionPool.Available ? 1m : 0m) - (transition.From == ToolStatusTransitionPool.Available ? 1m : 0m);
        decimal expectedDamaged = 3m + (transition.To == ToolStatusTransitionPool.Damaged ? 1m : 0m) - (transition.From == ToolStatusTransitionPool.Damaged ? 1m : 0m);
        decimal expectedLost = 2m + (transition.To == ToolStatusTransitionPool.Lost ? 1m : 0m) - (transition.From == ToolStatusTransitionPool.Lost ? 1m : 0m);
        decimal expectedRetired = 1m + (transition.To == ToolStatusTransitionPool.Retired ? 1m : 0m) - (transition.From == ToolStatusTransitionPool.Retired ? 1m : 0m);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_tool.AvailableQuantity, Is.EqualTo(expectedAvailable));
            Assert.That(_tool.DamagedQuantity, Is.EqualTo(expectedDamaged));
            Assert.That(_tool.LostQuantity, Is.EqualTo(expectedLost));
            Assert.That(_tool.RetiredQuantity, Is.EqualTo(expectedRetired));
            Assert.That(_tool.ReservedQuantity, Is.EqualTo(4m));
            Assert.That(_tool.OnHandQuantity, Is.EqualTo(0m));
            Assert.That(_tool.WeightedAverageCost, Is.Null);
            Assert.That(_tool.Movements, Has.Count.EqualTo(1));
            Assert.That(_history.Histories, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task Handle_MovesEntireSourcePool_ToZero()
    {
        var command = CreateCommand(quantity: 2, from: ToolStatusTransitionPool.Lost, to: ToolStatusTransitionPool.Retired);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_tool.LostQuantity, Is.EqualTo(0m));
            Assert.That(_tool.RetiredQuantity, Is.EqualTo(3m));
            Assert.That(_tool.AvailableQuantity, Is.EqualTo(10m));
            Assert.That(_tool.DamagedQuantity, Is.EqualTo(3m));
            Assert.That(_tool.ReservedQuantity, Is.EqualTo(4m));
            Assert.That(_tool.Movements, Has.Count.EqualTo(1));
            Assert.That(_history.Histories, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task Handle_Success_MovementIsToolStatusChangeWithMappedStatuses()
    {
        var command = CreateCommand(quantity: 2, from: ToolStatusTransitionPool.Lost, to: ToolStatusTransitionPool.Available, note: "  found  ");

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_tool.Movements, Has.Count.EqualTo(1));

            var movement = _tool.Movements.Last();
            Assert.That(movement.MovementType, Is.EqualTo(MovementType.ToolStatusChange));
            Assert.That(movement.Quantity, Is.EqualTo(2m));
            Assert.That(movement.FromToolStatus, Is.EqualTo(ToolStatus.Lost));
            Assert.That(movement.ToToolStatus, Is.EqualTo(ToolStatus.Available));
            Assert.That(movement.SourceType, Is.EqualTo(MovementSourceType.StockCorrection));
            Assert.That(movement.SourceReferenceId, Is.Null);
            Assert.That(movement.Reason, Is.Null);
            Assert.That(movement.UnitPrice, Is.Null);
            Assert.That(movement.Amount, Is.Null);
            Assert.That(movement.MovementDate, Is.EqualTo(_clockNow));
            Assert.That(movement.Note, Is.EqualTo("found"));
        });
    }

    [Test]
    public async Task Handle_Success_WritesAuditWithActorServerTimePoolsAndClientIp()
    {
        var command = CreateCommand(quantity: 2, from: ToolStatusTransitionPool.Available, to: ToolStatusTransitionPool.Damaged);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_history.Histories, Has.Count.EqualTo(1));

            var history = _history.Histories.Single();
            Assert.That(history.EntityType, Is.EqualTo("InventoryItem"));
            Assert.That(history.EntityId, Is.EqualTo(_tool.Id));
            Assert.That(history.Action, Is.EqualTo("Update"));
            Assert.That(history.ChangedFields, Is.EqualTo("AvailableQuantity,DamagedQuantity"));
            Assert.That(history.Reason, Is.Null);
            Assert.That(history.ChangedBy, Is.EqualTo(_owner));
            Assert.That(history.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(history.ChangedAt, Is.EqualTo(_clockNow));
            Assert.That(history.ClientIp, Is.EqualTo("192.168.1.100"));

            using var oldDoc = JsonDocument.Parse(history.OldValues!);
            var oldRoot = oldDoc.RootElement;
            Assert.That(oldRoot.EnumerateObject().Count(), Is.EqualTo(2));
            Assert.That(oldRoot.GetProperty("AvailableQuantity").GetDecimal(), Is.EqualTo(10m));
            Assert.That(oldRoot.GetProperty("DamagedQuantity").GetDecimal(), Is.EqualTo(3m));

            using var newDoc = JsonDocument.Parse(history.NewValues!);
            var newRoot = newDoc.RootElement;
            Assert.That(newRoot.EnumerateObject().Count(), Is.EqualTo(6));
            Assert.That(newRoot.GetProperty("AvailableQuantity").GetDecimal(), Is.EqualTo(8m));
            Assert.That(newRoot.GetProperty("DamagedQuantity").GetDecimal(), Is.EqualTo(5m));
            Assert.That(newRoot.GetProperty("ToolStatusMovementId").GetGuid(), Is.EqualTo(_tool.Movements.Last().Id));
            Assert.That(newRoot.GetProperty("FromStatus").GetString(), Is.EqualTo("Available"));
            Assert.That(newRoot.GetProperty("ToStatus").GetString(), Is.EqualTo("Damaged"));
            Assert.That(newRoot.GetProperty("Quantity").GetInt32(), Is.EqualTo(2));

            Assert.That(history.OldValues, Does.Not.Contain("192.168.1.100"));
            Assert.That(history.NewValues, Does.Not.Contain("192.168.1.100"));
        });
    }

    [Test]
    public async Task Handle_Success_ChangedFieldsFollowSourceThenDestination()
    {
        var command = CreateCommand(quantity: 1, from: ToolStatusTransitionPool.Damaged, to: ToolStatusTransitionPool.Available);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_history.Histories.Single().ChangedFields, Is.EqualTo("DamagedQuantity,AvailableQuantity"));
        });
    }

    [Test]
    public async Task Handle_Success_DoesNotChangeItemStatusWhenAllUnitsRetired()
    {
        var cmd1 = CreateCommand(quantity: 10, from: ToolStatusTransitionPool.Available, to: ToolStatusTransitionPool.Retired);
        var res1 = await _handler.Handle(cmd1, CancellationToken.None);
        Assert.That(res1.IsSuccess, Is.True);

        WithVersion(_tool);
        var cmd2 = CreateCommand(quantity: 3, from: ToolStatusTransitionPool.Damaged, to: ToolStatusTransitionPool.Retired);
        var res2 = await _handler.Handle(cmd2, CancellationToken.None);
        Assert.That(res2.IsSuccess, Is.True);

        WithVersion(_tool);
        var cmd3 = CreateCommand(quantity: 2, from: ToolStatusTransitionPool.Lost, to: ToolStatusTransitionPool.Retired);
        var res3 = await _handler.Handle(cmd3, CancellationToken.None);
        Assert.That(res3.IsSuccess, Is.True);

        Assert.Multiple(() =>
        {
            Assert.That(_tool.Status, Is.EqualTo(InventoryItemStatus.Active));
            Assert.That(_tool.AvailableQuantity, Is.EqualTo(0m));
            Assert.That(_tool.DamagedQuantity, Is.EqualTo(0m));
            Assert.That(_tool.LostQuantity, Is.EqualTo(0m));
            Assert.That(_tool.RetiredQuantity, Is.EqualTo(16m));
        });
    }

    [Test]
    public async Task Handle_PassesRowVersionAndCancellationTokenToRepositories()
    {
        using var cts = new CancellationTokenSource();
        var token = cts.Token;
        byte[] customRowVersion = [9, 8, 7, 6, 5, 4, 3, 2];
        WithVersion(_tool, customRowVersion);
        var command = CreateCommand(rowVersion: customRowVersion);

        var result = await _handler.Handle(command, token);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_items.LastOriginalRowVersion, Is.EqualTo(customRowVersion));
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
