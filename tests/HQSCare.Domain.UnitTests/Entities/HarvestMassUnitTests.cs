using System.Globalization;
using HQSCare.Domain.Errors;
using HQSCare.Domain.ValueObjects;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

[TestFixture]
public class HarvestMassUnitTests
{
    [TestCase("KG", true)]
    [TestCase("kg", true)]
    [TestCase(" TA ", true)]
    [TestCase("tan", true)]
    [TestCase("M", false)]
    [TestCase("", false)]
    [TestCase(null, false)]
    public void IsValidUnitCode_ShouldValidateCorrectly(string? code, bool expected)
    {
        Assert.That(HarvestMassUnit.IsValidUnitCode(code), Is.EqualTo(expected));
    }

    [Test]
    public void NormalizeToKg_ValidKg_ShouldReturnExactValue()
    {
        var result = HarvestMassUnit.NormalizeToKg("KG", 123.4567m);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value, Is.EqualTo(123.4567m));
    }

    [Test]
    public void NormalizeToKg_ValidTa_ShouldMultiplyBy100()
    {
        var result = HarvestMassUnit.NormalizeToKg("TA", 5.25m);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value, Is.EqualTo(525.0000m));
    }

    [Test]
    public void NormalizeToKg_ValidTan_ShouldMultiplyBy1000()
    {
        var result = HarvestMassUnit.NormalizeToKg("TAN", 2.5m);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value, Is.EqualTo(2500.0000m));
    }

    [Test]
    public void NormalizeToKg_InvalidUnitCode_ShouldReturnInvalidMassUnit()
    {
        var result = HarvestMassUnit.NormalizeToKg("METER", 10m);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(HarvestRecordErrors.InvalidMassUnitCode));
    }

    [TestCase(0)]
    [TestCase(-1.5)]
    public void NormalizeToKg_NonPositiveQuantity_ShouldReturnEnteredQuantityMustBePositive(decimal quantity)
    {
        var result = HarvestMassUnit.NormalizeToKg("KG", quantity);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(HarvestRecordErrors.EnteredQuantityMustBePositiveCode));
    }

    [Test]
    public void NormalizeToKg_ScaleExceeded_ShouldReturnEnteredQuantityScaleExceeded()
    {
        var result = HarvestMassUnit.NormalizeToKg("KG", 10.12345m);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(HarvestRecordErrors.EnteredQuantityScaleExceededCode));
    }

    [Test]
    public void NormalizeToKg_ExceedsAllowedRange_ShouldReturnEnteredQuantityExceedsAllowedRange()
    {
        var result = HarvestMassUnit.NormalizeToKg("KG", 100_000_000_000_000m);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(HarvestRecordErrors.EnteredQuantityExceedsAllowedRangeCode));
    }

    [Test]
    public void NormalizeToKg_TanOverflowRisk_ShouldReturnNormalizedQuantityOverflow()
    {
        var result = HarvestMassUnit.NormalizeToKg("TAN", 100_000_000_000m);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(HarvestRecordErrors.NormalizedQuantityOverflowCode));
    }

    [Test]
    public void CalculateSafeTotal_AccumulationOverflow_ShouldReturnErrorWithoutThrowing()
    {
        decimal[] quantities = [decimal.MaxValue - 10m, 20m];

        var result = HarvestMassUnit.CalculateSafeTotal(quantities, null);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(HarvestRecordErrors.AccumulationOverflowCode));
    }

    [Test]
    public void CalculateSafeTotal_WithDiscardedQuantity_ShouldAccumulateCorrectly()
    {
        decimal[] quantities = [100.5m, 200.25m];

        var result = HarvestMassUnit.CalculateSafeTotal(quantities, 15.25m);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value, Is.EqualTo(316.00m));
    }

    [TestCase("KG", "0.0001", "0.0001")]
    [TestCase("TA", "0.0001", "0.0100")]
    [TestCase("TAN", "0.0001", "0.1000")]
    [TestCase("KG", "99999999999999.9999", "99999999999999.9999")]
    [TestCase("TA", "999999999999.9999", "99999999999999.9900")]
    [TestCase("TAN", "99999999999.9999", "99999999999999.9000")]
    public void NormalizeToKg_BoundaryValues_ShouldSucceed(string unit, string inputStr, string expectedKgStr)
    {
        var input = decimal.Parse(inputStr, CultureInfo.InvariantCulture);
        var expectedKg = decimal.Parse(expectedKgStr, CultureInfo.InvariantCulture);
        var result = HarvestMassUnit.NormalizeToKg(unit, input);
        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value, Is.EqualTo(expectedKg));
    }

    [Test]
    public void CalculateSafeTotal_DiscardedQuantity_DecimalMaxValue_ShouldReturnOverflowError()
    {
        decimal[] quantities = [100m];
        var result = HarvestMassUnit.CalculateSafeTotal(quantities, decimal.MaxValue);
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(HarvestRecordErrors.AccumulationOverflowCode));
    }
}
