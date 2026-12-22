using System.Globalization;
using FluentValidation.TestHelper;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.InventoryItems.Commands.CreateInventoryItem;
using HQSCare.Application.Features.InventoryItems.Commands.UpdateInventoryItem;
using HQSCare.Application.Features.InventoryItems.Commands.UpdateInventoryItemStatus;
using HQSCare.Application.Features.InventoryItems.Queries.GetInventoryItem;
using HQSCare.Application.Features.InventoryItems.Queries.GetInventoryItems;
using HQSCare.Domain.Enums;
using NUnit.Framework;
using HQSCare.Application.Features.InventoryItems.Common;
using HQSCare.Application.Features.InventoryItems.Validation;

namespace HQSCare.Application.UnitTests.Features.InventoryItems;

[TestFixture]
public class InventoryItemValidatorTests
{
    // --- CreateInventoryItemCommandValidator ---

    [Test]
    public void Create_WhenOrchardIdEmpty_ReturnsOrchardIdRequired()
    {
        var result = new CreateInventoryItemCommandValidator().TestValidate(
            new CreateInventoryItemCommand(Guid.Empty, InventoryItemType.ConsumableMaterial, "Item", Guid.NewGuid(), null, null, null));
        result.ShouldHaveValidationErrorFor(x => x.OrchardId)
            .WithErrorCode(InventoryItemValidationCodes.OrchardIdRequired);
    }

    [Test]
    public void Create_WhenItemTypeNull_ReturnsItemTypeRequired()
    {
        var result = new CreateInventoryItemCommandValidator().TestValidate(
            new CreateInventoryItemCommand(Guid.NewGuid(), null, "Item", Guid.NewGuid(), null, null, null));
        result.ShouldHaveValidationErrorFor(x => x.ItemType)
            .WithErrorCode(InventoryItemValidationCodes.ItemTypeRequired);
    }

