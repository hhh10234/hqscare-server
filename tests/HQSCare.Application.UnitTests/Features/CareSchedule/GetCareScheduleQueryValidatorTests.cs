using FluentValidation.TestHelper;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.CareSchedule.Queries.GetCareSchedule;
using NUnit.Framework;
using HQSCare.Application.Features.CareSchedule.Validation;

namespace HQSCare.Application.UnitTests.Features.CareSchedule;

[TestFixture]
public sealed class GetCareScheduleQueryValidatorTests
{
    private GetCareScheduleQueryValidator _validator = null!;

    [SetUp]
    public void SetUp()
    {
        _validator = new GetCareScheduleQueryValidator();
    }

    [Test]
    public void UT_SKD_021_WhenFromDateGreaterThanToDate_FailsWithDateRangeInvalid()
    {
        var query = new GetCareScheduleQuery(
            OrchardId: Guid.NewGuid(),
            FromDate: new DateOnly(2026, 11, 20),
            ToDate: new DateOnly(2026, 11, 10));

        var result = _validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor("dateRange")
            .WithErrorCode(CareScheduleValidationCodes.DateRangeInvalid);
    }

    [Test]
    public void UT_SKD_021_WhenFromDateEqualsToDateOrOpenEnded_PassesValidation()
    {
        var sameDate = new DateOnly(2026, 11, 10);
        var sameDateQuery = new GetCareScheduleQuery(
            OrchardId: Guid.NewGuid(),
            FromDate: sameDate,
            ToDate: sameDate);
        var fromOnlyQuery = new GetCareScheduleQuery(
            OrchardId: Guid.NewGuid(),
            FromDate: sameDate);
        var toOnlyQuery = new GetCareScheduleQuery(
            OrchardId: Guid.NewGuid(),
            ToDate: sameDate);

        Assert.Multiple(() =>
        {
            _validator.TestValidate(sameDateQuery).ShouldNotHaveAnyValidationErrors();
            _validator.TestValidate(fromOnlyQuery).ShouldNotHaveAnyValidationErrors();
            _validator.TestValidate(toOnlyQuery).ShouldNotHaveAnyValidationErrors();
        });
    }

