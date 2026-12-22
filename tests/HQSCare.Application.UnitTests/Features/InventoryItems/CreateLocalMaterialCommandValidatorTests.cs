using FluentValidation.TestHelper;
using HQSCare.Application.Features.InventoryItems.Commands.CreateLocalMaterial;
using NUnit.Framework;
using HQSCare.Application.Features.InventoryItems.Validation;

namespace HQSCare.Application.UnitTests.Features.InventoryItems;

[TestFixture]
public class CreateLocalMaterialCommandValidatorTests
{
    private CreateLocalMaterialCommandValidator _validator = null!;

    [SetUp]
    public void SetUp()
    {
        _validator = new CreateLocalMaterialCommandValidator();
    }

    [Test]
    public void WhenCommandIsValid_ShouldPassValidation()
    {
        var command = new CreateLocalMaterialCommand(
            Guid.NewGuid(),
            "Phân bón NPK 16-16-8",
            Guid.NewGuid(),
            1.5m,
            Guid.NewGuid());

        var result = _validator.TestValidate(command);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void WhenOrchardIdIsEmpty_ShouldFailWithOrchardIdRequired()
    {
        var command = new CreateLocalMaterialCommand(
            Guid.Empty,
            "Phân bón NPK",
            Guid.NewGuid(),
            1.0m,
            null);

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.OrchardId)
            .WithErrorCode(InventoryItemValidationCodes.OrchardIdRequired);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void WhenItemNameIsEmpty_ShouldFailWithItemNameRequired(string? name)
    {
        var command = new CreateLocalMaterialCommand(
            Guid.NewGuid(),
            name!,
            Guid.NewGuid(),
            1.0m,
            null);

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.ItemName)
            .WithErrorCode(InventoryItemValidationCodes.ItemNameRequired);
    }

    [Test]
    public void WhenItemNameExceedsMaxLength_ShouldFailWithItemNameTooLong()
    {
        var command = new CreateLocalMaterialCommand(
            Guid.NewGuid(),
            new string('A', 151),
            Guid.NewGuid(),
            1.0m,
            null);

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.ItemName)
            .WithErrorCode(InventoryItemValidationCodes.ItemNameTooLong);
    }

    [Test]
    public void WhenStockUnitIdIsEmpty_ShouldFailWithStockUnitIdRequired()
    {
        var command = new CreateLocalMaterialCommand(
            Guid.NewGuid(),
            "Phân bón",
            Guid.Empty,
            1.0m,
            null);

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.StockUnitId)
            .WithErrorCode(InventoryItemValidationCodes.StockUnitIdRequired);
    }

    [Test]
    public void WhenConversionFactorIsNull_ShouldFailWithConversionFactorRequired()
    {
        var command = new CreateLocalMaterialCommand(
            Guid.NewGuid(),
            "Phân bón",
            Guid.NewGuid(),
            null,
            null);

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.ConversionFactor)
            .WithErrorCode(InventoryItemValidationCodes.ConversionFactorRequired);
    }

    [TestCase("0")]
    [TestCase("-1")]
    [TestCase("-0.0001")]
    public void WhenConversionFactorIsZeroOrNegative_ShouldFailWithConversionFactorPositive(string factorString)
    {
        var factor = decimal.Parse(factorString, System.Globalization.CultureInfo.InvariantCulture);
        var command = new CreateLocalMaterialCommand(
            Guid.NewGuid(),
            "Phân bón",
            Guid.NewGuid(),
            factor,
            null);

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.ConversionFactor)
            .WithErrorCode(InventoryItemValidationCodes.ConversionFactorPositive);
    }

    [Test]
    public void WhenConversionFactorExceedsMaxRange_ShouldFailWithConversionFactorOutOfRange()
    {
        var command = new CreateLocalMaterialCommand(
            Guid.NewGuid(),
            "Phân bón",
            Guid.NewGuid(),
            100000000000000m,
            null);

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.ConversionFactor)
            .WithErrorCode(InventoryItemValidationCodes.ConversionFactorOutOfRange);
    }

    [TestCase("0.00001")]
    [TestCase("1.12345")]
    [TestCase("2.00009")]
    public void WhenConversionFactorHasMoreThan4MeaningfulDecimals_ShouldFailWithConversionFactorPrecisionInvalid(string factorString)
    {
        var factor = decimal.Parse(factorString, System.Globalization.CultureInfo.InvariantCulture);
        var command = new CreateLocalMaterialCommand(
            Guid.NewGuid(),
            "Phân bón",
            Guid.NewGuid(),
            factor,
            null);

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.ConversionFactor)
            .WithErrorCode(InventoryItemValidationCodes.ConversionFactorPrecisionInvalid);
    }

    [TestCase("1.50000")]
    [TestCase("1.0000")]
    [TestCase("0.0001")]
    [TestCase("99999999999999.9999")]
    public void WhenConversionFactorHasValidPrecisionOrTrailingZeros_ShouldPassValidation(string factorString)
    {
        var factor = decimal.Parse(factorString, System.Globalization.CultureInfo.InvariantCulture);
        var command = new CreateLocalMaterialCommand(
            Guid.NewGuid(),
            "Phân bón",
            Guid.NewGuid(),
            factor,
            Guid.NewGuid());

        var result = _validator.TestValidate(command);

        result.ShouldNotHaveValidationErrorFor(x => x.ConversionFactor);
    }

    [Test]
    public void WhenPurchasePackageUnitIdEmptyGuid_ShouldFailWithPurchasePackageUnitIdInvalidValue()
    {
        var command = new CreateLocalMaterialCommand(
            Guid.NewGuid(),
            "Phân bón",
            Guid.NewGuid(),
            1.0m,
            Guid.Empty);

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.PurchasePackageUnitId)
            .WithErrorCode(InventoryItemValidationCodes.PurchasePackageUnitIdInvalidValue);
    }

    [Test]
    public void WhenFactorNotOneWithoutPackageUnit_ShouldFailWithRequiresPackageUnit()
    {
        var command = new CreateLocalMaterialCommand(
            Guid.NewGuid(),
            "Phân bón",
            Guid.NewGuid(),
            25m,
            null);

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.ConversionFactor)
            .WithErrorCode(InventoryItemValidationCodes.ConversionFactorRequiresPackageUnit);
    }

    [Test]
    public void WhenFactorNotOneWithPackageUnit_ShouldNotHaveConversionFactorError()
    {
        var command = new CreateLocalMaterialCommand(
            Guid.NewGuid(),
            "Phân bón",
            Guid.NewGuid(),
            25m,
            Guid.NewGuid());

        var result = _validator.TestValidate(command);

        result.ShouldNotHaveValidationErrorFor(x => x.ConversionFactor);
    }

    [Test]
    public void WhenFactorOneWithoutPackageUnit_ShouldNotHaveConversionFactorError()
    {
        var command = new CreateLocalMaterialCommand(
            Guid.NewGuid(),
            "Phân bón",
            Guid.NewGuid(),
            1.0m,
            null);

        var result = _validator.TestValidate(command);

        result.ShouldNotHaveValidationErrorFor(x => x.ConversionFactor);
    }

    [Test]
    public void WhenFactorNotPositiveWithoutPackageUnit_ShouldNotFailWithRequiresPackageUnit()
    {
        var command = new CreateLocalMaterialCommand(
            Guid.NewGuid(),
            "Phân bón",
            Guid.NewGuid(),
            0m,
            null);

        var result = _validator.TestValidate(command);

        Assert.That(
            result.Errors.Select(e => e.ErrorCode),
            Does.Not.Contain(InventoryItemValidationCodes.ConversionFactorRequiresPackageUnit));
    }
}
