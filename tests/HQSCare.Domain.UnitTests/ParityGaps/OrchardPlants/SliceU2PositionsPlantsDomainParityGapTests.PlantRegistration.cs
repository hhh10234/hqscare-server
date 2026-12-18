using System.Reflection;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.ParityGaps;

public sealed partial class SliceU2PositionsPlantsDomainParityGapTests
{
    // UT-PLG-001 gap: padded Notes trim & private Plant() ctor reflection
    [Test]
    public void Plant_Create_WithPaddedNotesAndPrivateConstructor_ShouldTrimAndConstruct()
    {
        var ctor = typeof(Plant).GetConstructor(
            BindingFlags.Instance | BindingFlags.NonPublic,
            null,
            Type.EmptyTypes,
            null);

        Assert.That(ctor, Is.Not.Null);

        var blankPlant = ctor!.Invoke(null) as Plant;
        Assert.That(blankPlant, Is.Not.Null);

        var positionId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var plantingDate = new DateOnly(2026, 11, 1);

        var trimmedResult = Plant.Create(positionId, varietyId, plantingDate, _today, "  Initial tree  ");
        var blankNotesResult = Plant.Create(positionId, varietyId, plantingDate, _today, "   ");

        Assert.Multiple(() =>
        {
            Assert.That(blankPlant!.Id, Is.EqualTo(Guid.Empty));
            Assert.That(blankPlant.RowVersion, Is.Empty);
            Assert.That(trimmedResult.IsSuccess, Is.True);
            Assert.That(trimmedResult.Value.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(trimmedResult.Value.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
            Assert.That(trimmedResult.Value.StatusEffectiveDate, Is.EqualTo(plantingDate));
            Assert.That(trimmedResult.Value.StatusReason, Is.Null);
            Assert.That(trimmedResult.Value.Notes, Is.EqualTo("Initial tree"));
            Assert.That(trimmedResult.Value.ReplacesPlantId, Is.Null);
            Assert.That(trimmedResult.Value.IsTerminal, Is.False);
            Assert.That(blankNotesResult.IsSuccess, Is.True);
            Assert.That(blankNotesResult.Value.Notes, Is.Null);
        });
    }

    // UT-PLG-002 gap: plantingDate == today, trimmed Notes 500 vs 501, and Guid.Empty guards
    [Test]
    public void Plant_Create_BoundaryDatesNotesAndEmptyGuidGuards_ShouldMatchContract()
    {
        var positionId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var padded500Notes = "  " + new string('n', Plant.MaxNotesLength) + "  ";
        var padded501Notes = "  " + new string('n', Plant.MaxNotesLength + 1) + "  ";

        var todayResult = Plant.Create(positionId, varietyId, _today, _today, padded500Notes);
        var futureResult = Plant.Create(positionId, varietyId, _today.AddDays(1), _today, null);

        var emptyPositionEx = Assert.Throws<ArgumentException>(() =>
            Plant.Create(Guid.Empty, varietyId, _today, _today));
        var emptyVarietyEx = Assert.Throws<ArgumentException>(() =>
            Plant.Create(positionId, Guid.Empty, _today, _today));
        var notesTooLongEx = Assert.Throws<ArgumentException>(() =>
            Plant.Create(positionId, varietyId, _today, _today, padded501Notes));

        Assert.Multiple(() =>
        {
            Assert.That(todayResult.IsSuccess, Is.True);
            Assert.That(todayResult.Value.Notes, Has.Length.EqualTo(Plant.MaxNotesLength));
            Assert.That(futureResult.IsFailure, Is.True);
            Assert.That(futureResult.Error, Is.EqualTo(PlantErrors.PlantingDateInFuture));
            Assert.That(emptyPositionEx!.ParamName, Is.EqualTo("plantPositionId"));
            Assert.That(emptyVarietyEx!.ParamName, Is.EqualTo("varietyId"));
            Assert.That(notesTooLongEx!.ParamName, Is.EqualTo("notes"));
        });
    }

    // UT-PLG-003 gap: Removed and Ended historical creation + trimming of statusReason & notes + Active
    [TestCase(PlantLifecycleStatus.Dead)]
    [TestCase(PlantLifecycleStatus.Removed)]
    [TestCase(PlantLifecycleStatus.Ended)]
    public void Plant_CreateHistorical_TerminalStatuses_ShouldTrimReasonAndNotesAndInitializeTerminal(
        PlantLifecycleStatus terminalStatus)
    {
        var positionId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var plantingDate = new DateOnly(2026, 10, 1);
        var effectiveDate = new DateOnly(2026, 10, 15);

        var result = Plant.CreateHistorical(
            positionId,
            varietyId,
            plantingDate,
            terminalStatus,
            effectiveDate,
            _today,
            "  Historical terminal reason  ",
            "  Historical note  ");

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            var plant = result.Value;
            Assert.That(plant.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(plant.PlantPositionId, Is.EqualTo(positionId));
            Assert.That(plant.VarietyId, Is.EqualTo(varietyId));
            Assert.That(plant.PlantingDate, Is.EqualTo(plantingDate));
            Assert.That(plant.LifecycleStatus, Is.EqualTo(terminalStatus));
            Assert.That(plant.StatusEffectiveDate, Is.EqualTo(effectiveDate));
            Assert.That(plant.StatusReason, Is.EqualTo("Historical terminal reason"));
            Assert.That(plant.Notes, Is.EqualTo("Historical note"));
            Assert.That(plant.ReplacesPlantId, Is.Null);
            Assert.That(plant.IsTerminal, Is.True);
        });
    }

    [Test]
    public void Plant_CreateHistorical_ActiveWithNullReason_ShouldSucceedAsNonTerminal()
    {
        var plantingDate = new DateOnly(2026, 10, 1);
        var effectiveDate = new DateOnly(2026, 10, 5);

        var result = Plant.CreateHistorical(
            Guid.NewGuid(),
            Guid.NewGuid(),
            plantingDate,
            PlantLifecycleStatus.Active,
            effectiveDate,
            _today,
            statusReason: null,
            notes: "  Legacy note  ");

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.IsTerminal, Is.False);
            Assert.That(result.Value.StatusReason, Is.Null);
            Assert.That(result.Value.Notes, Is.EqualTo("Legacy note"));
            Assert.That(result.Value.ReplacesPlantId, Is.Null);
        });
    }

    // UT-PLG-004 gap: Guid.Empty guards, length > 500 guards, and Domain Active non-blank reason behavior
    [Test]
    public void Plant_CreateHistorical_NegativeGuardsLengthsAndActiveReason_ShouldMatchDomainContract()
    {
        var positionId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var plantingDate = new DateOnly(2026, 10, 1);
        var effectiveDate = new DateOnly(2026, 10, 10);
        var padded500Reason = " " + new string('r', Plant.MaxStatusReasonLength) + " ";
        var padded501Reason = " " + new string('r', Plant.MaxStatusReasonLength + 1) + " ";
        var padded501Notes = " " + new string('n', Plant.MaxNotesLength + 1) + " ";

        var emptyPositionEx = Assert.Throws<ArgumentException>(() =>
            Plant.CreateHistorical(Guid.Empty, varietyId, plantingDate, PlantLifecycleStatus.Dead, effectiveDate, _today, "Dead"));
        var emptyVarietyEx = Assert.Throws<ArgumentException>(() =>
            Plant.CreateHistorical(positionId, Guid.Empty, plantingDate, PlantLifecycleStatus.Dead, effectiveDate, _today, "Dead"));
        var reasonTooLongEx = Assert.Throws<ArgumentException>(() =>
            Plant.CreateHistorical(positionId, varietyId, plantingDate, PlantLifecycleStatus.Dead, effectiveDate, _today, padded501Reason));
        var notesTooLongEx = Assert.Throws<ArgumentException>(() =>
            Plant.CreateHistorical(positionId, varietyId, plantingDate, PlantLifecycleStatus.Dead, effectiveDate, _today, "Dead", padded501Notes));

        var invalidEnum = Plant.CreateHistorical(positionId, varietyId, plantingDate, (PlantLifecycleStatus)99, effectiveDate, _today, "Reason");
        var futurePlanting = Plant.CreateHistorical(positionId, varietyId, _today.AddDays(1), PlantLifecycleStatus.Removed, _today, _today, "Reason");
        var effectiveBeforePlanting = Plant.CreateHistorical(positionId, varietyId, plantingDate, PlantLifecycleStatus.Ended, plantingDate.AddDays(-1), _today, "Reason");
        var effectiveInFuture = Plant.CreateHistorical(positionId, varietyId, plantingDate, PlantLifecycleStatus.Dead, _today.AddDays(1), _today, "Reason");
        var removedBlankReason = Plant.CreateHistorical(positionId, varietyId, plantingDate, PlantLifecycleStatus.Removed, effectiveDate, _today, "   ");
        var endedBlankReason = Plant.CreateHistorical(positionId, varietyId, plantingDate, PlantLifecycleStatus.Ended, effectiveDate, _today, string.Empty);
        var maxReasonResult = Plant.CreateHistorical(positionId, varietyId, plantingDate, PlantLifecycleStatus.Dead, effectiveDate, _today, padded500Reason);
        var activeWithNonBlankReason = Plant.CreateHistorical(positionId, varietyId, plantingDate, PlantLifecycleStatus.Active, effectiveDate, _today, "  Domain allows active reason  ");

        Assert.Multiple(() =>
        {
            Assert.That(emptyPositionEx!.ParamName, Is.EqualTo("plantPositionId"));
            Assert.That(emptyVarietyEx!.ParamName, Is.EqualTo("varietyId"));
            Assert.That(reasonTooLongEx!.ParamName, Is.EqualTo("statusReason"));
            Assert.That(notesTooLongEx!.ParamName, Is.EqualTo("notes"));
            Assert.That(invalidEnum.Error, Is.EqualTo(PlantErrors.InvalidLifecycleStatus));
            Assert.That(futurePlanting.Error, Is.EqualTo(PlantErrors.PlantingDateInFuture));
            Assert.That(effectiveBeforePlanting.Error, Is.EqualTo(PlantErrors.StatusEffectiveDateBeforePlantingDate));
            Assert.That(effectiveInFuture.Error, Is.EqualTo(PlantErrors.StatusEffectiveDateInFuture));
            Assert.That(removedBlankReason.Error, Is.EqualTo(PlantErrors.StatusReasonRequired));
            Assert.That(endedBlankReason.Error, Is.EqualTo(PlantErrors.StatusReasonRequired));
            Assert.That(maxReasonResult.IsSuccess, Is.True);
            Assert.That(maxReasonResult.Value.StatusReason, Has.Length.EqualTo(Plant.MaxStatusReasonLength));
            Assert.That(activeWithNonBlankReason.IsSuccess, Is.True);
            Assert.That(activeWithNonBlankReason.Value.StatusReason, Is.EqualTo("Domain allows active reason"));
        });
    }

    // UT-PLG-005 (Domain portion): all 7 active UC-037 codes + 2 unreferenced Domain catalog constants
    [Test]
    public void PlantErrors_Catalog_ShouldExposeAllRegistrationActiveAndCatalogOnlyConstants()
    {
        Assert.Multiple(() =>
        {
            Assert.That(PlantErrors.PositionRequiresReplacementCode, Is.EqualTo("Plant.PositionRequiresReplacement"));
            Assert.That(PlantErrors.PositionRequiresReplacement.Code, Is.EqualTo("Plant.PositionRequiresReplacement"));
            Assert.That(PlantErrors.AllPositionsOccupiedCode, Is.EqualTo("Plant.AllPositionsOccupied"));
            Assert.That(PlantErrors.AllPositionsOccupied.Code, Is.EqualTo("Plant.AllPositionsOccupied"));
            Assert.That(PlantErrors.OccupiedPositionsConfirmationRequiredCode, Is.EqualTo("Plant.OccupiedPositionsConfirmationRequired"));
            Assert.That(PlantErrors.OccupiedPositionsConfirmationRequired.Code, Is.EqualTo("Plant.OccupiedPositionsConfirmationRequired"));
            Assert.That(PlantErrors.StaleConfirmationSnapshotCode, Is.EqualTo("Plant.StaleConfirmationSnapshot"));
            Assert.That(PlantErrors.StaleConfirmationSnapshot.Code, Is.EqualTo("Plant.StaleConfirmationSnapshot"));
            Assert.That(PlantErrors.BatchSizeExceededCode, Is.EqualTo("Plant.BatchSizeExceeded"));
            Assert.That(PlantErrors.BatchSizeExceeded.Code, Is.EqualTo("Plant.BatchSizeExceeded"));
            Assert.That(PlantErrors.RowHasNoPositionsCode, Is.EqualTo("Plant.RowHasNoPositions"));
            Assert.That(PlantErrors.RowHasNoPositions.Code, Is.EqualTo("Plant.RowHasNoPositions"));
            Assert.That(PlantErrors.ActivePlantAlreadyExistsAtPositionCode, Is.EqualTo("Plant.ActivePlantAlreadyExistsAtPosition"));
            Assert.That(PlantErrors.ActivePlantAlreadyExistsAtPosition.Code, Is.EqualTo("Plant.ActivePlantAlreadyExistsAtPosition"));

            Assert.That(PlantErrors.StatusEffectiveDateMismatchWithPlantingDateCode, Is.EqualTo("Plant.StatusEffectiveDateMismatchWithPlantingDate"));
            Assert.That(PlantErrors.StatusEffectiveDateMismatchWithPlantingDate.Code, Is.EqualTo("Plant.StatusEffectiveDateMismatchWithPlantingDate"));
            Assert.That(PlantErrors.StatusEffectiveDateMismatchWithPlantingDate.Type, Is.EqualTo(ErrorType.Validation));
            Assert.That(PlantErrors.StatusReasonNotAllowedForActiveStatusCode, Is.EqualTo("Plant.StatusReasonNotAllowedForActiveStatus"));
            Assert.That(PlantErrors.StatusReasonNotAllowedForActiveStatus.Code, Is.EqualTo("Plant.StatusReasonNotAllowedForActiveStatus"));
            Assert.That(PlantErrors.StatusReasonNotAllowedForActiveStatus.Type, Is.EqualTo(ErrorType.Validation));
        });
    }
}
