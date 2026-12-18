using FluentValidation.TestHelper;
using HQSCare.Application.Features.Plants.Commands.RegisterPlants;
using HQSCare.Application.Features.Plants.Common;
using HQSCare.Domain.Enums;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;
using HQSCare.Application.Features.Plants.Validation;

namespace HQSCare.Application.UnitTests.Features.Plants;

[TestFixture]
public sealed class RegisterPlantsCommandValidatorTests
{
    private static readonly DateTimeOffset _fixedNow = new(2026, 11, 6, 10, 0, 0, TimeSpan.FromHours(7));
    private FakeTimeProvider _timeProvider = null!;
    private RegisterPlantsCommandValidator _validator = null!;

    [SetUp]
    public void SetUp()
    {
        _timeProvider = new FakeTimeProvider(_fixedNow);
        _validator = new RegisterPlantsCommandValidator(_timeProvider);
    }

    [Test]
    public void Validate_WhenOrchardIdIsEmpty_ShouldHaveValidationError()
    {
        var command = CreateValidSelectedCommand() with { OrchardId = Guid.Empty };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.OrchardId)
            .WithErrorCode(RegisterPlantsValidationCodes.OrchardIdRequired);
    }

    [Test]
    public void Validate_WhenModeIsInvalid_ShouldHaveValidationError()
    {
        var command = CreateValidSelectedCommand() with { Mode = (RegisterPlantsRegistrationMode)999 };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.Mode)
            .WithErrorCode(RegisterPlantsValidationCodes.ModeRequired);
    }

    [Test]
    public void Validate_SelectedMode_WhenPositionIdsIsNull_ShouldHaveValidationError()
    {
        var command = CreateValidSelectedCommand() with { PositionIds = null };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.PositionIds)
            .WithErrorCode(RegisterPlantsValidationCodes.PositionIdsRequired);
    }

    [Test]
    public void Validate_SelectedMode_WhenPositionIdsIsEmpty_ShouldHaveValidationError()
    {
        var command = CreateValidSelectedCommand() with { PositionIds = [] };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.PositionIds)
            .WithErrorCode(RegisterPlantsValidationCodes.PositionIdsEmpty);
    }

    [Test]
    public void Validate_SelectedMode_WhenPositionIdsExceeds500_ShouldHaveValidationError()
    {
        var command = CreateValidSelectedCommand() with
        {
            PositionIds = Enumerable.Range(0, 501).Select(_ => Guid.NewGuid()).ToList()
        };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.PositionIds)
            .WithErrorCode(RegisterPlantsValidationCodes.PositionIdsOutOfRange);
    }

    [Test]
    public void Validate_SelectedMode_WhenPositionIdsContainsDuplicates_ShouldHaveValidationError()
    {
        var duplicate = Guid.NewGuid();
        var command = CreateValidSelectedCommand() with
        {
            PositionIds = [duplicate, duplicate]
        };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.PositionIds)
            .WithErrorCode(RegisterPlantsValidationCodes.PositionIdsDuplicate);
    }

    [Test]
    public void Validate_SelectedMode_WhenPositionIdsContainsEmptyGuid_ShouldHaveValidationError()
    {
        var command = CreateValidSelectedCommand() with
        {
            PositionIds = [Guid.NewGuid(), Guid.Empty]
        };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.PositionIds)
            .WithErrorCode(RegisterPlantsValidationCodes.PositionIdsInvalidElement);
    }

    [Test]
    public void Validate_SelectedMode_WhenZoneOrRowProvided_ShouldHaveValidationError()
    {
        var command = CreateValidSelectedCommand() with
        {
            ZoneId = Guid.NewGuid(),
            RowId = Guid.NewGuid()
        };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.ZoneId)
            .WithErrorCode(RegisterPlantsValidationCodes.ZoneIdNotAllowed);
        result.ShouldHaveValidationErrorFor(x => x.RowId)
            .WithErrorCode(RegisterPlantsValidationCodes.RowIdNotAllowed);
    }

    [Test]
    public void Validate_SelectedMode_WhenConfirmingWithoutToken_ShouldHaveValidationError()
    {
        var command = CreateValidSelectedCommand() with
        {
            ConfirmRemaining = true,
            ConfirmationSnapshotToken = null
        };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.ConfirmationSnapshotToken)
            .WithErrorCode(RegisterPlantsValidationCodes.ConfirmationSnapshotTokenRequired);
    }

    [Test]
    public void Validate_SelectedMode_WhenConfirmingWithInvalidTokenFormat_ShouldHaveValidationError()
    {
        var command = CreateValidSelectedCommand() with
        {
            ConfirmRemaining = true,
            ConfirmationSnapshotToken = "invalid-token"
        };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.ConfirmationSnapshotToken)
            .WithErrorCode(RegisterPlantsValidationCodes.ConfirmationSnapshotTokenInvalid);
    }

    [Test]
    public void Validate_SelectedMode_WhenNotConfirmingWithToken_ShouldHaveValidationError()
    {
        var command = CreateValidSelectedCommand() with
        {
            ConfirmRemaining = false,
            ConfirmationSnapshotToken = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"
        };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.ConfirmationSnapshotToken)
            .WithErrorCode(RegisterPlantsValidationCodes.ConfirmationSnapshotTokenNotAllowed);
    }

    [Test]
    public void Validate_AllEmptyMode_WhenZoneOrRowMissing_ShouldHaveValidationError()
    {
        var command = CreateValidAllEmptyCommand() with
        {
            ZoneId = null,
            RowId = Guid.Empty
        };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.ZoneId)
            .WithErrorCode(RegisterPlantsValidationCodes.ZoneIdRequired);
        result.ShouldHaveValidationErrorFor(x => x.RowId)
            .WithErrorCode(RegisterPlantsValidationCodes.RowIdRequired);
    }

    [Test]
    public void Validate_AllEmptyMode_WhenPositionIdsProvided_ShouldHaveValidationError()
    {
        var command = CreateValidAllEmptyCommand() with
        {
            PositionIds = [Guid.NewGuid()]
        };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.PositionIds)
            .WithErrorCode(RegisterPlantsValidationCodes.PositionIdsNotAllowed);
    }

    [Test]
    public void Validate_AllEmptyMode_WhenConfirmRemainingIsTrue_ShouldHaveValidationError()
    {
        var command = CreateValidAllEmptyCommand() with
        {
            ConfirmRemaining = true
        };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.ConfirmRemaining)
            .WithErrorCode(RegisterPlantsValidationCodes.ConfirmationNotAllowedForEmptyMode);
    }

    [Test]
    public void Validate_WhenPlantingDateIsNull_ShouldHaveValidationError()
    {
        var command = CreateValidSelectedCommand() with { PlantingDate = null };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.PlantingDate)
            .WithErrorCode(PlantValidationCodes.PlantingDateRequired);
    }

    [Test]
    public void Validate_WhenVarietyIdIsEmpty_ShouldHaveValidationError()
    {
        var command = CreateValidSelectedCommand() with { VarietyId = Guid.Empty };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.VarietyId)
            .WithErrorCode(PlantValidationCodes.VarietyIdRequired);
    }

    [Test]
    public void Validate_WhenInitialStatusIsInvalidValue_ShouldHaveValidationError()
    {
        var command = CreateValidSelectedCommand() with { InitialStatus = (PlantLifecycleStatus)999 };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.InitialStatus)
            .WithErrorCode(RegisterPlantsValidationCodes.InitialStatusInvalidValue);
    }

    [Test]
    public void Validate_WhenInitialStatusIsNull_DefaultsToActive_ShouldNotHaveValidationError()
    {
        var command = CreateValidSelectedCommand() with
        {
            InitialStatus = null,
            StatusEffectiveDate = null,
            StatusReason = null
        };
        var result = _validator.TestValidate(command);
        result.ShouldNotHaveValidationErrorFor(x => x.InitialStatus);
    }

    [TestCase(PlantLifecycleStatus.Dead)]
    [TestCase(PlantLifecycleStatus.Removed)]
    [TestCase(PlantLifecycleStatus.Ended)]
    public void Validate_WhenInitialStatusIsNonActive_DefinedStatuses_WithValidDateAndReason_ShouldNotHaveValidationError(
        PlantLifecycleStatus nonActiveStatus)
    {
        var command = CreateValidSelectedCommand() with
        {
            PlantingDate = new DateOnly(2026, 11, 1),
            InitialStatus = nonActiveStatus,
            StatusEffectiveDate = new DateOnly(2026, 11, 2),
            StatusReason = "Valid non-active status reason"
        };
        var result = _validator.TestValidate(command);
        result.ShouldNotHaveValidationErrorFor(x => x.InitialStatus);
        result.ShouldNotHaveValidationErrorFor(x => x.StatusEffectiveDate);
        result.ShouldNotHaveValidationErrorFor(x => x.StatusReason);
    }

    [Test]
    public void Validate_WhenNonActiveStatusEffectiveDateIsNull_ShouldHaveValidationError()
    {
        var command = CreateValidSelectedCommand() with
        {
            PlantingDate = new DateOnly(2026, 11, 1),
            InitialStatus = PlantLifecycleStatus.Dead,
            StatusEffectiveDate = null,
            StatusReason = "Valid reason"
        };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.StatusEffectiveDate)
            .WithErrorCode(RegisterPlantsValidationCodes.StatusEffectiveDateRequired);
    }

    [Test]
    public void Validate_WhenNonActiveStatusEffectiveDateIsInFuture_ShouldHaveValidationError()
    {
        var command = CreateValidSelectedCommand() with
        {
            PlantingDate = new DateOnly(2026, 11, 1),
            InitialStatus = PlantLifecycleStatus.Dead,
            StatusEffectiveDate = new DateOnly(2026, 11, 7), // Tomorrow
            StatusReason = "Valid reason"
        };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.StatusEffectiveDate)
            .WithErrorCode(RegisterPlantsValidationCodes.StatusEffectiveDateInFuture);
    }

    [Test]
    public void Validate_WhenPlantingDateIsInFuture_ShouldHaveValidationError()
    {
        var command = CreateValidSelectedCommand() with
        {
            PlantingDate = new DateOnly(2026, 11, 7) // Today is 2026-11-06
        };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.PlantingDate)
            .WithErrorCode(RegisterPlantsValidationCodes.PlantingDateInFuture);
    }

    [Test]
    public void Validate_WhenActiveStatusHasReason_ShouldHaveValidationError()
    {
        var command = CreateValidSelectedCommand() with
        {
            InitialStatus = PlantLifecycleStatus.Active,
            StatusReason = "Some reason"
        };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.StatusReason)
            .WithErrorCode(RegisterPlantsValidationCodes.StatusReasonNotAllowed);
    }

    [Test]
    public void Validate_WhenActiveStatusEffectiveDateMismatchesPlantingDate_ShouldHaveValidationError()
    {
        var command = CreateValidSelectedCommand() with
        {
            PlantingDate = new DateOnly(2026, 11, 1),
            InitialStatus = PlantLifecycleStatus.Active,
            StatusEffectiveDate = new DateOnly(2026, 11, 2)
        };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.StatusEffectiveDate)
            .WithErrorCode(RegisterPlantsValidationCodes.StatusEffectiveDateMismatchWithPlantingDate);
    }

    [Test]
    public void Validate_WhenNonActiveStatusMissingReason_ShouldHaveValidationError()
    {
        var command = CreateValidSelectedCommand() with
        {
            PlantingDate = new DateOnly(2026, 11, 1),
            InitialStatus = PlantLifecycleStatus.Dead,
            StatusEffectiveDate = new DateOnly(2026, 11, 2),
            StatusReason = null
        };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.StatusReason)
            .WithErrorCode(RegisterPlantsValidationCodes.StatusReasonRequired);
    }

    [Test]
    public void Validate_WhenNonActiveStatusEffectiveDatePrecedesPlantingDate_ShouldHaveValidationError()
    {
        var command = CreateValidSelectedCommand() with
        {
            PlantingDate = new DateOnly(2026, 11, 2),
            InitialStatus = PlantLifecycleStatus.Dead,
            StatusEffectiveDate = new DateOnly(2026, 11, 1),
            StatusReason = "Dead plant"
        };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.StatusEffectiveDate)
            .WithErrorCode(RegisterPlantsValidationCodes.StatusEffectiveDateBeforePlantingDate);
    }

    [Test]
    public void Validate_WhenNonActiveStatusReasonIsWhitespaceOnly_ShouldHaveValidationError()
    {
        var command = CreateValidSelectedCommand() with
        {
            PlantingDate = new DateOnly(2026, 11, 1),
            InitialStatus = PlantLifecycleStatus.Dead,
            StatusEffectiveDate = new DateOnly(2026, 11, 1),
            StatusReason = "    "
        };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.StatusReason)
            .WithErrorCode(RegisterPlantsValidationCodes.StatusReasonRequired);
    }

    [Test]
    public void Validate_WhenNonActiveStatusReasonHasWhitespacePadding_WithTrimmedLength500_ShouldNotHaveValidationError()
    {
        var paddedReason500 = "  " + new string('r', 500) + "  ";
        var command = CreateValidSelectedCommand() with
        {
            PlantingDate = new DateOnly(2026, 11, 1),
            InitialStatus = PlantLifecycleStatus.Dead,
            StatusEffectiveDate = new DateOnly(2026, 11, 1),
            StatusReason = paddedReason500
        };
        var result = _validator.TestValidate(command);
        result.ShouldNotHaveValidationErrorFor(x => x.StatusReason);
    }

    [Test]
    public void Validate_WhenNonActiveStatusReasonHasWhitespacePadding_WithTrimmedLength501_ShouldHaveValidationError()
    {
        var paddedReason501 = "  " + new string('r', 501) + "  ";
        var command = CreateValidSelectedCommand() with
        {
            PlantingDate = new DateOnly(2026, 11, 1),
            InitialStatus = PlantLifecycleStatus.Dead,
            StatusEffectiveDate = new DateOnly(2026, 11, 1),
            StatusReason = paddedReason501
        };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.StatusReason)
            .WithErrorCode(PlantValidationCodes.ReasonTooLong);
    }

    [Test]
    public void Validate_WhenNotesHasWhitespacePadding_WithTrimmedLength500_ShouldNotHaveValidationError()
    {
        var paddedNotes500 = " " + new string('n', 500) + " ";
        var command = CreateValidSelectedCommand() with
        {
            Notes = paddedNotes500
        };
        var result = _validator.TestValidate(command);
        result.ShouldNotHaveValidationErrorFor(x => x.Notes);
    }

    [Test]
    public void Validate_WhenNotesHasWhitespacePadding_WithTrimmedLength501_ShouldHaveValidationError()
    {
        var paddedNotes501 = " " + new string('n', 501) + " ";
        var command = CreateValidSelectedCommand() with
        {
            Notes = paddedNotes501
        };
        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.Notes)
            .WithErrorCode(RegisterPlantsValidationCodes.NotesTooLong);
    }

    [Test]
    public void Validate_WhenNotesIsWhitespaceOnly_LongerThan500_ShouldNotHaveValidationError()
    {
        var whitespaceNotes505 = new string(' ', 505);
        var command = CreateValidSelectedCommand() with
        {
            Notes = whitespaceNotes505
        };
        var result = _validator.TestValidate(command);
        result.ShouldNotHaveValidationErrorFor(x => x.Notes);
    }

    [Test]
    public void Validate_WhenValidCommand_ShouldNotHaveValidationErrors()
    {
        var command = CreateValidSelectedCommand();
        var result = _validator.TestValidate(command);
        result.ShouldNotHaveAnyValidationErrors();
    }

    private static RegisterPlantsCommand CreateValidSelectedCommand() =>
        new(
            OrchardId: Guid.NewGuid(),
            Mode: RegisterPlantsRegistrationMode.SelectedPositions,
            PositionIds: [Guid.NewGuid(), Guid.NewGuid()],
            ZoneId: null,
            RowId: null,
            VarietyId: Guid.NewGuid(),
            PlantingDate: new DateOnly(2026, 11, 1),
            InitialStatus: PlantLifecycleStatus.Active,
            StatusEffectiveDate: null,
            StatusReason: null,
            Notes: "Healthy sapling",
            ConfirmRemaining: false,
            ConfirmationSnapshotToken: null);

    private static RegisterPlantsCommand CreateValidAllEmptyCommand() =>
        new(
            OrchardId: Guid.NewGuid(),
            Mode: RegisterPlantsRegistrationMode.AllEmptyInRow,
            PositionIds: null,
            ZoneId: Guid.NewGuid(),
            RowId: Guid.NewGuid(),
            VarietyId: Guid.NewGuid(),
            PlantingDate: new DateOnly(2026, 11, 1),
            InitialStatus: PlantLifecycleStatus.Active,
            StatusEffectiveDate: null,
            StatusReason: null,
            Notes: null,
            ConfirmRemaining: false,
            ConfirmationSnapshotToken: null);
}
