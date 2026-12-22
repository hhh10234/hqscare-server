using System.Text.Json;
using FluentValidation.TestHelper;
using HQSCare.Application.Features.Plants.Commands.RegisterPlants;
using HQSCare.Application.Features.Plants.Common;
using HQSCare.Application.Features.Plants.Contracts;
using HQSCare.Application.Features.Plants.Validation;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.ParityGaps;

public sealed partial class SliceU2PositionsMapSearchRegParityGapTests
{
    // =========================================================================
    // Plant-Registration.md Parity Gaps (UT-PLG-005 .. UT-PLG-029)
    // =========================================================================

    // UT-PLG-005 (Application portion): PlantChangeHistory.InitialRegistration + RegisterPlantsResponse
    [Test]
    public void PlantChangeHistory_InitialRegistrationAndResponseDto_ShouldProduceExpectedAuditAndDtoValues()
    {
        var posId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var userId = Guid.NewGuid();

        var activePlant = Plant.Create(posId, varietyId, _defaultPlantingDate, _fixedVnToday, "  Active note  ").Value;
        var deadPlant = Plant.CreateHistorical(
            posId, varietyId, _defaultPlantingDate, PlantLifecycleStatus.Dead, new DateOnly(2026, 11, 4),
            _fixedVnToday, "  Blight damage  ", "  Survey note  ").Value;

        var activeHistory = PlantChangeHistory.InitialRegistration(activePlant, userId, _fixedUtcNow);
        var deadHistory = PlantChangeHistory.InitialRegistration(deadPlant, userId, _fixedUtcNow);

        using var activeDoc = JsonDocument.Parse(activeHistory.NewValues!);
        using var deadDoc = JsonDocument.Parse(deadHistory.NewValues!);

        Guid[] plantIds = [activePlant.Id];
        Guid[] posIds = [posId];
        var dto = new RegisterPlantsResponse(1, plantIds, posIds, 0, []);

        Assert.Multiple(() =>
        {
            Assert.That(activeHistory.EntityType, Is.EqualTo("Plant"));
            Assert.That(activeHistory.EntityId, Is.EqualTo(activePlant.Id));
            Assert.That(activeHistory.Action, Is.EqualTo("Create"));
            Assert.That(activeHistory.ChangedFields, Is.EqualTo("PlantPositionId,VarietyId,PlantingDate,LifecycleStatus,StatusEffectiveDate,StatusReason,Notes"));
            Assert.That(activeHistory.OldValues, Is.Null);
            Assert.That(activeHistory.Reason, Is.Null);
            Assert.That(activeHistory.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(activeHistory.ChangedBy, Is.EqualTo(userId));
            Assert.That(activeHistory.ChangedAt, Is.EqualTo(_fixedUtcNow));
            Assert.That(activeHistory.ClientIp, Is.Null);
            Assert.That(activeDoc.RootElement.GetProperty("plantPositionId").GetGuid(), Is.EqualTo(posId));
            Assert.That(activeDoc.RootElement.GetProperty("varietyId").GetGuid(), Is.EqualTo(varietyId));
            Assert.That(activeDoc.RootElement.GetProperty("plantingDate").GetString(), Is.EqualTo("2026-11-01"));
            Assert.That(activeDoc.RootElement.GetProperty("lifecycleStatus").GetString(), Is.EqualTo("Active"));
            Assert.That(activeDoc.RootElement.GetProperty("statusEffectiveDate").GetString(), Is.EqualTo("2026-11-01"));
            Assert.That(activeDoc.RootElement.GetProperty("statusReason").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(activeDoc.RootElement.GetProperty("notes").GetString(), Is.EqualTo("Active note"));

            Assert.That(deadHistory.Reason, Is.EqualTo("Blight damage"));
            Assert.That(deadHistory.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(deadDoc.RootElement.GetProperty("lifecycleStatus").GetString(), Is.EqualTo("Dead"));
            Assert.That(deadDoc.RootElement.GetProperty("statusEffectiveDate").GetString(), Is.EqualTo("2026-11-04"));
            Assert.That(deadDoc.RootElement.GetProperty("statusReason").GetString(), Is.EqualTo("Blight damage"));
            Assert.That(deadDoc.RootElement.GetProperty("notes").GetString(), Is.EqualTo("Survey note"));

            Assert.That(dto.RegisteredCount, Is.EqualTo(1));
            Assert.That(dto.RegisteredPlantIds, Is.EqualTo(plantIds));
            Assert.That(dto.RegisteredPositionIds, Is.EqualTo(posIds));
            Assert.That(dto.SkippedOccupiedCount, Is.EqualTo(0));
            Assert.That(dto.SkippedOccupiedPositionIds, Is.Empty);
        });
    }

    // UT-PLG-009 gap: valid AllEmptyInRow and explicit Active with StatusEffectiveDate == PlantingDate
    [Test]
    public void RegisterPlantsValidator_AllEmptyInRowAndExplicitActiveMatchingEffectiveDate_ShouldPass()
    {
        var validator = new RegisterPlantsCommandValidator(new FakeTimeProvider(_fixedUtcNow));

        var allEmptyCmd = new RegisterPlantsCommand(
            Guid.NewGuid(),
            RegisterPlantsRegistrationMode.AllEmptyInRow,
            PositionIds: null,
            ZoneId: Guid.NewGuid(),
            RowId: Guid.NewGuid(),
            VarietyId: Guid.NewGuid(),
            PlantingDate: _defaultPlantingDate,
            InitialStatus: PlantLifecycleStatus.Active,
            StatusEffectiveDate: _defaultPlantingDate);

        var selectedExplicitActiveCmd = new RegisterPlantsCommand(
            Guid.NewGuid(),
            RegisterPlantsRegistrationMode.SelectedPositions,
            PositionIds: [Guid.NewGuid()],
            ZoneId: null,
            RowId: null,
            VarietyId: Guid.NewGuid(),
            PlantingDate: _defaultPlantingDate,
            InitialStatus: PlantLifecycleStatus.Active,
            StatusEffectiveDate: _defaultPlantingDate);

        validator.TestValidate(allEmptyCmd).ShouldNotHaveAnyValidationErrors();
        validator.TestValidate(selectedExplicitActiveCmd).ShouldNotHaveAnyValidationErrors();
    }

    // UT-PLG-011 gap: SelectedPositions PositionIds == null emits BOTH Required and ungated Empty
    [Test]
    public void RegisterPlantsValidator_SelectedModeWhenPositionIdsIsNull_ShouldEmitRequiredAndEmptyErrors()
    {
        var validator = new RegisterPlantsCommandValidator(new FakeTimeProvider(_fixedUtcNow));
        var command = new RegisterPlantsCommand(
            Guid.NewGuid(),
            RegisterPlantsRegistrationMode.SelectedPositions,
            PositionIds: null,
            ZoneId: null,
            RowId: null,
            VarietyId: Guid.NewGuid(),
            PlantingDate: _defaultPlantingDate);

        var result = validator.TestValidate(command);
        var posIdCodes = result.Errors
            .Where(e => string.Equals(e.PropertyName, nameof(RegisterPlantsCommand.PositionIds), StringComparison.Ordinal))
            .Select(e => e.ErrorCode)
            .ToArray();

        Assert.That(posIdCodes, Is.EqualTo(_positionIdsNullErrorCodes));
    }

    // UT-PLG-012 gap: inclusive bounds 1 and 500 distinct non-empty PositionIds pass
    [TestCase(1)]
    [TestCase(500)]
    public void RegisterPlantsValidator_SelectedModeAtPositionIdsBounds_ShouldPass(int count)
    {
        var validator = new RegisterPlantsCommandValidator(new FakeTimeProvider(_fixedUtcNow));
        var ids = Enumerable.Range(0, count).Select(_ => Guid.NewGuid()).ToList();
        var command = new RegisterPlantsCommand(
            Guid.NewGuid(),
            RegisterPlantsRegistrationMode.SelectedPositions,
            PositionIds: ids,
            ZoneId: null,
            RowId: null,
            VarietyId: Guid.NewGuid(),
            PlantingDate: _defaultPlantingDate);

        validator.TestValidate(command).ShouldNotHaveAnyValidationErrors();
    }

    // UT-PLG-013 gap: AllEmptyInRow PositionIds=[] rejected & non-null ConfirmationSnapshotToken (''/'   '/43-char) rejected
    [Test]
    public void RegisterPlantsValidator_AllEmptyEmptyListAndNonNullTokens_ShouldFailWithNotAllowed()
    {
        var validator = new RegisterPlantsCommandValidator(new FakeTimeProvider(_fixedUtcNow));
        var baseCmd = new RegisterPlantsCommand(
            Guid.NewGuid(),
            RegisterPlantsRegistrationMode.AllEmptyInRow,
            PositionIds: null,
            ZoneId: Guid.NewGuid(),
            RowId: Guid.NewGuid(),
            VarietyId: Guid.NewGuid(),
            PlantingDate: _defaultPlantingDate);

        validator.TestValidate(baseCmd with { PositionIds = [] })
            .ShouldHaveValidationErrorFor(x => x.PositionIds)
            .WithErrorCode(RegisterPlantsValidationCodes.PositionIdsNotAllowed);

        validator.TestValidate(baseCmd with { ConfirmationSnapshotToken = null })
            .ShouldNotHaveAnyValidationErrors();

        string[] disallowedTokens = [string.Empty, "   ", new string('A', 43)];
        foreach (var badToken in disallowedTokens)
        {
            validator.TestValidate(baseCmd with { ConfirmationSnapshotToken = badToken })
                .ShouldHaveValidationErrorFor(x => x.ConfirmationSnapshotToken)
                .WithErrorCode(RegisterPlantsValidationCodes.ConfirmationSnapshotTokenNotAllowed);
        }
    }

    // UT-PLG-014 gap: ConfirmRemaining=true with ''/'   ' emits Required + Invalid; ConfirmRemaining=false with ''/'   ' emits NotAllowed
    [Test]
    public void RegisterPlantsValidator_SelectedModeBlankConfirmationTokens_ShouldEmitExactErrors()
    {
        var validator = new RegisterPlantsCommandValidator(new FakeTimeProvider(_fixedUtcNow));
        var baseCmd = new RegisterPlantsCommand(
            Guid.NewGuid(),
            RegisterPlantsRegistrationMode.SelectedPositions,
            PositionIds: [Guid.NewGuid()],
            ZoneId: null,
            RowId: null,
            VarietyId: Guid.NewGuid(),
            PlantingDate: _defaultPlantingDate);

        foreach (var blankToken in _blankNonNullStrings)
        {
            var confirmingRes = validator.TestValidate(baseCmd with { ConfirmRemaining = true, ConfirmationSnapshotToken = blankToken });
            var confirmingCodes = confirmingRes.Errors
                .Where(e => string.Equals(e.PropertyName, nameof(RegisterPlantsCommand.ConfirmationSnapshotToken), StringComparison.Ordinal))
                .Select(e => e.ErrorCode)
                .ToArray();
            Assert.That(confirmingCodes, Is.EqualTo(_confirmationTokenBlankErrorCodes));

            validator.TestValidate(baseCmd with { ConfirmRemaining = false, ConfirmationSnapshotToken = blankToken })
                .ShouldHaveValidationErrorFor(x => x.ConfirmationSnapshotToken)
                .WithErrorCode(RegisterPlantsValidationCodes.ConfirmationSnapshotTokenNotAllowed);
        }
    }

    // UT-PLG-016 gap: Active with '   ' StatusReason passes; Dead/Removed/Ended with null/''/'   ' fails
    [Test]
    public void RegisterPlantsValidator_StatusReasonWhitespaceAndNonActiveEmpty_ShouldMatchRules()
    {
        var validator = new RegisterPlantsCommandValidator(new FakeTimeProvider(_fixedUtcNow));
        var baseCmd = new RegisterPlantsCommand(
            Guid.NewGuid(),
            RegisterPlantsRegistrationMode.SelectedPositions,
            PositionIds: [Guid.NewGuid()],
            ZoneId: null,
            RowId: null,
            VarietyId: Guid.NewGuid(),
            PlantingDate: _defaultPlantingDate);

        validator.TestValidate(baseCmd with { InitialStatus = PlantLifecycleStatus.Active, StatusReason = "   " })
            .ShouldNotHaveValidationErrorFor(x => x.StatusReason);

        validator.TestValidate(baseCmd with { InitialStatus = null, StatusReason = "   " })
            .ShouldNotHaveValidationErrorFor(x => x.StatusReason);

        foreach (var nonActive in _nonActiveStatuses)
        {
            foreach (var blankReason in _blankNullableStrings)
            {
                validator.TestValidate(baseCmd with
                {
                    InitialStatus = nonActive,
                    StatusEffectiveDate = _defaultPlantingDate,
                    StatusReason = blankReason
                })
                .ShouldHaveValidationErrorFor(x => x.StatusReason)
                .WithErrorCode(RegisterPlantsValidationCodes.StatusReasonRequired);
            }
        }
    }

    // UT-PLG-018 gap: explicitly assert zero Plant and ChangeHistory writes across orchard access/inactive guards
    [Test]
    public async Task RegisterPlantsHandler_OrchardGuards_ShouldWriteZeroPlantsAndHistories()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Orchard 1", "Ben Tre", ownerId: ownerId);
        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var plantRepo = new FakePlantRepository();
        var historyRepo = new FakeChangeHistoryRepository();

        var cmd = new RegisterPlantsCommand(
            orchard.Id,
            RegisterPlantsRegistrationMode.SelectedPositions,
            PositionIds: [Guid.NewGuid()],
            ZoneId: null,
            RowId: null,
            VarietyId: Guid.NewGuid(),
            PlantingDate: _defaultPlantingDate);

        var ownerHandler = new RegisterPlantsCommandHandler(
            orchardRepo, new FakeZoneRepository(), new FakePlantingRowRepository(), plantRepo, new FakePlantQueries(),
            historyRepo, new FakeCurrentUser(ownerId), new FakeTimeProvider(_fixedUtcNow));
        var foreignHandler = new RegisterPlantsCommandHandler(
            orchardRepo, new FakeZoneRepository(), new FakePlantingRowRepository(), plantRepo, new FakePlantQueries(),
            historyRepo, new FakeCurrentUser(Guid.NewGuid()), new FakeTimeProvider(_fixedUtcNow));

        var missingRes = await ownerHandler.Handle(cmd with { OrchardId = Guid.NewGuid() }, CancellationToken.None);
        var foreignRes = await foreignHandler.Handle(cmd, CancellationToken.None);
        orchard.Deactivate("Inactive");
        var inactiveRes = await ownerHandler.Handle(cmd, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(missingRes.IsFailure, Is.True);
            Assert.That(missingRes.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFoundCode));
            Assert.That(foreignRes.IsFailure, Is.True);
            Assert.That(foreignRes.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFoundCode));
            Assert.That(inactiveRes.IsFailure, Is.True);
            Assert.That(inactiveRes.Error, Is.EqualTo(MemberOrchardErrors.OrchardInactive));
            Assert.That(plantRepo.Plants, Is.Empty);
            Assert.That(historyRepo.Histories, Is.Empty);
        });
    }

    // UT-PLG-019 gap: AllEmptyInRow when zone vertex count is present, but ExistsInZoneAsync returns false -> PlantingRow.NotFound
    [Test]
    public async Task RegisterPlantsHandler_AllEmptyZoneExistsButRowNotInZone_ShouldReturnRowNotFoundWithoutWrites()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Orchard 1", "Ben Tre", ownerId: ownerId);
        var zoneId = Guid.NewGuid();
        var foreignRowId = Guid.NewGuid();

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var zoneRepo = new FakeZoneRepository { CustomVertexCount = 4 };
        var rowRepo = new FakePlantingRowRepository();
        var plantRepo = new FakePlantRepository();
        var historyRepo = new FakeChangeHistoryRepository();

        var handler = new RegisterPlantsCommandHandler(
            orchardRepo, zoneRepo, rowRepo, plantRepo, new FakePlantQueries(),
            historyRepo, new FakeCurrentUser(ownerId), new FakeTimeProvider(_fixedUtcNow));

        var result = await handler.Handle(
            new RegisterPlantsCommand(
                orchard.Id,
                RegisterPlantsRegistrationMode.AllEmptyInRow,
                PositionIds: null,
                ZoneId: zoneId,
                RowId: foreignRowId,
                VarietyId: Guid.NewGuid(),
                PlantingDate: _defaultPlantingDate),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(PlantingRowErrors.NotFoundCode));
            Assert.That(rowRepo.ExistsInZoneCallCount, Is.EqualTo(1));
            Assert.That(rowRepo.GetByIdCallCount, Is.EqualTo(0));
            Assert.That(plantRepo.Plants, Is.Empty);
            Assert.That(historyRepo.Histories, Is.Empty);
        });
    }

    // UT-PLG-020 gap: explicitly assert zero Plant and ChangeHistory writes on Variety.NotFound / Variety.Inactive
    [Test]
    public async Task RegisterPlantsHandler_VarietyGuards_ShouldWriteZeroPlantsAndHistories()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Orchard 1", "Ben Tre", ownerId: ownerId);
        var posId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var plantRepo = new FakePlantRepository();
        var plantQueries = new FakePlantQueries();
        plantQueries.PositionsInOrchard.Add(new PlantPositionSummaryResponse(posId, Guid.NewGuid(), "1"));
        var historyRepo = new FakeChangeHistoryRepository();

        var handler = new RegisterPlantsCommandHandler(
            orchardRepo, new FakeZoneRepository(), new FakePlantingRowRepository(), plantRepo, plantQueries,
            historyRepo, new FakeCurrentUser(ownerId), new FakeTimeProvider(_fixedUtcNow));

        var cmd = new RegisterPlantsCommand(
            orchard.Id,
            RegisterPlantsRegistrationMode.SelectedPositions,
            PositionIds: [posId],
            ZoneId: null,
            RowId: null,
            VarietyId: varietyId,
            PlantingDate: _defaultPlantingDate);

        var notFoundRes = await handler.Handle(cmd, CancellationToken.None);
        plantQueries.VarietyStatuses[varietyId] = MasterDataStatus.Inactive;
        var inactiveRes = await handler.Handle(cmd, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(notFoundRes.IsFailure, Is.True);
            Assert.That(notFoundRes.Error.Code, Is.EqualTo(VarietyErrors.NotFoundCode));
            Assert.That(inactiveRes.IsFailure, Is.True);
            Assert.That(inactiveRes.Error, Is.EqualTo(VarietyErrors.Inactive));
            Assert.That(plantRepo.Plants, Is.Empty);
            Assert.That(historyRepo.Histories, Is.Empty);
        });
    }

    // UT-PLG-021 gap: mixed [neverUsed, historicalEmpty, active] batch enforces Policy 2A priority without writes
    [Test]
    public async Task RegisterPlantsHandler_SelectedModeMixedWithHistoricalEmpty_ShouldRejectWholeBatchWithPolicy2A()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Orchard 1", "Ben Tre", ownerId: ownerId);
        var rowId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var neverUsedId = Guid.NewGuid();
        var historicalEmptyId = Guid.NewGuid();
        var activeOccupiedId = Guid.NewGuid();

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var plantRepo = new FakePlantRepository();
        var plantQueries = new FakePlantQueries();
        plantQueries.VarietyStatuses[varietyId] = MasterDataStatus.Active;
        plantQueries.PositionsInOrchard.AddRange(
        [
            new PlantPositionSummaryResponse(neverUsedId, rowId, "1"),
            new PlantPositionSummaryResponse(historicalEmptyId, rowId, "2"),
            new PlantPositionSummaryResponse(activeOccupiedId, rowId, "3")
        ]);
        plantQueries.PositionClassifications.AddRange(
        [
            new PositionPlantClassificationResponse(neverUsedId, "1", IsOccupied: false, ActivePlantId: null, ActivePlantRowVersion: null, HasAnyHistory: false),
            new PositionPlantClassificationResponse(historicalEmptyId, "2", IsOccupied: false, ActivePlantId: null, ActivePlantRowVersion: null, HasAnyHistory: true),
            new PositionPlantClassificationResponse(activeOccupiedId, "3", IsOccupied: true, ActivePlantId: Guid.NewGuid(), ActivePlantRowVersion: _rowVersionA, HasAnyHistory: true)
        ]);
        var historyRepo = new FakeChangeHistoryRepository();

        var handler = new RegisterPlantsCommandHandler(
            orchardRepo, new FakeZoneRepository(), new FakePlantingRowRepository(), plantRepo, plantQueries,
            historyRepo, new FakeCurrentUser(ownerId), new FakeTimeProvider(_fixedUtcNow));

        var result = await handler.Handle(
            new RegisterPlantsCommand(
                orchard.Id,
                RegisterPlantsRegistrationMode.SelectedPositions,
                PositionIds: [neverUsedId, historicalEmptyId, activeOccupiedId],
                ZoneId: null,
                RowId: null,
                VarietyId: varietyId,
                PlantingDate: _defaultPlantingDate),
            CancellationToken.None);

        Guid[] expectedRequiresReplacement = [historicalEmptyId];
        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.InstanceOf<PositionRequiresReplacementError>());
            var policyError = (PositionRequiresReplacementError)result.Error;
            Assert.That(policyError.Code, Is.EqualTo(PlantErrors.PositionRequiresReplacementCode));
            Assert.That(policyError.RequiresReplacementPositionIds, Is.EqualTo(expectedRequiresReplacement));
            Assert.That(plantRepo.Plants, Is.Empty);
            Assert.That(historyRepo.Histories, Is.Empty);
        });
    }

    // UT-PLG-022 gap: explicitly assert zero writes when mixed selection requires confirmation
    [Test]
    public async Task RegisterPlantsHandler_SelectedModeConfirmationRequired_ShouldWriteZeroPlantsAndHistories()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Orchard 1", "Ben Tre", ownerId: ownerId);
        var rowId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var emptyId = Guid.NewGuid();
        var occupiedId = Guid.NewGuid();

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var plantRepo = new FakePlantRepository();
        var plantQueries = new FakePlantQueries();
        plantQueries.VarietyStatuses[varietyId] = MasterDataStatus.Active;
        plantQueries.PositionsInOrchard.AddRange(
        [
            new PlantPositionSummaryResponse(emptyId, rowId, "1"),
            new PlantPositionSummaryResponse(occupiedId, rowId, "2")
        ]);
        plantQueries.PositionClassifications.AddRange(
        [
            new PositionPlantClassificationResponse(emptyId, "1", IsOccupied: false, ActivePlantId: null, ActivePlantRowVersion: null, HasAnyHistory: false),
            new PositionPlantClassificationResponse(occupiedId, "2", IsOccupied: true, ActivePlantId: Guid.NewGuid(), ActivePlantRowVersion: _rowVersionA, HasAnyHistory: true)
        ]);
        var historyRepo = new FakeChangeHistoryRepository();

        var handler = new RegisterPlantsCommandHandler(
            orchardRepo, new FakeZoneRepository(), new FakePlantingRowRepository(), plantRepo, plantQueries,
            historyRepo, new FakeCurrentUser(ownerId), new FakeTimeProvider(_fixedUtcNow));

        var result = await handler.Handle(
            new RegisterPlantsCommand(
                orchard.Id,
                RegisterPlantsRegistrationMode.SelectedPositions,
                PositionIds: [emptyId, occupiedId],
                ZoneId: null,
                RowId: null,
                VarietyId: varietyId,
                PlantingDate: _defaultPlantingDate),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.InstanceOf<OccupiedPositionsConfirmationRequiredError>());
            Assert.That(plantRepo.Plants, Is.Empty);
            Assert.That(historyRepo.Histories, Is.Empty);
        });
    }

    // UT-PLG-024 gap: multiple unsorted occupied & empty positions sort both output lists ascending with 1:1 plant/history alignment
    [Test]
    public async Task RegisterPlantsHandler_SelectedModeMultiUnsortedConfirmed_ShouldSortAndAlignRegisteredAndSkipped()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Orchard 1", "Ben Tre", ownerId: ownerId);
        var rowId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();

        Guid[] rawPool = [Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()];
        var sortedPool = rawPool.OrderBy(id => id).ToArray();

        var emptyLow = sortedPool[0];
        var occLow = sortedPool[1];
        var emptyHigh = sortedPool[2];
        var occHigh = sortedPool[3];
        Guid[] submittedDescending = [occHigh, emptyHigh, occLow, emptyLow];

        var classifications = new List<PositionPlantClassificationResponse>
        {
            new(occHigh, "4", IsOccupied: true, ActivePlantId: Guid.NewGuid(), ActivePlantRowVersion: _rowVersionA, HasAnyHistory: true),
            new(emptyHigh, "3", IsOccupied: false, ActivePlantId: null, ActivePlantRowVersion: null, HasAnyHistory: false),
            new(occLow, "2", IsOccupied: true, ActivePlantId: Guid.NewGuid(), ActivePlantRowVersion: _rowVersionB, HasAnyHistory: true),
            new(emptyLow, "1", IsOccupied: false, ActivePlantId: null, ActivePlantRowVersion: null, HasAnyHistory: false)
        };

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var plantRepo = new FakePlantRepository();
        var plantQueries = new FakePlantQueries();
        plantQueries.VarietyStatuses[varietyId] = MasterDataStatus.Active;
        plantQueries.PositionsInOrchard.AddRange(submittedDescending.Select((id, i) => new PlantPositionSummaryResponse(id, rowId, $"POS-{i}")));
        plantQueries.PositionClassifications.AddRange(classifications);
        var historyRepo = new FakeChangeHistoryRepository();

        var token = PlantRegistrationSnapshotHelper.ComputeToken(
            orchard.Id,
            RegisterPlantsRegistrationMode.SelectedPositions,
            zoneId: null,
            rowId: null,
            varietyId,
            _defaultPlantingDate,
            PlantLifecycleStatus.Active,
            _defaultPlantingDate,
            statusReason: null,
            notes: null,
            classifications);

        var handler = new RegisterPlantsCommandHandler(
            orchardRepo, new FakeZoneRepository(), new FakePlantingRowRepository(), plantRepo, plantQueries,
            historyRepo, new FakeCurrentUser(ownerId), new FakeTimeProvider(_fixedUtcNow));

        var result = await handler.Handle(
            new RegisterPlantsCommand(
                orchard.Id,
                RegisterPlantsRegistrationMode.SelectedPositions,
                PositionIds: submittedDescending,
                ZoneId: null,
                RowId: null,
                VarietyId: varietyId,
                PlantingDate: _defaultPlantingDate,
                ConfirmRemaining: true,
                ConfirmationSnapshotToken: token),
            CancellationToken.None);

        Guid[] expectedEmptySorted = [emptyLow, emptyHigh];
        Guid[] expectedOccupiedSorted = [occLow, occHigh];

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            var dto = result.Value;
            Assert.That(dto.RegisteredCount, Is.EqualTo(2));
            Assert.That(dto.RegisteredPositionIds, Is.EqualTo(expectedEmptySorted));
            Assert.That(dto.RegisteredPositionIds, Is.Ordered);
            Assert.That(dto.SkippedOccupiedCount, Is.EqualTo(2));
            Assert.That(dto.SkippedOccupiedPositionIds, Is.EqualTo(expectedOccupiedSorted));
            Assert.That(dto.SkippedOccupiedPositionIds, Is.Ordered);
            Assert.That(dto.RegisteredPlantIds, Has.Count.EqualTo(2));
            Assert.That(plantRepo.Plants, Has.Count.EqualTo(2));
            Assert.That(historyRepo.Histories, Has.Count.EqualTo(2));

            for (var i = 0; i < 2; i++)
            {
                Assert.That(plantRepo.Plants[i].Id, Is.EqualTo(dto.RegisteredPlantIds[i]));
                Assert.That(plantRepo.Plants[i].PlantPositionId, Is.EqualTo(dto.RegisteredPositionIds[i]));
                Assert.That(historyRepo.Histories[i].EntityId, Is.EqualTo(dto.RegisteredPlantIds[i]));
            }
        });
    }

    // UT-PLG-025 gap: reverse probe drift (scalar > 0, projection empty) + zero writes on RowHasNoPositions & 501 count
    [Test]
    public async Task RegisterPlantsHandler_AllEmptyReverseProbeDriftAndZeroWrites_ShouldReturnConflictsWithoutWrites()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Orchard 1", "Ben Tre", ownerId: ownerId);
        var zoneId = Guid.NewGuid();
        var row = PlantingRow.Create(zoneId, "Row 1", CreateRowLine());
        var varietyId = Guid.NewGuid();

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var zoneRepo = new FakeZoneRepository { CustomVertexCount = 4 };
        var rowRepo = new FakePlantingRowRepository();
        rowRepo.PlantingRows.Add(row);
        var plantRepo = new FakePlantRepository();
        var plantQueries = new FakePlantQueries();
        plantQueries.VarietyStatuses[varietyId] = MasterDataStatus.Active;
        var historyRepo = new FakeChangeHistoryRepository();

        var handler = new RegisterPlantsCommandHandler(
            orchardRepo, zoneRepo, rowRepo, plantRepo, plantQueries,
            historyRepo, new FakeCurrentUser(ownerId), new FakeTimeProvider(_fixedUtcNow));

        var cmd = new RegisterPlantsCommand(
            orchard.Id,
            RegisterPlantsRegistrationMode.AllEmptyInRow,
            PositionIds: null,
            ZoneId: zoneId,
            RowId: row.Id,
            VarietyId: varietyId,
            PlantingDate: _defaultPlantingDate);

        plantQueries.TotalPositionCountResponse = 0;
        var noPositionsRes = await handler.Handle(cmd, CancellationToken.None);

        plantQueries.TotalPositionCountResponse = 501;
        plantQueries.CandidatePositionCountResponse = 501;
        var over500Res = await handler.Handle(cmd, CancellationToken.None);

        plantQueries.TotalPositionCountResponse = 5;
        plantQueries.CandidatePositionCountResponse = 3;
        plantQueries.RowCandidatePositions.Clear();
        var reverseDriftRes = await handler.Handle(cmd, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(noPositionsRes.IsFailure, Is.True);
            Assert.That(noPositionsRes.Error, Is.EqualTo(PlantErrors.RowHasNoPositions));
            Assert.That(over500Res.IsFailure, Is.True);
            Assert.That(over500Res.Error, Is.EqualTo(PlantErrors.BatchSizeExceeded));
            Assert.That(reverseDriftRes.IsFailure, Is.True);
            Assert.That(reverseDriftRes.Error, Is.InstanceOf<AllPositionsOccupiedError>());
            var occErr = (AllPositionsOccupiedError)reverseDriftRes.Error;
            Assert.That(occErr.RowId, Is.EqualTo(row.Id));
            Assert.That(occErr.OccupiedCount, Is.EqualTo(5L));
            Assert.That(occErr.OccupiedPositionIds, Is.Null);
            Assert.That(plantRepo.Plants, Is.Empty);
            Assert.That(historyRepo.Histories, Is.Empty);
        });
    }

    // UT-PLG-026 gap: direct handler validator-bypass 5 Domain errors + Active status bypass ignoring mismatched date/reason
    [Test]
    public async Task RegisterPlantsHandler_ValidatorBypassDomainErrorsAndActiveFieldIgnore_ShouldMatchContract()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Orchard 1", "Ben Tre", ownerId: ownerId);
        var posId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var plantRepo = new FakePlantRepository();
        var plantQueries = new FakePlantQueries();
        plantQueries.VarietyStatuses[varietyId] = MasterDataStatus.Active;
        plantQueries.PositionsInOrchard.Add(new PlantPositionSummaryResponse(posId, Guid.NewGuid(), "1"));
        plantQueries.PositionClassifications.Add(
            new PositionPlantClassificationResponse(posId, "1", IsOccupied: false, ActivePlantId: null, ActivePlantRowVersion: null, HasAnyHistory: false));
        var historyRepo = new FakeChangeHistoryRepository();

        var handler = new RegisterPlantsCommandHandler(
            orchardRepo, new FakeZoneRepository(), new FakePlantingRowRepository(), plantRepo, plantQueries,
            historyRepo, new FakeCurrentUser(ownerId), new FakeTimeProvider(_fixedUtcNow));

        var baseCmd = new RegisterPlantsCommand(
            orchard.Id,
            RegisterPlantsRegistrationMode.SelectedPositions,
            PositionIds: [posId],
            ZoneId: null,
            RowId: null,
            VarietyId: varietyId,
            PlantingDate: _defaultPlantingDate);

        var futurePlantingRes = await handler.Handle(
            baseCmd with { PlantingDate = _fixedVnToday.AddDays(1) }, CancellationToken.None);
        var invalidEnumRes = await handler.Handle(
            baseCmd with { InitialStatus = (PlantLifecycleStatus)99, StatusEffectiveDate = _defaultPlantingDate, StatusReason = "Dead" },
            CancellationToken.None);
        var effectiveBeforePlantingRes = await handler.Handle(
            baseCmd with { InitialStatus = PlantLifecycleStatus.Dead, StatusEffectiveDate = _defaultPlantingDate.AddDays(-1), StatusReason = "Dead" },
            CancellationToken.None);
        var effectiveInFutureRes = await handler.Handle(
            baseCmd with { InitialStatus = PlantLifecycleStatus.Dead, StatusEffectiveDate = _fixedVnToday.AddDays(1), StatusReason = "Dead" },
            CancellationToken.None);
        var missingReasonRes = await handler.Handle(
            baseCmd with { InitialStatus = PlantLifecycleStatus.Dead, StatusEffectiveDate = _defaultPlantingDate, StatusReason = "   " },
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(futurePlantingRes.IsFailure, Is.True);
            Assert.That(futurePlantingRes.Error, Is.EqualTo(PlantErrors.PlantingDateInFuture));
            Assert.That(invalidEnumRes.IsFailure, Is.True);
            Assert.That(invalidEnumRes.Error, Is.EqualTo(PlantErrors.InvalidLifecycleStatus));
            Assert.That(effectiveBeforePlantingRes.IsFailure, Is.True);
            Assert.That(effectiveBeforePlantingRes.Error, Is.EqualTo(PlantErrors.StatusEffectiveDateBeforePlantingDate));
            Assert.That(effectiveInFutureRes.IsFailure, Is.True);
            Assert.That(effectiveInFutureRes.Error, Is.EqualTo(PlantErrors.StatusEffectiveDateInFuture));
            Assert.That(missingReasonRes.IsFailure, Is.True);
            Assert.That(missingReasonRes.Error, Is.EqualTo(PlantErrors.StatusReasonRequired));
            Assert.That(plantRepo.Plants, Is.Empty);
            Assert.That(historyRepo.Histories, Is.Empty);
        });

        var activeBypassRes = await handler.Handle(
            baseCmd with
            {
                InitialStatus = PlantLifecycleStatus.Active,
                StatusEffectiveDate = _defaultPlantingDate.AddDays(-5),
                StatusReason = "Ignored by handler"
            },
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(activeBypassRes.IsSuccess, Is.True);
            Assert.That(plantRepo.Plants, Has.Count.EqualTo(1));
            Assert.That(plantRepo.Plants[0].LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
            Assert.That(plantRepo.Plants[0].StatusEffectiveDate, Is.EqualTo(_defaultPlantingDate));
            Assert.That(plantRepo.Plants[0].StatusReason, Is.Null);
            Assert.That(historyRepo.Histories.Single().Reason, Is.Null);
        });
    }

    // UT-PLG-027 gap: Active SkippedOccupiedCount==0 / StatusReason==null / Reason==null & Dead ChangedAt
    [Test]
    public async Task RegisterPlantsHandler_SelectedModeActiveAndDeadAuditDetails_ShouldMatchContract()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Orchard 1", "Ben Tre", ownerId: ownerId);
        var varietyId = Guid.NewGuid();
        var posActiveId = Guid.NewGuid();
        var posDeadId = Guid.NewGuid();

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var plantRepo = new FakePlantRepository();
        var plantQueries = new FakePlantQueries();
        plantQueries.VarietyStatuses[varietyId] = MasterDataStatus.Active;
        plantQueries.PositionsInOrchard.AddRange(
        [
            new PlantPositionSummaryResponse(posActiveId, Guid.NewGuid(), "1"),
            new PlantPositionSummaryResponse(posDeadId, Guid.NewGuid(), "2")
        ]);
        plantQueries.PositionClassifications.AddRange(
        [
            new PositionPlantClassificationResponse(posActiveId, "1", IsOccupied: false, ActivePlantId: null, ActivePlantRowVersion: null, HasAnyHistory: false),
            new PositionPlantClassificationResponse(posDeadId, "2", IsOccupied: false, ActivePlantId: null, ActivePlantRowVersion: null, HasAnyHistory: false)
        ]);
        var historyRepo = new FakeChangeHistoryRepository();

        var handler = new RegisterPlantsCommandHandler(
            orchardRepo, new FakeZoneRepository(), new FakePlantingRowRepository(), plantRepo, plantQueries,
            historyRepo, new FakeCurrentUser(ownerId), new FakeTimeProvider(_fixedUtcNow));

        var activeRes = await handler.Handle(
            new RegisterPlantsCommand(
                orchard.Id,
                RegisterPlantsRegistrationMode.SelectedPositions,
                PositionIds: [posActiveId],
                ZoneId: null,
                RowId: null,
                VarietyId: varietyId,
                PlantingDate: _defaultPlantingDate,
                Notes: "  Healthy sapling  "),
            CancellationToken.None);

        var deadEffective = new DateOnly(2026, 11, 3);
        var deadRes = await handler.Handle(
            new RegisterPlantsCommand(
                orchard.Id,
                RegisterPlantsRegistrationMode.SelectedPositions,
                PositionIds: [posDeadId],
                ZoneId: null,
                RowId: null,
                VarietyId: varietyId,
                PlantingDate: _defaultPlantingDate,
                InitialStatus: PlantLifecycleStatus.Dead,
                StatusEffectiveDate: deadEffective,
                StatusReason: "  Root rot  ",
                Notes: "  Historical note  "),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(activeRes.IsSuccess, Is.True);
            Assert.That(activeRes.Value.SkippedOccupiedCount, Is.EqualTo(0));
            Assert.That(activeRes.Value.SkippedOccupiedPositionIds, Is.Empty);
            Assert.That(plantRepo.Plants[0].Notes, Is.EqualTo("Healthy sapling"));
            Assert.That(plantRepo.Plants[0].StatusReason, Is.Null);
            Assert.That(historyRepo.Histories[0].Reason, Is.Null);
            Assert.That(historyRepo.Histories[0].ChangedAt, Is.EqualTo(_fixedUtcNow));

            Assert.That(deadRes.IsSuccess, Is.True);
            Assert.That(deadRes.Value.SkippedOccupiedCount, Is.EqualTo(0));
            Assert.That(deadRes.Value.SkippedOccupiedPositionIds, Is.Empty);
            Assert.That(plantRepo.Plants[1].LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Dead));
            Assert.That(plantRepo.Plants[1].StatusReason, Is.EqualTo("Root rot"));
            Assert.That(plantRepo.Plants[1].Notes, Is.EqualTo("Historical note"));
            Assert.That(historyRepo.Histories[1].Reason, Is.EqualTo("Root rot"));
            Assert.That(historyRepo.Histories[1].ChangedAt, Is.EqualTo(_fixedUtcNow));
            Assert.That(historyRepo.Histories[1].ActorType, Is.EqualTo(ActorType.User));
            Assert.That(historyRepo.Histories[1].ChangedBy, Is.EqualTo(ownerId));
        });
    }

    // UT-PLG-028 gap: SelectedPositions max batch boundary (500 unsorted positions) sorted & 1:1 aligned
    [Test]
    public async Task RegisterPlantsHandler_SelectedMode500UnsortedPositions_ShouldSortAndAlign1To1()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Orchard 1", "Ben Tre", ownerId: ownerId);
        var rowId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();

        var descendingIds = Enumerable.Range(0, 500)
            .Select(_ => Guid.NewGuid())
            .OrderByDescending(id => id)
            .ToArray();

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var plantRepo = new FakePlantRepository();
        var plantQueries = new FakePlantQueries();
        plantQueries.VarietyStatuses[varietyId] = MasterDataStatus.Active;
        for (var i = 0; i < descendingIds.Length; i++)
        {
            var id = descendingIds[i];
            plantQueries.PositionsInOrchard.Add(new PlantPositionSummaryResponse(id, rowId, $"P-{i:D3}"));
            plantQueries.PositionClassifications.Add(
                new PositionPlantClassificationResponse(id, $"P-{i:D3}", IsOccupied: false, ActivePlantId: null, ActivePlantRowVersion: null, HasAnyHistory: false));
        }
        var historyRepo = new FakeChangeHistoryRepository();

        var handler = new RegisterPlantsCommandHandler(
            orchardRepo, new FakeZoneRepository(), new FakePlantingRowRepository(), plantRepo, plantQueries,
            historyRepo, new FakeCurrentUser(ownerId), new FakeTimeProvider(_fixedUtcNow));

        var result = await handler.Handle(
            new RegisterPlantsCommand(
                orchard.Id,
                RegisterPlantsRegistrationMode.SelectedPositions,
                PositionIds: descendingIds,
                ZoneId: null,
                RowId: null,
                VarietyId: varietyId,
                PlantingDate: _defaultPlantingDate),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            var dto = result.Value;
            Assert.That(dto.RegisteredCount, Is.EqualTo(500));
            Assert.That(dto.RegisteredPlantIds, Has.Count.EqualTo(500));
            Assert.That(dto.RegisteredPositionIds, Has.Count.EqualTo(500));
            Assert.That(dto.RegisteredPositionIds, Is.Ordered);
            Assert.That(dto.SkippedOccupiedCount, Is.EqualTo(0));
            Assert.That(dto.SkippedOccupiedPositionIds, Is.Empty);
            Assert.That(plantRepo.Plants, Has.Count.EqualTo(500));
            Assert.That(historyRepo.Histories, Has.Count.EqualTo(500));

            for (var i = 0; i < 500; i++)
            {
                Assert.That(plantRepo.Plants[i].Id, Is.EqualTo(dto.RegisteredPlantIds[i]));
                Assert.That(plantRepo.Plants[i].PlantPositionId, Is.EqualTo(dto.RegisteredPositionIds[i]));
                Assert.That(historyRepo.Histories[i].EntityId, Is.EqualTo(dto.RegisteredPlantIds[i]));
            }
        });
    }

    // UT-PLG-029 (Application portion): pre-cancelled CancellationToken throws OperationCanceledException with zero writes
    [Test]
    public void RegisterPlantsHandler_WhenCancellationRequested_ShouldThrowOperationCanceledExceptionWithoutWrites()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Orchard 1", "Ben Tre", ownerId: ownerId);
        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var plantRepo = new FakePlantRepository();
        var historyRepo = new FakeChangeHistoryRepository();

        var handler = new RegisterPlantsCommandHandler(
            orchardRepo, new FakeZoneRepository(), new FakePlantingRowRepository(), plantRepo, new FakePlantQueries(),
            historyRepo, new FakeCurrentUser(ownerId), new FakeTimeProvider(_fixedUtcNow));

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var cmd = new RegisterPlantsCommand(
            orchard.Id,
            RegisterPlantsRegistrationMode.SelectedPositions,
            PositionIds: [Guid.NewGuid()],
            ZoneId: null,
            RowId: null,
            VarietyId: Guid.NewGuid(),
            PlantingDate: _defaultPlantingDate);

        Assert.ThrowsAsync<OperationCanceledException>(async () =>
            await handler.Handle(cmd, cts.Token));
        Assert.That(plantRepo.Plants, Is.Empty);
        Assert.That(historyRepo.Histories, Is.Empty);
    }
}
