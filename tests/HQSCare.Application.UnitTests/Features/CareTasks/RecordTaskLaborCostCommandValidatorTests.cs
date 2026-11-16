using FluentValidation.TestHelper;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.CareTasks.Commands.RecordTaskLaborCost;
using HQSCare.Domain.Entities;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.CareTasks;

[TestFixture]
public class RecordTaskLaborCostCommandValidatorTests
{
    private RecordTaskLaborCostCommandValidator _validator = null!;

    [SetUp]
    public void SetUp()
    {
        _validator = new RecordTaskLaborCostCommandValidator();
    }

    private static RecordTaskLaborCostCommand CreateValidCommand() =>
        new(
            OrchardId: Guid.NewGuid(),
            TaskId: Guid.NewGuid(),
            TotalLaborCost: 350000m,
            LaborCostNote: "Two workers",
            CorrectionReason: null,
            RowVersion: [1, 2, 3, 4, 5, 6, 7, 8]);

    [Test]
    public void Validate_ValidCommand_HasNoErrors()
    {
        var command = CreateValidCommand();
        var result = _validator.TestValidate(command);
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_ZeroAmount_HasNoErrors()
    {
        var command = CreateValidCommand() with { TotalLaborCost = 0m };
        var result = _validator.TestValidate(command);
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_SmallestAndLargestAmount_HasNoErrors()
    {
        var smallestResult = _validator.TestValidate(CreateValidCommand() with { TotalLaborCost = 0.01m });
        smallestResult.ShouldNotHaveAnyValidationErrors();

        var largestResult = _validator.TestValidate(CreateValidCommand() with { TotalLaborCost = CareTask.MaxTotalLaborCost });
        largestResult.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_WithoutNoteAndReason_HasNoErrors()
    {
        var command = CreateValidCommand() with { LaborCostNote = null, CorrectionReason = null };
        var result = _validator.TestValidate(command);
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_NoteAndReasonAtMaxLength_HasNoErrors()
    {
        var exactLengthCommand = CreateValidCommand() with
        {
            LaborCostNote = new string('a', CareTask.MaxLaborCostNoteLength),
            CorrectionReason = new string('b', CareTask.MaxLaborCostCorrectionReasonLength)
        };
        var exactResult = _validator.TestValidate(exactLengthCommand);
        exactResult.ShouldNotHaveAnyValidationErrors();

        var paddedLengthCommand = CreateValidCommand() with
        {
            LaborCostNote = "  " + new string('a', CareTask.MaxLaborCostNoteLength) + "  ",
            CorrectionReason = "  " + new string('b', CareTask.MaxLaborCostCorrectionReasonLength) + "  "
        };
        var paddedResult = _validator.TestValidate(paddedLengthCommand);
        paddedResult.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_EmptyOrchardId_ReturnsRequired()
    {
        var command = CreateValidCommand() with { OrchardId = Guid.Empty };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.OrchardId)
            .WithErrorCode(CareTaskValidationCodes.OrchardIdRequired);
    }

    [Test]
    public void Validate_EmptyTaskId_ReturnsRequired()
    {
        var command = CreateValidCommand() with { TaskId = Guid.Empty };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.TaskId)
            .WithErrorCode(CareTaskValidationCodes.IdRequired);
    }

    [Test]
    public void Validate_MissingAmount_ReturnsRequired()
    {
        var command = CreateValidCommand() with { TotalLaborCost = null };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.TotalLaborCost)
            .WithErrorCode(CareTaskValidationCodes.TotalLaborCostRequired);
        Assert.That(result.Errors.Select(e => e.ErrorCode), Does.Not.Contain(CareTaskValidationCodes.TotalLaborCostOutOfRange));
    }

    [Test]
    public void Validate_NegativeAmount_ReturnsOutOfRange()
    {
        var command = CreateValidCommand() with { TotalLaborCost = -0.01m };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.TotalLaborCost)
            .WithErrorCode(CareTaskValidationCodes.TotalLaborCostOutOfRange);
    }

    [Test]
    public void Validate_AmountWithThreeDecimals_ReturnsOutOfRange()
    {
        var command = CreateValidCommand() with { TotalLaborCost = 100000.005m };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.TotalLaborCost)
            .WithErrorCode(CareTaskValidationCodes.TotalLaborCostOutOfRange);
    }

    [Test]
    public void Validate_AmountAboveMaximum_ReturnsOutOfRange()
    {
        var command = CreateValidCommand() with { TotalLaborCost = CareTask.MaxTotalLaborCost + 0.01m };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.TotalLaborCost)
            .WithErrorCode(CareTaskValidationCodes.TotalLaborCostOutOfRange);
    }

    [Test]
    public void Validate_NoteTooLong_ReturnsTooLong()
    {
        var command = CreateValidCommand() with { LaborCostNote = new string('a', CareTask.MaxLaborCostNoteLength + 1) };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.LaborCostNote)
            .WithErrorCode(CareTaskValidationCodes.LaborCostNoteTooLong);
    }

    [Test]
    public void Validate_CorrectionReasonTooLong_ReturnsTooLong()
    {
        var command = CreateValidCommand() with { CorrectionReason = new string('a', CareTask.MaxLaborCostCorrectionReasonLength + 1) };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.CorrectionReason)
            .WithErrorCode(CareTaskValidationCodes.CorrectionReasonTooLong);
    }

    [Test]
    public void Validate_EmptyRowVersion_ReturnsRequired()
    {
        var nullResult = _validator.TestValidate(CreateValidCommand() with { RowVersion = null! });
        nullResult.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(CareTaskValidationCodes.RowVersionRequired);
        Assert.That(nullResult.Errors.Select(e => e.ErrorCode), Does.Not.Contain(CareTaskValidationCodes.RowVersionInvalidFormat));

        var emptyResult = _validator.TestValidate(CreateValidCommand() with { RowVersion = [] });
        emptyResult.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(CareTaskValidationCodes.RowVersionRequired);
        Assert.That(emptyResult.Errors.Select(e => e.ErrorCode), Does.Not.Contain(CareTaskValidationCodes.RowVersionInvalidFormat));
    }

    [Test]
    public void Validate_RowVersionWithWrongLength_ReturnsInvalidFormat()
    {
        var fourByteResult = _validator.TestValidate(CreateValidCommand() with { RowVersion = new byte[4] });
        fourByteResult.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(CareTaskValidationCodes.RowVersionInvalidFormat);

        var nineByteResult = _validator.TestValidate(CreateValidCommand() with { RowVersion = new byte[9] });
        nineByteResult.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(CareTaskValidationCodes.RowVersionInvalidFormat);
    }
}
