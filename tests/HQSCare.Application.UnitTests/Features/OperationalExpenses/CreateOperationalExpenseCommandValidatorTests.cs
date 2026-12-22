using FluentValidation.TestHelper;
using HQSCare.Application.Features.OperationalExpenses.Commands.CreateOperationalExpense;
using HQSCare.Domain.Enums;
using NUnit.Framework;
using HQSCare.Application.Features.OperationalExpenses.Validation;

namespace HQSCare.Application.UnitTests.Features.OperationalExpenses;

[TestFixture]
public class CreateOperationalExpenseCommandValidatorTests
{
    private CreateOperationalExpenseCommandValidator _validator = null!;

    [SetUp]
    public void SetUp()
    {
        _validator = new CreateOperationalExpenseCommandValidator();
    }

    private static CreateOperationalExpenseCommand CreateValidCommand() =>
        new(
            OrchardId: Guid.NewGuid(),
            ExpenseDate: new DateOnly(2026, 11, 11),
            Amount: 1500000.50m,
            Category: ExpenseCategory.Transport,
            Note: "Truck rental",
            RelatedCareTaskId: null,
            RelatedZoneId: null,
            RelatedCropSeasonId: null);

    [Test]
    public void Validate_ValidCommand_HasNoErrors()
    {
        var command = CreateValidCommand();
        var result = _validator.TestValidate(command);
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_EachSingleRelatedTarget_HasNoErrors()
    {
        var taskOnly = CreateValidCommand() with { RelatedCareTaskId = Guid.NewGuid() };
        var taskResult = _validator.TestValidate(taskOnly);
        taskResult.ShouldNotHaveAnyValidationErrors();

        var zoneOnly = CreateValidCommand() with { RelatedZoneId = Guid.NewGuid() };
        var zoneResult = _validator.TestValidate(zoneOnly);
        zoneResult.ShouldNotHaveAnyValidationErrors();

        var seasonOnly = CreateValidCommand() with { RelatedCropSeasonId = Guid.NewGuid() };
        var seasonResult = _validator.TestValidate(seasonOnly);
        seasonResult.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_FutureDateAndBoundaryAmounts_HasNoErrors()
    {
        var futureDate = CreateValidCommand() with { ExpenseDate = new DateOnly(2099, 12, 31) };
        _validator.TestValidate(futureDate).ShouldNotHaveAnyValidationErrors();

        var minAmount = CreateValidCommand() with { Amount = 0.01m };
        _validator.TestValidate(minAmount).ShouldNotHaveAnyValidationErrors();

        var maxAmount = CreateValidCommand() with { Amount = CreateOperationalExpenseCommandValidator.MaxAmount };
        _validator.TestValidate(maxAmount).ShouldNotHaveAnyValidationErrors();

        var twoDecimals = CreateValidCommand() with { Amount = 12.30m };
        _validator.TestValidate(twoDecimals).ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_NoteAtMaxLengthAfterTrim_HasNoErrors()
    {
        var paddedNote = CreateValidCommand() with { Note = "  " + new string('a', 500) + "  " };
        var result = _validator.TestValidate(paddedNote);
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_EmptyOrchardId_ReturnsOrchardIdRequired()
    {
        var command = CreateValidCommand() with { OrchardId = Guid.Empty };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.OrchardId)
            .WithErrorCode(OperationalExpenseValidationCodes.OrchardIdRequired);
    }

    [Test]
    public void Validate_MissingExpenseDate_ReturnsExpenseDateRequired()
    {
        var command = CreateValidCommand() with { ExpenseDate = null };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.ExpenseDate)
            .WithErrorCode(OperationalExpenseValidationCodes.ExpenseDateRequired);
    }

    [Test]
    public void Validate_MissingAmount_ReturnsAmountRequired()
    {
        var command = CreateValidCommand() with { Amount = null };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.Amount)
            .WithErrorCode(OperationalExpenseValidationCodes.AmountRequired);
        Assert.That(result.Errors.Select(e => e.ErrorCode), Does.Not.Contain(OperationalExpenseValidationCodes.AmountOutOfRange));
    }

    [Test]
    public void Validate_ZeroOrNegativeAmount_ReturnsAmountOutOfRange()
    {
        var zeroCommand = CreateValidCommand() with { Amount = 0m };
        var zeroResult = _validator.TestValidate(zeroCommand);
        zeroResult.ShouldHaveValidationErrorFor(x => x.Amount)
            .WithErrorCode(OperationalExpenseValidationCodes.AmountOutOfRange);

        var negativeCommand = CreateValidCommand() with { Amount = -0.01m };
        var negativeResult = _validator.TestValidate(negativeCommand);
        negativeResult.ShouldHaveValidationErrorFor(x => x.Amount)
            .WithErrorCode(OperationalExpenseValidationCodes.AmountOutOfRange);
    }

    [Test]
    public void Validate_AmountWithThreeDecimals_ReturnsAmountOutOfRange()
    {
        var command = CreateValidCommand() with { Amount = 100.005m };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.Amount)
            .WithErrorCode(OperationalExpenseValidationCodes.AmountOutOfRange);
    }

