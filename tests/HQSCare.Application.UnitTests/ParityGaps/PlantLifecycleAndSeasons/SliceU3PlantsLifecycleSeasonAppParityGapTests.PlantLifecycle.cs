using System.Text.Json;
using HQSCare.Application.Features.OrchardMap.Contracts;
using HQSCare.Application.Features.Plants.Commands.ChangePlantStatus;
using HQSCare.Application.Features.Plants.Commands.ReplacePlant;
using HQSCare.Application.Features.Plants.Commands.UpdatePlantInformation;
using HQSCare.Application.Features.Plants.Contracts;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;
using HQSCare.Application.Features.Plants.Common;

namespace HQSCare.Application.UnitTests.ParityGaps;

public sealed partial class SliceU3PlantsLifecycleSeasonAppParityGapTests
{
    // =========================================================================
    // Plant-Information-Update (UT-PIU-008, UT-PIU-015, UT-PIU-020)
    // =========================================================================

    // UT-PIU-008
    [Test]
    public void PlantChangeHistory_InformationUpdate_SetsEntityTypeAndOldNewFields()
    {
        var today = new DateOnly(2026, 11, 6);
        var originalDate = new DateOnly(2026, 10, 27);
        var newDate = new DateOnly(2026, 10, 28);
        var originalVariety = Guid.NewGuid();
        var newVariety = Guid.NewGuid();
        var plant = Plant.Create(Guid.NewGuid(), originalVariety, originalDate, today, "old").Value;
        plant.UpdateInformation(newVariety, newDate, null, today);
        var actorId = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 11, 6, 0, 0, 0, TimeSpan.Zero);

        var history = PlantChangeHistory.InformationUpdate(
            plant, originalVariety, originalDate, "old", originalDate, actorId, now, "192.0.2.1");

        using var oldDoc = JsonDocument.Parse(history.OldValues!);
        using var newDoc = JsonDocument.Parse(history.NewValues!);

