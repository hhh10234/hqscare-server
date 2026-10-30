using FluentValidation.TestHelper;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Plants.Commands.ChangePlantStatus;
using HQSCare.Domain.Enums;
using NUnit.Framework;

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
        new(Guid.NewGuid(), PlantLifecycleStatus.Dead, new DateOnly(2026, 10, 20), "Tree died after flooding.", []);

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
    public void Validate_WhenConfirmedOpenTaskIdsIsNull_ShouldNotHaveAnyValidationErrors()
    {
        var command = ValidCommand() with { ConfirmedOpenTaskIds = null };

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

