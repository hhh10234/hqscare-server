using HQSCare.Application.Features.InventoryItems.DTOs;
using HQSCare.Application.Features.InventoryItems.Queries.GetInventoryItemById;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.InventoryItems;

[TestFixture]
public class GetInventoryItemByIdQueryHandlerTests
{
    private FakeMemberOrchardRepository _orchardRepository = null!;
    private FakeInventoryItemQueries _inventoryItemQueries = null!;
    private FakeCurrentUser _currentUser = null!;
    private Guid _ownerId;
    private MemberOrchard _orchard = null!;

    [SetUp]
    public void SetUp()
    {
        _ownerId = Guid.NewGuid();
        _currentUser = new FakeCurrentUser(_ownerId);

        _orchard = MemberOrchard.Create("VO-01", "Vườn Thử Nghiệm", "Bến Tre");
        _orchard.AssignOwner(_ownerId);
        _orchardRepository = new FakeMemberOrchardRepository();
        _orchardRepository.Orchards.Add(_orchard);

        _inventoryItemQueries = new FakeInventoryItemQueries();
    }

    private GetInventoryItemByIdQueryHandler CreateHandler() =>
        new(_orchardRepository, _inventoryItemQueries, _currentUser);

    [Test]
    public async Task WhenOrchardNotFound_ShouldReturnOrchardNotFound()
    {
        var handler = CreateHandler();
        var missingOrchardId = Guid.NewGuid();
        var query = new GetInventoryItemByIdQuery(missingOrchardId, Guid.NewGuid());

        var result = await handler.Handle(query, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFoundCode));
        });
    }

    [Test]
    public async Task WhenOrchardNotOwnedByCurrentUser_ShouldReturnOrchardNotFound()
    {
        var anotherOwnerId = Guid.NewGuid();
        var anotherOrchard = MemberOrchard.Create("VO-02", "Vườn Khác", "Tiền Giang");
        anotherOrchard.AssignOwner(anotherOwnerId);
        _orchardRepository.Orchards.Add(anotherOrchard);

        var handler = CreateHandler();
        var query = new GetInventoryItemByIdQuery(anotherOrchard.Id, Guid.NewGuid());

        var result = await handler.Handle(query, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFoundCode));
        });
    }

    [Test]
    public async Task WhenItemNotFound_ShouldReturnItemNotFound()
    {
        _inventoryItemQueries.ItemResponse = null;
        var handler = CreateHandler();
        var missingItemId = Guid.NewGuid();
        var query = new GetInventoryItemByIdQuery(_orchard.Id, missingItemId);

        var result = await handler.Handle(query, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(InventoryItemErrors.NotFoundCode));
        });
    }

    [Test]
    public async Task WhenItemExists_ShouldReturnItemDto()
    {
        var itemId = Guid.NewGuid();
        var expectedDto = new InventoryItemDto
        {
            Id = itemId,
            MemberOrchardId = _orchard.Id,
            ItemType = InventoryItemType.ConsumableMaterial,
            ItemName = "Phân NPK",
            StockUnitId = Guid.NewGuid(),
            StockUnitCode = "BAO",
            StockUnitName = "Bao",
            ConversionFactor = 1.0m,
            OnHandQuantity = 10m,
            ReservedQuantity = 2m,
            AvailableQuantity = 8m,
            MaterialAvailableQuantity = 8m,
            Status = InventoryItemStatus.Active,
            RowVersion = "AAAAAAAAB9M="
        };
        _inventoryItemQueries.ItemResponse = expectedDto;

        var handler = CreateHandler();
        var query = new GetInventoryItemByIdQuery(_orchard.Id, itemId);

        var result = await handler.Handle(query, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.Id, Is.EqualTo(itemId));
            Assert.That(result.Value.ItemName, Is.EqualTo("Phân NPK"));
        });
    }
}
