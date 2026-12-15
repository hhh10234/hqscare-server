using FluentValidation.TestHelper;
using HQSCare.Application.Features.InventoryItems.Commands.CreateLocalTool;
using NUnit.Framework;
using HQSCare.Application.Features.InventoryItems.Validation;

namespace HQSCare.Application.UnitTests.Features.InventoryItems;

[TestFixture]
public class CreateLocalToolCommandValidatorTests
{
    private CreateLocalToolCommandValidator _validator = null!;

    [SetUp]
    public void SetUp()
    {
        _validator = new CreateLocalToolCommandValidator();
    }

    [Test]
    public void WhenCommandIsValid_ShouldPassValidation()
    {
        var command = new CreateLocalToolCommand(
            Guid.NewGuid(),
            "Kéo cắt cành Felco",
            Guid.NewGuid());

        var result = _validator.TestValidate(command);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void WhenOrchardIdIsEmpty_ShouldFailWithOrchardIdRequired()
    {
        var command = new CreateLocalToolCommand(
            Guid.Empty,
            "Kéo cắt cành",
            Guid.NewGuid());

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.OrchardId)
            .WithErrorCode(InventoryItemValidationCodes.OrchardIdRequired);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void WhenItemNameIsEmpty_ShouldFailWithItemNameRequired(string? name)
    {
        var command = new CreateLocalToolCommand(
            Guid.NewGuid(),
            name!,
            Guid.NewGuid());

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.ItemName)
            .WithErrorCode(InventoryItemValidationCodes.ItemNameRequired);
    }

    [Test]
    public void WhenItemNameExceedsMaxLength_ShouldFailWithItemNameTooLong()
    {
        var command = new CreateLocalToolCommand(
            Guid.NewGuid(),
            new string('A', 151),
            Guid.NewGuid());

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.ItemName)
            .WithErrorCode(InventoryItemValidationCodes.ItemNameTooLong);
    }

    [Test]
    public void WhenStockUnitIdIsEmpty_ShouldFailWithStockUnitIdRequired()
    {
        var command = new CreateLocalToolCommand(
            Guid.NewGuid(),
            "Kéo cắt cành",
            Guid.Empty);

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.StockUnitId)
            .WithErrorCode(InventoryItemValidationCodes.StockUnitIdRequired);
    }
}
