using System.Globalization;
using FluentValidation;
using FluentValidation.TestHelper;
using HQSCare.Application.Features.InventoryItems.Commands.RecordToolPurchase;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;
using HQSCare.Application.Features.InventoryItems.Validation;

namespace HQSCare.Application.UnitTests.Features.InventoryItems;

[TestFixture]
public class ToolPurchaseValidatorTests
{
    private static readonly DateTimeOffset _now = new(2026, 11, 8, 15, 0, 0, TimeSpan.Zero);
    private FakeTimeProvider _clock = null!;
    private RecordToolPurchaseCommandValidator _validator = null!;

    [SetUp]
    public void SetUp()
    {
        _clock = new FakeTimeProvider(_now);
        _validator = new RecordToolPurchaseCommandValidator(_clock);
    }

    private static RecordToolPurchaseCommand CreateValidCommand() =>
        new(
            OrchardId: Guid.NewGuid(),
            ItemId: Guid.NewGuid(),
            PurchasedAt: _now,
            Quantity: 5,
            Amount: 100000m,
            Note: "Valid tool purchase note",
            RowVersion: [1, 2, 3, 4, 5, 6, 7, 8]);

    // --- Validator: Constructor ---

    [Test]
    public void Validate_ParameterlessConstructor_UsesSystemClock()
    {
        var validator = new RecordToolPurchaseCommandValidator();
        var command = CreateValidCommand() with { PurchasedAt = _now.AddMinutes(-5) };
        var result = validator.TestValidate(command);
        result.ShouldNotHaveValidationErrorFor(x => x.PurchasedAt);
    }

    [Test]
    public void Validate_ConstructorWithNullClock_ThrowsArgumentNullException()
    {
        Assert.That(() => new RecordToolPurchaseCommandValidator(null!),
            Throws.ArgumentNullException);
    }

    // --- Validator: Identifiers and RowVersion ---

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

        var emptyResult = _validator.TestValidate(CreateValidCommand() with { RowVersion = [] });
        emptyResult.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(InventoryItemValidationCodes.RowVersionRequired);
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

    [Test]
    public void Validate_WhenRowVersionExactEightBytes_PassesRowVersionRules()
    {
        var command = CreateValidCommand() with { RowVersion = new byte[8] };
        var result = _validator.TestValidate(command);
        result.ShouldNotHaveValidationErrorFor(x => x.RowVersion);
    }

    // --- Validator: PurchasedAt ---

