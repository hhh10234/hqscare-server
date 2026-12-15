using System.Globalization;
using FluentValidation.TestHelper;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.MaterialConsumption.Queries.GetMaterialConsumption;
using NUnit.Framework;
using HQSCare.Application.Features.MaterialConsumption.Validation;

namespace HQSCare.Application.UnitTests.Features.MaterialConsumption;

[TestFixture]
public class GetMaterialConsumptionQueryValidatorTests
{
    private GetMaterialConsumptionQueryValidator _validator = null!;

    [SetUp]
    public void SetUp()
    {
        _validator = new GetMaterialConsumptionQueryValidator();
    }

    private static GetMaterialConsumptionQuery ValidQuery() => new(Guid.NewGuid());

    [Test]
    public void Validate_NoFilters_HasNoErrors()
    {
        var result = _validator.TestValidate(ValidQuery());

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_AllFiltersAndBoundaryValues_HasNoErrors()
    {
        var query = ValidQuery() with
        {
            CropSeasonId = Guid.NewGuid(),
            ZoneId = Guid.NewGuid(),
            InventoryItemId = Guid.NewGuid(),
            FromDate = new DateOnly(2000, 1, 1),
            ToDate = new DateOnly(2100, 12, 31),
            PageNumber = 1,
            PageSize = 100
        };

        var result = _validator.TestValidate(query);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_OnlyFromDate_HasNoErrors()
    {
        var query = ValidQuery() with { FromDate = new DateOnly(2026, 11, 1), ToDate = null };

        var result = _validator.TestValidate(query);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_OnlyToDate_HasNoErrors()
    {
        var query = ValidQuery() with { FromDate = null, ToDate = new DateOnly(2026, 11, 30) };

        var result = _validator.TestValidate(query);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_SameFromAndToDate_HasNoErrors()
    {
        var query = ValidQuery() with
        {
            FromDate = new DateOnly(2026, 11, 13),
            ToDate = new DateOnly(2026, 11, 13)
        };

        var result = _validator.TestValidate(query);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_EmptyOrchardId_ReturnsOrchardIdRequired()
    {
        var query = ValidQuery() with { OrchardId = Guid.Empty };

        var result = _validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.OrchardId)
            .WithErrorCode(MaterialConsumptionValidationCodes.OrchardIdRequired);
    }

    [Test]
    public void Validate_EmptyCropSeasonId_ReturnsCropSeasonIdInvalidValue()
    {
        var query = ValidQuery() with { CropSeasonId = Guid.Empty };

        var result = _validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.CropSeasonId)
            .WithErrorCode(MaterialConsumptionValidationCodes.CropSeasonIdInvalidValue);
    }

    [Test]
    public void Validate_EmptyZoneId_ReturnsZoneIdInvalidValue()
    {
        var query = ValidQuery() with { ZoneId = Guid.Empty };

        var result = _validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.ZoneId)
            .WithErrorCode(MaterialConsumptionValidationCodes.ZoneIdInvalidValue);
    }

    [Test]
    public void Validate_EmptyInventoryItemId_ReturnsInventoryItemIdInvalidValue()
    {
        var query = ValidQuery() with { InventoryItemId = Guid.Empty };

        var result = _validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.InventoryItemId)
            .WithErrorCode(MaterialConsumptionValidationCodes.InventoryItemIdInvalidValue);
    }

    [TestCase("1999-12-31")]
    [TestCase("2101-01-01")]
    public void Validate_FromDateOutOfRange_ReturnsFromDateOutOfRange(string rawDate)
    {
        var date = DateOnly.Parse(rawDate, CultureInfo.InvariantCulture);
        var query = ValidQuery() with { FromDate = date, ToDate = new DateOnly(2100, 12, 31) };

        var result = _validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.FromDate)
            .WithErrorCode(MaterialConsumptionValidationCodes.FromDateOutOfRange);
        Assert.That(result.Errors.Any(e => e.ErrorCode == MaterialConsumptionValidationCodes.ToDateBeforeFromDate), Is.False);
    }

    [TestCase("1999-12-31")]
    [TestCase("2101-01-01")]
    public void Validate_ToDateOutOfRange_ReturnsToDateOutOfRange(string rawDate)
    {
        var date = DateOnly.Parse(rawDate, CultureInfo.InvariantCulture);
        var query = ValidQuery() with { FromDate = new DateOnly(2000, 1, 1), ToDate = date };

        var result = _validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.ToDate)
            .WithErrorCode(MaterialConsumptionValidationCodes.ToDateOutOfRange);
        Assert.That(result.Errors.Any(e => e.ErrorCode == MaterialConsumptionValidationCodes.ToDateBeforeFromDate), Is.False);
    }

    [Test]
    public void Validate_OnlyFromDateOutOfRange_ReturnsFromDateOutOfRange()
    {
        var query = ValidQuery() with { FromDate = new DateOnly(1999, 12, 31), ToDate = null };

        var result = _validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.FromDate)
            .WithErrorCode(MaterialConsumptionValidationCodes.FromDateOutOfRange);
    }

    [Test]
    public void Validate_ToDateBeforeFromDate_ReturnsBeforeFromDate()
    {
        var query = ValidQuery() with
        {
            FromDate = new DateOnly(2026, 11, 30),
            ToDate = new DateOnly(2026, 11, 1)
        };

        var result = _validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.ToDate)
            .WithErrorCode(MaterialConsumptionValidationCodes.ToDateBeforeFromDate);
    }

    [Test]
    public void Validate_PageNumberZero_ReturnsPageNumberOutOfRange()
    {
        var query = ValidQuery() with { PageNumber = 0 };

        var result = _validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.PageNumber)
            .WithErrorCode(CommonValidationCodes.PageNumberOutOfRange);
    }

    [TestCase(0)]
    [TestCase(101)]
    public void Validate_PageSizeOutOfRange_ReturnsPageSizeOutOfRange(int pageSize)
    {
        var query = ValidQuery() with { PageSize = pageSize };

        var result = _validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.PageSize)
            .WithErrorCode(CommonValidationCodes.PageSizeOutOfRange);
    }

    [Test]
    public void Validate_PageOffsetOverflow_ReturnsPageNumberOutOfRange()
    {
        var query = ValidQuery() with { PageNumber = int.MaxValue, PageSize = 100 };

        var result = _validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.PageNumber)
            .WithErrorCode(CommonValidationCodes.PageNumberOutOfRange);
    }
}
