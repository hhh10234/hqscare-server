using FluentValidation.TestHelper;
using HQSCare.Application.Features.CropSeasons.Commands.CreateCropSeason;
using NUnit.Framework;
using HQSCare.Application.Features.CropSeasons.Validation;

namespace HQSCare.Application.UnitTests.Features.CropSeasons;

[TestFixture]
public sealed class CreateCropSeasonCommandValidatorTests
{
    private CreateCropSeasonCommandValidator _validator = null!;

    [SetUp]
    public void SetUp()
    {
        _validator = new CreateCropSeasonCommandValidator();
    }

    [Test]
    public void Validate_MissingMemberOrchardId_ReturnsMemberOrchardIdRequired()
    {
        var command = CreateValidCommand() with { MemberOrchardId = null };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.MemberOrchardId)
            .WithErrorCode(CropSeasonValidationCodes.MemberOrchardIdRequired);
    }

    [Test]
    public void Validate_MissingZoneId_ReturnsZoneIdRequired()
    {
        var command = CreateValidCommand() with { ZoneId = null };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.ZoneId)
            .WithErrorCode(CropSeasonValidationCodes.ZoneIdRequired);
    }

    [Test]
    public void Validate_MissingVarietyId_ReturnsVarietyIdRequired()
    {
        var command = CreateValidCommand() with { VarietyId = null };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.VarietyId)
            .WithErrorCode(CropSeasonValidationCodes.VarietyIdRequired);
    }

    [Test]
    public void Validate_MissingCurrentLifecycleStageId_ReturnsCurrentLifecycleStageIdRequired()
    {
        var command = CreateValidCommand() with { CurrentLifecycleStageId = null };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.CurrentLifecycleStageId)
            .WithErrorCode(CropSeasonValidationCodes.CurrentLifecycleStageIdRequired);
    }

    [Test]
    public void Validate_MissingBaselineLifecycleId_ReturnsBaselineLifecycleIdRequired()
    {
        var command = CreateValidCommand() with { BaselineLifecycleId = null };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.BaselineLifecycleId)
            .WithErrorCode(CropSeasonValidationCodes.BaselineLifecycleIdRequired);
    }

    [Test]
    public void Validate_MissingInitialSeasonalStageId_ReturnsInitialSeasonalStageIdRequired()
    {
        var command = CreateValidCommand() with { InitialSeasonalStageId = null };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.InitialSeasonalStageId)
            .WithErrorCode(CropSeasonValidationCodes.InitialSeasonalStageIdRequired);
    }

    [Test]
    public void Validate_MissingStartDate_ReturnsStartDateRequired()
    {
        var command = CreateValidCommand() with { StartDate = null };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.StartDate)
            .WithErrorCode(CropSeasonValidationCodes.StartDateRequired);
    }

    [Test]
    public void Validate_MissingSeasonName_ReturnsSeasonNameRequired()
    {
        var command = CreateValidCommand() with { SeasonName = string.Empty };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.SeasonName)
            .WithErrorCode(CropSeasonValidationCodes.SeasonNameRequired);
    }

    [Test]
    public void Validate_SeasonNameTooLong_ReturnsSeasonNameTooLong()
    {
        var command = CreateValidCommand() with { SeasonName = new string('A', 151) };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.SeasonName)
            .WithErrorCode(CropSeasonValidationCodes.SeasonNameTooLong);
    }

    [Test]
    public void Validate_ValidCommand_PassesValidation()
    {
        var command = CreateValidCommand();
        var result = _validator.TestValidate(command);
        result.ShouldNotHaveAnyValidationErrors();
    }

    private static CreateCropSeasonCommand CreateValidCommand() => new(
        MemberOrchardId: Guid.NewGuid(),
        ZoneId: Guid.NewGuid(),
        VarietyId: Guid.NewGuid(),
        CurrentLifecycleStageId: Guid.NewGuid(),
        BaselineLifecycleId: Guid.NewGuid(),
        InitialSeasonalStageId: Guid.NewGuid(),
        StartDate: new DateOnly(2026, 11, 15),
        SeasonName: "Vụ Mùa 2026-2027",
        EndDate: new DateOnly(2027, 5, 15));
}