    [Test]
    public void Create_WhenItemTypeInvalidValue_ReturnsItemTypeInvalidValue()
    {
        var result = new CreateInventoryItemCommandValidator().TestValidate(
            new CreateInventoryItemCommand(Guid.NewGuid(), (InventoryItemType)99, "Item", Guid.NewGuid(), null, null, null));
        result.ShouldHaveValidationErrorFor(x => x.ItemType)
            .WithErrorCode(InventoryItemValidationCodes.ItemTypeInvalidValue);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void Create_WhenItemNameMissingOrWhitespace_ReturnsItemNameRequired(string? itemName)
    {
        var result = new CreateInventoryItemCommandValidator().TestValidate(
            new CreateInventoryItemCommand(Guid.NewGuid(), InventoryItemType.ConsumableMaterial, itemName!, Guid.NewGuid(), null, null, null));
        result.ShouldHaveValidationErrorFor(x => x.ItemName)
            .WithErrorCode(InventoryItemValidationCodes.ItemNameRequired);
    }

    [Test]
    public void Create_WhenItemNameTooLong_ReturnsItemNameTooLong()
    {
        var result = new CreateInventoryItemCommandValidator().TestValidate(
            new CreateInventoryItemCommand(Guid.NewGuid(), InventoryItemType.ConsumableMaterial, new string('A', 151), Guid.NewGuid(), null, null, null));
        result.ShouldHaveValidationErrorFor(x => x.ItemName)
            .WithErrorCode(InventoryItemValidationCodes.ItemNameTooLong);
    }

    [Test]
    public void Create_WhenStockUnitIdEmpty_ReturnsStockUnitIdRequired()
    {
        var result = new CreateInventoryItemCommandValidator().TestValidate(
            new CreateInventoryItemCommand(Guid.NewGuid(), InventoryItemType.ConsumableMaterial, "Item", Guid.Empty, null, null, null));
        result.ShouldHaveValidationErrorFor(x => x.StockUnitId)
            .WithErrorCode(InventoryItemValidationCodes.StockUnitIdRequired);
    }

    [Test]
    public void Create_WhenInputProductIdEmptyGuid_ReturnsInputProductIdInvalidValue()
    {
        var result = new CreateInventoryItemCommandValidator().TestValidate(
            new CreateInventoryItemCommand(Guid.NewGuid(), InventoryItemType.ConsumableMaterial, "Item", Guid.NewGuid(), Guid.Empty, null, null));
        result.ShouldHaveValidationErrorFor(x => x.InputProductId)
            .WithErrorCode(InventoryItemValidationCodes.InputProductIdInvalidValue);
    }

    [Test]
    public void Create_WhenPurchasePackageUnitIdEmptyGuid_ReturnsPurchasePackageUnitIdInvalidValue()
    {
        var result = new CreateInventoryItemCommandValidator().TestValidate(
            new CreateInventoryItemCommand(Guid.NewGuid(), InventoryItemType.ConsumableMaterial, "Item", Guid.NewGuid(), null, Guid.Empty, null));
        result.ShouldHaveValidationErrorFor(x => x.PurchasePackageUnitId)
            .WithErrorCode(InventoryItemValidationCodes.PurchasePackageUnitIdInvalidValue);
    }

    [Test]
    public void Create_WhenFactorNotOneWithoutPackageUnit_ReturnsRequiresPackageUnit()
    {
        var result = new CreateInventoryItemCommandValidator().TestValidate(
            new CreateInventoryItemCommand(Guid.NewGuid(), InventoryItemType.ConsumableMaterial, "Item", Guid.NewGuid(), null, null, 25m));
        result.ShouldHaveValidationErrorFor(x => x.ConversionFactor)
            .WithErrorCode(InventoryItemValidationCodes.ConversionFactorRequiresPackageUnit);
    }

    [Test]
    public void Create_WhenFactorNotOneWithPackageUnit_HasNoConversionFactorError()
    {
        var result = new CreateInventoryItemCommandValidator().TestValidate(
            new CreateInventoryItemCommand(Guid.NewGuid(), InventoryItemType.ConsumableMaterial, "Item", Guid.NewGuid(), null, Guid.NewGuid(), 25m));
        result.ShouldNotHaveValidationErrorFor(x => x.ConversionFactor);
    }

    [TestCase("1")]
    [TestCase(null)]
    public void Create_WhenFactorOneOrNullWithoutPackageUnit_HasNoConversionFactorError(string? factorStr)
    {
        decimal? factor = factorStr is null ? null : decimal.Parse(factorStr, CultureInfo.InvariantCulture);
        var result = new CreateInventoryItemCommandValidator().TestValidate(
            new CreateInventoryItemCommand(Guid.NewGuid(), InventoryItemType.ConsumableMaterial, "Item", Guid.NewGuid(), null, null, factor));
        result.ShouldNotHaveValidationErrorFor(x => x.ConversionFactor);
    }

    [Test]
    public void Create_ToolWithFactorNotOne_DoesNotReturnRequiresPackageUnit()
    {
        var result = new CreateInventoryItemCommandValidator().TestValidate(
            new CreateInventoryItemCommand(Guid.NewGuid(), InventoryItemType.ReusableTool, "Item", Guid.NewGuid(), null, null, 10m));
        Assert.That(
            result.Errors.Select(e => e.ErrorCode),
            Does.Not.Contain(InventoryItemValidationCodes.ConversionFactorRequiresPackageUnit));
    }

    [Test]
    public void Create_WhenFactorOutOfRangeWithoutPackageUnit_ReturnsOnlyOutOfRange()
    {
        var result = new CreateInventoryItemCommandValidator().TestValidate(
            new CreateInventoryItemCommand(Guid.NewGuid(), InventoryItemType.ConsumableMaterial, "Item", Guid.NewGuid(), null, null, 0m));
        Assert.Multiple(() =>
        {
            result.ShouldHaveValidationErrorFor(x => x.ConversionFactor)
                .WithErrorCode(InventoryItemValidationCodes.ConversionFactorOutOfRange);
            Assert.That(
                result.Errors.Select(e => e.ErrorCode),
                Does.Not.Contain(InventoryItemValidationCodes.ConversionFactorRequiresPackageUnit));
        });
    }

    [TestCase("0")]
    [TestCase("-1")]
    [TestCase("100000000000000")]
    [TestCase("1.23456")]
    public void Create_WhenConversionFactorOutOfRange_ReturnsConversionFactorOutOfRange(string factorStr)
    {
        var factor = decimal.Parse(factorStr, CultureInfo.InvariantCulture);
        var result = new CreateInventoryItemCommandValidator().TestValidate(
            new CreateInventoryItemCommand(Guid.NewGuid(), InventoryItemType.ConsumableMaterial, "Item", Guid.NewGuid(), null, null, factor));
        result.ShouldHaveValidationErrorFor(x => x.ConversionFactor)
            .WithErrorCode(InventoryItemValidationCodes.ConversionFactorOutOfRange);
    }

    [Test]
    public void Create_WhenBoundaryAndNullValues_IsValid()
    {
        new CreateInventoryItemCommandValidator().TestValidate(
            new CreateInventoryItemCommand(
                Guid.NewGuid(),
                InventoryItemType.ConsumableMaterial,
                new string('N', 150),
                Guid.NewGuid(),
                Guid.NewGuid(),
                Guid.NewGuid(),
                0.0001m))
            .ShouldNotHaveAnyValidationErrors();

        new CreateInventoryItemCommandValidator().TestValidate(
            new CreateInventoryItemCommand(
                Guid.NewGuid(),
                InventoryItemType.ReusableTool,
                $" {new string('T', 150)} ",
                Guid.NewGuid(),
                null,
                null,
                99999999999999.9999m))
            .ShouldNotHaveAnyValidationErrors();

        new CreateInventoryItemCommandValidator().TestValidate(
            new CreateInventoryItemCommand(
                Guid.NewGuid(),
                InventoryItemType.ConsumableMaterial,
                "Valid Item",
                Guid.NewGuid(),
                null,
                null,
                null))
            .ShouldNotHaveAnyValidationErrors();
    }

    // --- UpdateInventoryItemCommandValidator ---

    [Test]
    public void Update_WhenOrchardIdOrItemIdEmpty_ReturnsRequiredCodes()
    {
        var result = new UpdateInventoryItemCommandValidator().TestValidate(
            new UpdateInventoryItemCommand(Guid.Empty, Guid.Empty, "Item", Guid.NewGuid(), null, null, null, new byte[8]));
        result.ShouldHaveValidationErrorFor(x => x.OrchardId)
            .WithErrorCode(InventoryItemValidationCodes.OrchardIdRequired);
        result.ShouldHaveValidationErrorFor(x => x.ItemId)
            .WithErrorCode(InventoryItemValidationCodes.IdRequired);
    }

    [Test]
    public void Update_WhenRowVersionEmpty_ReturnsRowVersionRequired()
    {
        var result = new UpdateInventoryItemCommandValidator().TestValidate(
            new UpdateInventoryItemCommand(Guid.NewGuid(), Guid.NewGuid(), "Item", Guid.NewGuid(), null, null, null, []));
        result.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(InventoryItemValidationCodes.RowVersionRequired);
    }

    [TestCase(1)]
    [TestCase(7)]
    [TestCase(9)]
    public void Update_WhenRowVersionLengthInvalid_ReturnsRowVersionInvalidFormat(int length)
    {
        var result = new UpdateInventoryItemCommandValidator().TestValidate(
            new UpdateInventoryItemCommand(Guid.NewGuid(), Guid.NewGuid(), "Item", Guid.NewGuid(), null, null, null, new byte[length]));
        result.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(InventoryItemValidationCodes.RowVersionInvalidFormat);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void Update_WhenItemNameMissingOrWhitespace_ReturnsItemNameRequired(string? itemName)
    {
        var result = new UpdateInventoryItemCommandValidator().TestValidate(
            new UpdateInventoryItemCommand(Guid.NewGuid(), Guid.NewGuid(), itemName!, Guid.NewGuid(), null, null, null, new byte[8]));
        result.ShouldHaveValidationErrorFor(x => x.ItemName)
            .WithErrorCode(InventoryItemValidationCodes.ItemNameRequired);
    }

    [Test]
    public void Update_WhenItemNameTooLong_ReturnsItemNameTooLong()
    {
        var result = new UpdateInventoryItemCommandValidator().TestValidate(
            new UpdateInventoryItemCommand(Guid.NewGuid(), Guid.NewGuid(), new string('A', 151), Guid.NewGuid(), null, null, null, new byte[8]));
        result.ShouldHaveValidationErrorFor(x => x.ItemName)
            .WithErrorCode(InventoryItemValidationCodes.ItemNameTooLong);
    }

    [Test]
    public void Update_WhenStockUnitIdEmpty_ReturnsStockUnitIdRequired()
    {
        var result = new UpdateInventoryItemCommandValidator().TestValidate(
            new UpdateInventoryItemCommand(Guid.NewGuid(), Guid.NewGuid(), "Item", Guid.Empty, null, null, null, new byte[8]));
        result.ShouldHaveValidationErrorFor(x => x.StockUnitId)
            .WithErrorCode(InventoryItemValidationCodes.StockUnitIdRequired);
    }

    [Test]
    public void Update_WhenInputProductIdEmptyGuid_ReturnsInputProductIdInvalidValue()
    {
        var result = new UpdateInventoryItemCommandValidator().TestValidate(
            new UpdateInventoryItemCommand(Guid.NewGuid(), Guid.NewGuid(), "Item", Guid.NewGuid(), Guid.Empty, null, null, new byte[8]));
        result.ShouldHaveValidationErrorFor(x => x.InputProductId)
            .WithErrorCode(InventoryItemValidationCodes.InputProductIdInvalidValue);
    }

    [Test]
    public void Update_WhenPurchasePackageUnitIdEmptyGuid_ReturnsPurchasePackageUnitIdInvalidValue()
    {
        var result = new UpdateInventoryItemCommandValidator().TestValidate(
            new UpdateInventoryItemCommand(Guid.NewGuid(), Guid.NewGuid(), "Item", Guid.NewGuid(), null, Guid.Empty, null, new byte[8]));
        result.ShouldHaveValidationErrorFor(x => x.PurchasePackageUnitId)
            .WithErrorCode(InventoryItemValidationCodes.PurchasePackageUnitIdInvalidValue);
    }

    [Test]
    public void Update_WhenFactorNotOneWithoutPackageUnit_ReturnsRequiresPackageUnit()
    {
        var result = new UpdateInventoryItemCommandValidator().TestValidate(
            new UpdateInventoryItemCommand(Guid.NewGuid(), Guid.NewGuid(), "Item", Guid.NewGuid(), null, null, 25m, new byte[8]));
        result.ShouldHaveValidationErrorFor(x => x.ConversionFactor)
            .WithErrorCode(InventoryItemValidationCodes.ConversionFactorRequiresPackageUnit);
    }

    [Test]
    public void Update_WhenFactorNotOneWithPackageUnit_HasNoConversionFactorError()
    {
        var result = new UpdateInventoryItemCommandValidator().TestValidate(
            new UpdateInventoryItemCommand(Guid.NewGuid(), Guid.NewGuid(), "Item", Guid.NewGuid(), null, Guid.NewGuid(), 25m, new byte[8]));
        result.ShouldNotHaveValidationErrorFor(x => x.ConversionFactor);
    }

    [TestCase("1")]
    [TestCase(null)]
    public void Update_WhenFactorOneOrNullWithoutPackageUnit_HasNoConversionFactorError(string? factorStr)
    {
        decimal? factor = factorStr is null ? null : decimal.Parse(factorStr, CultureInfo.InvariantCulture);
        var result = new UpdateInventoryItemCommandValidator().TestValidate(
            new UpdateInventoryItemCommand(Guid.NewGuid(), Guid.NewGuid(), "Item", Guid.NewGuid(), null, null, factor, new byte[8]));
        result.ShouldNotHaveValidationErrorFor(x => x.ConversionFactor);
    }

    [TestCase("0")]
    [TestCase("-1")]
    [TestCase("100000000000000")]
    [TestCase("1.23456")]
    public void Update_WhenConversionFactorOutOfRange_ReturnsConversionFactorOutOfRange(string factorStr)
    {
        var factor = decimal.Parse(factorStr, CultureInfo.InvariantCulture);
        var result = new UpdateInventoryItemCommandValidator().TestValidate(
            new UpdateInventoryItemCommand(Guid.NewGuid(), Guid.NewGuid(), "Item", Guid.NewGuid(), null, null, factor, new byte[8]));
        result.ShouldHaveValidationErrorFor(x => x.ConversionFactor)
            .WithErrorCode(InventoryItemValidationCodes.ConversionFactorOutOfRange);
    }

    [Test]
    public void Update_WhenBoundaryAndNullValues_IsValid()
    {
        new UpdateInventoryItemCommandValidator().TestValidate(
            new UpdateInventoryItemCommand(
                Guid.NewGuid(),
                Guid.NewGuid(),
                new string('N', 150),
                Guid.NewGuid(),
                Guid.NewGuid(),
                Guid.NewGuid(),
                0.0001m,
                new byte[8]))
            .ShouldNotHaveAnyValidationErrors();

        new UpdateInventoryItemCommandValidator().TestValidate(
            new UpdateInventoryItemCommand(
                Guid.NewGuid(),
                Guid.NewGuid(),
                "Valid Item",
                Guid.NewGuid(),
                null,
                Guid.NewGuid(),
                99999999999999.9999m,
                new byte[8]))
            .ShouldNotHaveAnyValidationErrors();

        new UpdateInventoryItemCommandValidator().TestValidate(
            new UpdateInventoryItemCommand(
                Guid.NewGuid(),
                Guid.NewGuid(),
                "Valid Item",
                Guid.NewGuid(),
                null,
                null,
                null,
                new byte[8]))
            .ShouldNotHaveAnyValidationErrors();
    }

    // --- UpdateInventoryItemStatusCommandValidator ---

    [Test]
    public void UpdateStatus_WhenOrchardIdOrItemIdEmpty_ReturnsRequiredCodes()
    {
        var result = new UpdateInventoryItemStatusCommandValidator().TestValidate(
            new UpdateInventoryItemStatusCommand(Guid.Empty, Guid.Empty, false, new byte[8]));
        result.ShouldHaveValidationErrorFor(x => x.OrchardId)
            .WithErrorCode(InventoryItemValidationCodes.OrchardIdRequired);
        result.ShouldHaveValidationErrorFor(x => x.ItemId)
            .WithErrorCode(InventoryItemValidationCodes.IdRequired);
    }

    [Test]
    public void UpdateStatus_WhenIsActiveNull_ReturnsIsActiveRequired()
    {
        var result = new UpdateInventoryItemStatusCommandValidator().TestValidate(
            new UpdateInventoryItemStatusCommand(Guid.NewGuid(), Guid.NewGuid(), null, new byte[8]));
        result.ShouldHaveValidationErrorFor(x => x.IsActive)
            .WithErrorCode(InventoryItemValidationCodes.IsActiveRequired);
    }

    [Test]
    public void UpdateStatus_WhenRowVersionEmpty_ReturnsRowVersionRequired()
    {
        var result = new UpdateInventoryItemStatusCommandValidator().TestValidate(
            new UpdateInventoryItemStatusCommand(Guid.NewGuid(), Guid.NewGuid(), false, []));
        result.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(InventoryItemValidationCodes.RowVersionRequired);
    }

    [TestCase(1)]
    [TestCase(7)]
    [TestCase(9)]
    public void UpdateStatus_WhenRowVersionInvalidFormat_ReturnsRowVersionInvalidFormat(int length)
    {
        var result = new UpdateInventoryItemStatusCommandValidator().TestValidate(
            new UpdateInventoryItemStatusCommand(Guid.NewGuid(), Guid.NewGuid(), false, new byte[length]));
        result.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(InventoryItemValidationCodes.RowVersionInvalidFormat);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void UpdateStatus_WhenValid_IsValid(bool isActive)
    {
        new UpdateInventoryItemStatusCommandValidator().TestValidate(
            new UpdateInventoryItemStatusCommand(Guid.NewGuid(), Guid.NewGuid(), isActive, new byte[8]))
            .ShouldNotHaveAnyValidationErrors();
    }

    // --- GetInventoryItemsQueryValidator ---

    [Test]
    public void GetItems_WhenOrchardIdEmpty_ReturnsOrchardIdRequired()
    {
        var result = new GetInventoryItemsQueryValidator().TestValidate(
            new GetInventoryItemsQuery(Guid.Empty));
        result.ShouldHaveValidationErrorFor(x => x.OrchardId)
            .WithErrorCode(InventoryItemValidationCodes.OrchardIdRequired);
    }

    [Test]
    public void GetItems_WhenPageNumberLessThanOne_ReturnsPageNumberOutOfRange()
    {
        var result = new GetInventoryItemsQueryValidator().TestValidate(
            new GetInventoryItemsQuery(Guid.NewGuid(), PageNumber: 0));
        result.ShouldHaveValidationErrorFor(x => x.PageNumber)
            .WithErrorCode(CommonValidationCodes.PageNumberOutOfRange);
    }

    [TestCase(0)]
    [TestCase(101)]
    public void GetItems_WhenPageSizeOutOfRange_ReturnsPageSizeOutOfRange(int pageSize)
    {
        var result = new GetInventoryItemsQueryValidator().TestValidate(
            new GetInventoryItemsQuery(Guid.NewGuid(), PageSize: pageSize));
        result.ShouldHaveValidationErrorFor(x => x.PageSize)
            .WithErrorCode(CommonValidationCodes.PageSizeOutOfRange);
    }

    [Test]
    public void GetItems_WhenSearchTermTooLong_ReturnsSearchTermTooLong()
    {
        var result = new GetInventoryItemsQueryValidator().TestValidate(
            new GetInventoryItemsQuery(Guid.NewGuid(), SearchTerm: new string('S', 101)));
        result.ShouldHaveValidationErrorFor(x => x.SearchTerm)
            .WithErrorCode(CommonValidationCodes.SearchTermTooLong);
    }

    [Test]
    public void GetItems_WhenItemTypeOrStatusInvalidEnum_ReturnsInvalidValueCodes()
    {
        var result = new GetInventoryItemsQueryValidator().TestValidate(
            new GetInventoryItemsQuery(
                Guid.NewGuid(),
                ItemType: (InventoryItemType)99,
                Status: (InventoryItemStatus)99));
        result.ShouldHaveValidationErrorFor(x => x.ItemType)
            .WithErrorCode(InventoryItemValidationCodes.ItemTypeInvalidValue);
        result.ShouldHaveValidationErrorFor(x => x.Status)
            .WithErrorCode(InventoryItemValidationCodes.StatusInvalidValue);
    }

    [Test]
    public void GetItems_WhenBoundaryValues_IsValid()
    {
        new GetInventoryItemsQueryValidator().TestValidate(
            new GetInventoryItemsQuery(
                Guid.NewGuid(),
                PageNumber: 1,
                PageSize: 100,
                SearchTerm: new string('S', 100),
                ItemType: InventoryItemType.ConsumableMaterial,
                Status: InventoryItemStatus.Active))
            .ShouldNotHaveAnyValidationErrors();

        new GetInventoryItemsQueryValidator().TestValidate(
            new GetInventoryItemsQuery(Guid.NewGuid()))
            .ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void GetItems_WhenSortByOutsideEnum_ReturnsSortByInvalidValue()
    {
        var result = new GetInventoryItemsQueryValidator().TestValidate(
            new GetInventoryItemsQuery(Guid.NewGuid(), SortBy: (InventoryItemSortField)99));
        result.ShouldHaveValidationErrorFor(x => x.SortBy)
            .WithErrorCode(InventoryItemValidationCodes.SortByInvalidValue);
    }

    [Test]
    public void GetItems_WhenSortDirectionOutsideEnum_ReturnsSortDirectionInvalidValue()
    {
        var result = new GetInventoryItemsQueryValidator().TestValidate(
            new GetInventoryItemsQuery(Guid.NewGuid(), SortDirection: (SortDirection)99));
        result.ShouldHaveValidationErrorFor(x => x.SortDirection)
            .WithErrorCode(CommonValidationCodes.SortDirectionInvalidValue);
    }

    [TestCaseSource(nameof(DefinedSortCases))]
    public void GetItems_WhenSortValuesDefined_IsValid(InventoryItemSortField? sortBy, SortDirection? sortDirection)
    {
        new GetInventoryItemsQueryValidator().TestValidate(
            new GetInventoryItemsQuery(Guid.NewGuid(), SortBy: sortBy, SortDirection: sortDirection))
            .ShouldNotHaveAnyValidationErrors();
    }

    private static IEnumerable<TestCaseData> DefinedSortCases()
    {
        yield return new TestCaseData((InventoryItemSortField?)null, (SortDirection?)null);

        foreach (var field in Enum.GetValues<InventoryItemSortField>())
        {
            foreach (var direction in Enum.GetValues<SortDirection>())
            {
                yield return new TestCaseData((InventoryItemSortField?)field, (SortDirection?)direction);
            }
        }
    }

    // --- GetInventoryItemQueryValidator ---

    [Test]
    public void GetItem_WhenOrchardIdOrItemIdEmpty_ReturnsRequiredCodes()
    {
        var result = new GetInventoryItemQueryValidator().TestValidate(
            new GetInventoryItemQuery(Guid.Empty, Guid.Empty));
        result.ShouldHaveValidationErrorFor(x => x.OrchardId)
            .WithErrorCode(InventoryItemValidationCodes.OrchardIdRequired);
        result.ShouldHaveValidationErrorFor(x => x.ItemId)
            .WithErrorCode(InventoryItemValidationCodes.IdRequired);
    }

    [Test]
    public void GetItem_WhenValid_IsValid()
    {
        new GetInventoryItemQueryValidator().TestValidate(
            new GetInventoryItemQuery(Guid.NewGuid(), Guid.NewGuid()))
            .ShouldNotHaveAnyValidationErrors();
    }
}
