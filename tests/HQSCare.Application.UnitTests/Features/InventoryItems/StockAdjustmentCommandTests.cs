using System.Globalization;
using System.Reflection;
using System.Text.Json;
using HQSCare.Application.Features.InventoryItems.Commands.RecordStockAdjustment;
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
public class StockAdjustmentCommandTests
{
    private static readonly byte[] DefaultRowVersion = [1, 2, 3, 4, 5, 6, 7, 8];
    private static readonly byte[] StaleRowVersion = [8, 7, 6, 5, 4, 3, 2, 1];
    private static readonly DateTimeOffset _clockNow = new(2026, 11, 10, 2, 0, 0, TimeSpan.Zero);

    private FakeMemberOrchardRepository _orchards = null!;
    private FakeInventoryItemRepository _items = null!;
    private FakeChangeHistoryRepository _history = null!;
    private FakeCurrentUser _currentUser = null!;
    private FakeClientIpProvider _clientIpProvider = null!;
    private FakeTimeProvider _clock = null!;

    private Guid _owner;
    private MemberOrchard _orchard = null!;
    private InventoryItem _material = null!;
    private RecordStockAdjustmentCommandHandler _handler = null!;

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

        _material = WithVersion(Valid(InventoryItem.CreateConsumableMaterial(
            _orchard.Id,
            "NPK Fertilizer",
            Guid.NewGuid(),
            conversionFactor: 1.0m)));
        _items.Items.Add(_material);

