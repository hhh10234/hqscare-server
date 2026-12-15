using System.Globalization;
using System.Reflection;
using FluentValidation.TestHelper;
using HQSCare.Application.Features.InventoryItems.Commands.RecordMaterialStockReceipt;
using HQSCare.Application.Features.InventoryItems.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;
using HQSCare.Application.Features.InventoryItems.Validation;

namespace HQSCare.Application.UnitTests.Features.InventoryItems;

[TestFixture]
public class MaterialStockReceiptValidatorTests
{
    private static readonly DateTimeOffset _now = new(2026, 11, 8, 15, 0, 0, TimeSpan.Zero);
    private FakeTimeProvider _clock = null!;
    private RecordMaterialStockReceiptCommandValidator _validator = null!;

    [SetUp]
    public void SetUp()
    {
        _clock = new FakeTimeProvider(_now);
        _validator = new RecordMaterialStockReceiptCommandValidator(_clock);
    }

    private static RecordMaterialStockReceiptCommand CreateValidCommand() =>
        new(
            OrchardId: Guid.NewGuid(),
            ItemId: Guid.NewGuid(),
            ReceivedAt: _now,
            PackageQuantity: 10m,
            PackagePrice: 50000m,
            SourceType: MovementSourceType.PrivatePurchase,
            Note: "Valid receipt note",
            PackageUnitId: null,
            QuantityPerPackage: null,
            RowVersion: [1, 2, 3, 4, 5, 6, 7, 8]);

    private static InventoryItem CreateTestItem(
        decimal conversionFactor = 1.0m,
        decimal onHandQuantity = 0m,
        decimal? weightedAverageCost = null)
    {
        var itemResult = InventoryItem.CreateConsumableMaterial(
            memberOrchardId: Guid.NewGuid(),
            itemName: "NPK Fertilizer",
            stockUnitId: Guid.NewGuid(),
            conversionFactor: conversionFactor > 0m ? conversionFactor : 1.0m);
        var item = itemResult.Value;

        if (conversionFactor != 1.0m)
        {
            typeof(InventoryItem).GetProperty(nameof(InventoryItem.ConversionFactor), BindingFlags.Public | BindingFlags.Instance)!
                .SetValue(item, conversionFactor);
        }

        if (onHandQuantity != 0m)
        {
            typeof(InventoryItem).GetProperty(nameof(InventoryItem.OnHandQuantity), BindingFlags.Public | BindingFlags.Instance)!
                .SetValue(item, onHandQuantity);
        }

        if (weightedAverageCost.HasValue)
        {
            typeof(InventoryItem).GetProperty(nameof(InventoryItem.WeightedAverageCost), BindingFlags.Public | BindingFlags.Instance)!
                .SetValue(item, weightedAverageCost.Value);
        }

        return item;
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

    // --- Validator: ReceivedAt ---

    [Test]
    public void Validate_WhenReceivedAtNull_ReturnsReceivedAtRequired()
    {
        var command = CreateValidCommand() with { ReceivedAt = null };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.ReceivedAt)
            .WithErrorCode(InventoryItemValidationCodes.ReceivedAtRequired);
    }

