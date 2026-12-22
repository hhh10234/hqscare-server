using FluentValidation.TestHelper;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.CropSeasons.Queries.GetCropSeasonsPaged;
using NUnit.Framework;
using HQSCare.Application.Features.CropSeasons.Validation;

namespace HQSCare.Application.UnitTests.Features.CropSeasons;

[TestFixture]
public sealed class GetCropSeasonsPagedQueryValidatorTests
{
    private GetCropSeasonsPagedQueryValidator _validator = null!;

    [SetUp]
    public void SetUp()
    {
        _validator = new GetCropSeasonsPagedQueryValidator();
    }

    [Test]
    public void Validate_MissingMemberOrchardId_ReturnsMemberOrchardIdRequired()
    {
        var query = new GetCropSeasonsPagedQuery(null, null, null, null, 1, 20);
        var result = _validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.MemberOrchardId)
            .WithErrorCode(CropSeasonValidationCodes.MemberOrchardIdRequired);
    }

    [Test]
    public void Validate_EmptyMemberOrchardId_ReturnsMemberOrchardIdRequired()
    {
        var query = new GetCropSeasonsPagedQuery(Guid.Empty, null, null, null, 1, 20);
        var result = _validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.MemberOrchardId)
            .WithErrorCode(CropSeasonValidationCodes.MemberOrchardIdRequired);
    }

    [TestCase(0)]
    [TestCase(-1)]
    public void Validate_PageNumberOutOfRange_ReturnsPageNumberOutOfRange(int pageNumber)
    {
        var query = new GetCropSeasonsPagedQuery(Guid.NewGuid(), null, null, null, pageNumber, 20);
        var result = _validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.PageNumber)
            .WithErrorCode(CommonValidationCodes.PageNumberOutOfRange);
    }

    [TestCase(0)]
    [TestCase(-5)]
    [TestCase(101)]
    public void Validate_PageSizeOutOfRange_ReturnsPageSizeOutOfRange(int pageSize)
    {
        var query = new GetCropSeasonsPagedQuery(Guid.NewGuid(), null, null, null, 1, pageSize);
        var result = _validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.PageSize)
            .WithErrorCode(CommonValidationCodes.PageSizeOutOfRange);
    }

    [Test]
    public void Validate_OffsetOverflow_ReturnsPageNumberOutOfRange()
    {
        var query = new GetCropSeasonsPagedQuery(Guid.NewGuid(), null, null, null, int.MaxValue, 10);
        var result = _validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.PageNumber)
            .WithErrorCode(CommonValidationCodes.PageNumberOutOfRange);
    }

    [TestCase("NotAStatus")]
    [TestCase("999")]
    [TestCase("Active,Closed")]
    [TestCase("1")]
    [TestCase("0")]
    public void Validate_InvalidStatus_ReturnsStatusInvalidValue(string invalidStatus)
    {
        var query = new GetCropSeasonsPagedQuery(Guid.NewGuid(), null, null, invalidStatus, 1, 10);
        var result = _validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.Status)
            .WithErrorCode(CropSeasonValidationCodes.StatusInvalidValue);
    }

    [Test]
    public void Validate_EmptyZoneId_ReturnsZoneIdRequired()
    {
        var query = new GetCropSeasonsPagedQuery(Guid.NewGuid(), Guid.Empty, null, null, 1, 10);
        var result = _validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.ZoneId)
            .WithErrorCode(CropSeasonValidationCodes.ZoneIdRequired);
    }

    [Test]
    public void Validate_EmptyVarietyId_ReturnsVarietyIdRequired()
    {
        var query = new GetCropSeasonsPagedQuery(Guid.NewGuid(), null, Guid.Empty, null, 1, 10);
        var result = _validator.TestValidate(query);
        result.ShouldHaveValidationErrorFor(x => x.VarietyId)
            .WithErrorCode(CropSeasonValidationCodes.VarietyIdRequired);
    }

    [TestCase("Active")]
    [TestCase("Closed")]
    [TestCase("active")]
    [TestCase(null)]
    public void Validate_ValidQuery_PassesValidation(string? status)
    {
        var query = new GetCropSeasonsPagedQuery(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            status,
            1,
            20);

        var result = _validator.TestValidate(query);
        result.ShouldNotHaveAnyValidationErrors();
    }
}
