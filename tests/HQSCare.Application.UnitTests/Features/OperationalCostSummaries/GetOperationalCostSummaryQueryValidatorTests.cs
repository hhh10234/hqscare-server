using System.Globalization;
using FluentValidation.TestHelper;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.OperationalCostSummaries.Queries.GetOperationalCostSummary;
using NUnit.Framework;
using HQSCare.Application.Features.OperationalCostSummaries.Common;
using HQSCare.Application.Features.OperationalCostSummaries.Validation;

namespace HQSCare.Application.UnitTests.Features.OperationalCostSummaries;

[TestFixture]
public class GetOperationalCostSummaryQueryValidatorTests
{
    private GetOperationalCostSummaryQueryValidator _validator = null!;

    [SetUp]
    public void SetUp()
    {
        _validator = new GetOperationalCostSummaryQueryValidator();
    }

    private static GetOperationalCostSummaryQuery ValidQuery() =>
        new(Guid.NewGuid(), CostSummaryScope.Zone, new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30));

    [TestCase(CostSummaryScope.Task)]
    [TestCase(CostSummaryScope.Zone)]
    [TestCase(CostSummaryScope.CropSeason)]
    public void Validate_ValidQueryForEachScope_HasNoErrors(CostSummaryScope scope)
    {
        var query = ValidQuery() with { Scope = scope };

        var result = _validator.TestValidate(query);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_BoundaryValues_HasNoErrors()
    {
        var query = ValidQuery() with
        {
            FromDate = new DateOnly(2000, 1, 1),
            ToDate = new DateOnly(2100, 12, 31),
            TargetId = Guid.NewGuid(),
            PageNumber = 1,
            PageSize = 100
        };

        var result = _validator.TestValidate(query);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_SameFromAndToDate_HasNoErrors()
    {
        var query = ValidQuery() with
        {
            FromDate = new DateOnly(2026, 11, 12),
            ToDate = new DateOnly(2026, 11, 12)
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
            .WithErrorCode(OperationalCostSummaryValidationCodes.OrchardIdRequired);
    }

    [Test]
    public void Validate_MissingScope_ReturnsScopeRequiredOnly()
    {
        var query = ValidQuery() with { Scope = null };

        var result = _validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.Scope)
            .WithErrorCode(OperationalCostSummaryValidationCodes.ScopeRequired);
        Assert.That(result.Errors.Any(e => e.ErrorCode == OperationalCostSummaryValidationCodes.ScopeInvalidValue), Is.False);
    }

    [TestCase(0)]
    [TestCase(99)]
    public void Validate_UndefinedScope_ReturnsScopeInvalidValue(int value)
    {
        var query = ValidQuery() with { Scope = (CostSummaryScope)value };

        var result = _validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.Scope)
            .WithErrorCode(OperationalCostSummaryValidationCodes.ScopeInvalidValue);
    }

    [Test]
    public void Validate_EmptyTargetId_ReturnsTargetIdInvalidValue()
    {
        var query = ValidQuery() with { TargetId = Guid.Empty };

        var result = _validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.TargetId)
            .WithErrorCode(OperationalCostSummaryValidationCodes.TargetIdInvalidValue);
    }

    [Test]
    public void Validate_NullTargetId_HasNoErrors()
    {
        var query = ValidQuery() with { TargetId = null };

        var result = _validator.TestValidate(query);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_MissingFromDate_ReturnsFromDateRequired()
    {
        var query = ValidQuery() with { FromDate = null };

        var result = _validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.FromDate)
            .WithErrorCode(OperationalCostSummaryValidationCodes.FromDateRequired);
        Assert.That(result.Errors.Any(e => e.ErrorCode == OperationalCostSummaryValidationCodes.ToDateBeforeFromDate), Is.False);
    }

    [Test]
    public void Validate_MissingToDate_ReturnsToDateRequired()
    {
        var query = ValidQuery() with { ToDate = null };

        var result = _validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.ToDate)
            .WithErrorCode(OperationalCostSummaryValidationCodes.ToDateRequired);
        Assert.That(result.Errors.Any(e => e.ErrorCode == OperationalCostSummaryValidationCodes.ToDateBeforeFromDate), Is.False);
    }

    [TestCase("1999-12-31")]
    [TestCase("2101-01-01")]
    public void Validate_FromDateOutOfRange_ReturnsFromDateOutOfRange(string rawDate)
    {
        var date = DateOnly.Parse(rawDate, CultureInfo.InvariantCulture);
        var query = ValidQuery() with
        {
            FromDate = date,
            ToDate = new DateOnly(2100, 12, 31)
        };

        var result = _validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.FromDate)
            .WithErrorCode(OperationalCostSummaryValidationCodes.FromDateOutOfRange);
        Assert.That(result.Errors.Any(e => e.ErrorCode == OperationalCostSummaryValidationCodes.ToDateBeforeFromDate), Is.False);
    }

    [TestCase("1999-12-31")]
    [TestCase("2101-01-01")]
    public void Validate_ToDateOutOfRange_ReturnsToDateOutOfRange(string rawDate)
    {
        var date = DateOnly.Parse(rawDate, CultureInfo.InvariantCulture);
        var query = ValidQuery() with
        {
            FromDate = new DateOnly(2000, 1, 1),
            ToDate = date
        };

        var result = _validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.ToDate)
            .WithErrorCode(OperationalCostSummaryValidationCodes.ToDateOutOfRange);
        Assert.That(result.Errors.Any(e => e.ErrorCode == OperationalCostSummaryValidationCodes.ToDateBeforeFromDate), Is.False);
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
            .WithErrorCode(OperationalCostSummaryValidationCodes.ToDateBeforeFromDate);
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