        Assert.Multiple(() =>
        {
            Assert.That(history.EntityType, Is.EqualTo("Plant"));
            Assert.That(history.EntityId, Is.EqualTo(plant.Id));
            Assert.That(history.Action, Is.EqualTo("Update"));
            Assert.That(history.ChangedFields, Is.EqualTo("VarietyId,PlantingDate,Notes,StatusEffectiveDate"));
            Assert.That(history.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(history.ChangedBy, Is.EqualTo(actorId));
            Assert.That(history.ChangedAt, Is.EqualTo(now));
            Assert.That(history.Reason, Is.Null);
            Assert.That(history.ClientIp, Is.EqualTo("192.0.2.1"));

            Assert.That(oldDoc.RootElement.GetProperty("varietyId").GetGuid(), Is.EqualTo(originalVariety));
            Assert.That(oldDoc.RootElement.GetProperty("plantingDate").GetString(), Is.EqualTo("2026-10-27"));
            Assert.That(oldDoc.RootElement.GetProperty("notes").GetString(), Is.EqualTo("old"));
            Assert.That(oldDoc.RootElement.GetProperty("statusEffectiveDate").GetString(), Is.EqualTo("2026-10-27"));
            Assert.That(oldDoc.RootElement.TryGetProperty("clientIp", out _), Is.False);
            Assert.That(oldDoc.RootElement.EnumerateObject().Count(), Is.EqualTo(4));

            Assert.That(newDoc.RootElement.GetProperty("varietyId").GetGuid(), Is.EqualTo(newVariety));
            Assert.That(newDoc.RootElement.GetProperty("plantingDate").GetString(), Is.EqualTo("2026-10-28"));
            Assert.That(newDoc.RootElement.GetProperty("notes").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(newDoc.RootElement.GetProperty("statusEffectiveDate").GetString(), Is.EqualTo("2026-10-28"));
            Assert.That(newDoc.RootElement.TryGetProperty("clientIp", out _), Is.False);
            Assert.That(newDoc.RootElement.EnumerateObject().Count(), Is.EqualTo(4));
        });
    }

    // UT-PIU-015
    [Test]
    public async Task UpdatePlantInformationHandler_ForeignPlant_MasksBeforeStaleVersionAndStagesNoHistory()
    {
        var today = new DateOnly(2026, 11, 6);
        var plantingDate = new DateOnly(2026, 1, 1);
        var ownerA = Guid.NewGuid();
        var ownerB = Guid.NewGuid();
        var plant = Plant.Create(Guid.NewGuid(), Guid.NewGuid(), plantingDate, today, "original").Value;
        SetRowVersion(plant, _validRowVersionBytes);

        var plants = new FakePlantRepository();
        plants.Plants.Add(plant);
        var orchards = new FakeMemberOrchardRepository();
        orchards.OrchardsByPlantId[plant.Id] = MemberOrchard.Create("Orchard A", "Addr", ownerId: ownerA);
        var queries = new FakePlantQueries();
        var history = new FakeChangeHistoryRepository();

        var handler = new UpdatePlantInformationCommandHandler(
            plants,
            orchards,
            queries,
            history,
            new FakeCurrentUser(ownerB),
            new FakeClientIpProvider("192.0.2.10"),
            new FakeTimeProvider(new DateTimeOffset(2026, 11, 6, 0, 0, 0, TimeSpan.Zero)));

        var result = await handler.Handle(
            new UpdatePlantInformationCommand(plant.Id, plant.VarietyId, plant.PlantingDate, "updated", _staleRowVersion),
            CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.EqualTo(PlantErrors.NotFound(plant.Id)));
            Assert.That(plants.OriginalRowVersions, Is.Empty);
            Assert.That(history.Entries, Is.Empty);
            Assert.That(plant.Notes, Is.EqualTo("original"));
        });
    }

    // UT-PIU-020
    [Test]
    public async Task UpdatePlantInformationHandler_NotesOnlyAndActiveVarietyDateChange_MutatesPlantAndStagesAudit()
    {
        var today = new DateOnly(2026, 11, 6);
        var initialDate = new DateOnly(2026, 1, 1);
        var ownerId = Guid.NewGuid();
        var utcNow = new DateTimeOffset(2026, 11, 6, 0, 0, 0, TimeSpan.Zero);

        // (a) Notes-only change preserving inactive variety
        var plantsA = new FakePlantRepository();
        var orchardsA = new FakeMemberOrchardRepository();
        var queriesA = new FakePlantQueries();
        var historyA = new FakeChangeHistoryRepository();
        var plantA = Plant.Create(Guid.NewGuid(), Guid.NewGuid(), initialDate, today, "original").Value;
        var inactiveVarietyId = plantA.VarietyId;
        SetRowVersion(plantA, _validRowVersionBytes);
        plantsA.Plants.Add(plantA);
        orchardsA.OrchardsByPlantId[plantA.Id] = MemberOrchard.Create("Orchard", "Addr", ownerId: ownerId);
        queriesA.VarietyStatuses[inactiveVarietyId] = MasterDataStatus.Inactive;

        var handlerA = new UpdatePlantInformationCommandHandler(
            plantsA, orchardsA, queriesA, historyA,
            new FakeCurrentUser(ownerId), new FakeClientIpProvider("::ffff:192.0.2.10"), new FakeTimeProvider(utcNow));

        var resultA = await handlerA.Handle(
            new UpdatePlantInformationCommand(plantA.Id, inactiveVarietyId, initialDate, "  updated  ", _validRowVersion),
            CancellationToken.None);

        // (b) Active changed variety and planting date
        var plantsB = new FakePlantRepository();
        var orchardsB = new FakeMemberOrchardRepository();
        var queriesB = new FakePlantQueries();
        var historyB = new FakeChangeHistoryRepository();
        var plantB = Plant.Create(Guid.NewGuid(), Guid.NewGuid(), initialDate, today, "original").Value;
        SetRowVersion(plantB, _validRowVersionBytes);
        plantsB.Plants.Add(plantB);
        orchardsB.OrchardsByPlantId[plantB.Id] = MemberOrchard.Create("Orchard", "Addr", ownerId: ownerId);
        var newVarietyId = Guid.NewGuid();
        var newDate = initialDate.AddDays(1);
        queriesB.VarietyStatuses[newVarietyId] = MasterDataStatus.Active;

        var handlerB = new UpdatePlantInformationCommandHandler(
            plantsB, orchardsB, queriesB, historyB,
            new FakeCurrentUser(ownerId), new FakeClientIpProvider("192.0.2.10"), new FakeTimeProvider(utcNow));

        var resultB = await handlerB.Handle(
            new UpdatePlantInformationCommand(plantB.Id, newVarietyId, newDate, "original", _validRowVersion),
            CancellationToken.None);

        Assert.That(resultA.IsSuccess, Is.True);
        Assert.That(resultB.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(plantA.VarietyId, Is.EqualTo(inactiveVarietyId));
            Assert.That(plantA.Notes, Is.EqualTo("updated"));
            Assert.That(plantsA.OriginalRowVersions.Single().RowVersion, Is.EqualTo(_validRowVersionBytes));
            Assert.That(historyA.Entries, Has.Count.EqualTo(1));
            Assert.That(historyA.Entries[0].ChangedFields, Is.EqualTo("Notes"));
            Assert.That(historyA.Entries[0].Reason, Is.Null);
            Assert.That(historyA.Entries[0].ClientIp, Is.EqualTo("192.0.2.10"));

            Assert.That(plantB.VarietyId, Is.EqualTo(newVarietyId));
            Assert.That(plantB.PlantingDate, Is.EqualTo(newDate));
            Assert.That(plantB.StatusEffectiveDate, Is.EqualTo(newDate));
            Assert.That(resultB.Value.VarietyId, Is.EqualTo(newVarietyId));
            Assert.That(resultB.Value.PlantingDate, Is.EqualTo(newDate));
            Assert.That(resultB.Value.StatusEffectiveDate, Is.EqualTo(newDate));
            Assert.That(historyB.Entries, Has.Count.EqualTo(1));
            Assert.That(historyB.Entries[0].ChangedFields, Is.EqualTo("VarietyId,PlantingDate,StatusEffectiveDate"));
        });
    }

    // =========================================================================
    // Change-Plant-Status (UT-CPS-022)
    // =========================================================================

    // UT-CPS-022
    [Test]
    public async Task ChangePlantStatusHandler_WhenNewStatusIsRemoved_EndsPlantAndStagesRemovedHistory()
    {
        var utcNow = new DateTimeOffset(2026, 10, 28, 17, 30, 0, TimeSpan.Zero);
        var vietnamToday = new DateOnly(2026, 10, 29);
        var plantingDate = new DateOnly(2026, 1, 10);
        var effectiveDate = new DateOnly(2026, 10, 20);
        var ownerId = Guid.NewGuid();

        var plant = Plant.Create(Guid.NewGuid(), Guid.NewGuid(), plantingDate, vietnamToday).Value;
        SetRowVersion(plant, _validRowVersionBytes);

        var plants = new FakePlantRepository();
        plants.Plants.Add(plant);
        var orchards = new FakeMemberOrchardRepository();
        orchards.OrchardsByPlantId[plant.Id] = MemberOrchard.Create("Primary Orchard", "Addr", ownerId: ownerId);
        var queries = new FakePlantQueries();
        var history = new FakeChangeHistoryRepository();

        var handler = new ChangePlantStatusCommandHandler(
            plants, orchards, queries, history, new FakeCurrentUser(ownerId), new FakeTimeProvider(utcNow));

        var result = await handler.Handle(
            new ChangePlantStatusCommand(plant.Id, PlantLifecycleStatus.Removed, effectiveDate, "Removed for replanting.", null, _validRowVersion),
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(history.Entries, Has.Count.EqualTo(1));
        var entry = history.Entries[0];
        Assert.Multiple(() =>
        {
            Assert.That(plant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Removed));
            Assert.That(plant.StatusEffectiveDate, Is.EqualTo(effectiveDate));
            Assert.That(plant.IsTerminal, Is.True);

            Assert.That(entry.EntityType, Is.EqualTo("Plant"));
            Assert.That(entry.EntityId, Is.EqualTo(plant.Id));
            Assert.That(entry.Action, Is.EqualTo("StatusChange"));
            Assert.That(entry.Reason, Is.EqualTo("Removed for replanting."));
            Assert.That(entry.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(entry.ChangedBy, Is.EqualTo(ownerId));
            Assert.That(entry.ChangedAt, Is.EqualTo(utcNow));
            Assert.That(entry.OldValues, Does.Contain("Active"));
            Assert.That(entry.NewValues, Does.Contain("Removed").And.Contain("2026-10-20"));
        });
    }

    // =========================================================================
    // Plant-Replacement (UT-RPL-019)
    // =========================================================================

    // UT-RPL-019
    [Test]
    public async Task ReplacePlantHandler_WhenOpenTasksConfirmed_ReplacesPlantAndStagesTwoHistories()
    {
        var utcNow = new DateTimeOffset(2026, 10, 28, 17, 30, 0, TimeSpan.Zero);
        var vietnamToday = new DateOnly(2026, 10, 29);
        var oldPlantingDate = new DateOnly(2026, 1, 10);
        var replaceDate = new DateOnly(2026, 10, 20);
        var ownerId = Guid.NewGuid();
        var positionId = Guid.NewGuid();
        var newVarietyId = Guid.NewGuid();

        var oldPlant = Plant.Create(positionId, Guid.NewGuid(), oldPlantingDate, vietnamToday).Value;
        SetRowVersion(oldPlant, _validRowVersionBytes);

        var plants = new FakePlantRepository();
        plants.Plants.Add(oldPlant);
        var orchards = new FakeMemberOrchardRepository();
        orchards.OrchardsByPlantPositionId[positionId] = MemberOrchard.Create("Primary Orchard", "Addr", ownerId: ownerId);
        var queries = new FakePlantQueries();
        queries.VarietyStatuses[newVarietyId] = MasterDataStatus.Active;
        queries.OpenTasksByPlantId[oldPlant.Id] =
        [
            new PlantOpenTaskResponse(Guid.NewGuid(), CareTaskType.Corrective, CareTaskTargetScope.Plant, CareTaskStatus.Scheduled, new DateOnly(2026, 11, 2))
        ];
        var history = new FakeChangeHistoryRepository();

        var handler = new ReplacePlantCommandHandler(
            plants, orchards, queries, history, new FakeCurrentUser(ownerId), new FakeTimeProvider(utcNow));

        var firstResult = await handler.Handle(
            new ReplacePlantCommand(positionId, oldPlant.Id, newVarietyId, replaceDate, "Storm replacement.", null, _validRowVersion),
            CancellationToken.None);

        Assert.That(firstResult.IsFailure, Is.True);
        var confirmedVersion = ((OpenTasksNotConfirmedError)firstResult.Error).OpenTasksVersion;

        var secondResult = await handler.Handle(
            new ReplacePlantCommand(positionId, oldPlant.Id, newVarietyId, replaceDate, "Storm replacement.", confirmedVersion, _validRowVersion),
            CancellationToken.None);

        Assert.That(secondResult.IsSuccess, Is.True);
        var newPlant = plants.Plants.Single(p => p.Id != oldPlant.Id);
        Assert.Multiple(() =>
        {
            Assert.That(oldPlant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Removed));
            Assert.That(plants.Plants, Has.Count.EqualTo(2));
            Assert.That(history.Entries, Has.Count.EqualTo(2));
            Assert.That(history.Entries.Single(h => h.EntityId == oldPlant.Id).Action, Is.EqualTo("StatusChange"));
            Assert.That(history.Entries.Single(h => h.EntityId == oldPlant.Id).NewValues, Does.Contain("Removed"));
            Assert.That(history.Entries.Single(h => h.EntityId == newPlant.Id).Action, Is.EqualTo("Create"));
            Assert.That(history.Entries.Single(h => h.EntityId == newPlant.Id).NewValues, Does.Contain(oldPlant.Id.ToString()));
        });
    }

    // =========================================================================
    // Plant-Details-And-History (UT-PDH-015, UT-PDH-016)
    // =========================================================================

    // UT-PDH-015
    [Test]
    public void PlantStatusHistory_Build_WhenEndedWithoutReason_AssertsBothTerminalAndActiveItems()
    {
        var plantingDate = new DateOnly(2026, 1, 10);
        var endDate = new DateOnly(2026, 3, 5);

        var items = PlantStatusHistory.Build(PlantLifecycleStatus.Dead, plantingDate, endDate, null);

        Assert.That(items, Has.Count.EqualTo(2));
        Assert.Multiple(() =>
        {
            Assert.That(items[0].Status, Is.EqualTo(PlantLifecycleStatus.Dead));
            Assert.That(items[0].EffectiveDate, Is.EqualTo(endDate));
            Assert.That(items[0].Reason, Is.Null);

            Assert.That(items[1].Status, Is.EqualTo(PlantLifecycleStatus.Active));
            Assert.That(items[1].EffectiveDate, Is.EqualTo(plantingDate));
            Assert.That(items[1].Reason, Is.Null);
        });
    }

    // UT-PDH-016
    [Test]
    public void PlantDetailsAndHistoryDtos_ContractShapeAndShallowWithExpressions_RetainValues()
    {
        var plantId = Guid.NewGuid();
        var positionId = Guid.NewGuid();
        var rowId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var findingId = Guid.NewGuid();
        var inspectionId = Guid.NewGuid();
        var plantingDate = new DateOnly(2026, 1, 10);
        var effectiveDate = new DateOnly(2026, 1, 10);
        var completedAt = new DateTimeOffset(2026, 2, 1, 8, 0, 0, TimeSpan.Zero);
        var verifiedAt = new DateTimeOffset(2026, 2, 1, 12, 0, 0, TimeSpan.Zero);

        var point = new GeoJsonPoint("Point", _pointCoordinates);
        var location = new PlantLocationResponse(positionId, 1, rowId, "Row 1", zoneId, "Zone 1", point);
        var statusItem = new PlantStatusHistoryItemResponse(PlantLifecycleStatus.Active, effectiveDate, null);
        var positionHistoryItem = new PlantPositionHistoryItemResponse(
            plantId, varietyId, "Cam Sanh", plantingDate, PlantLifecycleStatus.Active, effectiveDate, null, null);
        var careTaskItem = new PlantTaskHistoryItemResponse(
            Guid.NewGuid(), CareTaskType.RoutineCare, CareTaskTargetScope.Plant, CareTaskStatus.Verified,
            new DateOnly(2026, 2, 1), completedAt, verifiedAt, "Watering", null);
        var correctiveTaskItem = new PlantTaskHistoryItemResponse(
            Guid.NewGuid(), CareTaskType.Corrective, CareTaskTargetScope.Plant, CareTaskStatus.Scheduled,
            new DateOnly(2026, 2, 5), null, null, null, findingId);
        var inspectionItem = new PlantInspectionHistoryItemResponse(
            inspectionId, new DateOnly(2026, 2, 2), InspectionOutcome.AbnormalityFound, "Yellow leaves");
        var findingItem = new PlantFindingHistoryItemResponse(
            findingId, new DateOnly(2026, 2, 2), FindingStatus.OpenMonitoring, "Pest noticed", null, inspectionId);

        var linkedHistory = new PlantLinkedHistoryResponse(
            [careTaskItem], 1,
            [correctiveTaskItem], 1,
            [inspectionItem], 1,
            [findingItem], 1,
            HarvestHistoryAvailable: true);

        IReadOnlyList<PlantStatusHistoryItemResponse> statusHistory = [statusItem];
        IReadOnlyList<PlantPositionHistoryItemResponse> positionHistory = [positionHistoryItem];

        var detailDto = new PlantDetailResponse(
            plantId,
            _validRowVersionBytes,
            location,
            varietyId,
            "Cam Sanh",
            plantingDate,
            PlantLifecycleStatus.Active,
            IsEnded: false,
            effectiveDate,
            StatusReason: null,
            Notes: "Nursery",
            ReplacesPlantId: null,
            statusHistory,
            positionHistory,
            PositionHistoryCount: 1,
            linkedHistory);

        var copiedDetail = detailDto with { Notes = null, IsEnded = true };

        IReadOnlyList<PlantPositionHistoryItemResponse> emptyPlants = [];
        var positionHistoryDto = new PlantPositionHistoryResponse(location, emptyPlants, PlantCount: 0);
        var copiedPositionHistory = positionHistoryDto with { PlantCount = 1 };

        Assert.Multiple(() =>
        {
            Assert.That(detailDto.Id, Is.EqualTo(plantId));
            Assert.That(detailDto.RowVersion, Is.SameAs(_validRowVersionBytes));
            Assert.That(detailDto.Location, Is.SameAs(location));
            Assert.That(detailDto.Location.Location.Type, Is.EqualTo("Point"));
            Assert.That(detailDto.Location.Location.Coordinates, Is.SameAs(_pointCoordinates));
            Assert.That(detailDto.VarietyId, Is.EqualTo(varietyId));
            Assert.That(detailDto.Location.RowId, Is.EqualTo(rowId));
            Assert.That(detailDto.Location.RowName, Is.EqualTo("Row 1"));
            Assert.That(detailDto.Location.ZoneId, Is.EqualTo(zoneId));
            Assert.That(detailDto.Location.ZoneName, Is.EqualTo("Zone 1"));
            Assert.That(detailDto.PositionHistory[0].VarietyId, Is.EqualTo(varietyId));
            Assert.That(detailDto.PositionHistory[0].VarietyName, Is.EqualTo("Cam Sanh"));
            Assert.That(detailDto.VarietyName, Is.EqualTo("Cam Sanh"));
            Assert.That(detailDto.PlantingDate, Is.EqualTo(plantingDate));
            Assert.That(detailDto.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
            Assert.That(detailDto.IsEnded, Is.False);
            Assert.That(detailDto.StatusEffectiveDate, Is.EqualTo(effectiveDate));
            Assert.That(detailDto.StatusReason, Is.Null);
            Assert.That(detailDto.Notes, Is.EqualTo("Nursery"));
            Assert.That(detailDto.ReplacesPlantId, Is.Null);
            Assert.That(detailDto.StatusHistory, Is.SameAs(statusHistory));
            Assert.That(detailDto.PositionHistory, Is.SameAs(positionHistory));
            Assert.That(detailDto.PositionHistoryCount, Is.EqualTo(1));
            Assert.That(detailDto.LinkedHistory, Is.SameAs(linkedHistory));
            Assert.That(detailDto.LinkedHistory.HarvestHistoryAvailable, Is.True);
            Assert.That(detailDto.LinkedHistory.CareTasks[0].CareType, Is.EqualTo("Watering"));
            Assert.That(detailDto.LinkedHistory.CorrectiveTasks[0].FindingId, Is.EqualTo(findingId));
            Assert.That(detailDto.LinkedHistory.Inspections[0].Result, Is.EqualTo(InspectionOutcome.AbnormalityFound));
            Assert.That(detailDto.LinkedHistory.Findings[0].ResolvedDate, Is.Null);

            Assert.That(copiedDetail, Is.Not.SameAs(detailDto));
            Assert.That(copiedDetail.Notes, Is.Null);
            Assert.That(copiedDetail.IsEnded, Is.True);
            Assert.That(copiedDetail.Id, Is.EqualTo(plantId));
            Assert.That(copiedDetail.VarietyId, Is.EqualTo(varietyId));
            Assert.That(copiedDetail.VarietyName, Is.EqualTo("Cam Sanh"));
            Assert.That(detailDto.Notes, Is.EqualTo("Nursery"));

            Assert.That(positionHistoryDto.Location, Is.SameAs(location));
            Assert.That(positionHistoryDto.Plants, Is.Empty);
            Assert.That(positionHistoryDto.PlantCount, Is.Zero);
            Assert.That(copiedPositionHistory.PlantCount, Is.EqualTo(1));
            Assert.That(copiedPositionHistory.Location, Is.SameAs(location));
        });
    }
}
