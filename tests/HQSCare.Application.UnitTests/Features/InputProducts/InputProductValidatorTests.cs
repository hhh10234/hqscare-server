using FluentValidation.TestHelper;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.InputProducts.Commands.CreateInputProduct;
using HQSCare.Application.Features.InputProducts.Commands.DeleteInputProduct;
using HQSCare.Application.Features.InputProducts.Commands.UpdateInputProduct;
using HQSCare.Application.Features.InputProducts.Commands.UpdateInputProductStatus;
using HQSCare.Application.Features.InputProducts.Queries.GetInputProductById;
using HQSCare.Application.Features.InputProducts.Queries.GetInputProductsPaged;
using HQSCare.Domain.Enums;
using NUnit.Framework;
using HQSCare.Application.Features.InputProducts.Validation;

namespace HQSCare.Application.UnitTests.Features.InputProducts;

[TestFixture]
public class InputProductValidatorTests
{
    [Test]
    public void CreateAndUpdate_WhenMultipleFieldsInvalid_PreserveOrderedFailures()
    {
        var create = new CreateInputProductCommand(null!, " ", "", new string('B', 101), null, null,
            VietGapPermittedStatus: (VietGapPermittedStatus)999, PreHarvestIntervalDays: -1, ReEntryIntervalHours: -1);
        var update = new UpdateInputProductCommand(Guid.Empty, create.ProductName, create.Category, create.PurchasePackage,
            create.Brand, null, null, [1], VietGapPermittedStatus: create.VietGapPermittedStatus,
            PreHarvestIntervalDays: -1, ReEntryIntervalHours: -1);

        (string, string, string)[] expected =
        [
            ("ProductName", InputProductValidationCodes.ProductNameRequired, "Product name is required."),
            ("Category", InputProductValidationCodes.CategoryRequired, "Category is required."),
            ("PurchasePackage", InputProductValidationCodes.PurchasePackageRequired, "Purchase package is required."),
            ("Brand", InputProductValidationCodes.BrandTooLong, "Brand must not exceed 100 characters."),
            ("VietGapPermittedStatus", InputProductValidationCodes.VietGapPermittedStatusInvalidValue, "VietGAP permitted status is invalid."),
            ("PreHarvestIntervalDays", InputProductValidationCodes.PreHarvestIntervalDaysNegative, "Pre-harvest interval days cannot be negative."),
            ("ReEntryIntervalHours", InputProductValidationCodes.ReEntryIntervalHoursNegative, "Re-entry interval hours cannot be negative."),
        ];
        (string, string, string)[] expectedUpdate =
        [
            ("Id", InputProductValidationCodes.IdRequired, "Input product identifier is required."),
            ("RowVersion", InputProductValidationCodes.RowVersionInvalidFormat, "Row version must contain exactly eight bytes."),
            .. expected,
        ];

        Assert.Multiple(() =>
        {
            Assert.That(new CreateInputProductCommandValidator().Validate(create).Errors
                .Select(e => (e.PropertyName, e.ErrorCode, e.ErrorMessage)), Is.EqualTo(expected));
            Assert.That(new UpdateInputProductCommandValidator().Validate(update).Errors
                .Select(e => (e.PropertyName, e.ErrorCode, e.ErrorMessage)), Is.EqualTo(expectedUpdate));
        });
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void Create_WhenRequiredTextMissing_ReturnsFieldCodes(string? value)
    {
        var result = new CreateInputProductCommandValidator().TestValidate(
            new CreateInputProductCommand(value!, value!, value!, null, null, null));
        result.ShouldHaveValidationErrorFor(x => x.ProductName)
            .WithErrorCode(InputProductValidationCodes.ProductNameRequired);
        result.ShouldHaveValidationErrorFor(x => x.Category)
            .WithErrorCode(InputProductValidationCodes.CategoryRequired);
        result.ShouldHaveValidationErrorFor(x => x.PurchasePackage)
            .WithErrorCode(InputProductValidationCodes.PurchasePackageRequired);
    }

    [Test]
    public void Create_WhenTextTooLong_ReturnsFieldCodes()
    {
        var result = new CreateInputProductCommandValidator().TestValidate(
            new CreateInputProductCommand(
                new string('P', 151),
                new string('C', 51),
                new string('K', 101),
                new string('B', 101),
                new string('M', 151),
                new string('A', 251)));
        result.ShouldHaveValidationErrorFor(x => x.ProductName)
            .WithErrorCode(InputProductValidationCodes.ProductNameTooLong);
        result.ShouldHaveValidationErrorFor(x => x.Category)
            .WithErrorCode(InputProductValidationCodes.CategoryTooLong);
        result.ShouldHaveValidationErrorFor(x => x.PurchasePackage)
            .WithErrorCode(InputProductValidationCodes.PurchasePackageTooLong);
        result.ShouldHaveValidationErrorFor(x => x.Brand)
            .WithErrorCode(InputProductValidationCodes.BrandTooLong);
        result.ShouldHaveValidationErrorFor(x => x.Manufacturer)
            .WithErrorCode(InputProductValidationCodes.ManufacturerTooLong);
        result.ShouldHaveValidationErrorFor(x => x.ActiveIngredient)
            .WithErrorCode(InputProductValidationCodes.ActiveIngredientTooLong);
    }

    [Test]
    public void Create_WhenTrimmedTextAtStorageLimits_IsValid()
    {
        new CreateInputProductCommandValidator().TestValidate(new CreateInputProductCommand(
            $" {new string('P', 150)} ",
            $" {new string('C', 50)} ",
            $" {new string('K', 100)} ",
            $" {new string('B', 100)} ",
            $" {new string('M', 150)} ",
            $" {new string('A', 250)} "))
            .ShouldNotHaveAnyValidationErrors();

        new CreateInputProductCommandValidator().TestValidate(new CreateInputProductCommand(
            "Product",
            "Category",
            "Package",
            null,
            null,
            null))
            .ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Update_WhenIdAndVersionMissing_ReturnsFieldCodes()
    {
        var result = new UpdateInputProductCommandValidator().TestValidate(
            new UpdateInputProductCommand(Guid.Empty, "Product", "Category", "Package", null, null, null, []));
        result.ShouldHaveValidationErrorFor(x => x.Id)
            .WithErrorCode(InputProductValidationCodes.IdRequired);
        result.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(InputProductValidationCodes.RowVersionRequired);
    }

    [TestCase(1)]
    [TestCase(7)]
    [TestCase(9)]
    public void Update_WhenVersionLengthInvalid_ReturnsFieldCode(int length)
    {
        var result = new UpdateInputProductCommandValidator().TestValidate(
            new UpdateInputProductCommand(Guid.NewGuid(), "Product", "Category", "Package", null, null, null, new byte[length]));
        result.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(InputProductValidationCodes.RowVersionInvalidFormat);
    }

    [Test]
    public void Update_WhenTextInvalid_ReturnsSameCodesAsCreate()
    {
        var result = new UpdateInputProductCommandValidator().TestValidate(
            new UpdateInputProductCommand(
                Guid.NewGuid(),
                "",
                "   ",
                "",
                new string('B', 101),
                new string('M', 151),
                new string('A', 251),
                new byte[8]));
        result.ShouldHaveValidationErrorFor(x => x.ProductName)
            .WithErrorCode(InputProductValidationCodes.ProductNameRequired);
        result.ShouldHaveValidationErrorFor(x => x.Category)
            .WithErrorCode(InputProductValidationCodes.CategoryRequired);
        result.ShouldHaveValidationErrorFor(x => x.PurchasePackage)
            .WithErrorCode(InputProductValidationCodes.PurchasePackageRequired);
        result.ShouldHaveValidationErrorFor(x => x.Brand)
            .WithErrorCode(InputProductValidationCodes.BrandTooLong);
        result.ShouldHaveValidationErrorFor(x => x.Manufacturer)
            .WithErrorCode(InputProductValidationCodes.ManufacturerTooLong);
        result.ShouldHaveValidationErrorFor(x => x.ActiveIngredient)
            .WithErrorCode(InputProductValidationCodes.ActiveIngredientTooLong);
    }

    [Test]
    public void Status_WhenMissingValues_ReturnsFieldCodes()
    {
        var result = new UpdateInputProductStatusCommandValidator().TestValidate(
            new UpdateInputProductStatusCommand(Guid.Empty, null, []));
        result.ShouldHaveValidationErrorFor(x => x.Id)
            .WithErrorCode(InputProductValidationCodes.IdRequired);
        result.ShouldHaveValidationErrorFor(x => x.IsActive)
            .WithErrorCode(InputProductValidationCodes.IsActiveRequired);
        result.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(InputProductValidationCodes.RowVersionRequired);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void Status_WhenBooleanProvided_IsValid(bool active)
    {
        new UpdateInputProductStatusCommandValidator().TestValidate(
            new UpdateInputProductStatusCommand(Guid.NewGuid(), active, new byte[8]))
            .ShouldNotHaveAnyValidationErrors();
    }

    [TestCase(null)]
    [TestCase("")]
    public void Delete_WhenRowVersionMissing_ReturnsRequired(string? rowVersion)
    {
        var result = new DeleteInputProductCommandValidator().TestValidate(
            new DeleteInputProductCommand(Guid.NewGuid(), rowVersion!));
        result.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(InputProductValidationCodes.RowVersionRequired);
    }

    [TestCase("not-base64")]
    [TestCase("AQID")]
    public void Delete_WhenRowVersionNotEightByteBase64_ReturnsInvalidFormat(string rowVersion)
    {
        var result = new DeleteInputProductCommandValidator().TestValidate(
            new DeleteInputProductCommand(Guid.NewGuid(), rowVersion));
        result.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(InputProductValidationCodes.RowVersionInvalidFormat);
    }

    [Test]
    public void Delete_WhenValid_IsValid()
    {
        new DeleteInputProductCommandValidator().TestValidate(
            new DeleteInputProductCommand(Guid.NewGuid(), Convert.ToBase64String(new byte[8])))
            .ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Delete_WhenIdEmpty_ReturnsIdRequired()
    {
        var result = new DeleteInputProductCommandValidator().TestValidate(
            new DeleteInputProductCommand(Guid.Empty, Convert.ToBase64String(new byte[8])));
        result.ShouldHaveValidationErrorFor(x => x.Id)
            .WithErrorCode(InputProductValidationCodes.IdRequired);
    }

    [Test]
    public void GetById_WhenIdEmpty_ReturnsIdRequired()
    {
        var result = new GetInputProductByIdQueryValidator().TestValidate(
            new GetInputProductByIdQuery(Guid.Empty));
        result.ShouldHaveValidationErrorFor(x => x.Id)
            .WithErrorCode(InputProductValidationCodes.IdRequired);
    }

    [TestCase(0, 20)]
    [TestCase(1, 0)]
    [TestCase(1, 101)]
    public void List_WhenPaginationInvalid_ReturnsFailure(int page, int size)
    {
        var result = new GetInputProductsPagedQueryValidator()
            .Validate(new GetInputProductsPagedQuery(page, size));
        Assert.That(result.IsValid, Is.False);
        Assert.That(result.Errors.All(e => e.ErrorCode.StartsWith("Common.", StringComparison.Ordinal)), Is.True);
    }

    [Test]
    public void List_WhenSearchCategoryOrStatusInvalid_ReturnsCodes()
    {
        var result = new GetInputProductsPagedQueryValidator().TestValidate(
            new GetInputProductsPagedQuery(
                SearchTerm: new string('S', 101),
                Category: new string('C', 51),
                Status: (MasterDataStatus)99));
        result.ShouldHaveValidationErrorFor(x => x.SearchTerm)
            .WithErrorCode(CommonValidationCodes.SearchTermTooLong);
        result.ShouldHaveValidationErrorFor(x => x.Category)
            .WithErrorCode(InputProductValidationCodes.CategoryTooLong);
        result.ShouldHaveValidationErrorFor(x => x.Status)
            .WithErrorCode(InputProductValidationCodes.StatusInvalidValue);

        new GetInputProductsPagedQueryValidator().TestValidate(new GetInputProductsPagedQuery())
            .ShouldNotHaveAnyValidationErrors();
    }
}