    [Test]
    public void Validate_WhenReceivedAtMinValue_ReturnsReceivedAtOutOfRange()
    {
        var command = CreateValidCommand() with { ReceivedAt = DateTimeOffset.MinValue };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.ReceivedAt)
            .WithErrorCode(InventoryItemValidationCodes.ReceivedAtOutOfRange);
    }

    [Test]
    public void Validate_WhenReceivedAtFutureUtc_ReturnsReceivedAtOutOfRange()
    {
        var command = CreateValidCommand() with { ReceivedAt = _now.AddSeconds(1) };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.ReceivedAt)
            .WithErrorCode(InventoryItemValidationCodes.ReceivedAtOutOfRange);
    }

    [Test]
    public void Validate_WhenReceivedAtFutureUtc7_ReturnsReceivedAtOutOfRange()
    {
        // 22:00:01+07:00 is 15:00:01Z, which is 1 second after _now (15:00:00Z)
        var futureUtc7 = new DateTimeOffset(2026, 11, 8, 22, 0, 1, TimeSpan.FromHours(7));
        var command = CreateValidCommand() with { ReceivedAt = futureUtc7 };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.ReceivedAt)
            .WithErrorCode(InventoryItemValidationCodes.ReceivedAtOutOfRange);
    }

    [Test]
    public void Validate_WhenReceivedAtExactInstantOrPastUtc7_IsValid()
    {
        // 22:00:00+07:00 is exactly 15:00:00Z (_now)
        var exactUtc7 = new DateTimeOffset(2026, 11, 8, 22, 0, 0, TimeSpan.FromHours(7));
        var resultExact = _validator.TestValidate(CreateValidCommand() with { ReceivedAt = exactUtc7 });
        resultExact.ShouldNotHaveValidationErrorFor(x => x.ReceivedAt);

        // Past receipt
        var pastUtc7 = new DateTimeOffset(2026, 11, 8, 21, 0, 0, TimeSpan.FromHours(7));
        var resultPast = _validator.TestValidate(CreateValidCommand() with { ReceivedAt = pastUtc7 });
        resultPast.ShouldNotHaveValidationErrorFor(x => x.ReceivedAt);

        var pastUtc = _now.AddDays(-10);
        var resultPastUtc = _validator.TestValidate(CreateValidCommand() with { ReceivedAt = pastUtc });
        resultPastUtc.ShouldNotHaveValidationErrorFor(x => x.ReceivedAt);
    }

    // --- Validator: PackageQuantity ---

    [Test]
    public void Validate_WhenPackageQuantityNull_ReturnsPackageQuantityRequired()
    {
        var command = CreateValidCommand() with { PackageQuantity = null };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.PackageQuantity)
            .WithErrorCode(InventoryItemValidationCodes.PackageQuantityRequired);
    }

    [TestCase("0")]
    [TestCase("-1")]
    [TestCase("-0.0001")]
    [TestCase("100000000000000")]
    [TestCase("1.23456")]
    public void Validate_WhenPackageQuantityOutOfRange_ReturnsPackageQuantityOutOfRange(string quantityStr)
    {
        var qty = decimal.Parse(quantityStr, CultureInfo.InvariantCulture);
        var command = CreateValidCommand() with { PackageQuantity = qty };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.PackageQuantity)
            .WithErrorCode(InventoryItemValidationCodes.PackageQuantityOutOfRange);
    }

    [TestCase("0.0001")]
    [TestCase("99999999999999.9999")]
    [TestCase("10.5000")]
    [TestCase("1")]
    public void Validate_WhenPackageQuantityValidBoundary_PassesQuantityRule(string quantityStr)
    {
        var qty = decimal.Parse(quantityStr, CultureInfo.InvariantCulture);
        var command = CreateValidCommand() with { PackageQuantity = qty };
        var result = _validator.TestValidate(command);
        result.ShouldNotHaveValidationErrorFor(x => x.PackageQuantity);
    }

    // --- Validator: PackagePrice ---

    [Test]
    public void Validate_WhenPackagePriceNull_ReturnsPackagePriceRequired()
    {
        var command = CreateValidCommand() with { PackagePrice = null };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.PackagePrice)
            .WithErrorCode(InventoryItemValidationCodes.PackagePriceRequired);
    }

    [TestCase("0")]
    [TestCase("-1")]
    [TestCase("-0.0001")]
    [TestCase("100000000000000")]
    [TestCase("50000.12345")]
    public void Validate_WhenPackagePriceOutOfRange_ReturnsPackagePriceOutOfRange(string priceStr)
    {
        var price = decimal.Parse(priceStr, CultureInfo.InvariantCulture);
        var command = CreateValidCommand() with { PackagePrice = price };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.PackagePrice)
            .WithErrorCode(InventoryItemValidationCodes.PackagePriceOutOfRange);
    }

    [TestCase("0.0001")]
    [TestCase("99999999999999.9999")]
    [TestCase("50000.0000")]
    [TestCase("100000")]
    public void Validate_WhenPackagePriceValidBoundary_PassesPriceRule(string priceStr)
    {
        var price = decimal.Parse(priceStr, CultureInfo.InvariantCulture);
        var command = CreateValidCommand() with { PackagePrice = price };
        var result = _validator.TestValidate(command);
        result.ShouldNotHaveValidationErrorFor(x => x.PackagePrice);
    }

    // --- Validator: SourceType ---

    [Test]
    public void Validate_WhenSourceTypeNull_ReturnsSourceTypeRequired()
    {
        var command = CreateValidCommand() with { SourceType = null };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.SourceType)
            .WithErrorCode(InventoryItemValidationCodes.SourceTypeRequired);
    }

    [TestCase(MovementSourceType.CooperativeHandover)]
    [TestCase(MovementSourceType.TaskUsage)]
    [TestCase(MovementSourceType.StockCorrection)]
    [TestCase((MovementSourceType)999)]
    public void Validate_WhenSourceTypeNotPrivatePurchase_ReturnsSourceTypeInvalidValue(MovementSourceType forbiddenSource)
    {
        var command = CreateValidCommand() with { SourceType = forbiddenSource };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.SourceType)
            .WithErrorCode(InventoryItemValidationCodes.SourceTypeInvalidValue);
    }

    [Test]
    public void Validate_WhenSourceTypePrivatePurchase_PassesSourceTypeRule()
    {
        var command = CreateValidCommand() with { SourceType = MovementSourceType.PrivatePurchase };
        var result = _validator.TestValidate(command);
        result.ShouldNotHaveValidationErrorFor(x => x.SourceType);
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

    [Test]
    public void Validate_WhenValidCommand_ShouldNotHaveAnyValidationErrors()
    {
        var command = CreateValidCommand();
        var result = _validator.TestValidate(command);
        result.ShouldNotHaveAnyValidationErrors();
    }

    // --- Validator: Package size of this receipt (SPEC §22.4) ---

    [Test]
    public void Validate_WhenNoPackageFields_HasNoPackageErrors()
    {
        var command = CreateValidCommand();
        var result = _validator.TestValidate(command);
        result.ShouldNotHaveValidationErrorFor(x => x.PackageUnitId);
        result.ShouldNotHaveValidationErrorFor(x => x.QuantityPerPackage);
        Assert.That(result.IsValid, Is.True);
    }

    [Test]
    public void Validate_WhenBothPackageFieldsValid_HasNoPackageErrors()
    {
        var command = CreateValidCommand() with { PackageUnitId = Guid.NewGuid(), QuantityPerPackage = 25m };
        var result = _validator.TestValidate(command);
        result.ShouldNotHaveValidationErrorFor(x => x.PackageUnitId);
        result.ShouldNotHaveValidationErrorFor(x => x.QuantityPerPackage);
        Assert.That(result.IsValid, Is.True);
    }

    [Test]
    public void Validate_WhenOnlyPackageUnitId_ReturnsQuantityPerPackageRequired()
    {
        var command = CreateValidCommand() with { PackageUnitId = Guid.NewGuid() };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.QuantityPerPackage)
            .WithErrorCode(InventoryItemValidationCodes.QuantityPerPackageRequired);
        result.ShouldNotHaveValidationErrorFor(x => x.PackageUnitId);
    }

    [Test]
    public void Validate_WhenOnlyQuantityPerPackage_ReturnsPackageUnitIdRequired()
    {
        var command = CreateValidCommand() with { QuantityPerPackage = 25m };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.PackageUnitId)
            .WithErrorCode(InventoryItemValidationCodes.PackageUnitIdRequired);
        result.ShouldNotHaveValidationErrorFor(x => x.QuantityPerPackage);
    }

    [Test]
    public void Validate_WhenPackageUnitIdEmptyGuid_ReturnsPackageUnitIdInvalidValue()
    {
        var command = CreateValidCommand() with { PackageUnitId = Guid.Empty, QuantityPerPackage = 25m };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.PackageUnitId)
            .WithErrorCode(InventoryItemValidationCodes.PackageUnitIdInvalidValue);
        Assert.That(
            result.Errors.Select(e => e.ErrorCode),
            Does.Not.Contain(InventoryItemValidationCodes.PackageUnitIdRequired));
    }

    [TestCase("0")]
    [TestCase("-1")]
    [TestCase("0.00001")]
    [TestCase("100000000000000")]
    public void Validate_WhenQuantityPerPackageOutOfRange_ReturnsOutOfRange(string value)
    {
        var quantityPerPackage = decimal.Parse(value, CultureInfo.InvariantCulture);
        var command = CreateValidCommand() with { PackageUnitId = Guid.NewGuid(), QuantityPerPackage = quantityPerPackage };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.QuantityPerPackage)
            .WithErrorCode(InventoryItemValidationCodes.QuantityPerPackageOutOfRange);
    }

    [Test]
    public void Validate_WhenQuantityPerPackageAtUpperBoundWithFourDecimals_IsValid()
    {
        var command = CreateValidCommand() with { PackageUnitId = Guid.NewGuid(), QuantityPerPackage = 99999999999999.9999m };
        var result = _validator.TestValidate(command);
        result.ShouldNotHaveValidationErrorFor(x => x.QuantityPerPackage);
    }

    // --- Helper: MaterialStockReceiptRules.ValidateAmounts ---

    [Test]
    public void ValidateAmounts_WhenItemNull_ThrowsArgumentNullException()
    {
        Assert.That(() => MaterialStockReceiptRules.ValidateAmounts(null!, 10m, 50000m),
            Throws.ArgumentNullException);
    }

    [TestCase("0")]
    [TestCase("-1")]
    public void ValidateAmounts_WhenItemConversionFactorZeroOrNegative_ReturnsInvalidConversionFactor(string factorStr)
    {
        var factor = decimal.Parse(factorStr, CultureInfo.InvariantCulture);
        var item = CreateTestItem(conversionFactor: factor);

        var result = MaterialStockReceiptRules.ValidateAmounts(item, 10m, 50000m);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.InvalidConversionFactor));
        });
    }

    [TestCase("100000000000000")]
    [TestCase("1.23456")]
    public void ValidateAmounts_WhenItemConversionFactorExceedsStorageOrScale_ReturnsReceiptValueOutOfRange(string factorStr)
    {
        var factor = decimal.Parse(factorStr, CultureInfo.InvariantCulture);
        var item = CreateTestItem(conversionFactor: factor);

        var result = MaterialStockReceiptRules.ValidateAmounts(item, 10m, 50000m);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.ReceiptValueOutOfRange));
        });
    }

    [Test]
    public void ValidateAmounts_WhenDirectCallDecimalMaxValue_ReturnsReceiptValueOutOfRange()
    {
        var item = CreateTestItem();

        var qtyOverflowResult = MaterialStockReceiptRules.ValidateAmounts(item, decimal.MaxValue, 50000m);
        Assert.Multiple(() =>
        {
            Assert.That(qtyOverflowResult.IsFailure, Is.True);
            Assert.That(qtyOverflowResult.Error, Is.EqualTo(InventoryItemErrors.ReceiptValueOutOfRange));
        });

        var priceOverflowResult = MaterialStockReceiptRules.ValidateAmounts(item, 10m, decimal.MaxValue);
        Assert.Multiple(() =>
        {
            Assert.That(priceOverflowResult.IsFailure, Is.True);
            Assert.That(priceOverflowResult.Error, Is.EqualTo(InventoryItemErrors.ReceiptValueOutOfRange));
        });
    }

    [TestCase("0", "50000")]
    [TestCase("-1", "50000")]
    [TestCase("1.23456", "50000")]
    [TestCase("10", "0")]
    [TestCase("10", "-50")]
    [TestCase("10", "50000.12345")]
    public void ValidateAmounts_WhenInputZeroNegativeOrScaleTooFine_ReturnsReceiptValueOutOfRange(string qtyStr, string priceStr)
    {
        var item = CreateTestItem();
        var qty = decimal.Parse(qtyStr, CultureInfo.InvariantCulture);
        var price = decimal.Parse(priceStr, CultureInfo.InvariantCulture);

        var result = MaterialStockReceiptRules.ValidateAmounts(item, qty, price);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.ReceiptValueOutOfRange));
        });
    }

    [TestCase("100000000000000")]
    [TestCase("-100000000000000")]
    [TestCase("10.12345")]
    public void ValidateAmounts_WhenPreviousOnHandOutOfStorageBounds_ReturnsReceiptValueOutOfRange(string onHandStr)
    {
        var onHand = decimal.Parse(onHandStr, CultureInfo.InvariantCulture);
        var item = CreateTestItem(onHandQuantity: onHand);

        var result = MaterialStockReceiptRules.ValidateAmounts(item, 10m, 50000m);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.ReceiptValueOutOfRange));
        });
    }

    [TestCase("-1")]
    [TestCase("100000000000000")]
    [TestCase("10.12345")]
    public void ValidateAmounts_WhenPreviousWacOutOfStorageBounds_ReturnsReceiptValueOutOfRange(string wacStr)
    {
        var wac = decimal.Parse(wacStr, CultureInfo.InvariantCulture);
        var item = CreateTestItem(onHandQuantity: 10m, weightedAverageCost: wac);

        var result = MaterialStockReceiptRules.ValidateAmounts(item, 10m, 50000m);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.ReceiptValueOutOfRange));
        });
    }

    [Test]
    public void ValidateAmounts_WhenProductPrecisionLost_ReturnsReceiptValueOutOfRange()
    {
        // 1.5555 * 1.2222 = 1.90113210 (8 decimal places, not exact at scale 4)
        var item = CreateTestItem(conversionFactor: 1.2222m);
        var result = MaterialStockReceiptRules.ValidateAmounts(item, 1.5555m, 10000m);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.ReceiptValueOutOfRange));
        });
    }

    [Test]
    public void ValidateAmounts_WhenStockOverflowsMaxStorage_ReturnsReceiptValueOutOfRange()
    {
        // OnHand + stockQuantity > 99999999999999.9999
        var item = CreateTestItem(conversionFactor: 1.0m, onHandQuantity: 99_999_999_999_995.0000m);
        var result = MaterialStockReceiptRules.ValidateAmounts(item, 10m, 10000m);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.ReceiptValueOutOfRange));
        });
    }

    [Test]
    public void ValidateAmounts_WhenUnitPriceRoundsToZero_ReturnsReceiptValueOutOfRange()
    {
        // price = 0.0001, factor = 10000 -> unitPrice = 0.00000001, rounds to 0.0000
        var item = CreateTestItem(conversionFactor: 10000m);
        var result = MaterialStockReceiptRules.ValidateAmounts(item, 10m, 0.0001m);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.ReceiptValueOutOfRange));
        });
    }

    [Test]
    public void ValidateAmounts_WhenUnitPriceExceedsMaxStorage_ReturnsReceiptValueOutOfRange()
    {
        // price = 99999999999999.9999, factor = 0.0001 -> unitPrice = 9.9999999999999999e17 > MaxDecimal184
        var item = CreateTestItem(conversionFactor: 0.0001m);
        var result = MaterialStockReceiptRules.ValidateAmounts(item, 1m, 99_999_999_999_999.9999m);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.ReceiptValueOutOfRange));
        });
    }

    [Test]
    public void ValidateAmounts_WhenAmountOverflowsMaxStorage_ReturnsReceiptValueOutOfRange()
    {
        // quantity * price > 9999999999999999.99
        var item = CreateTestItem();
        var result = MaterialStockReceiptRules.ValidateAmounts(item, 99_999_999_999_999.9999m, 99_999_999_999_999.9999m);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.ReceiptValueOutOfRange));
        });
    }

    [Test]
    public void ValidateAmounts_ProspectiveWacBranch1_WhenOnHandZeroOrNegative_ReturnsSuccess()
    {
        var zeroOnHandItem = CreateTestItem(conversionFactor: 2.0m, onHandQuantity: 0m, weightedAverageCost: null);
        var zeroResult = MaterialStockReceiptRules.ValidateAmounts(zeroOnHandItem, 10m, 50000m);
        Assert.That(zeroResult.IsSuccess, Is.True);

        var negativeOnHandItem = CreateTestItem(conversionFactor: 2.0m, onHandQuantity: -5m, weightedAverageCost: null);
        var negResult = MaterialStockReceiptRules.ValidateAmounts(negativeOnHandItem, 10m, 50000m);
        Assert.That(negResult.IsSuccess, Is.True);
    }

    [Test]
    public void ValidateAmounts_ProspectiveWacBranch2_WhenOnHandPositiveAndWacNull_ReturnsSuccess()
    {
        var item = CreateTestItem(conversionFactor: 1.0m, onHandQuantity: 50m, weightedAverageCost: null);
        var result = MaterialStockReceiptRules.ValidateAmounts(item, 10m, 50000m);
        Assert.That(result.IsSuccess, Is.True);
    }

    [Test]
    public void ValidateAmounts_ProspectiveWacBranch3_WhenOnHandPositiveAndWacNotNull_ReturnsSuccess()
    {
        var item = CreateTestItem(conversionFactor: 1.0m, onHandQuantity: 100m, weightedAverageCost: 40000m);
        var result = MaterialStockReceiptRules.ValidateAmounts(item, 10m, 50000m);
        Assert.That(result.IsSuccess, Is.True);
    }

    [Test]
    public void ValidateAmounts_Immutability_DoesNotMutateItemState()
    {
        var item = CreateTestItem(conversionFactor: 1.0m, onHandQuantity: 100m, weightedAverageCost: 40000m);

        var onHandBefore = item.OnHandQuantity;
        var wacBefore = item.WeightedAverageCost;
        var movementsBefore = item.Movements.Count;

        // Call helper with failing parameters
        var failResult = MaterialStockReceiptRules.ValidateAmounts(item, -10m, 50000m);
        Assert.That(failResult.IsFailure, Is.True);

        Assert.Multiple(() =>
        {
            Assert.That(item.OnHandQuantity, Is.EqualTo(onHandBefore), "OnHandQuantity must not mutate on failure.");
            Assert.That(item.WeightedAverageCost, Is.EqualTo(wacBefore), "WeightedAverageCost must not mutate on failure.");
            Assert.That(item.Movements.Count, Is.EqualTo(movementsBefore), "Movements must not mutate on failure.");
        });

        // Call helper with successful parameters
        var successResult = MaterialStockReceiptRules.ValidateAmounts(item, 10m, 50000m);
        Assert.That(successResult.IsSuccess, Is.True);

        Assert.Multiple(() =>
        {
            Assert.That(item.OnHandQuantity, Is.EqualTo(onHandBefore), "OnHandQuantity must not mutate on success.");
            Assert.That(item.WeightedAverageCost, Is.EqualTo(wacBefore), "WeightedAverageCost must not mutate on success.");
            Assert.That(item.Movements.Count, Is.EqualTo(movementsBefore), "Movements must not mutate on success.");
        });
    }
}