    [TestCase(0)]
    [TestCase(-1)]
    public void UT_SKD_022_WhenPageNumberIsLessThanOne_FailsWithPageNumberInvalid(int pageNumber)
    {
        var query = new GetCareScheduleQuery(
            OrchardId: Guid.NewGuid(),
            PageNumber: pageNumber,
            PageSize: 20);

        var result = _validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.PageNumber)
            .WithErrorCode(CommonValidationCodes.PageNumberOutOfRange);
    }

    [TestCase(0)]
    [TestCase(-1)]
    [TestCase(101)]
    public void UT_SKD_022_WhenPageSizeIsOutOfBounds_FailsWithPageSizeInvalid(int pageSize)
    {
        var query = new GetCareScheduleQuery(
            OrchardId: Guid.NewGuid(),
            PageNumber: 1,
            PageSize: pageSize);

        var result = _validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.PageSize)
            .WithErrorCode(CommonValidationCodes.PageSizeOutOfRange);
    }

    [Test]
    public void UT_SKD_022_WhenPageOffsetOverflowsIntMax_FailsWithPageNumberOutOfRange()
    {
        var query = new GetCareScheduleQuery(
            OrchardId: Guid.NewGuid(),
            PageNumber: 150_000_000,
            PageSize: 20);

        var result = _validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.PageNumber)
            .WithErrorCode(CommonValidationCodes.PageNumberOutOfRange);
    }

    [TestCase(1, 20)]
    [TestCase(1, 1)]
    [TestCase(1, 100)]
    public void UT_SKD_022_WhenPaginationBoundariesAreValid_PassesValidation(int pageNumber, int pageSize)
    {
        var query = new GetCareScheduleQuery(
            OrchardId: Guid.NewGuid(),
            PageNumber: pageNumber,
            PageSize: pageSize);

        var result = _validator.TestValidate(query);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [TestCase(null)]
    [TestCase(" recurring ")]
    [TestCase("ONETIME")]
    public void UT_SKD_023_WhenCareTypeIsValidOrOmitted_PassesValidation(string? careType)
    {
        var query = new GetCareScheduleQuery(
            OrchardId: Guid.NewGuid(),
            CareType: careType);

        var result = _validator.TestValidate(query);

        result.ShouldNotHaveValidationErrorFor(x => x.CareType);
    }

    [TestCase("InvalidType")]
    [TestCase("1")]
    [TestCase("")]
    [TestCase("   ")]
    public void UT_SKD_023_WhenCareTypeIsInvalidOrBlank_FailsWithCareTypeInvalid(string careType)
    {
        var query = new GetCareScheduleQuery(
            OrchardId: Guid.NewGuid(),
            CareType: careType);

        var result = _validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.CareType)
            .WithErrorCode(CareScheduleValidationCodes.CareTypeInvalid);
    }

    [TestCase(null)]
    [TestCase("Scheduled, InProgress, Planned")]
    [TestCase("completed , verified , cancelled")]
    public void UT_SKD_024_WhenStatusCommaListIsValidOrOmitted_PassesValidation(string? status)
    {
        var query = new GetCareScheduleQuery(
            OrchardId: Guid.NewGuid(),
            Status: status);

        var result = _validator.TestValidate(query);

        result.ShouldNotHaveValidationErrorFor(x => x.Status);
    }

    [TestCase(" , , ")]
    [TestCase(",,")]
    [TestCase("Scheduled, 2, Done")]
    [TestCase("InvalidStatus")]
    public void UT_SKD_024_WhenStatusCommaListIsInvalid_FailsWithStatusInvalid(string status)
    {
        var query = new GetCareScheduleQuery(
            OrchardId: Guid.NewGuid(),
            Status: status);

        var result = _validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.Status)
            .WithErrorCode(CareScheduleValidationCodes.StatusInvalid);
    }

    [TestCase(null)]
    [TestCase("WaitingVerification, Overdue")]
    [TestCase(" due , normal ")]
    public void UT_SKD_025_WhenOperationalStateCommaListIsValidOrOmitted_PassesValidation(string? operationalState)
    {
        var query = new GetCareScheduleQuery(
            OrchardId: Guid.NewGuid(),
            OperationalState: operationalState);

        var result = _validator.TestValidate(query);

        result.ShouldNotHaveValidationErrorFor(x => x.OperationalState);
    }

    [TestCase(",,")]
    [TestCase(" , , ")]
    [TestCase("Pending")]
    [TestCase("Unknown")]
    [TestCase("1")]
    public void UT_SKD_025_WhenOperationalStateCommaListIsInvalid_FailsWithOperationalStateInvalid(string operationalState)
    {
        var query = new GetCareScheduleQuery(
            OrchardId: Guid.NewGuid(),
            OperationalState: operationalState);

        var result = _validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.OperationalState)
            .WithErrorCode(CareScheduleValidationCodes.OperationalStateInvalid);
    }

    [Test]
    public void UT_SKD_026_WhenOrchardIdIsEmptyGuid_FailsWithOrchardIdInvalid()
    {
        var query = new GetCareScheduleQuery(OrchardId: Guid.Empty);

        var result = _validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.OrchardId)
            .WithErrorCode(CommonValidationCodes.OrchardIdInvalid);
    }

    [Test]
    public void UT_SKD_026_WhenCropSeasonIdIsEmptyGuid_FailsWithCropSeasonIdInvalid()
    {
        var query = new GetCareScheduleQuery(
            OrchardId: Guid.NewGuid(),
            CropSeasonId: Guid.Empty);

        var result = _validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.CropSeasonId)
            .WithErrorCode(CommonValidationCodes.CropSeasonIdInvalid);
    }

    [Test]
    public void UT_SKD_026_WhenZoneIdIsEmptyGuid_FailsWithZoneIdInvalid()
    {
        var query = new GetCareScheduleQuery(
            OrchardId: Guid.NewGuid(),
            ZoneId: Guid.Empty);

        var result = _validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.ZoneId)
            .WithErrorCode(CommonValidationCodes.ZoneIdInvalid);
    }

    [Test]
    public void UT_SKD_026_WhenStageIdIsEmptyGuid_FailsWithStageIdInvalid()
    {
        var query = new GetCareScheduleQuery(
            OrchardId: Guid.NewGuid(),
            StageId: Guid.Empty);

        var result = _validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.StageId)
            .WithErrorCode(CommonValidationCodes.StageIdInvalid);
    }

    [Test]
    public void UT_SKD_026_WhenCanonicalAndConvenienceIdsAreValid_PassesValidation()
    {
        var canonical = new GetCareScheduleQuery(
            OrchardId: Guid.NewGuid(),
            CropSeasonId: Guid.NewGuid(),
            ZoneId: Guid.NewGuid(),
            StageId: Guid.NewGuid());
        var convenience = new GetCareScheduleQuery(
            OrchardId: null,
            CropSeasonId: Guid.NewGuid(),
            ZoneId: Guid.NewGuid(),
            StageId: Guid.NewGuid());

        Assert.Multiple(() =>
        {
            _validator.TestValidate(canonical).ShouldNotHaveAnyValidationErrors();
            _validator.TestValidate(convenience).ShouldNotHaveAnyValidationErrors();
        });
    }
}
