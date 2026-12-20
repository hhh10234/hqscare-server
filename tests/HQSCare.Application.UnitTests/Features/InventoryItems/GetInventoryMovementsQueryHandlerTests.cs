using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InventoryItems.Contracts;
using HQSCare.Application.Features.InventoryItems.Queries.GetInventoryMovements;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.InventoryItems;

[TestFixture]
public class GetInventoryMovementsQueryHandlerTests
{
    private FakeOrchardQueries _orchardQueries = null!;
    private FakeInventoryItemQueries _inventoryItemQueries = null!;
    private FakeCurrentUser _currentUser = null!;
    private Guid _ownerId;
    private Guid _orchardId;
    private Guid _itemId;
    private GetInventoryMovementsQueryHandler _handler = null!;

    [SetUp]
    public void SetUp()
    {
        _ownerId = Guid.NewGuid();
        _orchardId = Guid.NewGuid();
        _itemId = Guid.NewGuid();
        _orchardQueries = new FakeOrchardQueries { OrchardBelongsToOwnerResult = true };
        _inventoryItemQueries = new FakeInventoryItemQueries
        {
            ItemResponse = CreateItemDto(_orchardId, _itemId),
        };
        _currentUser = new FakeCurrentUser(_ownerId);
        _handler = new GetInventoryMovementsQueryHandler(_orchardQueries, _inventoryItemQueries, _currentUser);
    }

