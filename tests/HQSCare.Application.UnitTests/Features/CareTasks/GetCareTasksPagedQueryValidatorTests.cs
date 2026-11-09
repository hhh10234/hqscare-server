using FluentValidation.TestHelper;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.CareTasks.Queries.GetCareTasksPaged;
using HQSCare.Domain.Enums;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.CareTasks;

[TestFixture]
public class GetCareTasksPagedQueryValidatorTests
{
    private GetCareTasksPagedQueryValidator _validator = null!;

    [SetUp]
    public void SetUp()
    {
        _validator = new GetCareTasksPagedQueryValidator();
    }

    [Test]
    public void WhenQueryIsValid_ShouldPassValidation()
    {
        var query = new GetCareTasksPagedQuery(
            Guid.NewGuid(),
            PageNumber: 1,
            PageSize: 10,
            Status: CareTaskStatus.Scheduled,
            TaskType: CareTaskType.RoutineCare,
            ZoneId: Guid.NewGuid(),
            CropSeasonId: Guid.NewGuid(),
            FromDate: new DateOnly(2026, 11, 1),
            ToDate: new DateOnly(2026, 11, 30),
            IsOverdueOnly: false);

        var result = _validator.TestValidate(query);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void WhenMemberOrchardIdIsEmpty_ShouldFailWithMemberOrchardIdRequired()
    {
        var query = new GetCareTasksPagedQuery(Guid.Empty);
        var result = _validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.MemberOrchardId)
            .WithErrorCode(CareTaskValidationCodes.MemberOrchardIdRequired);
    }

    [TestCase(0)]
    [TestCase(-1)]
    public void WhenPageNumberIsLessThan1_ShouldFailWithPageNumberOutOfRange(int pageNumber)
    {
        var query = new GetCareTasksPagedQuery(Guid.NewGuid(), PageNumber: pageNumber);
        var result = _validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.PageNumber)
            .WithErrorCode(CareTaskValidationCodes.PageNumberOutOfRange);
    }

    [TestCase(0)]
    [TestCase(-1)]
    [TestCase(101)]
    public void WhenPageSizeIsOutOfRange_ShouldFailWithPageSizeOutOfRange(int pageSize)
    {
        var query = new GetCareTasksPagedQuery(Guid.NewGuid(), PageSize: pageSize);
        var result = _validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.PageSize)
            .WithErrorCode(CareTaskValidationCodes.PageSizeOutOfRange);
    }

    [Test]
    public void WhenPageOffsetOverflows_ShouldFailWithPageNumberOutOfRange()
    {
        var query = new GetCareTasksPagedQuery(Guid.NewGuid(), PageNumber: int.MaxValue, PageSize: 100);
        var result = _validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.PageNumber)
            .WithErrorCode(CareTaskValidationCodes.PageNumberOutOfRange);
    }

    [Test]
    public void WhenStatusIsInvalidEnum_ShouldFailWithStatusInvalidValue()
    {
        var query = new GetCareTasksPagedQuery(Guid.NewGuid(), Status: (CareTaskStatus)999);
        var result = _validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.Status)
            .WithErrorCode(CareTaskValidationCodes.StatusInvalidValue);
    }

    [Test]
    public void WhenTaskTypeIsInvalidEnum_ShouldFailWithTaskTypeInvalidValue()
    {
        var query = new GetCareTasksPagedQuery(Guid.NewGuid(), TaskType: (CareTaskType)999);
        var result = _validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.TaskType)
            .WithErrorCode(CareTaskValidationCodes.TaskTypeInvalidValue);
    }

    [Test]
    public void WhenFromDateIsGreaterThanToDate_ShouldFailWithFromDateGreaterThanToDate()
    {
        var query = new GetCareTasksPagedQuery(
            Guid.NewGuid(),
            FromDate: new DateOnly(2026, 11, 20),
            ToDate: new DateOnly(2026, 11, 10));

        var result = _validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.FromDate)
            .WithErrorCode(CareTaskValidationCodes.FromDateGreaterThanToDate);
    }

    [Test]
    public void WhenFromDateEqualsToDate_ShouldPassValidation()
    {
        var query = new GetCareTasksPagedQuery(
            Guid.NewGuid(),
            FromDate: new DateOnly(2026, 11, 15),
            ToDate: new DateOnly(2026, 11, 15));

        var result = _validator.TestValidate(query);
        result.ShouldNotHaveValidationErrorFor(x => x.FromDate);
    }
}
