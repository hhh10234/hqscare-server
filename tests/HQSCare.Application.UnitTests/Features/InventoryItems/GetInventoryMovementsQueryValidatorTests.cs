using FluentValidation.TestHelper;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.InventoryItems.Queries.GetInventoryMovements;
using NUnit.Framework;
using HQSCare.Application.Features.InventoryItems.Validation;

namespace HQSCare.Application.UnitTests.Features.InventoryItems;

[TestFixture]
public class GetInventoryMovementsQueryValidatorTests
{
    private GetInventoryMovementsQueryValidator _validator = null!;

    [SetUp]
    public void SetUp()
    {
        _validator = new GetInventoryMovementsQueryValidator();
    }

    private static GetInventoryMovementsQuery CreateValidQuery() =>
        new(
            OrchardId: Guid.NewGuid(),
            ItemId: Guid.NewGuid(),
            FromDate: null,
            ToDate: null,
            PageNumber: 1,
            PageSize: 20);

    private static readonly (DateOnly? From, DateOnly? To)[] ValidDatePairs =
    [
        (null, null),
        (new DateOnly(2026, 11, 5), null),
        (null, new DateOnly(2026, 11, 6)),
        (new DateOnly(2026, 11, 5), new DateOnly(2026, 11, 6)),
        (new DateOnly(2026, 11, 5), new DateOnly(2026, 11, 5)),
        (new DateOnly(2000, 1, 1), new DateOnly(2000, 1, 1)),
        (new DateOnly(2100, 12, 31), new DateOnly(2100, 12, 31)),
        (new DateOnly(2000, 1, 1), new DateOnly(2100, 12, 31)),
    ];

    [TestCaseSource(nameof(ValidDatePairs))]
    public void Validate_ValidQuery_HasNoErrors((DateOnly? From, DateOnly? To) pair)
    {
        var query = CreateValidQuery() with { FromDate = pair.From, ToDate = pair.To };
        var result = _validator.TestValidate(query);
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_EmptyOrchardId_ReturnsRequired()
    {
        var query = CreateValidQuery() with { OrchardId = Guid.Empty };
        var result = _validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.OrchardId)
            .WithErrorCode(InventoryItemValidationCodes.OrchardIdRequired);
    }

    [Test]
    public void Validate_EmptyItemId_ReturnsRequired()
    {
        var query = CreateValidQuery() with { ItemId = Guid.Empty };
        var result = _validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.ItemId)
            .WithErrorCode(InventoryItemValidationCodes.IdRequired);
    }

    [TestCase(0)]
    [TestCase(-1)]
    public void Validate_PageNumberBelowOne_ReturnsOutOfRange(int pageNumber)
    {
        var query = CreateValidQuery() with { PageNumber = pageNumber };
        var result = _validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.PageNumber)
            .WithErrorCode(CommonValidationCodes.PageNumberOutOfRange);
    }

    [TestCase(0)]
    [TestCase(101)]
    public void Validate_PageSizeOutsideRange_ReturnsOutOfRange(int pageSize)
    {
        var query = CreateValidQuery() with { PageSize = pageSize };
        var result = _validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.PageSize)
            .WithErrorCode(CommonValidationCodes.PageSizeOutOfRange);
    }

    [Test]
    public void Validate_PageOffsetOverflow_ReturnsOutOfRange()
    {
        var query = CreateValidQuery() with { PageNumber = int.MaxValue, PageSize = 100 };
        var result = _validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.PageNumber)
            .WithErrorCode(CommonValidationCodes.PageNumberOutOfRange);
    }

    [TestCase(1999, 12, 31)]
    [TestCase(2101, 1, 1)]
    public void Validate_FromDateOutsideSupportedRange_ReturnsOutOfRange(int year, int month, int day)
    {
        var date = new DateOnly(year, month, day);
        var query = CreateValidQuery() with { FromDate = date };
        var result = _validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.FromDate)
            .WithErrorCode(InventoryItemValidationCodes.FromDateOutOfRange);
    }

    [TestCase(1999, 12, 31)]
    [TestCase(2101, 1, 1)]
    public void Validate_ToDateOutsideSupportedRange_ReturnsOutOfRange(int year, int month, int day)
    {
        var date = new DateOnly(year, month, day);
        var query = CreateValidQuery() with { ToDate = date };
        var result = _validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.ToDate)
            .WithErrorCode(InventoryItemValidationCodes.ToDateOutOfRange);
    }

    [Test]
    public void Validate_ToDateBeforeFromDate_ReturnsBeforeFromDate()
    {
        var query = CreateValidQuery() with
        {
            FromDate = new DateOnly(2026, 11, 10),
            ToDate = new DateOnly(2026, 11, 9),
        };
        var result = _validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.ToDate)
            .WithErrorCode(InventoryItemValidationCodes.ToDateBeforeFromDate);
    }

    [Test]
    public void Validate_DateOutOfRange_DoesNotAlsoReportBeforeFromDate()
    {
        var query = CreateValidQuery() with
        {
            FromDate = new DateOnly(2026, 11, 10),
            ToDate = new DateOnly(1999, 12, 31),
        };
        var result = _validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.ToDate)
            .WithErrorCode(InventoryItemValidationCodes.ToDateOutOfRange);
        Assert.That(result.Errors.Select(e => e.ErrorCode), Does.Not.Contain(InventoryItemValidationCodes.ToDateBeforeFromDate));
    }
}
