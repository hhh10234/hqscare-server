using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InventoryItems;
using HQSCare.Application.Features.InventoryItems.Commands.CreateInventoryItem;
using HQSCare.Application.Features.InventoryItems.Commands.UpdateInventoryItem;
using HQSCare.Application.Features.InventoryItems.Commands.UpdateInventoryItemStatus;
using HQSCare.Application.Features.InventoryItems.Contracts;
using HQSCare.Application.Features.InventoryItems.Queries.GetInventoryItem;
using HQSCare.Application.Features.InventoryItems.Queries.GetInventoryItems;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Application.UnitTests.Features.InputCoordination;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;
using HQSCare.Application.Features.InventoryItems.Common;

namespace HQSCare.Application.UnitTests.Features.InventoryItems;

[TestFixture]
public class InventoryItemCommandTests
{
    private static readonly byte[] Version = [1, 2, 3, 4, 5, 6, 7, 8];
    private static readonly byte[] StaleVersion = [8, 7, 6, 5, 4, 3, 2, 1];

    private FakeMemberOrchardRepository _orchards = null!;
    private FakeInventoryItemRepository _items = null!;
    private FakeUnitRepository _units = null!;
    private FakeInputProductRepository _products = null!;
    private FakeChangeHistoryRepository _history = null!;
    private FakeTimeProvider _clock = null!;
    private Guid _owner;
    private MemberOrchard _orchard = null!;
    private Unit _kilogram = null!;
    private Unit _bottle = null!;
    private InputProduct _urea = null!;
    private InventoryItem _material = null!;
    private CreateInventoryItemCommandHandler _create = null!;
    private UpdateInventoryItemCommandHandler _update = null!;
    private UpdateInventoryItemStatusCommandHandler _status = null!;

    [SetUp]
    public void SetUp()
    {
        _owner = Guid.NewGuid();
        _orchards = new FakeMemberOrchardRepository();
        _items = new FakeInventoryItemRepository();
        _units = new FakeUnitRepository();
        _products = new FakeInputProductRepository();
        _history = new FakeChangeHistoryRepository();
        _clock = new FakeTimeProvider(new DateTimeOffset(2026, 11, 6, 8, 0, 0, TimeSpan.Zero));

        _orchard = MemberOrchard.Create("Orchard one", "Ben Tre", ownerId: _owner);
        _orchards.Orchards.Add(_orchard);
        _kilogram = Unit.Create("KG", "Kilogram");
        _bottle = Unit.Create("BOTTLE", "Bottle");
        _units.Items.AddRange([_kilogram, _bottle]);
        _urea = InputProduct.Create("Urea 46%", "Fertilizer", "Bag 50 kg", null, "Maker A", null);
        _products.Items.Add(_urea);
        _material = WithVersion(Valid(InventoryItem.CreateConsumableMaterial(_orchard.Id, "Potash", _kilogram.Id)));
        _items.Items.Add(_material);

        var currentUser = new FakeCurrentUser(_owner);
        var resolver = new ConsumptionUnitResolver();
        _create = new(_orchards, _items, _units, _products, _history, currentUser, _clock, resolver);
        _update = new(_orchards, _items, _units, _products, _history, currentUser, _clock, resolver);
        _status = new(_orchards, _items, _history, currentUser, _clock);
    }

    private static T Valid<T>(Result<T> result)
    {
        Assert.That(result.IsSuccess, Is.True, "Test fixture must be valid.");
        return result.Value;
    }

    private static InventoryItem WithVersion(InventoryItem item)
    {
        typeof(InventoryItem).GetProperty(nameof(InventoryItem.RowVersion))!.SetValue(item, Version.ToArray());
        return item;
    }

    private CreateInventoryItemCommand CreateOf(
        InventoryItemType type = InventoryItemType.ConsumableMaterial,
        Guid? unitId = null,
        Guid? productId = null,
        Guid? packageUnitId = null,
        decimal? factor = null,
        Guid? orchardId = null) =>
        new(orchardId ?? _orchard.Id, type, " Urea for trees ", unitId ?? _kilogram.Id, productId, packageUnitId, factor);

    private UpdateInventoryItemCommand UpdateOf(
        InventoryItem? item = null,
        string name = "Potash",
        Guid? unitId = null,
        Guid? productId = null,
        Guid? packageUnitId = null,
        decimal? factor = null,
        byte[]? version = null,
        Guid? orchardId = null)
    {
        var target = item ?? _material;
        return new(orchardId ?? _orchard.Id, target.Id, name, unitId ?? target.StockUnitId, productId, packageUnitId, factor,
            version ?? Version);
    }

