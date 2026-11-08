using HQSCare.Application.Features.InventoryItems.Commands.CreateLocalMaterial;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.InventoryItems;

[TestFixture]
public class CreateLocalMaterialCommandHandlerTests
{
    private FakeMemberOrchardRepository _orchardRepository = null!;
    private FakeUnitRepository _unitRepository = null!;
    private FakeInventoryItemRepository _itemRepository = null!;
    private FakeChangeHistoryRepository _historyRepository = null!;
    private FakeCurrentUser _currentUser = null!;
    private FakeClientIpProvider _clientIpProvider = null!;
    private Guid _ownerId;
    private MemberOrchard _orchard = null!;
    private Unit _unit = null!;

    [SetUp]
    public void SetUp()
    {
        _ownerId = Guid.NewGuid();
        _currentUser = new FakeCurrentUser(_ownerId);
        _clientIpProvider = new FakeClientIpProvider("203.0.113.195");

        _orchard = MemberOrchard.Create("VO-01", "Vườn Thử Nghiệm", "Bến Tre");
        _orchard.AssignOwner(_ownerId);
        _orchardRepository = new FakeMemberOrchardRepository();
        _orchardRepository.Orchards.Add(_orchard);

        _unit = Unit.Create("BAO", "Bao 50kg");
        _unitRepository = new FakeUnitRepository();
        _unitRepository.Units.Add(_unit);

        _itemRepository = new FakeInventoryItemRepository();
        _historyRepository = new FakeChangeHistoryRepository();
    }

    private CreateLocalMaterialCommandHandler CreateHandler() =>
        new(
            _orchardRepository,
            _unitRepository,
            _itemRepository,
            _historyRepository,
            _currentUser,
            _clientIpProvider,
            TimeProvider.System);

    [Test]
    public async Task WhenOrchardNotFound_ShouldReturnOrchardNotFound()
    {
        var handler = CreateHandler();
        var missingOrchardId = Guid.NewGuid();
        var command = new CreateLocalMaterialCommand(missingOrchardId, "NPK", _unit.Id, 1.0m, null);

        var result = await handler.Handle(command, CancellationToken.None);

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
        var command = new CreateLocalMaterialCommand(anotherOrchard.Id, "NPK", _unit.Id, 1.0m, null);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFoundCode));
        });
    }

    [Test]
    public async Task WhenUnitNotFound_ShouldReturnUnitNotFound()
    {
        var handler = CreateHandler();
        var missingUnitId = Guid.NewGuid();
        var command = new CreateLocalMaterialCommand(_orchard.Id, "NPK", missingUnitId, 1.0m, null);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(UnitErrors.NotFoundCode));
        });
    }

    [Test]
    public async Task WhenUnitIsInactive_ShouldReturnStockUnitInactive()
    {
        _unit.Retire();
        var handler = CreateHandler();
        var command = new CreateLocalMaterialCommand(_orchard.Id, "NPK", _unit.Id, 1.0m, null);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(InventoryItemErrors.StockUnitInactiveCode));
        });
    }

    [Test]
    public async Task WhenValid_ShouldCreateMaterialAndRecordAuditWithClientIpInColumn()
    {
        var handler = CreateHandler();
        var command = new CreateLocalMaterialCommand(
            _orchard.Id,
            "Phân hữu cơ vi sinh",
            _unit.Id,
            1.5000m,
            "Bao 25kg");

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_itemRepository.Items, Has.Count.EqualTo(1));
            Assert.That(_historyRepository.Histories, Has.Count.EqualTo(1));
        });

        var createdItem = _itemRepository.Items[0];
        Assert.Multiple(() =>
        {
            Assert.That(createdItem.MemberOrchardId, Is.EqualTo(_orchard.Id));
            Assert.That(createdItem.ItemType, Is.EqualTo(InventoryItemType.ConsumableMaterial));
            Assert.That(createdItem.ItemName, Is.EqualTo("Phân hữu cơ vi sinh"));
            Assert.That(createdItem.StockUnitId, Is.EqualTo(_unit.Id));
            Assert.That(createdItem.ConversionFactor, Is.EqualTo(1.5000m));
            Assert.That(createdItem.PurchasePackage, Is.EqualTo("Bao 25kg"));
            Assert.That(createdItem.OnHandQuantity, Is.EqualTo(0m));
            Assert.That(createdItem.ReservedQuantity, Is.EqualTo(0m));
            Assert.That(createdItem.AvailableQuantity, Is.EqualTo(0m));
            Assert.That(createdItem.WeightedAverageCost, Is.Null);
            Assert.That(createdItem.Status, Is.EqualTo(InventoryItemStatus.Active));
            Assert.That(createdItem.InputProductId, Is.Null);
            Assert.That(createdItem.Movements, Is.Empty);
        });

        var audit = _historyRepository.Histories[0];
        Assert.Multiple(() =>
        {
            Assert.That(audit.EntityType, Is.EqualTo("InventoryItem"));
            Assert.That(audit.EntityId, Is.EqualTo(createdItem.Id));
            Assert.That(audit.Action, Is.EqualTo("Create"));
            Assert.That(audit.ChangedBy, Is.EqualTo(_ownerId));
            Assert.That(audit.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(audit.ClientIp, Is.EqualTo("203.0.113.195"));
            Assert.That(audit.NewValues, Does.Not.Contain("203.0.113.195"), "Client IP must not be embedded into JSON metadata.");
        });

        var dto = result.Value;
        Assert.Multiple(() =>
        {
            Assert.That(dto.Id, Is.EqualTo(createdItem.Id));
            Assert.That(dto.ItemName, Is.EqualTo("Phân hữu cơ vi sinh"));
            Assert.That(dto.StockUnitCode, Is.EqualTo(_unit.Code));
            Assert.That(dto.StockUnitName, Is.EqualTo(_unit.Name));
            Assert.That(dto.RowVersion, Is.Not.Null);
        });
    }
}
