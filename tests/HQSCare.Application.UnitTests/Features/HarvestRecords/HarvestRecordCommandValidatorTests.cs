using FluentValidation.TestHelper;
using HQSCare.Application.Features.HarvestRecords.Commands.CorrectHarvestRecord;
using HQSCare.Application.Features.HarvestRecords.Commands.RecordHarvest;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;
using HQSCare.Application.Features.HarvestRecords.Validation;

namespace HQSCare.Application.UnitTests.Features.HarvestRecords;

[TestFixture]
public class HarvestRecordCommandValidatorTests
{
    private FakeTimeProvider _clock = null!;
    private RecordHarvestCommandValidator _recordValidator = null!;
    private CorrectHarvestRecordCommandValidator _correctValidator = null!;

    [SetUp]
    public void SetUp()
    {
        _clock = new FakeTimeProvider(new DateTimeOffset(2026, 11, 25, 10, 0, 0, TimeSpan.Zero));
        _recordValidator = new RecordHarvestCommandValidator(_clock);
        _correctValidator = new CorrectHarvestRecordCommandValidator();
    }

    private static RecordHarvestCommand ValidRecord() =>
        new(
            Guid.NewGuid(),
            new DateOnly(2026, 11, 20),
            Guid.NewGuid(),
            5m,
            0.5m);

    private static CorrectHarvestRecordCommand ValidCorrect() =>
        new(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            5m,
            null,
            "Re-weighed at the warehouse",
            new byte[8]);

    [Test]
    public void Record_ValidCommand_HasNoErrors()
    {
        var command = ValidRecord();
        var result = _recordValidator.TestValidate(command);
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Record_EmptyCropSeasonId_HasRequiredCode()
    {
        var command = ValidRecord() with { CropSeasonId = Guid.Empty };
        _recordValidator.TestValidate(command)
            .ShouldHaveValidationErrorFor(x => x.CropSeasonId)
            .WithErrorCode(HarvestRecordValidationCodes.CropSeasonIdRequired);
    }

    [Test]
    public void Record_MissingHarvestDate_HasRequiredCodeOnly()
    {
        var command = ValidRecord() with { HarvestDate = null };
        var result = _recordValidator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.HarvestDate)
            .WithErrorCode(HarvestRecordValidationCodes.HarvestDateRequired);
        Assert.That(result.Errors.Select(e => e.ErrorCode), Does.Not.Contain(HarvestRecordValidationCodes.HarvestDateInFuture));
    }

    [Test]
    public void Record_HarvestDateToday_HasNoDateError()
    {
        var command = ValidRecord() with { HarvestDate = new DateOnly(2026, 11, 25) };
        _recordValidator.TestValidate(command).ShouldNotHaveValidationErrorFor(x => x.HarvestDate);
    }

    [Test]
    public void Record_HarvestDateTomorrow_HasInFutureCode()
    {
        var command = ValidRecord() with { HarvestDate = new DateOnly(2026, 11, 26) };
        _recordValidator.TestValidate(command)
            .ShouldHaveValidationErrorFor(x => x.HarvestDate)
            .WithErrorCode(HarvestRecordValidationCodes.HarvestDateInFuture);
    }

    [Test]
    public void Record_HarvestDateAfterUtcMidnightInVietnam_UsesVietnamDate()
    {
        _clock.SetUtcNow(new DateTimeOffset(2026, 11, 25, 17, 0, 0, TimeSpan.Zero));
        var command = ValidRecord() with { HarvestDate = new DateOnly(2026, 11, 26) };
        _recordValidator.TestValidate(command).ShouldNotHaveValidationErrorFor(x => x.HarvestDate);
    }

