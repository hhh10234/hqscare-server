using FluentValidation.TestHelper;
using HQSCare.Application.Features.InventoryItems.Commands.RecordStockAdjustment;
using HQSCare.Domain.Enums;
using NUnit.Framework;
using HQSCare.Application.Features.InventoryItems.Validation;

namespace HQSCare.Application.UnitTests.Features.InventoryItems;

[TestFixture]
public class StockAdjustmentValidatorTests
{
    private RecordStockAdjustmentCommandValidator _validator = null!;

    [SetUp]
    public void SetUp()
    {
        _validator = new RecordStockAdjustmentCommandValidator();
    }

    private static RecordStockAdjustmentCommand CreateValidCommand() =>
        new(
            OrchardId: Guid.NewGuid(),
            ItemId: Guid.NewGuid(),
            PhysicalQuantity: 12.5m,
            Reason: StockAdjustmentReason.CountDifference,
            Note: null,
            RowVersion: [1, 2, 3, 4, 5, 6, 7, 8]);

    private static readonly decimal[] ValidPhysicalQuantities =
    [
        0m,
        99_999_999_999_999.9999m,
        1.2345m
    ];

    private static readonly decimal[] OutOfRangePhysicalQuantities =
    [
        -0.0001m,
        -1m,
        RecordStockAdjustmentCommandValidator.MaxPhysicalQuantity + 0.0001m,
        1.23456m
    ];

    [TestCase(StockAdjustmentReason.CountDifference)]
    [TestCase(StockAdjustmentReason.Spoilage)]
    [TestCase(StockAdjustmentReason.Damaged)]
    [TestCase(StockAdjustmentReason.Lost)]
    [TestCase(StockAdjustmentReason.UnrecordedPriorUsage)]
    [TestCase(StockAdjustmentReason.DataEntryCorrection)]
    public void Validate_ValidCommand_ForEveryReasonExceptOther_HasNoErrors(StockAdjustmentReason reason)
    {
        var command = CreateValidCommand() with { Reason = reason, Note = null };
        var result = _validator.TestValidate(command);
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_OtherReasonWithNote_HasNoErrors()
    {
        var command = CreateValidCommand() with
        {
            Reason = StockAdjustmentReason.Other,
            Note = "Found in storage"
        };
        var result = _validator.TestValidate(command);
        result.ShouldNotHaveAnyValidationErrors();
    }

    [TestCaseSource(nameof(ValidPhysicalQuantities))]
    public void Validate_PhysicalQuantityZeroOrMaxOrFourDecimals_IsValid(decimal physicalQuantity)
    {
        var command = CreateValidCommand() with { PhysicalQuantity = physicalQuantity };
        var result = _validator.TestValidate(command);
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_PhysicalQuantityTrailingZeros_IsValid()
    {
        var command = CreateValidCommand() with { PhysicalQuantity = 1.50000m };
        var result = _validator.TestValidate(command);
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_WhenPhysicalQuantityNull_ReturnsPhysicalQuantityRequired()
    {
        var command = CreateValidCommand() with { PhysicalQuantity = null };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.PhysicalQuantity)
            .WithErrorCode(InventoryItemValidationCodes.PhysicalQuantityRequired);
        Assert.That(result.Errors.Select(e => e.ErrorCode), Does.Not.Contain(InventoryItemValidationCodes.PhysicalQuantityOutOfRange));
    }

    [TestCaseSource(nameof(OutOfRangePhysicalQuantities))]
    public void Validate_WhenPhysicalQuantityOutOfRange_ReturnsPhysicalQuantityOutOfRange(decimal physicalQuantity)
    {
        var command = CreateValidCommand() with { PhysicalQuantity = physicalQuantity };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.PhysicalQuantity)
            .WithErrorCode(InventoryItemValidationCodes.PhysicalQuantityOutOfRange);
    }

    [Test]
    public void Validate_WhenReasonNull_ReturnsReasonRequired()
    {
        var command = CreateValidCommand() with { Reason = null };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.Reason)
            .WithErrorCode(InventoryItemValidationCodes.ReasonRequired);
        Assert.That(result.Errors.Select(e => e.ErrorCode), Does.Not.Contain(InventoryItemValidationCodes.ReasonInvalidValue));
    }

    [Test]
    public void Validate_WhenReasonUndefined_ReturnsReasonInvalidValue()
    {
        var command = CreateValidCommand() with { Reason = (StockAdjustmentReason)99 };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.Reason)
            .WithErrorCode(InventoryItemValidationCodes.ReasonInvalidValue);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void Validate_WhenOtherReasonWithoutNote_ReturnsNoteRequiredForOtherReason(string? note)
    {
        var command = CreateValidCommand() with
        {
            Reason = StockAdjustmentReason.Other,
            Note = note
        };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.Note)
            .WithErrorCode(InventoryItemValidationCodes.NoteRequiredForOtherReason);
    }

    [Test]
    public void Validate_WhenNonOtherReasonWithoutNote_HasNoNoteError()
    {
        var command = CreateValidCommand() with
        {
            Reason = StockAdjustmentReason.Spoilage,
            Note = null
        };
        var result = _validator.TestValidate(command);
        result.ShouldNotHaveValidationErrorFor(x => x.Note);
    }

    [Test]
    public void Validate_WhenNoteExceeds500AfterTrim_ReturnsNoteTooLong()
    {
        var command = CreateValidCommand() with { Note = new string('a', 501) };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.Note)
            .WithErrorCode(InventoryItemValidationCodes.NoteTooLong);
    }

    [Test]
    public void Validate_WhenNoteIs500AfterTrim_IsValid()
    {
        var command = CreateValidCommand() with { Note = "  " + new string('a', 500) + "  " };
        var result = _validator.TestValidate(command);
        result.ShouldNotHaveValidationErrorFor(x => x.Note);
    }

    [Test]
    public void Validate_WhenOrchardIdEmpty_ReturnsOrchardIdRequired()
    {
        var command = CreateValidCommand() with { OrchardId = Guid.Empty };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.OrchardId)
            .WithErrorCode(InventoryItemValidationCodes.OrchardIdRequired);
    }

    [Test]
    public void Validate_WhenItemIdEmpty_ReturnsIdRequired()
    {
        var command = CreateValidCommand() with { ItemId = Guid.Empty };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.ItemId)
            .WithErrorCode(InventoryItemValidationCodes.IdRequired);
    }

    [Test]
    public void Validate_WhenRowVersionMissingOrEmpty_ReturnsRowVersionRequired()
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

    [TestCase(1)]
    [TestCase(7)]
    [TestCase(9)]
    public void Validate_WhenRowVersionLengthNotEight_ReturnsRowVersionInvalidFormat(int length)
    {
        var command = CreateValidCommand() with { RowVersion = new byte[length] };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(InventoryItemValidationCodes.RowVersionInvalidFormat);
    }
}
