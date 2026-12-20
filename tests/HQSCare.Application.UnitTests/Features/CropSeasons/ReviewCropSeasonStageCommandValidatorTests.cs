using FluentValidation.TestHelper;
using HQSCare.Application.Features.CropSeasons.Commands.ReviewCropSeasonStage;
using NUnit.Framework;
using HQSCare.Application.Features.CropSeasons.Validation;

namespace HQSCare.Application.UnitTests.Features.CropSeasons;

[TestFixture]
public sealed class ReviewCropSeasonStageCommandValidatorTests
{
    private static readonly DateOnly DefaultReviewDate = new(2026, 11, 25);
    private static readonly string ValidRowVersion = Convert.ToBase64String(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });

    private ReviewCropSeasonStageCommandValidator _validator = null!;

    [SetUp]
    public void SetUp()
    {
        _validator = new ReviewCropSeasonStageCommandValidator();
    }

    private static ReviewCropSeasonStageCommand CreateValidKeepCommand() =>
        new(
            Id: Guid.NewGuid(),
            StageId: Guid.NewGuid(),
            ReviewDate: DefaultReviewDate,
            FieldObservations: "Cây phát triển đồng đều, lá xanh đậm, không có dấu hiệu sâu bệnh.",
            Decision: "Keep",
            Reason: "Cần thêm thời gian theo dõi phân hóa mầm hoa.",
            NextReviewDate: DefaultReviewDate.AddDays(7),
            NextStageOneTimeDates: null,
            RowVersion: ValidRowVersion);

    private static ReviewCropSeasonStageCommand CreateValidTransitionCommand() =>
        new(
            Id: Guid.NewGuid(),
            StageId: Guid.NewGuid(),
            ReviewDate: DefaultReviewDate,
            FieldObservations: "Đạt ngưỡng chuyển giai đoạn theo quy trình kỹ thuật.",
            Decision: "Transition",
            Reason: "Chuyển sang giai đoạn chăm sóc tiếp theo.",
            NextReviewDate: null,
            NextStageOneTimeDates: new Dictionary<Guid, DateOnly>
            {
                [Guid.NewGuid()] = DefaultReviewDate.AddDays(3)
            },
            RowVersion: ValidRowVersion);

    // UT-CSR-013 (SPEC §9.3)
    [Test]
    public void Validate_ValidKeepCommand_PassesValidation()
    {
        var result = _validator.TestValidate(CreateValidKeepCommand());

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_ValidTransitionCommand_PassesValidation()
    {
        var result = _validator.TestValidate(CreateValidTransitionCommand());

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_TransitionWithoutReasonAndNextStageOneTimeDates_PassesValidation()
    {
        var command = CreateValidTransitionCommand() with
        {
            Reason = null,
            NextStageOneTimeDates = null
        };

        var result = _validator.TestValidate(command);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_EmptyCropSeasonId_ReturnsIdRequired()
    {
        var command = CreateValidKeepCommand() with { Id = Guid.Empty };

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.Id)
            .WithErrorCode(CropSeasonValidationCodes.IdRequired);
    }

    [Test]
    public void Validate_EmptyStageId_ReturnsStageIdRequired()
    {
        var command = CreateValidKeepCommand() with { StageId = Guid.Empty };

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.StageId)
            .WithErrorCode(CropSeasonValidationCodes.StageIdRequired);
    }

    [Test]
    public void Validate_NullReviewDate_ReturnsReviewDateRequired()
    {
        var command = CreateValidTransitionCommand() with { ReviewDate = null };

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.ReviewDate)
            .WithErrorCode(CropSeasonValidationCodes.ReviewDateRequired);
    }

    [Test]
    public void Validate_MinValueReviewDate_PassesValidator()
    {
        var keepCommand = CreateValidKeepCommand() with
        {
            ReviewDate = DateOnly.MinValue,
            NextReviewDate = DateOnly.MinValue.AddDays(1)
        };
        var transitionCommand = CreateValidTransitionCommand() with
        {
            ReviewDate = DateOnly.MinValue
        };

        Assert.Multiple(() =>
        {
            _validator.TestValidate(keepCommand).ShouldNotHaveAnyValidationErrors();
            _validator.TestValidate(transitionCommand).ShouldNotHaveAnyValidationErrors();
        });
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   \t\r\n")]
    public void Validate_MissingOrWhitespaceFieldObservations_ReturnsObservationsRequired(string? observations)
    {
        var command = CreateValidKeepCommand() with { FieldObservations = observations };

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.FieldObservations)
            .WithErrorCode(CropSeasonValidationCodes.ObservationsRequired);
    }

    [Test]
    public void Validate_FieldObservationsWithOuterWhitespaceTrimmedAt1000Chars_PassesValidation()
    {
        var paddedObservations = $"   {new string('a', 1000)}   ";
        var command = CreateValidKeepCommand() with { FieldObservations = paddedObservations };

        var result = _validator.TestValidate(command);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_FieldObservationsTrimmedExceeds1000Chars_ReturnsObservationsTooLong()
    {
        var tooLongObservations = $"  {new string('a', 1001)}  ";
        var command = CreateValidKeepCommand() with { FieldObservations = tooLongObservations };

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.FieldObservations)
            .WithErrorCode(CropSeasonValidationCodes.ObservationsTooLong);
    }

    [TestCase(null)]
    [TestCase("")]
    public void Validate_NullOrEmptyDecision_ReturnsDecisionRequired(string? decision)
    {
        var command = CreateValidKeepCommand() with { Decision = decision };

        var result = _validator.TestValidate(command);

        var decisionCodes = result.Errors
            .Where(e => e.PropertyName == nameof(ReviewCropSeasonStageCommand.Decision))
            .Select(e => e.ErrorCode)
            .ToList();

        Assert.That(decisionCodes, Is.EquivalentTo([CropSeasonValidationCodes.DecisionRequired]));
    }

    [TestCase("   ")]
    [TestCase("keep")]
    [TestCase("KEEP")]
    [TestCase("Keep ")]
    [TestCase(" Keep")]
    [TestCase("transition")]
    [TestCase("TRANSITION")]
    [TestCase("0")]
    [TestCase("1")]
    [TestCase("Other")]
    public void Validate_InvalidDecisionLiteral_ReturnsDecisionInvalidOnly(string decision)
    {
        var command = CreateValidKeepCommand() with { Decision = decision };

        var result = _validator.TestValidate(command);

        var decisionCodes = result.Errors
            .Where(e => e.PropertyName == nameof(ReviewCropSeasonStageCommand.Decision))
            .Select(e => e.ErrorCode)
            .ToList();

        Assert.That(decisionCodes, Is.EquivalentTo([CropSeasonValidationCodes.DecisionInvalid]));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   \t")]
    public void Validate_KeepWithoutReason_ReturnsReasonRequired(string? reason)
    {
        var command = CreateValidKeepCommand() with { Reason = reason };

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.Reason)
            .WithErrorCode(CropSeasonValidationCodes.ReasonRequired);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void Validate_TransitionWithoutReason_PassesValidation(string? reason)
    {
        var command = CreateValidTransitionCommand() with { Reason = reason };

        var result = _validator.TestValidate(command);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [TestCase("Keep")]
    [TestCase("Transition")]
    public void Validate_ReasonWithOuterWhitespaceTrimmedAt500Chars_PassesValidation(string decision)
    {
        var paddedReason = $"   {new string('r', 500)}   ";
        var command = (decision == "Keep" ? CreateValidKeepCommand() : CreateValidTransitionCommand()) with
        {
            Reason = paddedReason
        };

        var result = _validator.TestValidate(command);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [TestCase("Keep")]
    [TestCase("Transition")]
    public void Validate_ReasonTrimmedExceeds500Chars_ReturnsReasonTooLong(string decision)
    {
        var tooLongReason = $" {new string('r', 501)} ";
        var command = (decision == "Keep" ? CreateValidKeepCommand() : CreateValidTransitionCommand()) with
        {
            Reason = tooLongReason
        };

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.Reason)
            .WithErrorCode(CropSeasonValidationCodes.ReasonTooLong);
    }

    [Test]
    public void Validate_KeepWithoutNextReviewDate_ReturnsNextReviewDateRequired()
    {
        var command = CreateValidKeepCommand() with { NextReviewDate = null };

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.NextReviewDate)
            .WithErrorCode(CropSeasonValidationCodes.NextReviewDateRequired);
    }

    [TestCase(0)]
    [TestCase(-1)]
    [TestCase(-10)]
    public void Validate_KeepWithNextReviewDateEqualOrBeforeReviewDate_ReturnsNextReviewDateInvalid(int dayOffset)
    {
        var command = CreateValidKeepCommand() with
        {
            NextReviewDate = DefaultReviewDate.AddDays(dayOffset)
        };

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.NextReviewDate)
            .WithErrorCode(CropSeasonValidationCodes.NextReviewDateInvalid);
    }

    [TestCase(0)]
    [TestCase(-5)]
    public void Validate_TransitionWithNonFutureNextReviewDate_PassesValidator(int dayOffset)
    {
        var command = CreateValidTransitionCommand() with
        {
            NextReviewDate = DefaultReviewDate.AddDays(dayOffset)
        };

        var result = _validator.TestValidate(command);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void Validate_MissingRowVersion_ReturnsRowVersionRequired(string? rowVersion)
    {
        var command = CreateValidKeepCommand() with { RowVersion = rowVersion };

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(CropSeasonValidationCodes.RowVersionRequired);
    }

    [TestCase("not-base-64")]
    [TestCase("AAAA")]
    [TestCase("AAAAAAAA")]
    [TestCase("AAAAAAAAAAAA")]
    public void Validate_InvalidRowVersionFormat_ReturnsRowVersionInvalidFormat(string rowVersion)
    {
        var command = CreateValidKeepCommand() with { RowVersion = rowVersion };

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(CropSeasonValidationCodes.RowVersionInvalidFormat);
    }
}