    [Test]
    public void Record_HarvestDateBeforeVietnamMidnight_RejectsNextDay()
    {
        _clock.SetUtcNow(new DateTimeOffset(2026, 11, 25, 16, 59, 59, TimeSpan.Zero));
        var command = ValidRecord() with { HarvestDate = new DateOnly(2026, 11, 26) };
        _recordValidator.TestValidate(command)
            .ShouldHaveValidationErrorFor(x => x.HarvestDate)
            .WithErrorCode(HarvestRecordValidationCodes.HarvestDateInFuture);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void Record_MissingMeasurementUnitId_HasRequiredCode(bool useNull)
    {
        var command = ValidRecord() with { MeasurementUnitId = useNull ? null : Guid.Empty };
        _recordValidator.TestValidate(command)
            .ShouldHaveValidationErrorFor(x => x.MeasurementUnitId)
            .WithErrorCode(HarvestRecordValidationCodes.MeasurementUnitIdRequired);
    }

    [Test]
    public void Record_MissingEnteredQuantity_HasRequiredCode()
    {
        var command = ValidRecord() with { EnteredQuantity = null };
        _recordValidator.TestValidate(command)
            .ShouldHaveValidationErrorFor(x => x.EnteredQuantity)
            .WithErrorCode(HarvestRecordValidationCodes.EnteredQuantityRequired);
    }

    [Test]
    public void Record_NonPositiveQuantities_AreLeftToDomain()
    {
        var command = ValidRecord() with
        {
            EnteredQuantity = 0m,
            EstimatedDiscardedQuantityKg = -1m
        };
        _recordValidator.TestValidate(command).ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Correct_ValidCommand_HasNoErrors()
    {
        var command = ValidCorrect();
        _correctValidator.TestValidate(command).ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Correct_EmptyIds_HaveRequiredCodes()
    {
        var command = ValidCorrect() with
        {
            CropSeasonId = Guid.Empty,
            HarvestRecordId = Guid.Empty
        };
        var result = _correctValidator.TestValidate(command);
        Assert.Multiple(() =>
        {
            result.ShouldHaveValidationErrorFor(x => x.CropSeasonId)
                .WithErrorCode(HarvestRecordValidationCodes.CropSeasonIdRequired);
            result.ShouldHaveValidationErrorFor(x => x.HarvestRecordId)
                .WithErrorCode(HarvestRecordValidationCodes.IdRequired);
        });
    }

    [Test]
    public void Correct_MissingUnitAndQuantity_HaveRequiredCodes()
    {
        var command = ValidCorrect() with
        {
            MeasurementUnitId = null,
            EnteredQuantity = null
        };
        var result = _correctValidator.TestValidate(command);
        Assert.Multiple(() =>
        {
            result.ShouldHaveValidationErrorFor(x => x.MeasurementUnitId)
                .WithErrorCode(HarvestRecordValidationCodes.MeasurementUnitIdRequired);
            result.ShouldHaveValidationErrorFor(x => x.EnteredQuantity)
                .WithErrorCode(HarvestRecordValidationCodes.EnteredQuantityRequired);
        });
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void Correct_MissingOrWhitespaceReason_HasRequiredCode(string? reason)
    {
        var command = ValidCorrect() with { CorrectionReason = reason };
        var result = _correctValidator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.CorrectionReason)
            .WithErrorCode(HarvestRecordValidationCodes.CorrectionReasonRequired);
        Assert.That(result.Errors.Select(e => e.ErrorCode), Does.Not.Contain(HarvestRecordValidationCodes.CorrectionReasonTooLong));
    }

    [Test]
    public void Correct_ReasonOfMaxLength_HasNoReasonError()
    {
        var command = ValidCorrect() with { CorrectionReason = new string('a', 500) };
        _correctValidator.TestValidate(command).ShouldNotHaveValidationErrorFor(x => x.CorrectionReason);
    }

    [Test]
    public void Correct_ReasonPaddedToMaxLength_HasNoReasonError()
    {
        var command = ValidCorrect() with { CorrectionReason = "  " + new string('a', 500) + "  " };
        _correctValidator.TestValidate(command).ShouldNotHaveValidationErrorFor(x => x.CorrectionReason);
    }

    [Test]
    public void Correct_ReasonOverMaxLength_HasTooLongCode()
    {
        var command = ValidCorrect() with { CorrectionReason = new string('a', 501) };
        _correctValidator.TestValidate(command)
            .ShouldHaveValidationErrorFor(x => x.CorrectionReason)
            .WithErrorCode(HarvestRecordValidationCodes.CorrectionReasonTooLong);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void Correct_MissingRowVersion_HasRequiredCode(bool useNull)
    {
        var command = ValidCorrect() with { RowVersion = useNull ? null : [] };
        var result = _correctValidator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(HarvestRecordValidationCodes.RowVersionRequired);
        Assert.That(result.Errors.Select(e => e.ErrorCode), Does.Not.Contain(HarvestRecordValidationCodes.RowVersionInvalidFormat));
    }

    [Test]
    public void Correct_RowVersionWrongLength_HasInvalidFormatCode()
    {
        var command = ValidCorrect() with { RowVersion = new byte[7] };
        _correctValidator.TestValidate(command)
            .ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(HarvestRecordValidationCodes.RowVersionInvalidFormat);
    }
}
