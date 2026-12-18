using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InventoryItems.Contracts;
using HQSCare.Application.Features.InventoryItems.Queries.GetInventoryItemsPaged;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.InventoryItems;

[TestFixture]
public class GetInventoryItemsPagedQueryHandlerTests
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

        _orchard = MemberOrchard.Create("Vườn Thử Nghiệm", "Bến Tre");
        _orchard.AssignOwner(_ownerId);
        _orchardRepository = new FakeMemberOrchardRepository();
        _orchardRepository.Orchards.Add(_orchard);

        _inventoryItemQueries = new FakeInventoryItemQueries();
    }

    private GetInventoryItemsPagedQueryHandler CreateHandler() =>
        new(new FakeOrchardQueries { OwnershipOrchards = _orchardRepository.Orchards }, _inventoryItemQueries, _currentUser);

    [Test]
    public async Task WhenOrchardNotFound_ShouldReturnOrchardNotFound()
    {
        var handler = CreateHandler();
        var missingOrchardId = Guid.NewGuid();
        var query = new GetInventoryItemsPagedQuery(missingOrchardId, 1, 20);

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
        var anotherOrchard = MemberOrchard.Create("Vườn Khác", "Tiền Giang");
        anotherOrchard.AssignOwner(anotherOwnerId);
        _orchardRepository.Orchards.Add(anotherOrchard);

        var handler = CreateHandler();
        var query = new GetInventoryItemsPagedQuery(anotherOrchard.Id, 1, 20);

        var result = await handler.Handle(query, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFoundCode));
        });
    }

    [Test]
    public async Task WhenValid_ShouldReturnPagedList()
    {
        var items = new List<InventoryItemResponse>
        {
            new(
                Guid.NewGuid(),
                _orchard.Id,
                InventoryItemType.ConsumableMaterial,
                "Phân NPK",
                Guid.NewGuid(),
                "Bao",
                null,
                null,
                null,
                null,
                null,
                1.0m,
                false,
                0m,
                0m,
                0m,
                0m,
                0m,
                0m,
                null,
                InventoryItemStatus.Active,
                [1, 2, 3, 4, 5, 6, 7, 8])
        };
        _inventoryItemQueries.ItemsPagedResponse = new PaginatedList<InventoryItemResponse>(items, 1, 1, 20);

        var handler = CreateHandler();
        var query = new GetInventoryItemsPagedQuery(_orchard.Id, 1, 20);

        var result = await handler.Handle(query, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.Items, Has.Count.EqualTo(1));
            Assert.That(result.Value.Metadata.TotalCount, Is.EqualTo(1));
        });
    }
}