    [Test]
    public async Task Create_LocalMaterialWithoutFactor_UsesFactorOneAndRecordsActorHistory()
    {
        var result = await _create.Handle(CreateOf(), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        var item = _items.Items.Single(i => i.Id == result.Value.Id);
        var history = _history.Entries.Single();
        Assert.Multiple(() =>
        {
            Assert.That(item.MemberOrchardId, Is.EqualTo(_orchard.Id));
            Assert.That(item.ItemType, Is.EqualTo(InventoryItemType.ConsumableMaterial));
            Assert.That(item.ItemName, Is.EqualTo("Urea for trees"));
            Assert.That(item.InputProductId, Is.Null);
            Assert.That(item.ConversionFactor, Is.EqualTo(1m));
            Assert.That(item.OnHandQuantity, Is.EqualTo(0m));
            Assert.That(item.WeightedAverageCost, Is.Null);
            Assert.That(item.Status, Is.EqualTo(InventoryItemStatus.Active));
            Assert.That(history.EntityType, Is.EqualTo(nameof(InventoryItem)));
            Assert.That(history.EntityId, Is.EqualTo(item.Id));
            Assert.That(history.Action, Is.EqualTo("Create"));
            Assert.That(history.ChangedBy, Is.EqualTo(_owner));
            Assert.That(history.ActorType, Is.EqualTo(ActorType.User));
        });
    }

    [Test]
    public async Task Create_MaterialMappedToActiveProduct_StoresMappingAndFactor()
    {
        var result = await _create.Handle(
            CreateOf(productId: _urea.Id, factor: 50m), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        var item = _items.Items.Single(i => i.Id == result.Value.Id);
        Assert.Multiple(() =>
        {
            Assert.That(item.InputProductId, Is.EqualTo(_urea.Id));
            Assert.That(item.PurchasePackage, Is.Null);
            Assert.That(item.ConversionFactor, Is.EqualTo(50m));
        });
    }

    [Test]
    public async Task Create_ToolWithoutPurchaseDetails_Succeeds()
    {
        var result = await _create.Handle(CreateOf(type: InventoryItemType.ReusableTool, factor: 1m), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        var item = _items.Items.Single(i => i.Id == result.Value.Id);
        Assert.Multiple(() =>
        {
            Assert.That(item.ItemType, Is.EqualTo(InventoryItemType.ReusableTool));
            Assert.That(item.InputProductId, Is.Null);
            Assert.That(item.PurchasePackage, Is.Null);
            Assert.That(item.ConversionFactor, Is.EqualTo(1m));
        });
    }

    [TestCase(true, false, null)]
    [TestCase(false, true, null)]
    [TestCase(false, false, 10)]
    public async Task Create_ToolWithPurchaseDetails_ReturnsInvalidItemTypeWithoutWriting(
        bool withProduct, bool withPackageUnit, decimal? factor)
    {
        var result = await _create.Handle(
            CreateOf(type: InventoryItemType.ReusableTool, productId: withProduct ? _urea.Id : null,
                packageUnitId: withPackageUnit ? Guid.NewGuid() : null, factor: factor),
            CancellationToken.None);

        AssertFailureWithoutWrite(result, InventoryItemErrors.InvalidItemType.Code, expectedItems: 1);
    }

    [Test]
    public async Task Create_WhenOrchardBelongsToAnotherOwner_ReturnsOrchardNotFound()
    {
        var other = MemberOrchard.Create("Orchard two", "Ben Tre", ownerId: Guid.NewGuid());
        _orchards.Orchards.Add(other);

        var result = await _create.Handle(CreateOf(orchardId: other.Id), CancellationToken.None);

        AssertFailureWithoutWrite(result, MemberOrchardErrors.NotFound(other.Id).Code, expectedItems: 1);
    }

    [Test]
    public async Task Create_WhenOrchardMissing_ReturnsOrchardNotFound()
    {
        var result = await _create.Handle(CreateOf(orchardId: Guid.NewGuid()), CancellationToken.None);

        AssertFailureWithoutWrite(result, MemberOrchardErrors.NotFound(Guid.Empty).Code, expectedItems: 1);
    }

    [Test]
    public async Task Create_WhenUnitMissing_ReturnsUnitNotFound()
    {
        var result = await _create.Handle(CreateOf(unitId: Guid.NewGuid()), CancellationToken.None);

        AssertFailureWithoutWrite(result, UnitErrors.NotFound(Guid.Empty).Code, expectedItems: 1);
    }

    [Test]
    public async Task Create_WhenUnitInactive_ReturnsStockUnitInactive()
    {
        Assert.That(_bottle.Retire().IsSuccess, Is.True);

        var result = await _create.Handle(CreateOf(unitId: _bottle.Id), CancellationToken.None);

        AssertFailureWithoutWrite(result, InventoryItemErrors.StockUnitInactive.Code, expectedItems: 1);
    }

    [Test]
    public async Task Create_WhenProductMissing_ReturnsInputProductNotFound()
    {
        var result = await _create.Handle(CreateOf(productId: Guid.NewGuid()), CancellationToken.None);

        AssertFailureWithoutWrite(result, InputProductErrors.NotFound(Guid.Empty).Code, expectedItems: 1);
    }

    [Test]
    public async Task Create_WhenProductInactive_ReturnsInputProductInactive()
    {
        Assert.That(_urea.Retire().IsSuccess, Is.True);

        var result = await _create.Handle(CreateOf(productId: _urea.Id), CancellationToken.None);

        AssertFailureWithoutWrite(result, InventoryItemErrors.InputProductInactive.Code, expectedItems: 1);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Create_WhenProductAlreadyMappedInOrchard_ReturnsProductAlreadyMapped(bool mappedItemRetired)
    {
        var mapped = Valid(InventoryItem.CreateConsumableMaterial(_orchard.Id, "Urea", _kilogram.Id, 50m, _urea.Id));
        if (mappedItemRetired)
        {
            Assert.That(mapped.Retire().IsSuccess, Is.True);
        }

        _items.Items.Add(mapped);

        var result = await _create.Handle(CreateOf(productId: _urea.Id), CancellationToken.None);

        AssertFailureWithoutWrite(result, InventoryItemErrors.ProductAlreadyMapped.Code, expectedItems: 2);
    }

    [Test]
    public async Task Create_WhenProductMappedOnlyInAnotherOrchard_Succeeds()
    {
        _items.Items.Add(Valid(InventoryItem.CreateConsumableMaterial(Guid.NewGuid(), "Urea", _kilogram.Id, 50m, _urea.Id)));

        var result = await _create.Handle(CreateOf(productId: _urea.Id), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
    }

    [Test]
    public async Task Create_WithPackageUnit_StoresPackageUnit()
    {
        var result = await _create.Handle(
            CreateOf(packageUnitId: _bottle.Id, factor: 25m), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        var item = _items.Items.Single(i => i.Id == result.Value.Id);
        var history = _history.Entries.Single();
        Assert.Multiple(() =>
        {
            Assert.That(item.PurchasePackageUnitId, Is.EqualTo(_bottle.Id));
            Assert.That(item.ConversionFactor, Is.EqualTo(25m));
            Assert.That(history.NewValues, Does.Contain(_bottle.Id.ToString()));
        });
    }

    [Test]
    public async Task Create_PackageUnitMissing_ReturnsUnitNotFound()
    {
        var missing = Guid.NewGuid();

        var result = await _create.Handle(
            CreateOf(packageUnitId: missing, factor: 25m), CancellationToken.None);

        AssertFailureWithoutWrite(result, UnitErrors.NotFound(missing).Code, expectedItems: 1);
    }

    [Test]
    public async Task Create_PackageUnitInactive_ReturnsPackageUnitInactive()
    {
        Assert.That(_bottle.Retire().IsSuccess, Is.True);

        var result = await _create.Handle(
            CreateOf(packageUnitId: _bottle.Id, factor: 25m), CancellationToken.None);

        AssertFailureWithoutWrite(result, InventoryItemErrors.PackageUnitInactive.Code, expectedItems: 1);
    }

    [Test]
    public async Task Create_DuplicateActiveName_ReturnsDuplicateName()
    {
        _items.Items.Add(WithVersion(Valid(
            InventoryItem.CreateConsumableMaterial(_orchard.Id, "urea FOR trees", _kilogram.Id))));

        var result = await _create.Handle(CreateOf(), CancellationToken.None);

        AssertFailureWithoutWrite(result, InventoryItemErrors.DuplicateName.Code, expectedItems: 2);
    }

    [Test]
    public async Task Create_DuplicateNameOfRetiredItem_Succeeds()
    {
        var retired = WithVersion(Valid(
            InventoryItem.CreateConsumableMaterial(_orchard.Id, "urea FOR trees", _kilogram.Id)));
        Assert.That(retired.Retire().IsSuccess, Is.True);
        _items.Items.Add(retired);

        var result = await _create.Handle(CreateOf(), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_items.Items, Has.Count.EqualTo(3));
        });
    }

    [Test]
    public async Task Create_DuplicateNameInAnotherOrchard_Succeeds()
    {
        var otherOrchard = MemberOrchard.Create("Orchard two", "Ben Tre", ownerId: _owner);
        _orchards.Orchards.Add(otherOrchard);
        _items.Items.Add(WithVersion(Valid(
            InventoryItem.CreateConsumableMaterial(otherOrchard.Id, "Urea for trees", _kilogram.Id))));

        var result = await _create.Handle(CreateOf(), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
    }

    [Test]
    public async Task Create_WhenOrchardBelongsToAnotherOwner_DoesNotLookUpUnitsOrNames()
    {
        var other = MemberOrchard.Create("Orchard two", "Ben Tre", ownerId: Guid.NewGuid());
        _orchards.Orchards.Add(other);

        var result = await _create.Handle(
            CreateOf(orchardId: other.Id, packageUnitId: _bottle.Id, factor: 25m), CancellationToken.None);

        AssertFailureWithoutWrite(result, MemberOrchardErrors.NotFound(other.Id).Code, expectedItems: 1);
        Assert.Multiple(() =>
        {
            Assert.That(_units.GetByIdCount, Is.EqualTo(0));
            Assert.That(_items.NameQueryCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task Update_WhenValid_AppliesChangesAndRecordsChangedFields()
    {
        var result = await _update.Handle(
            UpdateOf(name: " Potash 60% ", unitId: _bottle.Id, productId: _urea.Id, factor: 25m),
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        var history = _history.Entries.Single();
        Assert.Multiple(() =>
        {
            Assert.That(_material.ItemName, Is.EqualTo("Potash 60%"));
            Assert.That(_material.StockUnitId, Is.EqualTo(_bottle.Id));
            Assert.That(_material.InputProductId, Is.EqualTo(_urea.Id));
            Assert.That(_material.PurchasePackage, Is.Null);
            Assert.That(_material.ConversionFactor, Is.EqualTo(25m));
            Assert.That(_items.LastVersion, Is.EqualTo(Version));
            Assert.That(history.Action, Is.EqualTo("Update"));
            Assert.That(history.ChangedBy, Is.EqualTo(_owner));
            Assert.That(history.ChangedFields,
                Is.EqualTo("ItemName,StockUnitId,InputProductId,ConversionFactor"));
        });
    }

    [Test]
    public async Task Update_WhenNothingChanges_SucceedsWithoutHistory()
    {
        var result = await _update.Handle(UpdateOf(), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_history.Entries, Is.Empty);
        });
    }

    [Test]
    public async Task Update_WhenOrchardBelongsToAnotherOwner_ReturnsOrchardNotFound()
    {
        var other = MemberOrchard.Create("Orchard two", "Ben Tre", ownerId: Guid.NewGuid());
        _orchards.Orchards.Add(other);

        var result = await _update.Handle(UpdateOf(name: "Renamed", orchardId: other.Id), CancellationToken.None);

        AssertFailureKeepsItem(result, MemberOrchardErrors.NotFound(other.Id).Code);
    }

    [Test]
    public async Task Update_WhenItemBelongsToAnotherOrchard_ReturnsItemNotFound()
    {
        var otherOrchard = MemberOrchard.Create("Orchard three", "Ben Tre", ownerId: _owner);
        _orchards.Orchards.Add(otherOrchard);

        var result = await _update.Handle(UpdateOf(name: "Renamed", orchardId: otherOrchard.Id), CancellationToken.None);

        AssertFailureKeepsItem(result, InventoryItemErrors.NotFoundCode);
    }

    [Test]
    public async Task Update_WhenItemMissing_ReturnsItemNotFound()
    {
        var missing = WithVersion(Valid(InventoryItem.CreateConsumableMaterial(_orchard.Id, "Ghost", _kilogram.Id)));

        var result = await _update.Handle(UpdateOf(item: missing), CancellationToken.None);

        AssertFailureKeepsItem(result, InventoryItemErrors.NotFoundCode);
    }

    [Test]
    public async Task Update_WhenVersionIsStale_ReturnsConcurrencyConflict()
    {
        var result = await _update.Handle(UpdateOf(name: "Renamed", version: StaleVersion), CancellationToken.None);

        AssertFailureKeepsItem(result, CommonErrors.ConcurrencyConflict.Code);
    }

    [Test]
    public async Task Update_WhenItemRetired_ReturnsItemRetiredBeforeCheckingTheNewUnit()
    {
        Assert.That(_material.Retire().IsSuccess, Is.True);
        Assert.That(_bottle.Retire().IsSuccess, Is.True);

        var result = await _update.Handle(UpdateOf(name: "Renamed", unitId: _bottle.Id), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Code, Is.EqualTo(InventoryItemErrors.ItemRetired.Code));
            Assert.That(_history.Entries, Is.Empty);
        });
    }

    [Test]
    public async Task Update_ChangeUnitWhenItemHasMovements_ReturnsUnitCannotBeChanged()
    {
        _items.ItemsWithMovements.Add(_material.Id);

        var result = await _update.Handle(UpdateOf(unitId: _bottle.Id), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Code, Is.EqualTo(InventoryItemErrors.UnitCannotBeChanged.Code));
            Assert.That(_material.StockUnitId, Is.EqualTo(_kilogram.Id));
            Assert.That(_history.Entries, Is.Empty);
        });
    }

    [Test]
    public async Task Update_OtherFieldsWhenItemHasMovements_Succeeds()
    {
        _items.ItemsWithMovements.Add(_material.Id);

        var result = await _update.Handle(UpdateOf(name: "Potash 60%", factor: 2m), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
    }

    [Test]
    public async Task Update_ChangeUnitToInactiveUnit_ReturnsStockUnitInactive()
    {
        Assert.That(_bottle.Retire().IsSuccess, Is.True);

        var result = await _update.Handle(UpdateOf(unitId: _bottle.Id), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Code, Is.EqualTo(InventoryItemErrors.StockUnitInactive.Code));
            Assert.That(_history.Entries, Is.Empty);
        });
    }

    [Test]
    public async Task Update_ChangeUnitToMissingUnit_ReturnsUnitNotFound()
    {
        var result = await _update.Handle(UpdateOf(unitId: Guid.NewGuid()), CancellationToken.None);

        Assert.That(result.Error.Code, Is.EqualTo(UnitErrors.NotFound(Guid.Empty).Code));
    }

    [Test]
    public async Task Update_KeepingAUnitThatBecameInactive_Succeeds()
    {
        Assert.That(_kilogram.Retire().IsSuccess, Is.True);

        var result = await _update.Handle(UpdateOf(name: "Potash 60%"), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
    }

    [Test]
    public async Task Update_KeepingAProductThatBecameInactive_Succeeds()
    {
        var mapped = WithVersion(
            Valid(InventoryItem.CreateConsumableMaterial(_orchard.Id, "Urea", _kilogram.Id, 50m, _urea.Id)));
        _items.Items.Add(mapped);
        Assert.That(_urea.Retire().IsSuccess, Is.True);

        var result = await _update.Handle(
            UpdateOf(item: mapped, name: "Urea renamed", productId: _urea.Id, factor: 50m),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(mapped.InputProductId, Is.EqualTo(_urea.Id));
        });
    }

    [Test]
    public async Task Update_ChangeToInactiveProduct_ReturnsInputProductInactive()
    {
        Assert.That(_urea.Retire().IsSuccess, Is.True);

        var result = await _update.Handle(UpdateOf(productId: _urea.Id), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Code, Is.EqualTo(InventoryItemErrors.InputProductInactive.Code));
            Assert.That(_history.Entries, Is.Empty);
        });
    }

    [Test]
    public async Task Update_ChangeToMissingProduct_ReturnsInputProductNotFound()
    {
        var result = await _update.Handle(UpdateOf(productId: Guid.NewGuid()), CancellationToken.None);

        Assert.That(result.Error.Code, Is.EqualTo(InputProductErrors.NotFound(Guid.Empty).Code));
    }

    [Test]
    public async Task Update_ChangeToProductMappedByAnotherItem_ReturnsProductAlreadyMapped()
    {
        _items.Items.Add(Valid(InventoryItem.CreateConsumableMaterial(_orchard.Id, "Urea", _kilogram.Id, 50m, _urea.Id)));

        var result = await _update.Handle(UpdateOf(productId: _urea.Id), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Code, Is.EqualTo(InventoryItemErrors.ProductAlreadyMapped.Code));
            Assert.That(_history.Entries, Is.Empty);
        });
    }

    [Test]
    public async Task Update_ToolWithProductMapping_ReturnsInvalidItemType()
    {
        var tool = WithVersion(Valid(InventoryItem.CreateReusableTool(_orchard.Id, "Pruning shears", _kilogram.Id)));
        _items.Items.Add(tool);

        var result = await _update.Handle(
            UpdateOf(item: tool, name: "Pruning shears", productId: _urea.Id), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Code, Is.EqualTo(InventoryItemErrors.InvalidItemType.Code));
            Assert.That(tool.InputProductId, Is.Null);
        });
    }

    [Test]
    public async Task Update_SetsPackageUnitAndRecordsChangedField()
    {
        var result = await _update.Handle(
            UpdateOf(packageUnitId: _bottle.Id, factor: 25m), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        var history = _history.Entries.Single();
        Assert.Multiple(() =>
        {
            Assert.That(_material.PurchasePackageUnitId, Is.EqualTo(_bottle.Id));
            Assert.That(history.ChangedFields, Is.EqualTo("PurchasePackageUnitId,ConversionFactor"));
        });
    }

    [Test]
    public async Task Update_FactorChangedAfterReceipt_ReturnsConversionFactorLocked()
    {
        _items.ItemsWithReceipts.Add(_material.Id);

        var result = await _update.Handle(
            UpdateOf(packageUnitId: _bottle.Id, factor: 25m), CancellationToken.None);

        AssertFailureKeepsItem(result, InventoryItemErrors.ConversionFactorLocked.Code);
        Assert.Multiple(() =>
        {
            Assert.That(_material.ConversionFactor, Is.EqualTo(1m));
            Assert.That(_material.PurchasePackageUnitId, Is.Null);
        });
    }

    [Test]
    public async Task Update_FactorUnchanged_DoesNotQueryReceipts()
    {
        _items.ItemsWithReceipts.Add(_material.Id);

        var result = await _update.Handle(
            UpdateOf(packageUnitId: _bottle.Id, factor: 1m), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_items.ReceiptQueryCount, Is.EqualTo(0));
            Assert.That(_material.PurchasePackageUnitId, Is.EqualTo(_bottle.Id));
        });
    }

    [Test]
    public async Task Update_FactorChangedWithoutReceipts_QueriesReceiptsOnceAndSucceeds()
    {
        var result = await _update.Handle(
            UpdateOf(packageUnitId: _bottle.Id, factor: 25m), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_items.ReceiptQueryCount, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task Update_NewPackageUnitMissing_ReturnsUnitNotFound()
    {
        var missing = Guid.NewGuid();

        var result = await _update.Handle(
            UpdateOf(packageUnitId: missing, factor: 25m), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(UnitErrors.NotFound(missing).Code));
            Assert.That(_history.Entries, Is.Empty);
        });
    }

    [Test]
    public async Task Update_NewInactivePackageUnit_ReturnsPackageUnitInactive()
    {
        Assert.That(_bottle.Retire().IsSuccess, Is.True);

        var result = await _update.Handle(
            UpdateOf(packageUnitId: _bottle.Id, factor: 25m), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(InventoryItemErrors.PackageUnitInactive.Code));
            Assert.That(_history.Entries, Is.Empty);
        });
    }

    [Test]
    public async Task Update_KeepInactivePackageUnit_Succeeds()
    {
        var lime = WithVersion(Valid(
            InventoryItem.CreateConsumableMaterial(_orchard.Id, "Lime", _kilogram.Id, 25m, null, _bottle.Id)));
        _items.Items.Add(lime);
        Assert.That(_bottle.Retire().IsSuccess, Is.True);

        var result = await _update.Handle(
            UpdateOf(item: lime, name: "Lime", packageUnitId: _bottle.Id, factor: 25m), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_units.GetByIdCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task Update_RenameToDuplicate_ReturnsDuplicateName()
    {
        _items.Items.Add(Valid(InventoryItem.CreateConsumableMaterial(_orchard.Id, "Urea", _kilogram.Id)));

        var result = await _update.Handle(UpdateOf(name: " urea "), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(InventoryItemErrors.DuplicateName.Code));
            Assert.That(_history.Entries, Is.Empty);
        });
    }

    [Test]
    public async Task Update_NameUnchangedWhileDuplicateExists_Succeeds()
    {
        _items.Items.Add(Valid(InventoryItem.CreateConsumableMaterial(_orchard.Id, "Potash", _kilogram.Id)));

        var result = await _update.Handle(
            UpdateOf(name: "Potash", factor: 1m, packageUnitId: _bottle.Id), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_items.NameQueryCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task Update_CaseOnlyRename_ChecksDuplicateExcludingItself()
    {
        var result = await _update.Handle(UpdateOf(name: "POTASH"), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_items.NameQueryCount, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task Update_WhenOrchardBelongsToAnotherOwner_DoesNotQueryReceiptsUnitsOrNames()
    {
        var other = MemberOrchard.Create("Orchard two", "Ben Tre", ownerId: Guid.NewGuid());
        _orchards.Orchards.Add(other);

        var result = await _update.Handle(
            UpdateOf(orchardId: other.Id, packageUnitId: _bottle.Id, factor: 25m, name: "Other"),
            CancellationToken.None);

        AssertFailureKeepsItem(result, MemberOrchardErrors.NotFound(other.Id).Code);
        Assert.Multiple(() =>
        {
            Assert.That(_items.ReceiptQueryCount, Is.EqualTo(0));
            Assert.That(_units.GetByIdCount, Is.EqualTo(0));
            Assert.That(_items.NameQueryCount, Is.EqualTo(0));
        });
    }

    [TestCase(false, InventoryItemStatus.Retired)]
    [TestCase(true, InventoryItemStatus.Active)]
    public async Task Status_WhenValid_TransitionsAndRecordsHistory(bool active, InventoryItemStatus expected)
    {
        if (active)
        {
            Assert.That(_material.Retire().IsSuccess, Is.True);
        }

        var result = await _status.Handle(
            new UpdateInventoryItemStatusCommand(_orchard.Id, _material.Id, active, Version), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        var history = _history.Entries.Single();
        Assert.Multiple(() =>
        {
            Assert.That(_material.Status, Is.EqualTo(expected));
            Assert.That(history.Action, Is.EqualTo("StatusChange"));
            Assert.That(history.ChangedFields, Is.EqualTo(nameof(InventoryItem.Status)));
            Assert.That(history.ChangedBy, Is.EqualTo(_owner));
        });
    }

    [TestCase(true, "InventoryItem.AlreadyActive")]
    [TestCase(false, "InventoryItem.AlreadyRetired")]
    public async Task Status_WhenAlreadyInTargetStatus_ReturnsConflictWithoutHistory(bool active, string code)
    {
        if (!active)
        {
            Assert.That(_material.Retire().IsSuccess, Is.True);
        }

        var result = await _status.Handle(
            new UpdateInventoryItemStatusCommand(_orchard.Id, _material.Id, active, Version), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Code, Is.EqualTo(code));
            Assert.That(_history.Entries, Is.Empty);
        });
    }

    [Test]
    public async Task Status_WhenOrchardBelongsToAnotherOwner_ReturnsOrchardNotFound()
    {
        var other = MemberOrchard.Create("Orchard two", "Ben Tre", ownerId: Guid.NewGuid());
        _orchards.Orchards.Add(other);

        var result = await _status.Handle(
            new UpdateInventoryItemStatusCommand(other.Id, _material.Id, false, Version), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFound(other.Id).Code));
            Assert.That(_material.Status, Is.EqualTo(InventoryItemStatus.Active));
        });
    }

    [Test]
    public async Task Status_WhenItemBelongsToAnotherOrchard_ReturnsItemNotFound()
    {
        var otherOrchard = MemberOrchard.Create("Orchard three", "Ben Tre", ownerId: _owner);
        _orchards.Orchards.Add(otherOrchard);

        var result = await _status.Handle(
            new UpdateInventoryItemStatusCommand(otherOrchard.Id, _material.Id, false, Version), CancellationToken.None);

        Assert.That(result.Error.Code, Is.EqualTo(InventoryItemErrors.NotFoundCode));
    }

    [Test]
    public async Task Status_WhenVersionIsStale_ReturnsConcurrencyConflict()
    {
        var result = await _status.Handle(
            new UpdateInventoryItemStatusCommand(_orchard.Id, _material.Id, false, StaleVersion), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Code, Is.EqualTo(CommonErrors.ConcurrencyConflict.Code));
            Assert.That(_material.Status, Is.EqualTo(InventoryItemStatus.Active));
        });
    }

    [Test]
    public async Task Status_ReactivateWithDuplicateName_ReturnsDuplicateName()
    {
        Assert.That(_material.Retire().IsSuccess, Is.True);
        _items.Items.Add(Valid(InventoryItem.CreateConsumableMaterial(_orchard.Id, "POTASH", _kilogram.Id)));

        var result = await _status.Handle(
            new UpdateInventoryItemStatusCommand(_orchard.Id, _material.Id, true, Version), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(InventoryItemErrors.DuplicateName.Code));
            Assert.That(_material.Status, Is.EqualTo(InventoryItemStatus.Retired));
            Assert.That(_history.Entries, Is.Empty);
        });
    }

    [Test]
    public async Task Status_Retire_DoesNotCheckNames()
    {
        _items.Items.Add(Valid(InventoryItem.CreateConsumableMaterial(_orchard.Id, "Potash", _kilogram.Id)));

        var result = await _status.Handle(
            new UpdateInventoryItemStatusCommand(_orchard.Id, _material.Id, false, Version), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_items.NameQueryCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task GetItems_WhenOrchardIsNotOwned_ReturnsOrchardNotFound()
    {
        var orchardQueries = new FakeOrchardQueries { OrchardBelongsToOwnerResult = false };
        var handler = new GetInventoryItemsQueryHandler(orchardQueries, new FakeInventoryItemQueries(), new FakeCurrentUser(_owner));

        var result = await handler.Handle(new GetInventoryItemsQuery(_orchard.Id), CancellationToken.None);

        Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFound(_orchard.Id).Code));
    }

    [Test]
    public async Task GetItems_WhenSortOmitted_PassesItemNameAscendingToQueries()
    {
        var queries = new FakeInventoryItemQueries();
        var handler = new GetInventoryItemsQueryHandler(new FakeOrchardQueries(), queries, new FakeCurrentUser(_owner));

        var result = await handler.Handle(new GetInventoryItemsQuery(_orchard.Id), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(queries.LastSortBy, Is.EqualTo(InventoryItemSortField.ItemName));
            Assert.That(queries.LastSortDirection, Is.EqualTo(SortDirection.Asc));
        });
    }

    [Test]
    public async Task GetItems_WhenSortProvided_PassesSortToQueries()
    {
        var queries = new FakeInventoryItemQueries();
        var handler = new GetInventoryItemsQueryHandler(new FakeOrchardQueries(), queries, new FakeCurrentUser(_owner));

        var result = await handler.Handle(
            new GetInventoryItemsQuery(
                _orchard.Id,
                SortBy: InventoryItemSortField.AvailableQuantity,
                SortDirection: SortDirection.Desc),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(queries.LastSortBy, Is.EqualTo(InventoryItemSortField.AvailableQuantity));
            Assert.That(queries.LastSortDirection, Is.EqualTo(SortDirection.Desc));
        });
    }

    [Test]
    public async Task GetItem_WhenOrchardIsNotOwned_ReturnsOrchardNotFound()
    {
        var orchardQueries = new FakeOrchardQueries { OrchardBelongsToOwnerResult = false };
        var handler = new GetInventoryItemQueryHandler(orchardQueries, new FakeInventoryItemQueries(), new FakeCurrentUser(_owner));

        var result = await handler.Handle(new GetInventoryItemQuery(_orchard.Id, _material.Id), CancellationToken.None);

        Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFound(_orchard.Id).Code));
    }

    [Test]
    public async Task GetItem_WhenItemIsNotInOrchard_ReturnsItemNotFound()
    {
        var handler = new GetInventoryItemQueryHandler(
            new FakeOrchardQueries(), new FakeInventoryItemQueries(), new FakeCurrentUser(_owner));

        var result = await handler.Handle(new GetInventoryItemQuery(_orchard.Id, Guid.NewGuid()), CancellationToken.None);

        Assert.That(result.Error.Code, Is.EqualTo(InventoryItemErrors.NotFoundCode));
    }

    private void AssertFailureWithoutWrite(Result result, string code, int expectedItems)
    {
        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(code));
            Assert.That(_items.Items, Has.Count.EqualTo(expectedItems));
            Assert.That(_history.Entries, Is.Empty);
        });
    }

    private void AssertFailureKeepsItem(Result result, string code)
    {
        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(code));
            Assert.That(_material.ItemName, Is.EqualTo("Potash"));
            Assert.That(_history.Entries, Is.Empty);
        });
    }

    private sealed class FakeInventoryItemRepository : IInventoryItemRepository
    {
        public List<InventoryItem> Items { get; } = [];
        public HashSet<Guid> ItemsWithMovements { get; } = [];
        public HashSet<Guid> ItemsWithReceipts { get; } = [];
        public byte[]? LastVersion { get; private set; }
        public int ReceiptQueryCount { get; private set; }
        public int NameQueryCount { get; private set; }

        public Task<InventoryItem?> GetByIdAsync(Guid id, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(Items.FirstOrDefault(i => i.Id == id));
        }

        public Task<InventoryItem?> GetWithMovementsByIdAsync(Guid id, CancellationToken ct = default) => GetByIdAsync(id, ct);

        public Task<IReadOnlyList<InventoryItem>> GetByIdsAsync(IEnumerable<Guid> ids, CancellationToken ct = default)
        {
            var idSet = ids.ToHashSet();
            IReadOnlyList<InventoryItem> result = Items.Where(i => idSet.Contains(i.Id)).ToList();
            return Task.FromResult(result);
        }

        public Task<InventoryItem?> GetForUpdateAsync(Guid id, byte[] originalRowVersion, CancellationToken ct = default)
        {
            LastVersion = originalRowVersion;
            return GetByIdAsync(id, ct);
        }

        public Task<bool> HasMovementsAsync(Guid id, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(ItemsWithMovements.Contains(id));
        }

        public Task<bool> ExistsForInputProductAsync(
            Guid memberOrchardId, Guid inputProductId, Guid? excludedItemId = null, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(Items.Any(i => i.MemberOrchardId == memberOrchardId && i.InputProductId == inputProductId
                && i.Id != excludedItemId));
        }

        public Task<bool> HasReceiptMovementsAsync(Guid id, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            ReceiptQueryCount++;
            return Task.FromResult(ItemsWithReceipts.Contains(id));
        }

        public Task<bool> ExistsActiveWithNameAsync(
            Guid memberOrchardId, string normalizedName, Guid? excludedItemId = null, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            NameQueryCount++;
            return Task.FromResult(Items.Any(i => i.MemberOrchardId == memberOrchardId
                && i.Status == InventoryItemStatus.Active
                && string.Equals(i.ItemName, normalizedName, StringComparison.OrdinalIgnoreCase)
                && i.Id != excludedItemId));
        }

        public Task AddAsync(InventoryItem item, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            Items.Add(item);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeUnitRepository : IUnitRepository
    {
        public List<Unit> Items { get; } = [];
        public int GetByIdCount { get; private set; }

        public Task<Unit?> GetByIdAsync(Guid id, CancellationToken ct = default)
        {
            GetByIdCount++;
            return Task.FromResult(Items.FirstOrDefault(u => u.Id == id));
        }

        public Task<Unit?> GetByCodeAsync(string code, CancellationToken ct = default) =>
            Task.FromResult(Items.FirstOrDefault(u => u.Code == code));

        public Task<Unit?> GetByNameAsync(string name, Guid? excludedId = null, CancellationToken ct = default) =>
            Task.FromResult(Items.FirstOrDefault(u => u.Name == name && u.Id != excludedId));

        public Task<Unit?> GetForUpdateAsync(Guid id, byte[] originalRowVersion, CancellationToken ct = default) =>
            GetByIdAsync(id, ct);

        public Task AddAsync(Unit unit, CancellationToken ct = default)
        {
            Items.Add(unit);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeInputProductRepository : IInputProductRepository
    {
        public List<InputProduct> Items { get; } = [];

        public Task<InputProduct?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult(Items.FirstOrDefault(p => p.Id == id));

        public Task<InputProduct?> GetByNameAndManufacturerAsync(
            string productName, string? manufacturer, Guid? excludedId = null, CancellationToken ct = default) =>
            Task.FromResult(Items.FirstOrDefault(p =>
                p.ProductName == productName && p.Manufacturer == manufacturer && p.Id != excludedId));

        public Task<InputProduct?> GetForUpdateAsync(Guid id, byte[] originalRowVersion, CancellationToken ct = default) =>
            GetByIdAsync(id, ct);

        public Task<bool> IsInUseAsync(Guid id, CancellationToken ct = default) => Task.FromResult(false);

        public Task AddAsync(InputProduct inputProduct, CancellationToken ct = default)
        {
            Items.Add(inputProduct);
            return Task.CompletedTask;
        }

        public void Remove(InputProduct inputProduct) => Items.Remove(inputProduct);
    }

    private sealed class FakeInventoryItemQueries : IInventoryItemQueries
    {
        public InventoryItemSortField? LastSortBy { get; private set; }
        public SortDirection? LastSortDirection { get; private set; }

        public Task<InventoryItemResponse?> GetByIdAsync(Guid orchardId, Guid itemId, CancellationToken ct = default) =>
            Task.FromResult<InventoryItemResponse?>(null);

        public Task<PaginatedList<InventoryItemResponse>> GetPagedListAsync(
            Guid orchardId, int pageNumber, int pageSize, string? searchTerm, InventoryItemType? itemType,
            InventoryItemStatus? status, InventoryItemSortField sortBy, SortDirection sortDirection,
            CancellationToken ct = default)
        {
            LastSortBy = sortBy;
            LastSortDirection = sortDirection;
            return Task.FromResult(new PaginatedList<InventoryItemResponse>([], 0, pageNumber, pageSize));
        }

        public Task<PaginatedList<InventoryItemResponse>> GetPagedAsync(
            Guid orchardId,
            int pageNumber,
            int pageSize,
            InventoryItemType? itemType,
            InventoryItemStatus? status,
            string? searchTerm,
            CancellationToken ct = default) =>
            GetPagedListAsync(orchardId, pageNumber, pageSize, searchTerm, itemType, status, InventoryItemSortField.ItemName, SortDirection.Asc, ct);

        public Task<PaginatedList<InventoryMovementResponse>> GetMovementsPagedAsync(
            Guid orchardId,
            Guid itemId,
            DateTimeOffset? fromInclusive,
            DateTimeOffset? toExclusive,
            int pageNumber,
            int pageSize,
            CancellationToken ct = default) =>
            Task.FromResult(new PaginatedList<InventoryMovementResponse>([], 0, pageNumber, pageSize));
    }
}