    [Test]
    public void Validate_AmountAboveMaximum_ReturnsAmountOutOfRange()
    {
        var command = CreateValidCommand() with { Amount = CreateOperationalExpenseCommandValidator.MaxAmount + 0.01m };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.Amount)
            .WithErrorCode(OperationalExpenseValidationCodes.AmountOutOfRange);
    }

    [Test]
    public void Validate_MissingCategory_ReturnsCategoryRequired()
    {
        var command = CreateValidCommand() with { Category = null };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.Category)
            .WithErrorCode(OperationalExpenseValidationCodes.CategoryRequired);
        Assert.That(result.Errors.Select(e => e.ErrorCode), Does.Not.Contain(OperationalExpenseValidationCodes.CategoryInvalidValue));
    }

    [Test]
    public void Validate_UndefinedCategory_ReturnsCategoryInvalidValue()
    {
        var undefined99 = CreateValidCommand() with { Category = (ExpenseCategory)99 };
        var result99 = _validator.TestValidate(undefined99);
        result99.ShouldHaveValidationErrorFor(x => x.Category)
            .WithErrorCode(OperationalExpenseValidationCodes.CategoryInvalidValue);

        var undefined0 = CreateValidCommand() with { Category = (ExpenseCategory)0 };
        var result0 = _validator.TestValidate(undefined0);
        result0.ShouldHaveValidationErrorFor(x => x.Category)
            .WithErrorCode(OperationalExpenseValidationCodes.CategoryInvalidValue);
    }

    [Test]
    public void Validate_NoteTooLong_ReturnsNoteTooLong()
    {
        var command = CreateValidCommand() with { Note = new string('a', 501) };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.Note)
            .WithErrorCode(OperationalExpenseValidationCodes.NoteTooLong);
    }

    [Test]
    public void Validate_EmptyRelatedIds_ReturnInvalidValue()
    {
        var emptyTask = CreateValidCommand() with { RelatedCareTaskId = Guid.Empty };
        var taskResult = _validator.TestValidate(emptyTask);
        taskResult.ShouldHaveValidationErrorFor(x => x.RelatedCareTaskId)
            .WithErrorCode(OperationalExpenseValidationCodes.RelatedCareTaskIdInvalidValue);

        var emptyZone = CreateValidCommand() with { RelatedZoneId = Guid.Empty };
        var zoneResult = _validator.TestValidate(emptyZone);
        zoneResult.ShouldHaveValidationErrorFor(x => x.RelatedZoneId)
            .WithErrorCode(OperationalExpenseValidationCodes.RelatedZoneIdInvalidValue);

        var emptySeason = CreateValidCommand() with { RelatedCropSeasonId = Guid.Empty };
        var seasonResult = _validator.TestValidate(emptySeason);
        seasonResult.ShouldHaveValidationErrorFor(x => x.RelatedCropSeasonId)
            .WithErrorCode(OperationalExpenseValidationCodes.RelatedCropSeasonIdInvalidValue);
    }

    [Test]
    public void Validate_TwoOrThreeRelatedTargets_ReturnsMultipleNotAllowed()
    {
        var taskAndZone = CreateValidCommand() with
        {
            RelatedCareTaskId = Guid.NewGuid(),
            RelatedZoneId = Guid.NewGuid()
        };
        var tzResult = _validator.TestValidate(taskAndZone);
        tzResult.ShouldHaveValidationErrorFor("RelatedTarget")
            .WithErrorCode(OperationalExpenseValidationCodes.RelatedTargetMultipleNotAllowed);

        var zoneAndSeason = CreateValidCommand() with
        {
            RelatedZoneId = Guid.NewGuid(),
            RelatedCropSeasonId = Guid.NewGuid()
        };
        var zsResult = _validator.TestValidate(zoneAndSeason);
        zsResult.ShouldHaveValidationErrorFor("RelatedTarget")
            .WithErrorCode(OperationalExpenseValidationCodes.RelatedTargetMultipleNotAllowed);

        var allThree = CreateValidCommand() with
        {
            RelatedCareTaskId = Guid.NewGuid(),
            RelatedZoneId = Guid.NewGuid(),
            RelatedCropSeasonId = Guid.NewGuid()
        };
        var allResult = _validator.TestValidate(allThree);
        allResult.ShouldHaveValidationErrorFor("RelatedTarget")
            .WithErrorCode(OperationalExpenseValidationCodes.RelatedTargetMultipleNotAllowed);
    }
}
