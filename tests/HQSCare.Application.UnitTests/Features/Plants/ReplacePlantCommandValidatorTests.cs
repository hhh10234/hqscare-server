using FluentValidation.TestHelper;
using HQSCare.Application.Features.Plants.Commands.ReplacePlant;
using NUnit.Framework;
using HQSCare.Application.Features.Plants.Validation;

namespace HQSCare.Application.UnitTests.Features.Plants;

[TestFixture]
public class ReplacePlantCommandValidatorTests
{
    private ReplacePlantCommandValidator _validator = null!;

    [SetUp]
    public void SetUp()
    {
        _validator = new ReplacePlantCommandValidator();
    }

    private static ReplacePlantCommand ValidCommand() =>
        new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), new DateOnly(2026, 10, 20), "Old tree removed after storm damage.", null, "AQIDBAUGBwg=");

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void Validate_WhenCurrentPlantIdSetAndVersionMissing_ReturnsOnlyRequired(string? rowVersion)
    {
        var result = _validator.TestValidate(ValidCommand() with { RowVersion = rowVersion });

        result.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(PlantValidationCodes.RowVersionRequired)
            .Only();
    }

    [TestCase("not-base64")]
    [TestCase("AQ==")]
    [TestCase("AQIDBAUGBwgJ")]
    public void Validate_WhenCurrentPlantIdSetAndVersionMalformed_ReturnsOnlyInvalidFormat(string rowVersion)
    {
        var result = _validator.TestValidate(ValidCommand() with { RowVersion = rowVersion });

        result.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(PlantValidationCodes.RowVersionInvalidFormat)
            .Only();
    }

    [TestCase("")]
    [TestCase("   ")]
    [TestCase("not-base64")]
    [TestCase("AQIDBAUGBwg=")]
    public void Validate_WhenCurrentPlantIdNullAndVersionNonNull_ReturnsOnlyNotAllowed(string rowVersion)
    {
        var command = ValidCommand() with { CurrentPlantId = null, RowVersion = rowVersion };

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(PlantValidationCodes.RowVersionNotAllowed)
            .Only();
    }

    [Test]
    public void Validate_WhenCommandIsValid_ShouldNotHaveAnyValidationErrors()
    {
        var command = ValidCommand();

        var result = _validator.TestValidate(command);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_WhenReasonIsNull_ShouldNotHaveAnyValidationErrors()
    {
        var command = ValidCommand() with { Reason = null };

        var result = _validator.TestValidate(command);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_WhenReasonIsWhitespace_ShouldNotHaveAnyValidationErrors()
    {
        var command = ValidCommand() with { Reason = "   " };

        var result = _validator.TestValidate(command);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_WhenReasonHasExactly500Characters_ShouldNotHaveAnyValidationErrors()
    {
        var command = ValidCommand() with { Reason = new string('a', 500) };

        var result = _validator.TestValidate(command);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_WhenPlantPositionIdIsEmpty_ShouldHavePlantPositionIdRequiredError()
    {
        var command = ValidCommand() with { PlantPositionId = Guid.Empty };

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.PlantPositionId)
            .WithErrorCode(PlantValidationCodes.PlantPositionIdRequired);
    }

    [Test]
    public void Validate_WhenVarietyIdIsEmpty_ShouldHaveVarietyIdRequiredError()
    {
        var command = ValidCommand() with { VarietyId = Guid.Empty };

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.VarietyId)
            .WithErrorCode(PlantValidationCodes.VarietyIdRequired);
    }

    [Test]
    public void Validate_WhenPlantingDateIsNull_ShouldHavePlantingDateRequiredError()
    {
        var command = ValidCommand() with { PlantingDate = null };

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.PlantingDate)
            .WithErrorCode(PlantValidationCodes.PlantingDateRequired);
    }

    [Test]
    public void Validate_WhenReasonHas501Characters_ShouldHaveReasonTooLongError()
    {
        var command = ValidCommand() with { Reason = new string('a', 501) };

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.Reason)
            .WithErrorCode(PlantValidationCodes.ReasonTooLong);
    }

    [Test]
    public void Validate_WhenCurrentPlantIdIsNull_ShouldNotHaveAnyValidationErrors()
    {
        var command = ValidCommand() with { CurrentPlantId = null, RowVersion = null };

        var result = _validator.TestValidate(command);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_WhenConfirmedOpenTasksVersionIsNull_ShouldNotHaveAnyValidationErrors()
    {
        var command = ValidCommand() with { ConfirmedOpenTasksVersion = null };

        var result = _validator.TestValidate(command);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_WhenConfirmedOpenTasksVersionHas64Characters_ShouldNotHaveValidationErrorForConfirmedOpenTasksVersion()
    {
        var command = ValidCommand() with { ConfirmedOpenTasksVersion = new string('A', 64) };

        var result = _validator.TestValidate(command);

        result.ShouldNotHaveValidationErrorFor(x => x.ConfirmedOpenTasksVersion);
    }

    [Test]
    public void Validate_WhenConfirmedOpenTasksVersionHas65Characters_ShouldHaveConfirmedOpenTasksVersionTooLongError()
    {
        var command = ValidCommand() with { ConfirmedOpenTasksVersion = new string('A', 65) };

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.ConfirmedOpenTasksVersion)
            .WithErrorCode(PlantValidationCodes.ConfirmedOpenTasksVersionTooLong);
    }
}
