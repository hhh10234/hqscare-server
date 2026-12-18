using HQSCare.Application.Features.InventoryItems.Commands.CreateLocalTool;
using HQSCare.Application.Features.InventoryItems.Common;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.InventoryItems;

[TestFixture]
public class CreateLocalToolCommandHandlerTests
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
        _clientIpProvider = new FakeClientIpProvider("198.51.100.42");

        _orchard = MemberOrchard.Create("Vườn Thử Nghiệm", "Bến Tre");
        _orchard.AssignOwner(_ownerId);
        _orchardRepository = new FakeMemberOrchardRepository();
        _orchardRepository.Orchards.Add(_orchard);

        _unit = Unit.Create("CAI", "Cái");
        _unitRepository = new FakeUnitRepository();
        _unitRepository.Units.Add(_unit);

        _itemRepository = new FakeInventoryItemRepository();
        _historyRepository = new FakeChangeHistoryRepository();
    }

    private CreateLocalToolCommandHandler CreateHandler() =>
        new(new LocalInventoryItemCreation(_orchardRepository, _unitRepository, _itemRepository,
            _historyRepository, _currentUser, _clientIpProvider, TimeProvider.System));

    [Test]
    public async Task WhenOrchardNotFound_ShouldReturnOrchardNotFound()
    {
        var handler = CreateHandler();
        var missingOrchardId = Guid.NewGuid();
        var command = new CreateLocalToolCommand(missingOrchardId, "Kéo", _unit.Id);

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
        var anotherOrchard = MemberOrchard.Create("Vườn Khác", "Tiền Giang");
        anotherOrchard.AssignOwner(anotherOwnerId);
        _orchardRepository.Orchards.Add(anotherOrchard);

        var handler = CreateHandler();
        var command = new CreateLocalToolCommand(anotherOrchard.Id, "Kéo", _unit.Id);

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
        var command = new CreateLocalToolCommand(_orchard.Id, "Kéo", missingUnitId);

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
        var command = new CreateLocalToolCommand(_orchard.Id, "Kéo", _unit.Id);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(InventoryItemErrors.StockUnitInactiveCode));
        });
    }

    [Test]
    public async Task WhenFactoryRejectsBlankName_ShouldReturnErrorWithoutWrites()
    {
        var handler = CreateHandler();
        var command = new CreateLocalToolCommand(_orchard.Id, "   ", _unit.Id);

        var result = await handler.Handle(command, TestContext.CurrentContext.CancellationToken);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.ItemNameRequired));
            Assert.That(_itemRepository.Items, Is.Empty);
            Assert.That(_historyRepository.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task WhenValid_ShouldCreateToolAndRecordAuditWithClientIpInColumn()
    {
        var handler = CreateHandler();
        var command = new CreateLocalToolCommand(
            _orchard.Id,
            "Kéo cắt cành chuyên dụng",
            _unit.Id);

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
            Assert.That(createdItem.ItemType, Is.EqualTo(InventoryItemType.ReusableTool));
            Assert.That(createdItem.ItemName, Is.EqualTo("Kéo cắt cành chuyên dụng"));
            Assert.That(createdItem.StockUnitId, Is.EqualTo(_unit.Id));
            Assert.That(createdItem.ConversionFactor, Is.EqualTo(1.0m));
            Assert.That(createdItem.PurchasePackage, Is.Null);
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
            Assert.That(audit.ClientIp, Is.EqualTo("198.51.100.42"));
            Assert.That(audit.NewValues, Does.Not.Contain("198.51.100.42"), "Client IP must not be embedded into JSON metadata.");
        });

        var dto = result.Value;
        Assert.Multiple(() =>
        {
            Assert.That(dto.Id, Is.EqualTo(createdItem.Id));
            Assert.That(dto.ItemName, Is.EqualTo("Kéo cắt cành chuyên dụng"));
            Assert.That(dto.StockUnitCode, Is.EqualTo(_unit.Code));
            Assert.That(dto.StockUnitName, Is.EqualTo(_unit.Name));
            Assert.That(dto.RowVersion, Is.Not.Null);
        });
    }

    [Test]
    public async Task WhenActiveItemWithSameNormalizedNameExists_ShouldReturnDuplicateName()
    {
        var existingMaterial = InventoryItem.CreateConsumableMaterial(_orchard.Id, "keo", _unit.Id).Value;
        _itemRepository.Items.Add(existingMaterial);
        var handler = CreateHandler();
        var countBefore = _itemRepository.Items.Count;
        var command = new CreateLocalToolCommand(_orchard.Id, " KEO ", _unit.Id);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(InventoryItemErrors.DuplicateName.Code));
            Assert.That(_itemRepository.Items, Has.Count.EqualTo(countBefore));
            Assert.That(_historyRepository.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task WhenOnlyRetiredItemHasSameName_ShouldSucceed()
    {
        var retiredTool = InventoryItem.CreateReusableTool(_orchard.Id, "Keo", _unit.Id).Value;
        retiredTool.Retire();
        _itemRepository.Items.Add(retiredTool);
        var handler = CreateHandler();
        var command = new CreateLocalToolCommand(_orchard.Id, "Keo", _unit.Id);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_itemRepository.Items, Has.Count.EqualTo(2));
            Assert.That(_historyRepository.Histories, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task WhenOrchardNotOwned_ShouldReturnOrchardNotFoundBeforeNameCheck()
    {
        var otherOrchard = MemberOrchard.Create("Other Orchard", "Tien Giang");
        otherOrchard.AssignOwner(Guid.NewGuid());
        _orchardRepository.Orchards.Add(otherOrchard);
        var existingInOther = InventoryItem.CreateConsumableMaterial(otherOrchard.Id, "Keo", _unit.Id).Value;
        _itemRepository.Items.Add(existingInOther);

        var handler = CreateHandler();
        var countBefore = _itemRepository.Items.Count;
        var command = new CreateLocalToolCommand(otherOrchard.Id, "Keo", _unit.Id);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFoundCode));
            Assert.That(_itemRepository.Items, Has.Count.EqualTo(countBefore));
            Assert.That(_historyRepository.Histories, Is.Empty);
        });
    }
}
