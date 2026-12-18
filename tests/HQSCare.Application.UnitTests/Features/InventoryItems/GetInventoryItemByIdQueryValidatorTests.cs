using FluentValidation.TestHelper;
using HQSCare.Application.Features.InventoryItems.Queries.GetInventoryItemById;
using NUnit.Framework;
using HQSCare.Application.Features.InventoryItems.Validation;

namespace HQSCare.Application.UnitTests.Features.InventoryItems;

[TestFixture]
public class GetInventoryItemByIdQueryValidatorTests
{
    private GetInventoryItemByIdQueryValidator _validator = null!;

    [SetUp]
    public void SetUp()
    {
        _validator = new GetInventoryItemByIdQueryValidator();
    }

    [Test]
    public void WhenQueryIsValid_ShouldPassValidation()
    {
        var query = new GetInventoryItemByIdQuery(Guid.NewGuid(), Guid.NewGuid());
        var result = _validator.TestValidate(query);
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void WhenOrchardIdIsEmpty_ShouldFailWithOrchardIdRequired()
    {
        var query = new GetInventoryItemByIdQuery(Guid.Empty, Guid.NewGuid());
        var result = _validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.OrchardId)
            .WithErrorCode(InventoryItemValidationCodes.OrchardIdRequired);
    }

    [Test]
    public void WhenItemIdIsEmpty_ShouldFailWithItemIdRequired()
    {
        var query = new GetInventoryItemByIdQuery(Guid.NewGuid(), Guid.Empty);
        var result = _validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.ItemId)
            .WithErrorCode(InventoryItemValidationCodes.ItemIdRequired);
    }
}