        _handler = new RecordStockAdjustmentCommandHandler(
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

    private RecordStockAdjustmentCommand CreateCommand(
        Guid? orchardId = null,
        Guid? itemId = null,
        decimal? physicalQuantity = 12.5m,
        StockAdjustmentReason? reason = StockAdjustmentReason.CountDifference,
        string? note = null,
        byte[]? rowVersion = null) =>
        new(
            orchardId ?? _orchard.Id,
            itemId ?? _material.Id,
            physicalQuantity,
            reason,
            note,
            rowVersion ?? DefaultRowVersion.ToArray());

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
            Assert.That(result.Error, Is.EqualTo(MemberOrchardErrors.NotFound(unknownOrchardId)));
            Assert.That(_items.GetForUpdateCallCount, Is.EqualTo(0));
            Assert.That(_history.Histories, Is.Empty);
            Assert.That(_material.OnHandQuantity, Is.EqualTo(0m));
            Assert.That(_material.Movements, Is.Empty);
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
            Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.NotFound(unknownItemId)));
            Assert.That(_history.Histories, Is.Empty);
            Assert.That(_material.OnHandQuantity, Is.EqualTo(0m));
            Assert.That(_material.Movements, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_WhenItemBelongsToAnotherOrchard_ReturnsItemNotFound()
    {
        var otherOrchard = MemberOrchard.Create("Other Orchard", "Ben Tre", ownerId: _owner);
        _orchards.Orchards.Add(otherOrchard);
        var otherItem = WithVersion(Valid(InventoryItem.CreateConsumableMaterial(
            otherOrchard.Id,
            "Other Fertilizer",
            Guid.NewGuid(),
            conversionFactor: 1.0m)));
        _items.Items.Add(otherItem);

        var command = CreateCommand(orchardId: _orchard.Id, itemId: otherItem.Id);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.NotFound(otherItem.Id)));
            Assert.That(_history.Histories, Is.Empty);
            Assert.That(_material.OnHandQuantity, Is.EqualTo(0m));
            Assert.That(_material.Movements, Is.Empty);
            Assert.That(otherItem.OnHandQuantity, Is.EqualTo(0m));
            Assert.That(otherItem.Movements, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_WhenRowVersionStale_ReturnsConcurrencyConflict_BeforeTypeCheck()
    {
        var tool = WithVersion(Valid(InventoryItem.CreateReusableTool(
            _orchard.Id,
            "Pruning Shears",
            Guid.NewGuid())));
        _items.Items.Add(tool);

        var command = CreateCommand(itemId: tool.Id, rowVersion: StaleRowVersion);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(CommonErrors.ConcurrencyConflict));
            Assert.That(_history.Histories, Is.Empty);
            Assert.That(tool.Movements, Is.Empty);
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

        var command = CreateCommand(itemId: tool.Id, rowVersion: DefaultRowVersion);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.InvalidItemType));
            Assert.That(_history.Histories, Is.Empty);
            Assert.That(tool.Movements, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_WhenMaterialRetired_ReturnsItemRetired()
    {
        _material.Retire();
        var command = CreateCommand();

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.ItemRetired));
            Assert.That(_history.Histories, Is.Empty);
            Assert.That(_material.OnHandQuantity, Is.EqualTo(0m));
            Assert.That(_material.Movements, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_WhenValueOutOfRange_ReturnsAdjustmentValueOutOfRange_AndDoesNotMutate()
    {
        SetProperty(_material, nameof(InventoryItem.OnHandQuantity), StockAdjustmentRules.MinSignedDecimal184);
        var command = CreateCommand(physicalQuantity: 1m);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.AdjustmentValueOutOfRange));
            Assert.That(_history.Histories, Is.Empty);
            Assert.That(_material.OnHandQuantity, Is.EqualTo(StockAdjustmentRules.MinSignedDecimal184));
            Assert.That(_material.Movements, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_WhenValueOutOfRangeAndPhysicalEqualsOnHand_ReturnsValueOutOfRangeFirst()
    {
        var invalidScale = 1.00001m;
        SetProperty(_material, nameof(InventoryItem.OnHandQuantity), invalidScale);
        var command = CreateCommand(physicalQuantity: invalidScale);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.AdjustmentValueOutOfRange));
            Assert.That(_history.Histories, Is.Empty);
            Assert.That(_material.OnHandQuantity, Is.EqualTo(invalidScale));
            Assert.That(_material.Movements, Is.Empty);
        });
    }

    [Test]
    public void Handle_WhenPhysicalQuantityNull_ThrowsInvalidOperationException()
    {
        var command = CreateCommand(physicalQuantity: null);

        Assert.That(
            async () => await _handler.Handle(command, CancellationToken.None),
            Throws.InvalidOperationException.With.Message.EqualTo("Physical quantity is required."));
    }

    [Test]
    public void Handle_WhenReasonNull_ThrowsInvalidOperationException()
    {
        var command = CreateCommand(reason: null);

        Assert.That(
            async () => await _handler.Handle(command, CancellationToken.None),
            Throws.InvalidOperationException.With.Message.EqualTo("Adjustment reason is required."));
    }

    // --- Success branch tests ---

    [Test]
    public async Task Handle_PositiveDeltaWithWac_SetsOnHandAndValuesMovement()
    {
        SetProperty(_material, nameof(InventoryItem.OnHandQuantity), 10m);
        SetProperty(_material, nameof(InventoryItem.WeightedAverageCost), 12.3456m);
        var command = CreateCommand(physicalQuantity: 12.5m);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_material.OnHandQuantity, Is.EqualTo(12.5m));
            Assert.That(_material.WeightedAverageCost, Is.EqualTo(12.3456m));
            Assert.That(_material.Movements, Has.Count.EqualTo(1));

            var movement = _material.Movements.Last();
            Assert.That(movement.MovementType, Is.EqualTo(MovementType.Adjustment));
            Assert.That(movement.Quantity, Is.EqualTo(2.5m));
            Assert.That(movement.UnitPrice, Is.EqualTo(12.3456m));
            Assert.That(movement.Amount, Is.EqualTo(30.86m));
        });
    }

    [Test]
    public async Task Handle_PositiveDeltaWithoutWac_LeavesValueNull()
    {
        SetProperty(_material, nameof(InventoryItem.OnHandQuantity), 10m);
        SetProperty(_material, nameof(InventoryItem.WeightedAverageCost), (decimal?)null);
        var command = CreateCommand(physicalQuantity: 12.5m);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_material.OnHandQuantity, Is.EqualTo(12.5m));
            Assert.That(_material.Movements, Has.Count.EqualTo(1));

            var movement = _material.Movements.Last();
            Assert.That(movement.Quantity, Is.EqualTo(2.5m));
            Assert.That(movement.UnitPrice, Is.Null);
            Assert.That(movement.Amount, Is.Null);
        });
    }

    [Test]
    public async Task Handle_NegativeDelta_LeavesValueNullAndWacUnchanged()
    {
        SetProperty(_material, nameof(InventoryItem.OnHandQuantity), 10m);
        SetProperty(_material, nameof(InventoryItem.WeightedAverageCost), 5m);
        var command = CreateCommand(physicalQuantity: 7.25m);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_material.OnHandQuantity, Is.EqualTo(7.25m));
            Assert.That(_material.WeightedAverageCost, Is.EqualTo(5m));
            Assert.That(_material.Movements, Has.Count.EqualTo(1));

            var movement = _material.Movements.Last();
            Assert.That(movement.Quantity, Is.EqualTo(-2.75m));
            Assert.That(movement.UnitPrice, Is.Null);
            Assert.That(movement.Amount, Is.Null);
        });
    }

    [TestCase("8", "8")]
    [TestCase("8", "8.0000")]
    [TestCase("0", "0")]
    public async Task Handle_WhenPhysicalEqualsOnHand_ReturnsAdjustmentNoChange_AndDoesNotWrite(string onHandStr, string physicalStr)
    {
        var onHand = decimal.Parse(onHandStr, CultureInfo.InvariantCulture);
        var physical = decimal.Parse(physicalStr, CultureInfo.InvariantCulture);

        SetProperty(_material, nameof(InventoryItem.OnHandQuantity), onHand);
        var command = CreateCommand(physicalQuantity: physical);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.AdjustmentNoChange));
            Assert.That(_history.Histories, Is.Empty);
            Assert.That(_material.Movements, Is.Empty);
            Assert.That(_material.OnHandQuantity, Is.EqualTo(onHand));
        });
    }

    [Test]
    public async Task Handle_FromNegativeOnHand_SetsAbsoluteCount()
    {
        SetProperty(_material, nameof(InventoryItem.OnHandQuantity), -3m);
        var command = CreateCommand(physicalQuantity: 5m);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_material.OnHandQuantity, Is.EqualTo(5m));
            Assert.That(_material.Movements, Has.Count.EqualTo(1));

            var movement = _material.Movements.Last();
            Assert.That(movement.Quantity, Is.EqualTo(8m));
        });
    }

    [Test]
    public async Task Handle_PhysicalBelowReserved_AllowsNegativeAvailable()
    {
        SetProperty(_material, nameof(InventoryItem.OnHandQuantity), 10m);
        SetProperty(_material, nameof(InventoryItem.ReservedQuantity), 6m);
        var command = CreateCommand(physicalQuantity: 2m);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_material.OnHandQuantity, Is.EqualTo(2m));
            Assert.That(_material.ReservedQuantity, Is.EqualTo(6m));
            Assert.That(_material.MaterialAvailableQuantity, Is.EqualTo(-4m));
        });
    }

    [TestCase("0.0050", "0.00")]
    [TestCase("0.0150", "0.02")]
    public async Task Handle_ValuedAmount_RoundsToEven(string wacStr, string expectedAmountStr)
    {
        var wac = decimal.Parse(wacStr, CultureInfo.InvariantCulture);
        var expectedAmount = decimal.Parse(expectedAmountStr, CultureInfo.InvariantCulture);

        SetProperty(_material, nameof(InventoryItem.OnHandQuantity), 0m);
        SetProperty(_material, nameof(InventoryItem.WeightedAverageCost), wac);
        var command = CreateCommand(physicalQuantity: 1m);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_material.Movements, Has.Count.EqualTo(1));

            var movement = _material.Movements.Last();
            Assert.That(movement.Amount, Is.EqualTo(expectedAmount));
        });
    }

    [Test]
    public async Task Handle_Success_WritesAuditWithActorServerTimeReasonAndClientIp()
    {
        var command = CreateCommand(reason: StockAdjustmentReason.Spoilage);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_history.Histories, Has.Count.EqualTo(1));

            var history = _history.Histories[0];
            Assert.That(history.EntityType, Is.EqualTo(nameof(InventoryItem)));
            Assert.That(history.EntityId, Is.EqualTo(_material.Id));
            Assert.That(history.Action, Is.EqualTo("Update"));
            Assert.That(history.ChangedFields, Is.EqualTo(nameof(InventoryItem.OnHandQuantity)));
            Assert.That(history.ChangedBy, Is.EqualTo(_owner));
            Assert.That(history.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(history.ChangedAt, Is.EqualTo(_clockNow));
            Assert.That(history.Reason, Is.EqualTo("Spoilage"));
            Assert.That(history.ClientIp, Is.EqualTo("192.168.1.100"));

            using var oldDoc = JsonDocument.Parse(history.OldValues!);
            Assert.That(oldDoc.RootElement.TryGetProperty("OnHandQuantity", out _), Is.True);

            using var newDoc = JsonDocument.Parse(history.NewValues!);
            Assert.That(newDoc.RootElement.GetProperty("OnHandQuantity").GetDecimal(), Is.EqualTo(12.5m));
            Assert.That(newDoc.RootElement.GetProperty("AdjustmentMovementId").GetGuid(), Is.EqualTo(_material.Movements.Last().Id));
            Assert.That(newDoc.RootElement.GetProperty("Delta").GetDecimal(), Is.EqualTo(12.5m));
            Assert.That(newDoc.RootElement.GetProperty("Reason").GetString(), Is.EqualTo("Spoilage"));
            Assert.That(newDoc.RootElement.TryGetProperty("UnitPrice", out _), Is.True);
            Assert.That(newDoc.RootElement.TryGetProperty("Amount", out _), Is.True);

            Assert.That(history.OldValues, Does.Not.Contain("192.168.1.100"));
            Assert.That(history.NewValues, Does.Not.Contain("192.168.1.100"));
        });
    }

    [Test]
    public async Task Handle_Success_MovementUsesServerClockStockCorrectionAndTrimmedNote()
    {
        var command = CreateCommand(reason: StockAdjustmentReason.Other, note: "  Found extra bags  ");

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_material.Movements, Has.Count.EqualTo(1));

            var movement = _material.Movements.Last();
            Assert.That(movement.MovementDate, Is.EqualTo(_clockNow));
            Assert.That(movement.SourceType, Is.EqualTo(MovementSourceType.StockCorrection));
            Assert.That(movement.SourceReferenceId, Is.Null);
            Assert.That(movement.Reason, Is.EqualTo("Other"));
            Assert.That(movement.Note, Is.EqualTo("Found extra bags"));
        });
    }

    [Test]
    public async Task Handle_PassesRowVersionAndCancellationTokenToRepositories()
    {
        using var cts = new CancellationTokenSource();
        var token = cts.Token;
        byte[] customRowVersion = [9, 8, 7, 6, 5, 4, 3, 2];
        WithVersion(_material, customRowVersion);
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
