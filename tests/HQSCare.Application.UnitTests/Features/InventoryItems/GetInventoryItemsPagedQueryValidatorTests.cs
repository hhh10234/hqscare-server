using FluentValidation.TestHelper;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.InventoryItems.Queries.GetInventoryItemsPaged;
using HQSCare.Domain.Enums;
using NUnit.Framework;
using HQSCare.Application.Features.InventoryItems.Validation;

namespace HQSCare.Application.UnitTests.Features.InventoryItems;

[TestFixture]
public class GetInventoryItemsPagedQueryValidatorTests
{
    private GetInventoryItemsPagedQueryValidator _validator = null!;

    [SetUp]
    public void SetUp()
    {
        _validator = new GetInventoryItemsPagedQueryValidator();
    }

    [Test]
    public void WhenQueryIsValid_ShouldPassValidation()
    {
        var query = new GetInventoryItemsPagedQuery(
            Guid.NewGuid(),
            PageNumber: 1,
            PageSize: 20,
            ItemType: InventoryItemType.ConsumableMaterial,
            Status: InventoryItemStatus.Active,
            SearchTerm: "NPK");

        var result = _validator.TestValidate(query);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void WhenOrchardIdIsEmpty_ShouldFailWithOrchardIdRequired()
    {
        var query = new GetInventoryItemsPagedQuery(Guid.Empty);
        var result = _validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.OrchardId)
            .WithErrorCode(InventoryItemValidationCodes.OrchardIdRequired);
    }

    [TestCase(0)]
    [TestCase(-1)]
    public void WhenPageNumberIsLessThan1_ShouldFailWithPageNumberOutOfRange(int pageNumber)
    {
        var query = new GetInventoryItemsPagedQuery(Guid.NewGuid(), PageNumber: pageNumber);
        var result = _validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.PageNumber)
            .WithErrorCode(CommonValidationCodes.PageNumberOutOfRange);
    }

    [TestCase(0)]
    [TestCase(-1)]
    [TestCase(101)]
    public void WhenPageSizeIsOutOfRange_ShouldFailWithPageSizeOutOfRange(int pageSize)
    {
        var query = new GetInventoryItemsPagedQuery(Guid.NewGuid(), PageSize: pageSize);
        var result = _validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.PageSize)
            .WithErrorCode(CommonValidationCodes.PageSizeOutOfRange);
    }

    [Test]
    public void WhenSearchTermExceedsMaxLength_ShouldFailWithSearchTermTooLong()
    {
        var query = new GetInventoryItemsPagedQuery(Guid.NewGuid(), SearchTerm: new string('S', 101));
        var result = _validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.SearchTerm)
            .WithErrorCode(InventoryItemValidationCodes.SearchTermTooLong);
    }

    [Test]
    public void WhenItemTypeIsInvalidEnum_ShouldFailWithItemTypeInvalidValue()
    {
        var query = new GetInventoryItemsPagedQuery(Guid.NewGuid(), ItemType: (InventoryItemType)999);
        var result = _validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.ItemType)
            .WithErrorCode(InventoryItemValidationCodes.ItemTypeInvalidValue);
    }

    [Test]
    public void WhenStatusIsInvalidEnum_ShouldFailWithStatusInvalidValue()
    {
        var query = new GetInventoryItemsPagedQuery(Guid.NewGuid(), Status: (InventoryItemStatus)999);
        var result = _validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.Status)
            .WithErrorCode(InventoryItemValidationCodes.StatusInvalidValue);
    }
}
