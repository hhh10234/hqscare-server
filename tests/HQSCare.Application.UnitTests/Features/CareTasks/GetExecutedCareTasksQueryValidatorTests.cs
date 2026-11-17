using FluentValidation.TestHelper;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.CareTasks.Queries.GetExecutedCareTasks;
using HQSCare.Domain.Enums;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.CareTasks;

[TestFixture]
public class GetExecutedCareTasksQueryValidatorTests
{
    private GetExecutedCareTasksQueryValidator _validator = null!;

    [SetUp]
    public void SetUp()
    {
        _validator = new GetExecutedCareTasksQueryValidator();
    }

    [Test]
    public void Validate_DefaultQuery_HasNoErrors()
    {
        var query = new GetExecutedCareTasksQuery(Guid.NewGuid());

        var result = _validator.TestValidate(query);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_AllFiltersValid_HasNoErrors()
    {
        var query = new GetExecutedCareTasksQuery(
            Guid.NewGuid(),
            Status: CareTaskStatus.Verified,
            LaborCostRecorded: false,
            FromDate: new DateOnly(2026, 11, 1),
            ToDate: new DateOnly(2026, 11, 30),
            PageNumber: 2,
            PageSize: 100);

        var result = _validator.TestValidate(query);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_EmptyOrchardId_ReturnsOrchardIdRequired()
    {
        var query = new GetExecutedCareTasksQuery(Guid.Empty);

        var result = _validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.OrchardId)
            .WithErrorCode(CareTaskValidationCodes.OrchardIdRequired);
    }

    [TestCase(CareTaskStatus.Completed)]
    [TestCase(CareTaskStatus.Verified)]
    public void Validate_StatusCompletedOrVerified_IsValid(CareTaskStatus status)
    {
        var query = new GetExecutedCareTasksQuery(Guid.NewGuid(), Status: status);

        var result = _validator.TestValidate(query);

        result.ShouldNotHaveValidationErrorFor(x => x.Status);
    }

    [TestCase(CareTaskStatus.Scheduled)]
    [TestCase(CareTaskStatus.InProgress)]
    [TestCase(CareTaskStatus.Cancelled)]
    [TestCase((CareTaskStatus)99)]
    public void Validate_StatusNotExecuted_ReturnsStatusInvalidValue(CareTaskStatus status)
    {
        var query = new GetExecutedCareTasksQuery(Guid.NewGuid(), Status: status);

        var result = _validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.Status)
            .WithErrorCode(CareTaskValidationCodes.StatusInvalidValue);
    }

    [Test]
    public void Validate_PageNumberBelowOne_ReturnsPageNumberOutOfRange()
    {
        var query = new GetExecutedCareTasksQuery(Guid.NewGuid(), PageNumber: 0);

        var result = _validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.PageNumber)
            .WithErrorCode(CommonValidationCodes.PageNumberOutOfRange);
    }

    [TestCase(0)]
    [TestCase(101)]
    public void Validate_PageSizeOutOfRange_ReturnsPageSizeOutOfRange(int pageSize)
    {
        var query = new GetExecutedCareTasksQuery(Guid.NewGuid(), PageSize: pageSize);

        var result = _validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.PageSize)
            .WithErrorCode(CommonValidationCodes.PageSizeOutOfRange);
    }

    [Test]
    public void Validate_PageOffsetTooLarge_ReturnsPageNumberOutOfRange()
    {
        var query = new GetExecutedCareTasksQuery(
            Guid.NewGuid(),
            PageNumber: int.MaxValue,
            PageSize: 100);

        var result = _validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.PageNumber)
            .WithErrorCode(CommonValidationCodes.PageNumberOutOfRange);
    }

    [TestCase(1999, 12, 31)]
    [TestCase(2101, 1, 1)]
    public void Validate_FromDateOutOfRange_ReturnsFromDateOutOfRange(int year, int month, int day)
    {
        var query = new GetExecutedCareTasksQuery(
            Guid.NewGuid(),
            FromDate: new DateOnly(year, month, day));

        var result = _validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.FromDate)
            .WithErrorCode(CareTaskValidationCodes.FromDateOutOfRange);
    }

    [TestCase(1999, 12, 31)]
    [TestCase(2101, 1, 1)]
    public void Validate_ToDateOutOfRange_ReturnsToDateOutOfRange(int year, int month, int day)
    {
        var query = new GetExecutedCareTasksQuery(
            Guid.NewGuid(),
            ToDate: new DateOnly(year, month, day));

        var result = _validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.ToDate)
            .WithErrorCode(CareTaskValidationCodes.ToDateOutOfRange);
    }

    [Test]
    public void Validate_FromDateAfterToDate_ReturnsFromDateGreaterThanToDate()
    {
        var query = new GetExecutedCareTasksQuery(
            Guid.NewGuid(),
            FromDate: new DateOnly(2026, 11, 30),
            ToDate: new DateOnly(2026, 11, 1));

        var result = _validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.FromDate)
            .WithErrorCode(CareTaskValidationCodes.FromDateGreaterThanToDate);
    }

    [Test]
    public void Validate_SameDayRange_IsValid()
    {
        var date = new DateOnly(2026, 11, 15);
        var query = new GetExecutedCareTasksQuery(
            Guid.NewGuid(),
            FromDate: date,
            ToDate: date);

        var result = _validator.TestValidate(query);

        result.ShouldNotHaveValidationErrorFor(x => x.FromDate);
        result.ShouldNotHaveValidationErrorFor(x => x.ToDate);
    }

    [Test]
    public void Validate_ReversedRangeWithOutOfRangeDate_ReportsOnlyRangeError()
    {
        var query = new GetExecutedCareTasksQuery(
            Guid.NewGuid(),
            FromDate: new DateOnly(2026, 11, 30),
            ToDate: new DateOnly(2101, 1, 1));

        var result = _validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.ToDate)
            .WithErrorCode(CareTaskValidationCodes.ToDateOutOfRange);
        result.ShouldNotHaveValidationErrorFor(x => x.FromDate);
    }

    [Test]
    public void Validate_OpenEndedRange_IsValid()
    {
        var queryFromOnly = new GetExecutedCareTasksQuery(
            Guid.NewGuid(),
            FromDate: new DateOnly(2026, 11, 1));

        var resultFromOnly = _validator.TestValidate(queryFromOnly);
        resultFromOnly.ShouldNotHaveAnyValidationErrors();

        var queryToOnly = new GetExecutedCareTasksQuery(
            Guid.NewGuid(),
            ToDate: new DateOnly(2026, 11, 30));

        var resultToOnly = _validator.TestValidate(queryToOnly);
        resultToOnly.ShouldNotHaveAnyValidationErrors();
    }
}
