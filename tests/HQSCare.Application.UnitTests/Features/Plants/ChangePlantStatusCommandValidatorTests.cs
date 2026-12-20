using FluentValidation.TestHelper;
using HQSCare.Application.Features.Plants.Commands.ChangePlantStatus;
using HQSCare.Domain.Enums;
using NUnit.Framework;
using HQSCare.Application.Features.Plants.Validation;

namespace HQSCare.Application.UnitTests.Features.Plants;

[TestFixture]
public class ChangePlantStatusCommandValidatorTests
{
    private ChangePlantStatusCommandValidator _validator = null!;

    [SetUp]
    public void SetUp()
    {
        _validator = new ChangePlantStatusCommandValidator();
    }

    private static ChangePlantStatusCommand ValidCommand() =>
        new(Guid.NewGuid(), PlantLifecycleStatus.Dead, new DateOnly(2026, 10, 20), "Tree died after flooding.", null, "AQIDBAUGBwg=");

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void Validate_WhenRowVersionIsMissing_ReturnsOnlyRequired(string? rowVersion)
    {
        var result = _validator.TestValidate(ValidCommand() with { RowVersion = rowVersion });

        result.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(PlantValidationCodes.RowVersionRequired)
            .Only();
    }

    [TestCase("not-base64")]
    [TestCase("AQ==")]
    [TestCase("AQIDBAUGBwgJ")]
    public void Validate_WhenRowVersionIsMalformed_ReturnsOnlyInvalidFormat(string rowVersion)
    {
        var result = _validator.TestValidate(ValidCommand() with { RowVersion = rowVersion });

        result.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(PlantValidationCodes.RowVersionInvalidFormat)
            .Only();
    }

    [Test]
    public void Validate_WhenRowVersionHasSurroundingWhitespace_AcceptsEightBytes()
    {
        var result = _validator.TestValidate(ValidCommand() with { RowVersion = "  AQIDBAUGBwg=  " });

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_WhenNewStatusIsDead_ShouldNotHaveAnyValidationErrors()
    {
        var command = ValidCommand();

        var result = _validator.TestValidate(command);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_WhenNewStatusIsRemoved_ShouldNotHaveAnyValidationErrors()
    {
        var command = ValidCommand() with { NewStatus = PlantLifecycleStatus.Removed };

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
    public void Validate_WhenIdIsEmpty_ShouldHaveIdRequiredError()
    {
        var command = ValidCommand() with { Id = Guid.Empty };

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.Id)
            .WithErrorCode(PlantValidationCodes.IdRequired);
    }

    [Test]
    public void Validate_WhenNewStatusIsNull_ShouldHaveNewStatusRequiredError()
    {
        var command = ValidCommand() with { NewStatus = null };

        var result = _validator.TestValidate(command);

        Assert.Multiple(() =>
        {
            result.ShouldHaveValidationErrorFor(x => x.NewStatus)
                .WithErrorCode(PlantValidationCodes.NewStatusRequired);
            Assert.That(result.Errors.Select(e => e.ErrorCode), Does.Not.Contain(PlantValidationCodes.NewStatusInvalidValue));
        });
    }

    [TestCase(PlantLifecycleStatus.Active)]
    [TestCase(PlantLifecycleStatus.Ended)]
    [TestCase((PlantLifecycleStatus)99)]
    public void Validate_WhenNewStatusIsNotDeadOrRemoved_ShouldHaveNewStatusInvalidValueError(PlantLifecycleStatus newStatus)
    {
        var command = ValidCommand() with { NewStatus = newStatus };

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.NewStatus)
            .WithErrorCode(PlantValidationCodes.NewStatusInvalidValue);
    }

    [Test]
    public void Validate_WhenEffectiveDateIsNull_ShouldHaveEffectiveDateRequiredError()
    {
        var command = ValidCommand() with { EffectiveDate = null };

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.EffectiveDate)
            .WithErrorCode(PlantValidationCodes.EffectiveDateRequired);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void Validate_WhenReasonIsMissing_ShouldHaveReasonRequiredError(string? reason)
    {
        var command = ValidCommand() with { Reason = reason };

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.Reason)
            .WithErrorCode(PlantValidationCodes.ReasonRequired);
    }

    [Test]
    public void Validate_WhenReasonExceeds500Characters_ShouldHaveReasonTooLongError()
    {
        var command = ValidCommand() with { Reason = new string('a', 501) };

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.Reason)
            .WithErrorCode(PlantValidationCodes.ReasonTooLong);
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