    [Test]
    public async Task Handle_OrchardNotOwnedOrMissing_ReturnsOrchardNotFound()
    {
        _orchardQueries.OrchardBelongsToOwnerResult = false;
        var query = new GetInventoryMovementsQuery(_orchardId, _itemId);

        var result = await _handler.Handle(query, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFoundCode));
            Assert.That(_inventoryItemQueries.GetMovementsCallCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task Handle_ItemNotInOrchard_ReturnsItemNotFound()
    {
        _inventoryItemQueries.ItemResponse = null;
        var query = new GetInventoryMovementsQuery(_orchardId, _itemId);

        var result = await _handler.Handle(query, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Code, Is.EqualTo(InventoryItemErrors.NotFoundCode));
            Assert.That(_inventoryItemQueries.GetMovementsCallCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task Handle_NoDates_PassesNullBounds()
    {
        var query = new GetInventoryMovementsQuery(_orchardId, _itemId, FromDate: null, ToDate: null);

        var result = await _handler.Handle(query, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(_inventoryItemQueries.LastMovementsRequest, Is.Not.Null);
        var req = _inventoryItemQueries.LastMovementsRequest!.Value;
        Assert.Multiple(() =>
        {
            Assert.That(req.OrchardId, Is.EqualTo(_orchardId));
            Assert.That(req.ItemId, Is.EqualTo(_itemId));
            Assert.That(req.FromInclusive, Is.Null);
            Assert.That(req.ToExclusive, Is.Null);
        });
    }

    [Test]
    public async Task Handle_WithDates_ConvertsVietnamDaysToUtcBounds()
    {
        var fromDate = new DateOnly(2026, 11, 5);
        var toDate = new DateOnly(2026, 11, 6);
        var query = new GetInventoryMovementsQuery(_orchardId, _itemId, fromDate, toDate);

        var result = await _handler.Handle(query, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(_inventoryItemQueries.LastMovementsRequest, Is.Not.Null);
        var req = _inventoryItemQueries.LastMovementsRequest!.Value;
        var expectedFrom = new DateTimeOffset(2026, 11, 4, 17, 0, 0, TimeSpan.Zero);
        var expectedTo = new DateTimeOffset(2026, 11, 6, 17, 0, 0, TimeSpan.Zero);
        Assert.Multiple(() =>
        {
            Assert.That(req.FromInclusive, Is.EqualTo(expectedFrom));
            Assert.That(req.ToExclusive, Is.EqualTo(expectedTo));
        });
    }

    [Test]
    public async Task Handle_SameDay_CoversExactlyOneVietnamDay()
    {
        var sameDay = new DateOnly(2026, 11, 5);
        var query = new GetInventoryMovementsQuery(_orchardId, _itemId, sameDay, sameDay);

        var result = await _handler.Handle(query, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(_inventoryItemQueries.LastMovementsRequest, Is.Not.Null);
        var req = _inventoryItemQueries.LastMovementsRequest!.Value;
        var expectedFrom = new DateTimeOffset(2026, 11, 4, 17, 0, 0, TimeSpan.Zero);
        var expectedTo = new DateTimeOffset(2026, 11, 5, 17, 0, 0, TimeSpan.Zero);
        Assert.Multiple(() =>
        {
            Assert.That(req.FromInclusive, Is.EqualTo(expectedFrom));
            Assert.That(req.ToExclusive, Is.EqualTo(expectedTo));
        });
    }

    [Test]
    public async Task Handle_OnlyFromDate_LeavesUpperBoundOpen()
    {
        var fromDate = new DateOnly(2026, 11, 5);
        var query = new GetInventoryMovementsQuery(_orchardId, _itemId, FromDate: fromDate, ToDate: null);

        var result = await _handler.Handle(query, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(_inventoryItemQueries.LastMovementsRequest, Is.Not.Null);
        var req = _inventoryItemQueries.LastMovementsRequest!.Value;
        var expectedFrom = new DateTimeOffset(2026, 11, 4, 17, 0, 0, TimeSpan.Zero);
        Assert.Multiple(() =>
        {
            Assert.That(req.FromInclusive, Is.EqualTo(expectedFrom));
            Assert.That(req.ToExclusive, Is.Null);
        });
    }

    [Test]
    public async Task Handle_OnlyToDate_LeavesLowerBoundOpen()
    {
        var toDate = new DateOnly(2026, 11, 6);
        var query = new GetInventoryMovementsQuery(_orchardId, _itemId, FromDate: null, ToDate: toDate);

        var result = await _handler.Handle(query, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(_inventoryItemQueries.LastMovementsRequest, Is.Not.Null);
        var req = _inventoryItemQueries.LastMovementsRequest!.Value;
        var expectedTo = new DateTimeOffset(2026, 11, 6, 17, 0, 0, TimeSpan.Zero);
        Assert.Multiple(() =>
        {
            Assert.That(req.FromInclusive, Is.Null);
            Assert.That(req.ToExclusive, Is.EqualTo(expectedTo));
        });
    }

    [Test]
    public async Task Handle_Success_ReturnsPageFromQueriesAndPassesPaging()
    {
        var movement = new InventoryMovementResponse(
            Guid.NewGuid(),
            MovementType.Receipt,
            new DateTimeOffset(2026, 11, 5, 3, 0, 0, TimeSpan.Zero),
            10m,
            2m,
            null,
            null,
            null,
            50000m,
            100000m,
            MovementSourceType.PrivatePurchase,
            null,
            null,
            null,
            null,
            "Note");
        var expectedPage = new PaginatedList<InventoryMovementResponse>([movement], 1, 3, 7);
        _inventoryItemQueries.MovementsPagedResponse = expectedPage;

        var query = new GetInventoryMovementsQuery(_orchardId, _itemId, PageNumber: 3, PageSize: 7);

        var result = await _handler.Handle(query, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(_inventoryItemQueries.LastMovementsRequest, Is.Not.Null);
        var req = _inventoryItemQueries.LastMovementsRequest!.Value;
        Assert.Multiple(() =>
        {
            Assert.That(result.Value, Is.SameAs(expectedPage));
            Assert.That(req.PageNumber, Is.EqualTo(3));
            Assert.That(req.PageSize, Is.EqualTo(7));
        });
    }

    [Test]
    public async Task Handle_PassesCancellationTokenToQueries()
    {
        using var cts = new CancellationTokenSource();
        var ct = cts.Token;
        var query = new GetInventoryMovementsQuery(_orchardId, _itemId);

        var result = await _handler.Handle(query, ct);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(_inventoryItemQueries.LastMovementsRequest, Is.Not.Null);
        Assert.That(_inventoryItemQueries.LastMovementsRequest!.Value.Ct, Is.EqualTo(ct));
    }

    private static InventoryItemResponse CreateItemDto(Guid orchardId, Guid itemId) =>
        new(
            itemId,
            orchardId,
            InventoryItemType.ConsumableMaterial,
            "Item Name",
            Guid.NewGuid(),
            "Unit Name",
            null,
            null,
            "Package",
            null,
            null,
            1m,
            false,
            10m,
            0m,
            10m,
            0m,
            0m,
            0m,
            null,
            InventoryItemStatus.Active,
            [1, 2, 3, 4, 5, 6, 7, 8]);
}
