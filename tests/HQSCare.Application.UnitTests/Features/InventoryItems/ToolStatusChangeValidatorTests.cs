using FluentValidation.TestHelper;
using HQSCare.Application.Features.InventoryItems.Commands.RecordToolStatusChange;
using HQSCare.Domain.Enums;
using NUnit.Framework;
using HQSCare.Application.Features.InventoryItems.Validation;

namespace HQSCare.Application.UnitTests.Features.InventoryItems;

[TestFixture]
public class ToolStatusChangeValidatorTests
{
    private RecordToolStatusChangeCommandValidator _validator = null!;

    [SetUp]
    public void SetUp()
    {
        _validator = new RecordToolStatusChangeCommandValidator();
    }

    private static RecordToolStatusChangeCommand CreateValidCommand() =>
        new(
            OrchardId: Guid.NewGuid(),
            ItemId: Guid.NewGuid(),
            Quantity: 2,
            FromStatus: ToolStatusTransitionPool.Available,
            ToStatus: ToolStatusTransitionPool.Damaged,
            Note: null,
            RowVersion: [1, 2, 3, 4, 5, 6, 7, 8]);

    private static readonly (ToolStatusTransitionPool From, ToolStatusTransitionPool To)[] AllowedStatusPairs =
    [
        (ToolStatusTransitionPool.Available, ToolStatusTransitionPool.Damaged),
        (ToolStatusTransitionPool.Available, ToolStatusTransitionPool.Lost),
        (ToolStatusTransitionPool.Available, ToolStatusTransitionPool.Retired),
        (ToolStatusTransitionPool.Damaged, ToolStatusTransitionPool.Available),
        (ToolStatusTransitionPool.Damaged, ToolStatusTransitionPool.Retired),
        (ToolStatusTransitionPool.Lost, ToolStatusTransitionPool.Available),
        (ToolStatusTransitionPool.Lost, ToolStatusTransitionPool.Retired),
    ];

    [TestCaseSource(nameof(AllowedStatusPairs))]
    public void Validate_ValidCommand_HasNoErrors((ToolStatusTransitionPool From, ToolStatusTransitionPool To) pair)
    {
        var command = CreateValidCommand() with { FromStatus = pair.From, ToStatus = pair.To };
        var result = _validator.TestValidate(command);
        result.ShouldNotHaveAnyValidationErrors();
    }

    [TestCase(ToolStatusTransitionPool.Damaged, ToolStatusTransitionPool.Lost)]
    [TestCase(ToolStatusTransitionPool.Retired, ToolStatusTransitionPool.Available)]
    [TestCase(ToolStatusTransitionPool.Available, ToolStatusTransitionPool.Available)]
    public void Validate_InvalidMatrixPair_PassesValidator(ToolStatusTransitionPool from, ToolStatusTransitionPool to)
    {
        var command = CreateValidCommand() with { FromStatus = from, ToStatus = to };
        var result = _validator.TestValidate(command);
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_MissingQuantity_ReturnsRequired()
    {
        var command = CreateValidCommand() with { Quantity = null };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.Quantity)
            .WithErrorCode(InventoryItemValidationCodes.QuantityRequired);
        Assert.That(result.Errors.Select(e => e.ErrorCode), Does.Not.Contain(InventoryItemValidationCodes.QuantityOutOfRange));
    }

    [TestCase(0)]
    [TestCase(-1)]
    [TestCase(int.MinValue)]
    public void Validate_QuantityZeroOrNegative_ReturnsOutOfRange(int quantity)
    {
        var command = CreateValidCommand() with { Quantity = quantity };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.Quantity)
            .WithErrorCode(InventoryItemValidationCodes.QuantityOutOfRange);
    }

    [Test]
    public void Validate_QuantityIntMax_IsValid()
    {
        var command = CreateValidCommand() with { Quantity = int.MaxValue };
        var result = _validator.TestValidate(command);
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_MissingFromStatus_ReturnsRequired()
    {
        var command = CreateValidCommand() with { FromStatus = null };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.FromStatus)
            .WithErrorCode(InventoryItemValidationCodes.FromStatusRequired);
        Assert.That(result.Errors.Select(e => e.ErrorCode), Does.Not.Contain(InventoryItemValidationCodes.FromStatusInvalidValue));
    }

    [Test]
    public void Validate_MissingToStatus_ReturnsRequired()
    {
        var command = CreateValidCommand() with { ToStatus = null };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.ToStatus)
            .WithErrorCode(InventoryItemValidationCodes.ToStatusRequired);
        Assert.That(result.Errors.Select(e => e.ErrorCode), Does.Not.Contain(InventoryItemValidationCodes.ToStatusInvalidValue));
    }

    [TestCase(0)]
    [TestCase(5)]
    [TestCase(99)]
    public void Validate_UndefinedFromStatus_ReturnsInvalidValue(int value)
    {
        var command = CreateValidCommand() with { FromStatus = (ToolStatusTransitionPool)value };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.FromStatus)
            .WithErrorCode(InventoryItemValidationCodes.FromStatusInvalidValue);
    }

    [TestCase(0)]
    [TestCase(5)]
    [TestCase(99)]
    public void Validate_UndefinedToStatus_ReturnsInvalidValue(int value)
    {
        var command = CreateValidCommand() with { ToStatus = (ToolStatusTransitionPool)value };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.ToStatus)
            .WithErrorCode(InventoryItemValidationCodes.ToStatusInvalidValue);
    }

    [Test]
    public void Validate_NoteExactly500AfterTrim_IsValid()
    {
        var command = CreateValidCommand() with { Note = "  " + new string('a', 500) + "  " };
        var result = _validator.TestValidate(command);
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_NoteOver500AfterTrim_ReturnsTooLong()
    {
        var command = CreateValidCommand() with { Note = new string('a', 501) };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.Note)
            .WithErrorCode(InventoryItemValidationCodes.NoteTooLong);
    }

    [Test]
    public void Validate_WhitespaceNote_IsValid()
    {
        var command = CreateValidCommand() with { Note = "   " };
        var result = _validator.TestValidate(command);
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_EmptyOrchardId_ReturnsRequired()
    {
        var command = CreateValidCommand() with { OrchardId = Guid.Empty };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.OrchardId)
            .WithErrorCode(InventoryItemValidationCodes.OrchardIdRequired);
    }

    [Test]
    public void Validate_EmptyItemId_ReturnsRequired()
    {
        var command = CreateValidCommand() with { ItemId = Guid.Empty };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.ItemId)
            .WithErrorCode(InventoryItemValidationCodes.IdRequired);
    }

    [Test]
    public void Validate_EmptyRowVersion_ReturnsRequired()
    {
        var nullResult = _validator.TestValidate(CreateValidCommand() with { RowVersion = null! });
        nullResult.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(InventoryItemValidationCodes.RowVersionRequired);
        Assert.That(nullResult.Errors.Select(e => e.ErrorCode), Does.Not.Contain(InventoryItemValidationCodes.RowVersionInvalidFormat));

        var emptyResult = _validator.TestValidate(CreateValidCommand() with { RowVersion = [] });
        emptyResult.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(InventoryItemValidationCodes.RowVersionRequired);
        Assert.That(emptyResult.Errors.Select(e => e.ErrorCode), Does.Not.Contain(InventoryItemValidationCodes.RowVersionInvalidFormat));
    }

    [TestCase(7)]
    [TestCase(9)]
    public void Validate_RowVersionNotEightBytes_ReturnsInvalidFormat(int length)
    {
        var command = CreateValidCommand() with { RowVersion = new byte[length] };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(InventoryItemValidationCodes.RowVersionInvalidFormat);
    }
}
