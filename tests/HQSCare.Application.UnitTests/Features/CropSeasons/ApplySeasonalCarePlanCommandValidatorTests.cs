using FluentValidation.TestHelper;
using HQSCare.Application.Features.CropSeasons.Commands.ApplySeasonalCarePlan;
using NUnit.Framework;
using HQSCare.Application.Features.CropSeasons.Validation;

namespace HQSCare.Application.UnitTests.Features.CropSeasons;

[TestFixture]
public sealed class ApplySeasonalCarePlanCommandValidatorTests
{
    private ApplySeasonalCarePlanCommandValidator _validator = null!;

    [SetUp]
    public void SetUp()
    {
        _validator = new ApplySeasonalCarePlanCommandValidator();
    }

    [Test]
    public void Validate_MissingCropSeasonId_ReturnsIdRequired()
    {
        var command = new ApplySeasonalCarePlanCommand(Guid.Empty, Convert.ToBase64String(new byte[8]));
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.CropSeasonId)
            .WithErrorCode(CropSeasonValidationCodes.IdRequired);
    }

    [Test]
    public void Validate_MissingRowVersion_ReturnsRowVersionRequired()
    {
        var command = new ApplySeasonalCarePlanCommand(Guid.NewGuid(), null);
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(CropSeasonValidationCodes.RowVersionRequired);
    }

    [TestCase("not-base-64")]
    [TestCase("AAAA")]
    [TestCase("AAAAAAAA")]
    [TestCase("AAAAAAAAAAAA")]
    public void Validate_InvalidRowVersionFormat_ReturnsRowVersionInvalidFormat(string rowVersion)
    {
        var command = new ApplySeasonalCarePlanCommand(Guid.NewGuid(), rowVersion);
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(CropSeasonValidationCodes.RowVersionInvalidFormat);
    }

    [Test]
    public void Validate_ValidCommand_PassesValidation()
    {
        var command = new ApplySeasonalCarePlanCommand(
            Guid.NewGuid(),
            Convert.ToBase64String(new byte[] { 0, 0, 0, 0, 0, 0, 1, 2 }),
            new Dictionary<Guid, DateOnly> { [Guid.NewGuid()] = new DateOnly(2026, 11, 20) },
            new Dictionary<Guid, DateOnly> { [Guid.NewGuid()] = new DateOnly(2026, 12, 1) });

        var result = _validator.TestValidate(command);
        result.ShouldNotHaveAnyValidationErrors();
    }
}
