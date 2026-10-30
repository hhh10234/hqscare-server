using FluentValidation.TestHelper;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Plants.Commands.ReplacePlant;
using NUnit.Framework;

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
        new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), new DateOnly(2026, 10, 20), "Old tree removed after storm damage.", null);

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
        var command = ValidCommand() with { CurrentPlantId = null };

        var result = _validator.TestValidate(command);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_WhenConfirmedOpenTaskIdsHasTwoItems_ShouldNotHaveAnyValidationErrors()
    {
        var command = ValidCommand() with { ConfirmedOpenTaskIds = NewIds(2) };

        var result = _validator.TestValidate(command);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_WhenConfirmedOpenTaskIdsHas500Items_ShouldNotHaveValidationErrorForConfirmedOpenTaskIds()
    {
        var command = ValidCommand() with { ConfirmedOpenTaskIds = NewIds(500) };

        var result = _validator.TestValidate(command);

        result.ShouldNotHaveValidationErrorFor(x => x.ConfirmedOpenTaskIds);
    }

    [Test]
    public void Validate_WhenConfirmedOpenTaskIdsHas501Items_ShouldHaveConfirmedOpenTaskIdsTooLongError()
    {
        var command = ValidCommand() with { ConfirmedOpenTaskIds = NewIds(501) };

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.ConfirmedOpenTaskIds)
            .WithErrorCode(PlantValidationCodes.ConfirmedOpenTaskIdsTooLong);
    }

    private static List<Guid> NewIds(int count) => Enumerable.Range(0, count).Select(_ => Guid.NewGuid()).ToList();
}