    [Test]
    public void Validate_WhenPurchasedAtNull_ReturnsPurchasedAtRequired()
    {
        var command = CreateValidCommand() with { PurchasedAt = null };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.PurchasedAt)
            .WithErrorCode(InventoryItemValidationCodes.PurchasedAtRequired);
    }

    [Test]
    public void Validate_WhenPurchasedAtMinValue_ReturnsPurchasedAtOutOfRange()
    {
        var command = CreateValidCommand() with { PurchasedAt = DateTimeOffset.MinValue };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.PurchasedAt)
            .WithErrorCode(InventoryItemValidationCodes.PurchasedAtOutOfRange);
    }

    [Test]
    public void Validate_WhenPurchasedAtFutureUtc_ReturnsPurchasedAtOutOfRange()
    {
        var command = CreateValidCommand() with { PurchasedAt = _now.AddSeconds(1) };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.PurchasedAt)
            .WithErrorCode(InventoryItemValidationCodes.PurchasedAtOutOfRange);
    }

    [Test]
    public void Validate_WhenPurchasedAtFutureUtc7_ReturnsPurchasedAtOutOfRange()
    {
        // 22:00:01+07:00 is 15:00:01Z, which is 1 second after _now (15:00:00Z)
        var futureUtc7 = new DateTimeOffset(2026, 11, 8, 22, 0, 1, TimeSpan.FromHours(7));
        var command = CreateValidCommand() with { PurchasedAt = futureUtc7 };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.PurchasedAt)
            .WithErrorCode(InventoryItemValidationCodes.PurchasedAtOutOfRange);
    }

    [Test]
    public void Validate_WhenPurchasedAtExactInstantOrPastUtc7_IsValid()
    {
        // 22:00:00+07:00 is exactly 15:00:00Z (_now)
        var exactUtc7 = new DateTimeOffset(2026, 11, 8, 22, 0, 0, TimeSpan.FromHours(7));
        var resultExact = _validator.TestValidate(CreateValidCommand() with { PurchasedAt = exactUtc7 });
        resultExact.ShouldNotHaveValidationErrorFor(x => x.PurchasedAt);

        // Past purchase in +07:00
        var pastUtc7 = new DateTimeOffset(2026, 11, 8, 21, 0, 0, TimeSpan.FromHours(7));
        var resultPast = _validator.TestValidate(CreateValidCommand() with { PurchasedAt = pastUtc7 });
        resultPast.ShouldNotHaveValidationErrorFor(x => x.PurchasedAt);

        // Past purchase in UTC
        var pastUtc = _now.AddDays(-10);
        var resultPastUtc = _validator.TestValidate(CreateValidCommand() with { PurchasedAt = pastUtc });
        resultPastUtc.ShouldNotHaveValidationErrorFor(x => x.PurchasedAt);
    }

    [Test]
    public void Validate_WhenPurchasedAtExactNow_IsValid()
    {
        var result = _validator.TestValidate(CreateValidCommand() with { PurchasedAt = _now });
        result.ShouldNotHaveValidationErrorFor(x => x.PurchasedAt);
    }

    // --- Validator: Quantity ---

    [Test]
    public void Validate_WhenQuantityNull_ReturnsQuantityRequired()
    {
        var command = CreateValidCommand() with { Quantity = null };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.Quantity)
            .WithErrorCode(InventoryItemValidationCodes.QuantityRequired);
    }

    [TestCase(0)]
    [TestCase(-1)]
    [TestCase(-100)]
    [TestCase(int.MinValue)]
    public void Validate_WhenQuantityZeroOrNegative_ReturnsQuantityOutOfRange(int quantity)
    {
        var command = CreateValidCommand() with { Quantity = quantity };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.Quantity)
            .WithErrorCode(InventoryItemValidationCodes.QuantityOutOfRange);
    }

    [TestCase(1)]
    [TestCase(5)]
    [TestCase(200)]
    [TestCase(int.MaxValue)]
    public void Validate_WhenQuantityPositiveBoundaries_PassesQuantityRule(int quantity)
    {
        var command = CreateValidCommand() with { Quantity = quantity };
        var result = _validator.TestValidate(command);
        result.ShouldNotHaveValidationErrorFor(x => x.Quantity);
    }

    // --- Validator: Amount ---

    [Test]
    public void Validate_WhenAmountNull_ReturnsAmountRequired()
    {
        var command = CreateValidCommand() with { Amount = null };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.Amount)
            .WithErrorCode(InventoryItemValidationCodes.AmountRequired);
    }

    [TestCase("-0.01")]
    [TestCase("-1")]
    [TestCase("-100")]
    public void Validate_WhenAmountNegative_ReturnsAmountOutOfRange(string amountStr)
    {
        var amount = decimal.Parse(amountStr, CultureInfo.InvariantCulture);
        var command = CreateValidCommand() with { Amount = amount };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.Amount)
            .WithErrorCode(InventoryItemValidationCodes.AmountOutOfRange);
    }

    [TestCase("10000000000000000.00")]
    [TestCase("9999999999999999.991")]
    public void Validate_WhenAmountExceedsMax_ReturnsAmountOutOfRange(string amountStr)
    {
        var amount = decimal.Parse(amountStr, CultureInfo.InvariantCulture);
        var command = CreateValidCommand() with { Amount = amount };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.Amount)
            .WithErrorCode(InventoryItemValidationCodes.AmountOutOfRange);
    }

    [Test]
    public void Validate_WhenAmountMaxPlusCent_ReturnsAmountOutOfRange()
    {
        var amount = 9999999999999999.99m + 0.01m;
        var command = CreateValidCommand() with { Amount = amount };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.Amount)
            .WithErrorCode(InventoryItemValidationCodes.AmountOutOfRange);
    }

    [TestCase("0.001")]
    [TestCase("10.123")]
    [TestCase("100.999")]
    [TestCase("0.0001")]
    public void Validate_WhenAmountOverprecision_ReturnsAmountOutOfRange(string amountStr)
    {
        var amount = decimal.Parse(amountStr, CultureInfo.InvariantCulture);
        var command = CreateValidCommand() with { Amount = amount };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.Amount)
            .WithErrorCode(InventoryItemValidationCodes.AmountOutOfRange);
    }

    [TestCase("0")]
    [TestCase("0.00")]
    [TestCase("0.0000")]
    [TestCase("0.01")]
    [TestCase("100000")]
    [TestCase("10.5000")]
    [TestCase("100.00")]
    [TestCase("9999999999999999.99")]
    public void Validate_WhenAmountValidBoundariesAndTrailingZeros_PassesAmountRule(string amountStr)
    {
        var amount = decimal.Parse(amountStr, CultureInfo.InvariantCulture);
        var command = CreateValidCommand() with { Amount = amount };
        var result = _validator.TestValidate(command);
        result.ShouldNotHaveValidationErrorFor(x => x.Amount);
    }

    // --- Validator: Note ---

    [Test]
    public void Validate_WhenNoteWhitespaceOrUpTo500Chars_PassesNoteRule()
    {
        var nullNote = _validator.TestValidate(CreateValidCommand() with { Note = null });
        nullNote.ShouldNotHaveValidationErrorFor(x => x.Note);

        var emptyNote = _validator.TestValidate(CreateValidCommand() with { Note = string.Empty });
        emptyNote.ShouldNotHaveValidationErrorFor(x => x.Note);

        var whitespaceNote = _validator.TestValidate(CreateValidCommand() with { Note = "   \t  \r\n  " });
        whitespaceNote.ShouldNotHaveValidationErrorFor(x => x.Note);

        var exact500Note = _validator.TestValidate(CreateValidCommand() with { Note = new string('A', 500) });
        exact500Note.ShouldNotHaveValidationErrorFor(x => x.Note);

        var padded500Note = _validator.TestValidate(CreateValidCommand() with { Note = $"  {new string('B', 500)}  " });
        padded500Note.ShouldNotHaveValidationErrorFor(x => x.Note);
    }

    [Test]
    public void Validate_WhenNoteExceeds500Chars_ReturnsNoteTooLong()
    {
        var command = CreateValidCommand() with { Note = new string('A', 501) };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.Note)
            .WithErrorCode(InventoryItemValidationCodes.NoteTooLong);
    }

    // --- Validator: Valid Command ---

    [Test]
    public void Validate_WhenValidCommand_ShouldNotHaveAnyValidationErrors()
    {
        var command = CreateValidCommand();
        var result = _validator.TestValidate(command);
        result.ShouldNotHaveAnyValidationErrors();
    }

    [TestCase("0")]
    [TestCase("100000.00")]
    public void Validate_WhenValidWithZeroOrPositiveAmount_ShouldNotHaveAnyValidationErrors(string amountStr)
    {
        var amount = decimal.Parse(amountStr, CultureInfo.InvariantCulture);
        var command = CreateValidCommand() with { Amount = amount };
        var result = _validator.TestValidate(command);
        result.ShouldNotHaveAnyValidationErrors();
    }
}
