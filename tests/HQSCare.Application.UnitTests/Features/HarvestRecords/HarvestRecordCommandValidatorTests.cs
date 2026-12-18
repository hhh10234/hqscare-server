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
            0.5m,
            [new HarvestGradeQuantityInput(Guid.NewGuid(), 3m)]);

    private static CorrectHarvestRecordCommand ValidCorrect() =>
        new(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            5m,
            null,
            [new HarvestGradeQuantityInput(Guid.NewGuid(), 3m)],
            "Re-weighed at the warehouse",
            new byte[8]);

    [Test]
    public void RecordAndCorrect_WhenMixedGradeLinesInvalid_PreserveOrderedIndexedFailures()
    {
        var duplicateId = Guid.NewGuid();
        HarvestGradeQuantityInput?[] gradeLines =
        [
            new(duplicateId, null), null, new(duplicateId, 1m), new(Guid.Empty, 1m),
        ];

        (string, string, string)[] expected =
        [
            ("GradeQuantities[1]", HarvestRecordValidationCodes.GradeQuantitiesHarvestGradeIdRequired, "Harvest grade identifier is required."),
            ("GradeQuantities[0]", HarvestRecordValidationCodes.GradeQuantitiesHarvestGradeIdDuplicate, "Each harvest grade can appear in only one grade line."),
            ("GradeQuantities[2]", HarvestRecordValidationCodes.GradeQuantitiesHarvestGradeIdDuplicate, "Each harvest grade can appear in only one grade line."),
            ("GradeQuantities[0].QuantityKg", HarvestRecordValidationCodes.GradeQuantitiesQuantityKgRequired, "Grade quantity in kilograms is required."),
            ("GradeQuantities[3].HarvestGradeId", HarvestRecordValidationCodes.GradeQuantitiesHarvestGradeIdRequired, "Harvest grade identifier is required."),
        ];

        Assert.Multiple(() =>
        {
            Assert.That(_recordValidator.Validate(ValidRecord() with { GradeQuantities = gradeLines }).Errors
                .Select(e => (e.PropertyName, e.ErrorCode, e.ErrorMessage)), Is.EqualTo(expected));
            Assert.That(_correctValidator.Validate(ValidCorrect() with { GradeQuantities = gradeLines }).Errors
                .Select(e => (e.PropertyName, e.ErrorCode, e.ErrorMessage)), Is.EqualTo(expected));
        });
    }

    [Test]
    public void Record_ValidCommand_HasNoErrors()
    {
        var command = ValidRecord();
        var result = _recordValidator.TestValidate(command);
        result.ShouldNotHaveAnyValidationErrors();
    }

    [TestCase(true)]
    [TestCase(false)]
    public void Record_NullOrEmptyGradeQuantities_HasNoErrors(bool useNull)
    {
        var command = ValidRecord() with { GradeQuantities = useNull ? null : [] };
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
            EstimatedDiscardedQuantityKg = -1m,
            GradeQuantities = [new HarvestGradeQuantityInput(Guid.NewGuid(), -2m)]
        };
        _recordValidator.TestValidate(command).ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Record_FiftyGradeLines_HasNoTooManyError()
    {
        var lines = Enumerable.Range(0, 50)
            .Select(_ => new HarvestGradeQuantityInput(Guid.NewGuid(), 1m))
            .ToList();
        var command = ValidRecord() with { GradeQuantities = lines };
        _recordValidator.TestValidate(command).ShouldNotHaveValidationErrorFor(x => x.GradeQuantities);
    }

    [Test]
    public void Record_FiftyOneGradeLines_HasTooManyCode()
    {
        var lines = Enumerable.Range(0, 51)
            .Select(_ => new HarvestGradeQuantityInput(Guid.NewGuid(), 1m))
            .ToList();
        var command = ValidRecord() with { GradeQuantities = lines };
        _recordValidator.TestValidate(command)
            .ShouldHaveValidationErrorFor(x => x.GradeQuantities)
            .WithErrorCode(HarvestRecordValidationCodes.GradeQuantitiesTooMany);
    }

    [Test]
    public void Record_NullGradeLine_HasHarvestGradeIdRequiredCode()
    {
        var command = ValidRecord() with { GradeQuantities = [null] };
        _recordValidator.TestValidate(command)
            .ShouldHaveValidationErrorFor("GradeQuantities[0]")
            .WithErrorCode(HarvestRecordValidationCodes.GradeQuantitiesHarvestGradeIdRequired);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void Record_GradeLineMissingHarvestGradeId_HasRequiredCode(bool useNull)
    {
        var input = new HarvestGradeQuantityInput(useNull ? null : Guid.Empty, 3m);
        var command = ValidRecord() with { GradeQuantities = [input] };
        var result = _recordValidator.TestValidate(command);
        result.ShouldHaveValidationErrorFor("GradeQuantities[0].HarvestGradeId")
            .WithErrorCode(HarvestRecordValidationCodes.GradeQuantitiesHarvestGradeIdRequired);
        Assert.That(result.Errors.Select(e => e.ErrorCode), Does.Not.Contain(HarvestRecordValidationCodes.GradeQuantitiesHarvestGradeIdDuplicate));
    }

    [Test]
    public void Record_GradeLineMissingQuantityKg_HasRequiredCode()
    {
        var input = new HarvestGradeQuantityInput(Guid.NewGuid(), null);
        var command = ValidRecord() with { GradeQuantities = [input] };
        _recordValidator.TestValidate(command)
            .ShouldHaveValidationErrorFor("GradeQuantities[0].QuantityKg")
            .WithErrorCode(HarvestRecordValidationCodes.GradeQuantitiesQuantityKgRequired);
    }

    [Test]
    public void Record_DuplicateHarvestGrade_HasDuplicateCodeOnBothLines()
    {
        var dupId = Guid.NewGuid();
        var otherId = Guid.NewGuid();
        var command = ValidRecord() with
        {
            GradeQuantities =
            [
                new HarvestGradeQuantityInput(dupId, 1m),
                new HarvestGradeQuantityInput(dupId, 2m),
                new HarvestGradeQuantityInput(otherId, 3m)
            ]
        };
        var result = _recordValidator.TestValidate(command);
        Assert.Multiple(() =>
        {
            result.ShouldHaveValidationErrorFor("GradeQuantities[0]")
                .WithErrorCode(HarvestRecordValidationCodes.GradeQuantitiesHarvestGradeIdDuplicate);
            result.ShouldHaveValidationErrorFor("GradeQuantities[1]")
                .WithErrorCode(HarvestRecordValidationCodes.GradeQuantitiesHarvestGradeIdDuplicate);
            result.ShouldNotHaveValidationErrorFor("GradeQuantities[2]");
        });
    }

    [Test]
    public void Correct_ValidCommand_HasNoErrors()
    {
        var command = ValidCorrect();
        _correctValidator.TestValidate(command).ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Correct_NullGradeQuantities_HasNoErrors()
    {
        var command = ValidCorrect() with { GradeQuantities = null };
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

    [Test]
    public void Correct_FiftyOneGradeLines_HasTooManyCode()
    {
        var lines = Enumerable.Range(0, 51)
            .Select(_ => new HarvestGradeQuantityInput(Guid.NewGuid(), 1m))
            .ToList();
        var command = ValidCorrect() with { GradeQuantities = lines };
        _correctValidator.TestValidate(command)
            .ShouldHaveValidationErrorFor(x => x.GradeQuantities)
            .WithErrorCode(HarvestRecordValidationCodes.GradeQuantitiesTooMany);
    }

    [Test]
    public void Correct_DuplicateHarvestGrade_HasDuplicateCode()
    {
        var id = Guid.NewGuid();
        var command = ValidCorrect() with
        {
            GradeQuantities =
            [
                new HarvestGradeQuantityInput(id, 1m),
                new HarvestGradeQuantityInput(id, 2m)
            ]
        };
        _correctValidator.TestValidate(command)
            .ShouldHaveValidationErrorFor("GradeQuantities[1]")
            .WithErrorCode(HarvestRecordValidationCodes.GradeQuantitiesHarvestGradeIdDuplicate);
    }

    [Test]
    public void Correct_GradeLineMissingQuantityKg_HasRequiredCode()
    {
        var command = ValidCorrect() with
        {
            GradeQuantities = [new HarvestGradeQuantityInput(Guid.NewGuid(), null)]
        };
        _correctValidator.TestValidate(command)
            .ShouldHaveValidationErrorFor("GradeQuantities[0].QuantityKg")
            .WithErrorCode(HarvestRecordValidationCodes.GradeQuantitiesQuantityKgRequired);
    }
}
