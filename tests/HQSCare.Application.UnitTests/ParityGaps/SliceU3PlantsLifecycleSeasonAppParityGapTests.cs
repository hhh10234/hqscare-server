using System.Text.Json;
using FluentValidation.TestHelper;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.CropSeasons;
using HQSCare.Application.Features.CropSeasons.Commands.ApplySeasonalCarePlan;
using HQSCare.Application.Features.CropSeasons.Commands.CreateCropSeason;
using HQSCare.Application.Features.CropSeasons.DTOs;
using HQSCare.Application.Features.CropSeasons.Queries.GetCropSeasonDetail;
using HQSCare.Application.Features.CropSeasons.Queries.GetCropSeasonsPaged;
using HQSCare.Application.Features.OrchardMap.DTOs;
using HQSCare.Application.Features.Plants;
using HQSCare.Application.Features.Plants.Commands.ChangePlantStatus;
using HQSCare.Application.Features.Plants.Commands.ReplacePlant;
using HQSCare.Application.Features.Plants.Commands.UpdatePlantInformation;
using HQSCare.Application.Features.Plants.DTOs;
using HQSCare.Application.Features.Varieties.DTOs;
using HQSCare.Application.Features.VarietyLifecycles;
using HQSCare.Application.Features.VarietyLifecycles.Commands.CreateVarietyLifecycle;
using HQSCare.Application.Features.VarietyLifecycles.Commands.UpdateVarietyLifecycle;
using HQSCare.Application.Features.VarietyLifecycles.DTOs;
using HQSCare.Application.Features.VarietyLifecycles.Queries.GetVarietyLifecycleByVariety;
using HQSCare.Application.Features.VarietyLifecycles.Queries.GetVarietyLifecycleDetail;
using HQSCare.Application.Features.VarietyLifecycles.Queries.GetVarietyLifecyclesPaged;
using HQSCare.Application.Features.VarietyLifecycles.Queries.GetVarietyLifecycleVersions;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Application.UnitTests.Features.VarietyLifecycles;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using Microsoft.Extensions.Time.Testing;
using NetTopologySuite.Geometries;
using NUnit.Framework;
using FakeInventoryItemRepository = HQSCare.Application.UnitTests.Features.VarietyLifecycles.FakeInventoryItemRepository;

namespace HQSCare.Application.UnitTests.ParityGaps;

[TestFixture]
public sealed class SliceU3PlantsLifecycleSeasonAppParityGapTests
{
    private const string _validRowVersion = "AQIDBAUGBwg=";
    private const string _staleRowVersion = "CAcGBQQDAgE=";
    private static readonly byte[] _validRowVersionBytes = [1, 2, 3, 4, 5, 6, 7, 8];
    private static readonly byte[] _v2RowVersionBytes = [2, 3, 4, 5, 6, 7, 8, 9];
    private static readonly byte[] _staleRowVersionBytes = [9, 9, 9, 9, 9, 9, 9, 9];
    private static readonly byte[] _threeRowVersionBytes = [1, 2, 3];
    private static readonly double[] _pointCoordinates = [106.15, 10.15];
    private static readonly DateTimeOffset _vlcUtcNow = new(2026, 11, 7, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset _csnVietnamApplyUtcNow = new(2026, 11, 15, 17, 30, 0, TimeSpan.Zero);
    private static readonly DateOnly _csnVietnamApplyDate = new(2026, 11, 16);
    private static readonly GeometryFactory _geometryFactory = new(new PrecisionModel(), 4326);
    private static readonly Coordinate[] _zoneCoordinates =
    [
        new(105.71, 10.01),
        new(105.73, 10.01),
        new(105.73, 10.03),
        new(105.71, 10.03),
        new(105.71, 10.01)
    ];

    private static readonly string?[] _nullEmptyWhitespaceValues = [null, string.Empty, "   "];
    private static readonly int[] _nonPositiveStageOrders = [0, -1];
    private static readonly decimal[] _invalidQuantityValues =
        [0m, -1.5m, 100_000_000_000_000m, decimal.MaxValue, decimal.MinValue];
    private static readonly decimal[] _validQuantityValues = [0.0001m, 99_999_999_999_999.9999m];
    private static readonly string[] _invalidRowVersionFormatInputs = ["not-base64!", Convert.ToBase64String(_threeRowVersionBytes)];
    private static readonly string[] _applyExpectedWarningsEmpty = [];
    private static readonly string[] _applyExpectedWarningsNoActions = ["Initial seasonal stage contains no care actions."];

    private static void SetId<T>(T entity, Guid id) where T : BaseEntity =>
        typeof(BaseEntity<Guid>).GetProperty(nameof(BaseEntity.Id))!.SetValue(entity, id);

    private static void SetRowVersion<T>(T entity, byte[] bytes) =>
        typeof(T).GetProperty("RowVersion")!.SetValue(entity, bytes);

    private static VarietyDto ActiveVariety(Guid varietyId, string name = "Mango Variety") =>
        new(varietyId, Guid.NewGuid(), "Fruit", name, "Description", MasterDataStatus.Active, _validRowVersionBytes);

    private static Zone CreateZoneForOrchard(MemberOrchard orchard, string name)
    {
        var zone = Zone.Create(orchard.Id, name, _geometryFactory.CreatePolygon(_zoneCoordinates));
        typeof(Zone).GetProperty(nameof(Zone.MemberOrchard))!.SetValue(zone, orchard);
        return zone;
    }

    private static List<CreateLifecycleStageInput> BuildTwoStageMangoStages(Guid? inventoryItemId = null) =>
    [
        new CreateLifecycleStageInput
        {
            StageOrder = 30,
            StageName = "Productive tree",
            TechnicalGuidance = "Monitor fruit set",
            SeasonalStages =
            [
                new CreateSeasonalStageInput
                {
                    StageOrder = 20,
                    StageName = "Harvest",
                    CareActions = []
                },
                new CreateSeasonalStageInput
                {
                    StageOrder = 10,
                    StageName = "Vegetative",
                    CareActions =
                    [
                        new CreateCareActionInput
                        {
                            CareType = "Watering",
                            Recurrence = "Recurring",
                            CycleIntervalDays = 7,
                            Milestone = null,
                            Instructions = "Water deeply",
                            DefaultInputProductId = inventoryItemId ?? Guid.NewGuid(),
                            DefaultQuantity = 2.5000m
                        },
                        new CreateCareActionInput
                        {
                            CareType = "Pruning",
                            Recurrence = "OneTime",
                            CycleIntervalDays = null,
                            Milestone = "Day 14",
                            Instructions = "Trim lower shoots",
                            DefaultInputProductId = null,
                            DefaultQuantity = null
                        }
                    ]
                }
            ]
        },
        new CreateLifecycleStageInput
        {
            StageOrder = 10,
            StageName = "Young tree",
            TechnicalGuidance = "Establish roots",
            SeasonalStages = []
        }
    ];

    private static CreateVarietyLifecycleCommand BuildTwoStageCreateCommand(
        Guid? varietyId = null,
        DateOnly? effectiveDate = null,
        List<CreateLifecycleStageInput>? stages = null) =>
        new(
            varietyId ?? Guid.NewGuid(),
            effectiveDate ?? new DateOnly(2026, 1, 1),
            stages ?? BuildTwoStageMangoStages(),
            ProtocolCode: "VG-MANGO-001",
            ProtocolName: "Mango VietGAP Protocol",
            ApproverTechnicalTitle: "Chief Agronomist",
            ApproverCredentialRef: "VG-CERT-001");

    private static UpdateVarietyLifecycleCommand BuildTwoStageUpdateCommand(
        Guid? id = null,
        DateOnly? effectiveDate = null,
        string? rowVersion = _validRowVersion,
        string? reason = null,
        List<CreateLifecycleStageInput>? stages = null) =>
        new(
            id ?? Guid.NewGuid(),
            effectiveDate ?? new DateOnly(2026, 6, 1),
            rowVersion,
            reason,
            stages ?? BuildTwoStageMangoStages(),
            ProtocolName: "Mango VietGAP Protocol v2",
            ApproverTechnicalTitle: "Chief Agronomist",
            ApproverCredentialRef: "VG-CERT-002",
            ChangeSummary: "Annual revision summary");

    private static List<CreateLifecycleStageInput> MutateCareActionZero(Func<CreateCareActionInput, CreateCareActionInput> mutate)
    {
        var stages = BuildTwoStageMangoStages();
        var stage0 = stages[0];
        var seasonal1 = stage0.SeasonalStages![1];
        var action0 = seasonal1.CareActions![0];
        var action1 = seasonal1.CareActions[1];

        stages[0] = stage0 with
        {
            SeasonalStages =
            [
                stage0.SeasonalStages[0],
                seasonal1 with { CareActions = [mutate(action0), action1] }
            ]
        };

        return stages;
    }

    private static CreateCropSeasonCommand BuildValidCreateCropSeasonCommand(
        Guid orchardId,
        Guid zoneId,
        Guid varietyId,
        Guid lifecycleStageId,
        Guid baselineId,
        Guid initialSeasonalStageId,
        DateOnly? endDate = null,
        string seasonName = "Spring Mango Season 2026") =>
        new(
            orchardId,
            zoneId,
            varietyId,
            lifecycleStageId,
            baselineId,
            initialSeasonalStageId,
            seasonName,
            new DateOnly(2026, 11, 15),
            endDate);

    private static (
        VarietyLifecycle Baseline,
        LifecycleStage LifecycleStage,
        SeasonalStage SeasonalStage1,
        SeasonalStage SeasonalStage2,
        CareAction RecurringAction,
        CareAction OneTimeAction) BuildCropSeasonBaseline(
        Guid orchardId,
        Guid varietyId,
        int version = 1,
        bool includeInitialActions = true)
    {
        var baseline = VarietyLifecycle.Create(orchardId, varietyId, new DateOnly(2026, 1, 1), version).Value;
        var lifecycleStage = baseline.AddLifecycleStage(10, "Productive tree").Value;
        var seasonalStage1 = lifecycleStage.AddSeasonalStage(10, "Flowering").Value;
        CareAction recAction = null!;
        CareAction oneTimeAction = null!;
        if (includeInitialActions)
        {
            recAction = seasonalStage1.AddCareAction("Watering", CareActionRecurrence.Recurring, 7, null).Value;
            oneTimeAction = seasonalStage1.AddCareAction("Fertilizing", CareActionRecurrence.OneTime, null, "Before bloom").Value;
        }

        var seasonalStage2 = lifecycleStage.AddSeasonalStage(20, "Fruit development").Value;
        seasonalStage2.AddCareAction("Weeding", CareActionRecurrence.Recurring, 14, null);

        return (baseline, lifecycleStage, seasonalStage1, seasonalStage2, recAction, oneTimeAction);
    }

    private static CropSeason CreateSeededCropSeason(
        Zone zone,
        VarietyLifecycle baseline,
        LifecycleStage lifecycleStage,
        SeasonalStage initialSeasonalStage,
        DateOnly? startDate = null,
        DateOnly? endDate = null)
    {
        var season = CropSeason.Create(
            zone.Id,
            baseline.VarietyId,
            lifecycleStage.Id,
            baseline.Id,
            initialSeasonalStage.Id,
            "Spring Mango Season 2026",
            startDate ?? new DateOnly(2026, 11, 15),
            endDate,
            baseline,
            zone).Value;

        SetRowVersion(season, _validRowVersionBytes);
        return season;
    }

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
            new PlantOpenTaskDto(Guid.NewGuid(), CareTaskType.Corrective, CareTaskTargetScope.Plant, CareTaskStatus.Scheduled, new DateOnly(2026, 11, 2))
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

        var point = new GeoJsonPointDto("Point", _pointCoordinates);
        var location = new PlantLocationDto(positionId, 1, rowId, "Row 1", zoneId, "Zone 1", point);
        var statusItem = new PlantStatusHistoryItemDto(PlantLifecycleStatus.Active, effectiveDate, null);
        var positionHistoryItem = new PlantPositionHistoryItemDto(
            plantId, varietyId, "Cam Sanh", plantingDate, PlantLifecycleStatus.Active, effectiveDate, null, null);
        var careTaskItem = new PlantTaskHistoryItemDto(
            Guid.NewGuid(), CareTaskType.RoutineCare, CareTaskTargetScope.Plant, CareTaskStatus.Verified,
            new DateOnly(2026, 2, 1), completedAt, verifiedAt, "Watering", null);
        var correctiveTaskItem = new PlantTaskHistoryItemDto(
            Guid.NewGuid(), CareTaskType.Corrective, CareTaskTargetScope.Plant, CareTaskStatus.Scheduled,
            new DateOnly(2026, 2, 5), null, null, null, findingId);
        var inspectionItem = new PlantInspectionHistoryItemDto(
            inspectionId, new DateOnly(2026, 2, 2), InspectionOutcome.AbnormalityFound, "Yellow leaves");
        var findingItem = new PlantFindingHistoryItemDto(
            findingId, new DateOnly(2026, 2, 2), FindingStatus.OpenMonitoring, "Pest noticed", null, inspectionId);

        var linkedHistory = new PlantLinkedHistoryDto(
            [careTaskItem], 1,
            [correctiveTaskItem], 1,
            [inspectionItem], 1,
            [findingItem], 1,
            HarvestHistoryAvailable: true);

        IReadOnlyList<PlantStatusHistoryItemDto> statusHistory = [statusItem];
        IReadOnlyList<PlantPositionHistoryItemDto> positionHistory = [positionHistoryItem];

        var detailDto = new PlantDetailDto(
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

        IReadOnlyList<PlantPositionHistoryItemDto> emptyPlants = [];
        var positionHistoryDto = new PlantPositionHistoryDto(location, emptyPlants, PlantCount: 0);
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

    // =========================================================================
    // Variety-Lifecycle-Management (UT-VLC-001..009, UT-VLC-011..025)
    // =========================================================================

    // UT-VLC-001
    [Test]
    public async Task CreateVarietyLifecycleHandler_OutOfOrderTwoStageTree_SortsStagesPreservesValuesAndAudits()
    {
        var repId = Guid.NewGuid();
        var orchardA = MemberOrchard.Create("Orchard A", "123 Farm Rd", ownerId: Guid.NewGuid());
        var varietyId = Guid.NewGuid();
        var inputProduct = InputProduct.Create("Organic Fertilizer", "Fertilizer", "Bag 25kg");

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchardA);
        var lifecycleRepo = new FakeVarietyLifecycleRepository();
        var varietyQueries = new FakeVarietyQueries();
        varietyQueries.Varieties[varietyId] = ActiveVariety(varietyId);
        var inputProductRepo = new FakeInputProductRepository();
        inputProductRepo.Products.Add(inputProduct);
        var historyRepo = new FakeChangeHistoryRepository();

        var handler = new CreateVarietyLifecycleCommandHandler(
            orchardRepo,
            lifecycleRepo,
            new FakeProtocolAdoptionRepository(),
            varietyQueries,
            inputProductRepo,
            new FakeLifecycleUserRepository(),
            new FakeLifecycleNotificationRepository(),
            historyRepo,
            new FakeCurrentUser(repId, roles: [Roles.CooperativeRepresentative]),
            new FakeClientIpProvider("192.0.2.20"),
            new FakeTimeProvider(_vlcUtcNow));

        var command = BuildTwoStageCreateCommand(varietyId, new DateOnly(2026, 1, 1), BuildTwoStageMangoStages(inputProduct.Id));
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(lifecycleRepo.Lifecycles, Has.Count.EqualTo(1));
        Assert.That(historyRepo.Entries, Has.Count.EqualTo(1));

        var saved = lifecycleRepo.Lifecycles[0];
        var stages = saved.Stages.ToList();
        var stage10 = stages[0];
        var stage30 = stages[1];
        var seasonal = stage30.SeasonalStages.ToList();
        var actions = seasonal[0].CareActions.ToList();
        var history = historyRepo.Entries[0];
        using var newDoc = JsonDocument.Parse(history.NewValues!);

        Assert.Multiple(() =>
        {
            Assert.That(result.Value.Id, Is.EqualTo(saved.Id).And.Not.EqualTo(Guid.Empty));
            Assert.That(result.Value.VarietyId, Is.EqualTo(varietyId));
            Assert.That(result.Value.Version, Is.EqualTo(1));
            Assert.That(result.Value.IsCurrent, Is.True);
            Assert.That(result.Value.EffectiveDate, Is.EqualTo(new DateOnly(2026, 1, 1)));

            Assert.That(stages, Has.Count.EqualTo(2));
            Assert.That(stage10.StageOrder, Is.EqualTo(10));
            Assert.That(stage10.StageName, Is.EqualTo("Young tree"));
            Assert.That(stage10.TechnicalGuidance, Is.EqualTo("Establish roots"));
            Assert.That(stage10.SeasonalStages, Is.Empty);

            Assert.That(stage30.StageOrder, Is.EqualTo(30));
            Assert.That(stage30.StageName, Is.EqualTo("Productive tree"));
            Assert.That(stage30.TechnicalGuidance, Is.EqualTo("Monitor fruit set"));
            Assert.That(seasonal, Has.Count.EqualTo(2));
            Assert.That(seasonal[0].StageOrder, Is.EqualTo(10));
            Assert.That(seasonal[0].StageName, Is.EqualTo("Vegetative"));
            Assert.That(seasonal[1].StageOrder, Is.EqualTo(20));
            Assert.That(seasonal[1].StageName, Is.EqualTo("Harvest"));
            Assert.That(seasonal[1].CareActions, Is.Empty);

            Assert.That(actions, Has.Count.EqualTo(2));
            Assert.That(actions[0].CareType, Is.EqualTo("Watering"));
            Assert.That(actions[0].Recurrence, Is.EqualTo(CareActionRecurrence.Recurring));
            Assert.That(actions[0].CycleIntervalDays, Is.EqualTo(7));
            Assert.That(actions[0].DefaultInputProductId, Is.EqualTo(inputProduct.Id));
            Assert.That(actions[0].DefaultQuantity, Is.EqualTo(2.5000m));

            Assert.That(actions[1].CareType, Is.EqualTo("Pruning"));
            Assert.That(actions[1].Recurrence, Is.EqualTo(CareActionRecurrence.OneTime));
            Assert.That(actions[1].Milestone, Is.EqualTo("Day 14"));
            Assert.That(actions[1].DefaultInputProductId, Is.Null);
            Assert.That(actions[1].DefaultQuantity, Is.Null);

            Assert.That(history.EntityType, Is.EqualTo("VarietyLifecycle"));
            Assert.That(history.EntityId, Is.EqualTo(saved.Id));
            Assert.That(history.Action, Is.EqualTo("Create"));
            Assert.That(history.ChangedBy, Is.EqualTo(repId));
            Assert.That(history.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(history.ChangedAt, Is.EqualTo(_vlcUtcNow));
            Assert.That(newDoc.RootElement.GetProperty("version").GetInt32(), Is.EqualTo(1));
            Assert.That(newDoc.RootElement.GetProperty("effectiveDate").GetString(), Is.EqualTo("2026-01-01"));
        });
    }

    // UT-VLC-002
    [Test]
    public async Task CreateVarietyLifecycleHandler_WhenActiveExists_ReturnsConflictWithoutMutatingOrAdding()
    {
        var ownerA = Guid.NewGuid();
        var orchardA = MemberOrchard.Create("Orchard A", "Addr", ownerId: ownerA);
        var varietyId = Guid.NewGuid();
        var existing = VarietyLifecycle.Create(orchardA.Id, varietyId, new DateOnly(2026, 1, 1)).Value;
        var existingStage = existing.AddLifecycleStage(10, "Existing Stage").Value;
        existingStage.AddSeasonalStage(10, "Existing Seasonal");

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchardA);
        var lifecycleRepo = new FakeVarietyLifecycleRepository();
        lifecycleRepo.Lifecycles.Add(existing);
        var varietyQueries = new FakeVarietyQueries();
        varietyQueries.Varieties[varietyId] = ActiveVariety(varietyId);
        var inventoryRepo = new FakeInventoryItemRepository();
        var historyRepo = new FakeChangeHistoryRepository();

        var handler = new CreateVarietyLifecycleCommandHandler(
            orchardRepo, lifecycleRepo, new FakeProtocolAdoptionRepository(), varietyQueries,
            new FakeInputProductRepository(), new FakeLifecycleUserRepository(), new FakeLifecycleNotificationRepository(), historyRepo,
            new FakeCurrentUser(ownerA, roles: [Roles.CooperativeRepresentative]), new FakeClientIpProvider("127.0.0.1"), new FakeTimeProvider(_vlcUtcNow));

        var command = BuildTwoStageCreateCommand(
            varietyId,
            new DateOnly(2026, 2, 1),
            [
                new CreateLifecycleStageInput
                {
                    StageOrder = 10,
                    StageName = "New Stage",
                    SeasonalStages = [new CreateSeasonalStageInput { StageOrder = 10, StageName = "S1", CareActions = [] }]
                }
            ]);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Code, Is.EqualTo(VarietyLifecycleErrors.ActiveLifecycleAlreadyExistsCode));
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.Conflict));
            Assert.That(lifecycleRepo.Lifecycles, Has.Count.EqualTo(1));
            Assert.That(existing.IsCurrent, Is.True);
            Assert.That(existing.Stages, Has.Count.EqualTo(1));
            Assert.That(existingStage.SeasonalStages, Has.Count.EqualTo(1));
            Assert.That(historyRepo.Entries, Is.Empty);
        });
    }

    // UT-VLC-003
    [Test]
    public async Task CreateVarietyLifecycleHandler_MissingVarietyOrMissingOrForeignInventory_ReturnsNotFoundWithoutWrites()
    {
        var ownerA = Guid.NewGuid();
        var orchardA = MemberOrchard.Create("Orchard A", "Addr", ownerId: ownerA);
        var orchardBId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var missingItemId = Guid.NewGuid();
        var foreignItemId = Guid.NewGuid();

        // (1) Missing shared variety
        var orchardRepo1 = new FakeMemberOrchardRepository();
        orchardRepo1.Orchards.Add(orchardA);
        var lifecycleRepo1 = new FakeVarietyLifecycleRepository();
        var historyRepo1 = new FakeChangeHistoryRepository();
        var handler1 = new CreateVarietyLifecycleCommandHandler(
            orchardRepo1, lifecycleRepo1, new FakeProtocolAdoptionRepository(), new FakeVarietyQueries(),
            new FakeInputProductRepository(), new FakeLifecycleUserRepository(), new FakeLifecycleNotificationRepository(), historyRepo1,
            new FakeCurrentUser(ownerA, roles: [Roles.CooperativeRepresentative]), new FakeClientIpProvider("127.0.0.1"), new FakeTimeProvider(_vlcUtcNow));
        var result1 = await handler1.Handle(BuildTwoStageCreateCommand(varietyId), CancellationToken.None);

        // (2) Missing input product
        var orchardRepo2 = new FakeMemberOrchardRepository();
        orchardRepo2.Orchards.Add(orchardA);
        var lifecycleRepo2 = new FakeVarietyLifecycleRepository();
        var varietyQueries2 = new FakeVarietyQueries();
        varietyQueries2.Varieties[varietyId] = ActiveVariety(varietyId);
        var historyRepo2 = new FakeChangeHistoryRepository();
        var handler2 = new CreateVarietyLifecycleCommandHandler(
            orchardRepo2, lifecycleRepo2, new FakeProtocolAdoptionRepository(), varietyQueries2,
            new FakeInputProductRepository(), new FakeLifecycleUserRepository(), new FakeLifecycleNotificationRepository(), historyRepo2,
            new FakeCurrentUser(ownerA, roles: [Roles.CooperativeRepresentative]), new FakeClientIpProvider("127.0.0.1"), new FakeTimeProvider(_vlcUtcNow));
        var result2 = await handler2.Handle(
            BuildTwoStageCreateCommand(varietyId, stages: BuildTwoStageMangoStages(missingItemId)), CancellationToken.None);

        // (3) Prohibited input product
        var orchardRepo3 = new FakeMemberOrchardRepository();
        orchardRepo3.Orchards.Add(orchardA);
        var lifecycleRepo3 = new FakeVarietyLifecycleRepository();
        var varietyQueries3 = new FakeVarietyQueries();
        varietyQueries3.Varieties[varietyId] = ActiveVariety(varietyId);
        var inputRepo3 = new FakeInputProductRepository();
        var bannedProduct = InputProduct.Create(
            "Prohibited Pesticide", "Pesticide", "Bottle 1L", vietGapPermittedStatus: VietGapPermittedStatus.Prohibited);
        SetId(bannedProduct, foreignItemId);
        inputRepo3.Products.Add(bannedProduct);
        var historyRepo3 = new FakeChangeHistoryRepository();
        var handler3 = new CreateVarietyLifecycleCommandHandler(
            orchardRepo3, lifecycleRepo3, new FakeProtocolAdoptionRepository(), varietyQueries3,
            inputRepo3, new FakeLifecycleUserRepository(), new FakeLifecycleNotificationRepository(), historyRepo3,
            new FakeCurrentUser(ownerA, roles: [Roles.CooperativeRepresentative]), new FakeClientIpProvider("127.0.0.1"), new FakeTimeProvider(_vlcUtcNow));
        var result3 = await handler3.Handle(
            BuildTwoStageCreateCommand(varietyId, stages: BuildTwoStageMangoStages(foreignItemId)), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result1.IsFailure, Is.True);
            Assert.That(result1.Error.Type, Is.EqualTo(ErrorType.NotFound));
            Assert.That(result1.Error.Code, Is.EqualTo(VarietyErrors.NotFoundCode));
            Assert.That(lifecycleRepo1.Lifecycles, Is.Empty);
            Assert.That(historyRepo1.Entries, Is.Empty);

            Assert.That(result2.IsFailure, Is.True);
            Assert.That(result2.Error.Type, Is.EqualTo(ErrorType.NotFound));
            Assert.That(result2.Error.Code, Is.EqualTo(InputProductErrors.NotFoundCode));
            Assert.That(lifecycleRepo2.Lifecycles, Is.Empty);
            Assert.That(historyRepo2.Entries, Is.Empty);

            Assert.That(result3.IsFailure, Is.True);
            Assert.That(result3.Error.Code, Is.EqualTo(VarietyLifecycleErrors.ProhibitedInputProductCode));
            Assert.That(lifecycleRepo3.Lifecycles, Is.Empty);
            Assert.That(historyRepo3.Entries, Is.Empty);
        });
    }

    // UT-VLC-004
    [Test]
    public async Task UpdateVarietyLifecycleHandler_ValidUpdate_ReplacesTreeGeneratesNewChildIdsPopulatesMetadataAndAudits()
    {
        var repId = Guid.NewGuid();
        var orchardA = MemberOrchard.Create("Orchard A", "Addr", ownerId: Guid.NewGuid());
        var varietyId = Guid.NewGuid();
        var product = InputProduct.Create("Organic Fertilizer", "Fertilizer", "Bag 25kg");

        var v1 = VarietyLifecycle.CreatePublished(
            varietyId,
            "VG-MANGO-004",
            "Mango Protocol",
            new DateOnly(2026, 1, 1),
            new DateOnly(2026, 1, 1),
            repId,
            "Coop Rep",
            "Chief Agronomist",
            "VG-CERT-004",
            _vlcUtcNow,
            version: 1).Value;
        var v1Stage = v1.AddLifecycleStage(10, "Old stage").Value;
        var v1Seasonal = v1Stage.AddSeasonalStage(10, "Old seasonal").Value;
        var v1Action = v1Seasonal.AddCareAction("Old watering", CareActionRecurrence.Recurring, 7, null).Value;
        SetRowVersion(v1, _validRowVersionBytes);

        var oldStageId = v1Stage.Id;
        var oldSeasonalId = v1Seasonal.Id;
        var oldActionId = v1Action.Id;

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchardA);
        var lifecycleRepo = new FakeVarietyLifecycleRepository();
        lifecycleRepo.Lifecycles.Add(v1);
        var varietyQueries = new FakeVarietyQueries();
        varietyQueries.Varieties[varietyId] = ActiveVariety(varietyId);
        var inputProductRepo = new FakeInputProductRepository();
        inputProductRepo.Products.Add(product);
        var historyRepo = new FakeChangeHistoryRepository();

        var handler = new UpdateVarietyLifecycleCommandHandler(
            orchardRepo, lifecycleRepo, new FakeProtocolAdoptionRepository(), varietyQueries,
            inputProductRepo, new FakeLifecycleUserRepository(), new FakeLifecycleNotificationRepository(), historyRepo,
            new FakeCurrentUser(repId, roles: [Roles.CooperativeRepresentative]), new FakeClientIpProvider("192.0.2.30"), new FakeTimeProvider(_vlcUtcNow));

        List<CreateLifecycleStageInput> replacementStages =
        [
            new CreateLifecycleStageInput
            {
                StageOrder = 30,
                StageName = "Improved productive tree",
                TechnicalGuidance = "Updated guidance",
                SeasonalStages =
                [
                    new CreateSeasonalStageInput
                    {
                        StageOrder = 10,
                        StageName = "Improved vegetative",
                        CareActions =
                        [
                            new CreateCareActionInput
                            {
                                CareType = "Fertilizing",
                                Recurrence = "Recurring",
                                CycleIntervalDays = 14,
                                DefaultInputProductId = product.Id,
                                DefaultQuantity = 3.7500m
                            }
                        ]
                    }
                ]
            }
        ];

        var command = new UpdateVarietyLifecycleCommand(
            v1.Id,
            new DateOnly(2026, 6, 1),
            _validRowVersion,
            "  Improve productive care  ",
            replacementStages,
            ProtocolName: "Mango Protocol v2",
            ApproverTechnicalTitle: "Chief Agronomist",
            ApproverCredentialRef: "VG-CERT-004B",
            ChangeSummary: "Updated stage care");

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(lifecycleRepo.Lifecycles, Has.Count.EqualTo(2));
        Assert.That(historyRepo.Entries, Has.Count.EqualTo(1));

        var v2 = lifecycleRepo.Lifecycles.Single(l => l.Id != v1.Id);
        var history = historyRepo.Entries[0];
        using var oldDoc = JsonDocument.Parse(history.OldValues!);
        using var newDoc = JsonDocument.Parse(history.NewValues!);

        Assert.Multiple(() =>
        {
            Assert.That(result.Value.Id, Is.EqualTo(v2.Id).And.Not.EqualTo(v1.Id));
            Assert.That(result.Value.Version, Is.EqualTo(2));
            Assert.That(result.Value.IsCurrent, Is.True);
            Assert.That(result.Value.EffectiveDate, Is.EqualTo(new DateOnly(2026, 6, 1)));

            var newStage = result.Value.Stages[0];
            var newSeasonal = newStage.SeasonalStages[0];
            var newAction = newSeasonal.CareActions[0];
            Assert.That(newStage.Id, Is.Not.EqualTo(oldStageId).And.Not.EqualTo(Guid.Empty));
            Assert.That(newStage.StageOrder, Is.EqualTo(30));
            Assert.That(newStage.StageName, Is.EqualTo("Improved productive tree"));
            Assert.That(newSeasonal.Id, Is.Not.EqualTo(oldSeasonalId).And.Not.EqualTo(Guid.Empty));
            Assert.That(newSeasonal.StageName, Is.EqualTo("Improved vegetative"));
            Assert.That(newAction.Id, Is.Not.EqualTo(oldActionId).And.Not.EqualTo(Guid.Empty));
            Assert.That(newAction.CareType, Is.EqualTo("Fertilizing"));
            Assert.That(newAction.DefaultInputProductId, Is.EqualTo(product.Id));
            Assert.That(newAction.DefaultInputProductName, Is.EqualTo("Organic Fertilizer"));
            Assert.That(newAction.DefaultQuantity, Is.EqualTo(3.7500m));

            Assert.That(v1.IsCurrent, Is.False);
            Assert.That(v1Stage.Id, Is.EqualTo(oldStageId));
            Assert.That(v1Seasonal.Id, Is.EqualTo(oldSeasonalId));
            Assert.That(v1Action.Id, Is.EqualTo(oldActionId));
            Assert.That(v1Stage.StageName, Is.EqualTo("Old stage"));
            Assert.That(lifecycleRepo.OriginalRowVersions[v1.Id], Is.EqualTo(_validRowVersionBytes));

            Assert.That(history.EntityType, Is.EqualTo("VarietyLifecycle"));
            Assert.That(history.EntityId, Is.EqualTo(v2.Id));
            Assert.That(history.Action, Is.EqualTo("Update"));
            Assert.That(history.Reason, Is.EqualTo("Improve productive care"));
            Assert.That(history.ChangedBy, Is.EqualTo(repId));
            Assert.That(history.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(history.ChangedAt, Is.EqualTo(_vlcUtcNow));
            Assert.That(oldDoc.RootElement.GetProperty("version").GetInt32(), Is.EqualTo(1));
            Assert.That(oldDoc.RootElement.GetProperty("effectiveDate").GetString(), Is.EqualTo("2026-01-01"));
            Assert.That(newDoc.RootElement.GetProperty("version").GetInt32(), Is.EqualTo(2));
            Assert.That(newDoc.RootElement.GetProperty("effectiveDate").GetString(), Is.EqualTo("2026-06-01"));
        });
    }

    // UT-VLC-005
    [Test]
    public async Task UpdateVarietyLifecycleHandler_MissingOrSupersededLifecycle_FailsWithoutWrites()
    {
        var repId = Guid.NewGuid();
        var orchardA = MemberOrchard.Create("Orchard A", "Addr", ownerId: Guid.NewGuid());
        var varietyId = Guid.NewGuid();

        var ownLifecycle = VarietyLifecycle.Create(orchardA.Id, varietyId, new DateOnly(2026, 1, 1)).Value;
        SetRowVersion(ownLifecycle, _validRowVersionBytes);
        var supersededLifecycle = VarietyLifecycle.Create(Guid.NewGuid(), varietyId, new DateOnly(2026, 1, 1)).Value;
        supersededLifecycle.Supersede();
        SetRowVersion(supersededLifecycle, _validRowVersionBytes);

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchardA);
        var lifecycleRepo = new FakeVarietyLifecycleRepository();
        lifecycleRepo.Lifecycles.Add(ownLifecycle);
        lifecycleRepo.Lifecycles.Add(supersededLifecycle);
        var varietyQueries = new FakeVarietyQueries();
        varietyQueries.Varieties[varietyId] = ActiveVariety(varietyId);
        var historyRepo = new FakeChangeHistoryRepository();

        var handler = new UpdateVarietyLifecycleCommandHandler(
            orchardRepo, lifecycleRepo, new FakeProtocolAdoptionRepository(), varietyQueries,
            new FakeInputProductRepository(), new FakeLifecycleUserRepository(), new FakeLifecycleNotificationRepository(), historyRepo,
            new FakeCurrentUser(repId, roles: [Roles.CooperativeRepresentative]), new FakeClientIpProvider("127.0.0.1"), new FakeTimeProvider(_vlcUtcNow));

        var missingId = Guid.NewGuid();
        var missingResult = await handler.Handle(
            BuildTwoStageUpdateCommand(missingId, rowVersion: _staleRowVersion), CancellationToken.None);
        var historicalResult = await handler.Handle(
            BuildTwoStageUpdateCommand(supersededLifecycle.Id, rowVersion: _staleRowVersion), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(missingResult.IsFailure, Is.True);
            Assert.That(missingResult.Error.Type, Is.EqualTo(ErrorType.NotFound));
            Assert.That(missingResult.Error.Code, Is.EqualTo(VarietyLifecycleErrors.NotFoundCode));

            Assert.That(historicalResult.IsFailure, Is.True);
            Assert.That(historicalResult.Error.Type, Is.EqualTo(ErrorType.Conflict));
            Assert.That(historicalResult.Error.Code, Is.EqualTo(VarietyLifecycleErrors.CannotUpdateHistoricalVersionCode));

            Assert.That(lifecycleRepo.Lifecycles, Has.Count.EqualTo(2));
            Assert.That(ownLifecycle.IsCurrent, Is.True);
            Assert.That(lifecycleRepo.OriginalRowVersions, Is.Empty);
            Assert.That(historyRepo.Entries, Is.Empty);
        });
    }

    // UT-VLC-006
    [Test]
    public async Task UpdateVarietyLifecycleHandler_TargetIsHistoricalWhileV2IsCurrent_ReturnsConflictWithoutWrites()
    {
        var repId = Guid.NewGuid();
        var orchardA = MemberOrchard.Create("Orchard A", "Addr", ownerId: Guid.NewGuid());
        var varietyId = Guid.NewGuid();

        var v1 = VarietyLifecycle.CreatePublished(
            varietyId, "VG-006", "Protocol", new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 1),
            repId, "Coop Rep", "Agronomist", "CERT-1", _vlcUtcNow).Value;
        SetRowVersion(v1, _validRowVersionBytes);
        var v2 = v1.CreateNextPublishedVersion(
            "Protocol v2", new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 1),
            repId, "Coop Rep", "Agronomist", "CERT-2", _vlcUtcNow, "Update").Value;
        SetRowVersion(v2, _v2RowVersionBytes);

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchardA);
        var lifecycleRepo = new FakeVarietyLifecycleRepository();
        lifecycleRepo.Lifecycles.Add(v1);
        lifecycleRepo.Lifecycles.Add(v2);
        var varietyQueries = new FakeVarietyQueries();
        varietyQueries.Varieties[varietyId] = ActiveVariety(varietyId);
        var historyRepo = new FakeChangeHistoryRepository();

        var handler = new UpdateVarietyLifecycleCommandHandler(
            orchardRepo, lifecycleRepo, new FakeProtocolAdoptionRepository(), varietyQueries,
            new FakeInputProductRepository(), new FakeLifecycleUserRepository(), new FakeLifecycleNotificationRepository(), historyRepo,
            new FakeCurrentUser(repId, roles: [Roles.CooperativeRepresentative]), new FakeClientIpProvider("127.0.0.1"), new FakeTimeProvider(_vlcUtcNow));

        var result = await handler.Handle(
            BuildTwoStageUpdateCommand(v1.Id, rowVersion: _validRowVersion), CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.Conflict));
            Assert.That(result.Error.Code, Is.EqualTo(VarietyLifecycleErrors.CannotUpdateHistoricalVersionCode));
            Assert.That(lifecycleRepo.Lifecycles, Has.Count.EqualTo(2));
            Assert.That(v1.IsCurrent, Is.False);
            Assert.That(v2.IsCurrent, Is.True);
            Assert.That(lifecycleRepo.OriginalRowVersions, Is.Empty);
            Assert.That(historyRepo.Entries, Is.Empty);
        });
    }

    // UT-VLC-007
    [Test]
    public async Task UpdateVarietyLifecycleHandler_RowVersionMismatch_ReturnsConcurrencyConflictWithoutWrites()
    {
        var ownerA = Guid.NewGuid();
        var orchardA = MemberOrchard.Create("Orchard A", "Addr", ownerId: ownerA);
        var varietyId = Guid.NewGuid();
        var v1 = VarietyLifecycle.Create(orchardA.Id, varietyId, new DateOnly(2026, 1, 1)).Value;
        SetRowVersion(v1, _validRowVersionBytes);

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchardA);
        var lifecycleRepo = new FakeVarietyLifecycleRepository();
        lifecycleRepo.Lifecycles.Add(v1);
        var varietyQueries = new FakeVarietyQueries();
        varietyQueries.Varieties[varietyId] = ActiveVariety(varietyId);
        var historyRepo = new FakeChangeHistoryRepository();

        var handler = new UpdateVarietyLifecycleCommandHandler(
            orchardRepo, lifecycleRepo, new FakeProtocolAdoptionRepository(), varietyQueries,
            new FakeInputProductRepository(), new FakeLifecycleUserRepository(), new FakeLifecycleNotificationRepository(), historyRepo,
            new FakeCurrentUser(ownerA, roles: [Roles.CooperativeRepresentative]), new FakeClientIpProvider("127.0.0.1"), new FakeTimeProvider(_vlcUtcNow));

        var result = await handler.Handle(
            BuildTwoStageUpdateCommand(v1.Id, rowVersion: Convert.ToBase64String(_staleRowVersionBytes)),
            CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.Conflict));
            Assert.That(result.Error.Code, Is.EqualTo(CommonErrors.ConcurrencyConflict.Code));
            Assert.That(v1.IsCurrent, Is.True);
            Assert.That(lifecycleRepo.Lifecycles, Has.Count.EqualTo(1));
            Assert.That(lifecycleRepo.OriginalRowVersions, Is.Empty);
            Assert.That(historyRepo.Entries, Is.Empty);
        });
    }

    // UT-VLC-008
    [Test]
    public async Task UpdateVarietyLifecycleHandler_EffectiveDateBoundaries_RejectsEarlierAndAcceptsEqual()
    {
        var repId = Guid.NewGuid();
        var orchardA = MemberOrchard.Create("Orchard A", "Addr", ownerId: Guid.NewGuid());
        var varietyId = Guid.NewGuid();
        var inputProduct = InputProduct.Create("Organic Fertilizer", "Fertilizer", "Bag 25kg");
        var currentDate = new DateOnly(2026, 1, 1);

        // (a) Earlier date 2025-12-31
        var v1Early = VarietyLifecycle.Create(orchardA.Id, varietyId, currentDate).Value;
        SetRowVersion(v1Early, _validRowVersionBytes);
        var orchardRepoA = new FakeMemberOrchardRepository();
        orchardRepoA.Orchards.Add(orchardA);
        var lifecycleRepoA = new FakeVarietyLifecycleRepository();
        lifecycleRepoA.Lifecycles.Add(v1Early);
        var varietyQueriesA = new FakeVarietyQueries();
        varietyQueriesA.Varieties[varietyId] = ActiveVariety(varietyId);
        var inputRepoA = new FakeInputProductRepository();
        inputRepoA.Products.Add(inputProduct);
        var historyRepoA = new FakeChangeHistoryRepository();

        var handlerA = new UpdateVarietyLifecycleCommandHandler(
            orchardRepoA, lifecycleRepoA, new FakeProtocolAdoptionRepository(), varietyQueriesA,
            inputRepoA, new FakeLifecycleUserRepository(), new FakeLifecycleNotificationRepository(), historyRepoA,
            new FakeCurrentUser(repId, roles: [Roles.CooperativeRepresentative]), new FakeClientIpProvider("127.0.0.1"), new FakeTimeProvider(_vlcUtcNow));

        var earlierResult = await handlerA.Handle(
            BuildTwoStageUpdateCommand(v1Early.Id, new DateOnly(2025, 12, 31), stages: BuildTwoStageMangoStages(inputProduct.Id)),
            CancellationToken.None);

        // (b) Equal date 2026-01-01
        var v1Equal = VarietyLifecycle.Create(orchardA.Id, varietyId, currentDate).Value;
        SetRowVersion(v1Equal, _validRowVersionBytes);
        var orchardRepoB = new FakeMemberOrchardRepository();
        orchardRepoB.Orchards.Add(orchardA);
        var lifecycleRepoB = new FakeVarietyLifecycleRepository();
        lifecycleRepoB.Lifecycles.Add(v1Equal);
        var varietyQueriesB = new FakeVarietyQueries();
        varietyQueriesB.Varieties[varietyId] = ActiveVariety(varietyId);
        var inputRepoB = new FakeInputProductRepository();
        inputRepoB.Products.Add(inputProduct);
        var historyRepoB = new FakeChangeHistoryRepository();

        var handlerB = new UpdateVarietyLifecycleCommandHandler(
            orchardRepoB, lifecycleRepoB, new FakeProtocolAdoptionRepository(), varietyQueriesB,
            inputRepoB, new FakeLifecycleUserRepository(), new FakeLifecycleNotificationRepository(), historyRepoB,
            new FakeCurrentUser(repId, roles: [Roles.CooperativeRepresentative]), new FakeClientIpProvider("127.0.0.1"), new FakeTimeProvider(_vlcUtcNow));

        var equalResult = await handlerB.Handle(
            BuildTwoStageUpdateCommand(v1Equal.Id, currentDate, stages: BuildTwoStageMangoStages(inputProduct.Id)),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(earlierResult.IsFailure, Is.True);
            Assert.That(earlierResult.Error.Type, Is.EqualTo(ErrorType.Validation));
            Assert.That(earlierResult.Error.Code, Is.EqualTo(VarietyLifecycleErrors.EffectiveDatePrecedesCurrentCode));
            Assert.That(v1Early.IsCurrent, Is.True);
            Assert.That(lifecycleRepoA.Lifecycles, Has.Count.EqualTo(1));
            Assert.That(historyRepoA.Entries, Is.Empty);

            Assert.That(equalResult.IsSuccess, Is.True);
            Assert.That(equalResult.Value.Id, Is.Not.EqualTo(v1Equal.Id));
            Assert.That(equalResult.Value.Version, Is.EqualTo(2));
            Assert.That(equalResult.Value.IsCurrent, Is.True);
            Assert.That(equalResult.Value.EffectiveDate, Is.EqualTo(currentDate));
            Assert.That(v1Equal.IsCurrent, Is.False);
            Assert.That(lifecycleRepoB.Lifecycles, Has.Count.EqualTo(2));
            Assert.That(historyRepoB.Entries, Has.Count.EqualTo(1));
        });
    }

    // UT-VLC-009
    [Test]
    public void UpdateVarietyLifecycleValidator_RowVersionWhitespaceAndValidFormat_ValidateCorrectly()
    {
        var validator = new UpdateVarietyLifecycleCommandValidator();

        foreach (var missing in _nullEmptyWhitespaceValues)
        {
            var res = validator.TestValidate(BuildTwoStageUpdateCommand(rowVersion: missing));
            res.ShouldHaveValidationErrorFor(x => x.RowVersion)
                .WithErrorCode(VarietyLifecycleValidationCodes.RowVersionRequired);
            Assert.That(res.Errors.Select(e => e.ErrorCode), Does.Not.Contain(VarietyLifecycleValidationCodes.RowVersionInvalid));
        }

        foreach (var malformed in _invalidRowVersionFormatInputs)
        {
            var res = validator.TestValidate(BuildTwoStageUpdateCommand(rowVersion: malformed));
            res.ShouldHaveValidationErrorFor(x => x.RowVersion)
                .WithErrorCode(VarietyLifecycleValidationCodes.RowVersionInvalid);
        }

        var validRes = validator.TestValidate(BuildTwoStageUpdateCommand(rowVersion: _validRowVersion));
        validRes.ShouldNotHaveAnyValidationErrors();
    }

    // UT-VLC-011
    [Test]
    public void VarietyLifecycleValidators_TwoStageNullAndDuplicateChecks_ReportIndexedPaths()
    {
        var createValidator = new CreateVarietyLifecycleCommandValidator();
        var updateValidator = new UpdateVarietyLifecycleCommandValidator();

        var dupRootStages = BuildTwoStageMangoStages();
        dupRootStages[1] = dupRootStages[1] with { StageOrder = 30 };

        var dupSeasonalStages = BuildTwoStageMangoStages();
        dupSeasonalStages[0] = dupSeasonalStages[0] with
        {
            SeasonalStages =
            [
                dupSeasonalStages[0].SeasonalStages![0] with { StageOrder = 10 },
                dupSeasonalStages[0].SeasonalStages![1] with { StageOrder = 10 }
            ]
        };

        var nullSeasonalElementStages = BuildTwoStageMangoStages();
        nullSeasonalElementStages[0] = nullSeasonalElementStages[0] with { SeasonalStages = [null!] };

        var nullCareActionsStages = BuildTwoStageMangoStages();
        nullCareActionsStages[0] = nullCareActionsStages[0] with
        {
            SeasonalStages =
            [
                nullCareActionsStages[0].SeasonalStages![0],
                nullCareActionsStages[0].SeasonalStages![1] with { CareActions = null }
            ]
        };

        var nullCareActionElementStages = BuildTwoStageMangoStages();
        nullCareActionElementStages[0] = nullCareActionElementStages[0] with
        {
            SeasonalStages =
            [
                nullCareActionElementStages[0].SeasonalStages![0],
                nullCareActionElementStages[0].SeasonalStages![1] with { CareActions = [null!] }
            ]
        };

        var r1 = createValidator.TestValidate(BuildTwoStageCreateCommand(stages: dupRootStages));
        var r1u = updateValidator.TestValidate(BuildTwoStageUpdateCommand(stages: dupRootStages));
        var r2 = createValidator.TestValidate(BuildTwoStageCreateCommand(stages: dupSeasonalStages));
        var r3 = createValidator.TestValidate(BuildTwoStageCreateCommand(stages: [null!]));
        var r4 = createValidator.TestValidate(BuildTwoStageCreateCommand(stages: nullSeasonalElementStages));
        var r5 = createValidator.TestValidate(BuildTwoStageCreateCommand(stages: nullCareActionsStages));
        var r6 = createValidator.TestValidate(BuildTwoStageCreateCommand(stages: nullCareActionElementStages));

        Assert.Multiple(() =>
        {
            r1.ShouldHaveValidationErrorFor(x => x.Stages).WithErrorCode(VarietyLifecycleValidationCodes.StageOrderDuplicate);
            r1u.ShouldHaveValidationErrorFor(x => x.Stages).WithErrorCode(VarietyLifecycleValidationCodes.StageOrderDuplicate);
            r2.ShouldHaveValidationErrorFor("Stages[0].SeasonalStages").WithErrorCode(VarietyLifecycleValidationCodes.SeasonalStageOrderDuplicate);
            r3.ShouldHaveValidationErrorFor(x => x.Stages).WithErrorCode(VarietyLifecycleValidationCodes.StagesElementRequired);
            r4.ShouldHaveValidationErrorFor("Stages[0].SeasonalStages").WithErrorCode(VarietyLifecycleValidationCodes.SeasonalStagesElementRequired);
            r5.ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].CareActions").WithErrorCode(VarietyLifecycleValidationCodes.CareActionsNotNull);
            r6.ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].CareActions").WithErrorCode(VarietyLifecycleValidationCodes.CareActionsElementRequired);
        });
    }

    // UT-VLC-012
    [Test]
    public void CreateVarietyLifecycleValidator_TwoLevelOrderAndNameBoundaries_ValidateLimitsAndGappedOrders()
    {
        var validator = new CreateVarietyLifecycleCommandValidator();

        foreach (var order in _nonPositiveStageOrders)
        {
            var badRoot = BuildTwoStageMangoStages();
            badRoot[0] = badRoot[0] with { StageOrder = order };
            validator.TestValidate(BuildTwoStageCreateCommand(stages: badRoot))
                .ShouldHaveValidationErrorFor("Stages[0].StageOrder")
                .WithErrorCode(VarietyLifecycleValidationCodes.StageOrderInvalid);

            var badSeasonal = BuildTwoStageMangoStages();
            badSeasonal[0] = badSeasonal[0] with
            {
                SeasonalStages = [badSeasonal[0].SeasonalStages![0], badSeasonal[0].SeasonalStages![1] with { StageOrder = order }]
            };
            validator.TestValidate(BuildTwoStageCreateCommand(stages: badSeasonal))
                .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].StageOrder")
                .WithErrorCode(VarietyLifecycleValidationCodes.SeasonalStageOrderInvalid);
        }

        var blankRootName = BuildTwoStageMangoStages();
        blankRootName[0] = blankRootName[0] with { StageName = "   " };
        validator.TestValidate(BuildTwoStageCreateCommand(stages: blankRootName))
            .ShouldHaveValidationErrorFor("Stages[0].StageName")
            .WithErrorCode(VarietyLifecycleValidationCodes.StageNameRequired);

        var blankSeasonalName = BuildTwoStageMangoStages();
        blankSeasonalName[0] = blankSeasonalName[0] with
        {
            SeasonalStages = [blankSeasonalName[0].SeasonalStages![0], blankSeasonalName[0].SeasonalStages![1] with { StageName = "   " }]
        };
        validator.TestValidate(BuildTwoStageCreateCommand(stages: blankSeasonalName))
            .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].StageName")
            .WithErrorCode(VarietyLifecycleValidationCodes.SeasonalStageNameRequired);

        var longRootName = BuildTwoStageMangoStages();
        longRootName[0] = longRootName[0] with { StageName = new string('A', 101) };
        validator.TestValidate(BuildTwoStageCreateCommand(stages: longRootName))
            .ShouldHaveValidationErrorFor("Stages[0].StageName")
            .WithErrorCode(VarietyLifecycleValidationCodes.StageNameTooLong);

        var longSeasonalName = BuildTwoStageMangoStages();
        longSeasonalName[0] = longSeasonalName[0] with
        {
            SeasonalStages = [longSeasonalName[0].SeasonalStages![0], longSeasonalName[0].SeasonalStages![1] with { StageName = new string('A', 101) }]
        };
        validator.TestValidate(BuildTwoStageCreateCommand(stages: longSeasonalName))
            .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].StageName")
            .WithErrorCode(VarietyLifecycleValidationCodes.SeasonalStageNameTooLong);

        var validBoundaryStages = BuildTwoStageMangoStages();
        validBoundaryStages[0] = validBoundaryStages[0] with
        {
            StageName = new string('A', 100),
            SeasonalStages =
            [
                validBoundaryStages[0].SeasonalStages![0],
                validBoundaryStages[0].SeasonalStages![1] with { StageName = new string('A', 100) }
            ]
        };
        validator.TestValidate(BuildTwoStageCreateCommand(stages: validBoundaryStages))
            .ShouldNotHaveAnyValidationErrors();
    }

    // UT-VLC-013
    [Test]
    public void CreateVarietyLifecycleValidator_MixedEmptyCollections_PassesWhileGlobalEmptyAndNullFail()
    {
        var validator = new CreateVarietyLifecycleCommandValidator();

        var allEmptyStages = BuildTwoStageMangoStages();
        allEmptyStages[0] = allEmptyStages[0] with { SeasonalStages = [] };
        allEmptyStages[1] = allEmptyStages[1] with { SeasonalStages = [] };
        validator.TestValidate(BuildTwoStageCreateCommand(stages: allEmptyStages))
            .ShouldHaveValidationErrorFor(x => x.Stages)
            .WithErrorCode(VarietyLifecycleValidationCodes.SeasonalStagesRequired);

        var nullSeasonalStages = BuildTwoStageMangoStages();
        nullSeasonalStages[0] = nullSeasonalStages[0] with { SeasonalStages = null };
        validator.TestValidate(BuildTwoStageCreateCommand(stages: nullSeasonalStages))
            .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages")
            .WithErrorCode(VarietyLifecycleValidationCodes.SeasonalStagesNotNull);

        // Mixed-empty: Young tree has SeasonalStages = [] and Harvest has CareActions = [] while Vegetative has actions
        validator.TestValidate(BuildTwoStageCreateCommand(stages: BuildTwoStageMangoStages()))
            .ShouldNotHaveAnyValidationErrors();
    }

    // UT-VLC-014
    [Test]
    public void CreateVarietyLifecycleValidator_RecurrenceRules_ValidatesNullNegativeAndPositiveControls()
    {
        var validator = new CreateVarietyLifecycleCommandValidator();

        var nullIntervalStages = MutateCareActionZero(a => a with { CycleIntervalDays = null, Milestone = null });
        validator.TestValidate(BuildTwoStageCreateCommand(stages: nullIntervalStages))
            .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].CareActions[0]")
            .WithErrorCode(VarietyLifecycleValidationCodes.RecurringRuleInvalid);

        var negativeIntervalStages = MutateCareActionZero(a => a with { CycleIntervalDays = -1, Milestone = null });
        validator.TestValidate(BuildTwoStageCreateCommand(stages: negativeIntervalStages))
            .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].CareActions[0]")
            .WithErrorCode(VarietyLifecycleValidationCodes.RecurringRuleInvalid);

        var validRecurringOneDay = MutateCareActionZero(a => a with { CycleIntervalDays = 1, Milestone = null });
        validator.TestValidate(BuildTwoStageCreateCommand(stages: validRecurringOneDay))
            .ShouldNotHaveAnyValidationErrors();

        var validOneTime150 = MutateCareActionZero(a => a with
        {
            Recurrence = "OneTime",
            CycleIntervalDays = null,
            Milestone = new string('M', 150)
        });
        validator.TestValidate(BuildTwoStageCreateCommand(stages: validOneTime150))
            .ShouldNotHaveAnyValidationErrors();
    }

    // UT-VLC-015
    [Test]
    public void CreateVarietyLifecycleValidator_DefaultQuantityZeroAndValidPositiveBounds_ValidateWithoutRounding()
    {
        var validator = new CreateVarietyLifecycleCommandValidator();

        var zeroStages = MutateCareActionZero(a => a with { DefaultQuantity = 0m });
        validator.TestValidate(BuildTwoStageCreateCommand(stages: zeroStages))
            .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].CareActions[0].DefaultQuantity")
            .WithErrorCode(VarietyLifecycleValidationCodes.DefaultQuantityInvalid);

        foreach (var validQty in _validQuantityValues)
        {
            var validStages = MutateCareActionZero(a => a with { DefaultQuantity = validQty });
            validator.TestValidate(BuildTwoStageCreateCommand(stages: validStages))
                .ShouldNotHaveAnyValidationErrors();
        }
    }

    // UT-VLC-016
    [Test]
    public async Task VarietyLifecycleQueriesAndUpdateReason_ForwardActorFiltersAndNormalizeReason()
    {
        var ownerId = Guid.NewGuid();
        var lifecycleId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var queries = new RecordingVarietyLifecycleQueries();

        var detailDto = new VarietyLifecycleDetailDto(() => _validRowVersion)
        {
            Id = lifecycleId,
            VarietyId = varietyId,
            VarietyName = "Mango",
            FruitTypeName = "Fruit",
            Version = 2,
            EffectiveDate = new DateOnly(2026, 6, 1),
            IsCurrent = true,
            Stages = []
        };
        queries.DetailByIdResult = detailDto;
        queries.CurrentByVarietyResult = detailDto;
        IReadOnlyList<VarietyLifecycleVersionDto> versionsList =
        [
            new VarietyLifecycleVersionDto { Id = lifecycleId, Version = 2, EffectiveDate = new DateOnly(2026, 6, 1), IsCurrent = true, CreatedAt = _vlcUtcNow },
            new VarietyLifecycleVersionDto { Id = Guid.NewGuid(), Version = 1, EffectiveDate = new DateOnly(2026, 1, 1), IsCurrent = false, CreatedAt = _vlcUtcNow.AddMonths(-5) }
        ];
        queries.VersionsResult = versionsList;
        var summaryPage = new PaginatedList<VarietyLifecycleSummaryDto>(
            [
                new VarietyLifecycleSummaryDto
                {
                    Id = lifecycleId,
                    VarietyId = varietyId,
                    VarietyName = "Mango",
                    FruitTypeName = "Fruit",
                    CurrentVersion = 2,
                    EffectiveDate = new DateOnly(2026, 6, 1),
                    StageCount = 2,
                    RowVersion = _validRowVersion
                }
            ],
            1, 1, 20);
        queries.PagedSummaryResult = summaryPage;

        var user = new FakeCurrentUser(ownerId);
        var detailFound = await new GetVarietyLifecycleDetailQueryHandler(queries, user).Handle(
            new GetVarietyLifecycleDetailQuery(lifecycleId), CancellationToken.None);
        var byVarietyFound = await new GetVarietyLifecycleByVarietyQueryHandler(queries, user).Handle(
            new GetVarietyLifecycleByVarietyQuery(varietyId), CancellationToken.None);
        var versionsFound = await new GetVarietyLifecycleVersionsQueryHandler(queries, user).Handle(
            new GetVarietyLifecycleVersionsQuery(lifecycleId), CancellationToken.None);
        var pagedFound = await new GetVarietyLifecyclesPagedQueryHandler(queries, user).Handle(
            new GetVarietyLifecyclesPagedQuery(varietyId, PageNumber: 1, PageSize: 20), CancellationToken.None);

        queries.DetailByIdResult = null;
        queries.CurrentByVarietyResult = null;
        queries.VersionsResult = null;
        var detailNull = await new GetVarietyLifecycleDetailQueryHandler(queries, user).Handle(
            new GetVarietyLifecycleDetailQuery(lifecycleId), CancellationToken.None);
        var byVarietyNull = await new GetVarietyLifecycleByVarietyQueryHandler(queries, user).Handle(
            new GetVarietyLifecycleByVarietyQuery(varietyId), CancellationToken.None);
        var versionsNull = await new GetVarietyLifecycleVersionsQueryHandler(queries, user).Handle(
            new GetVarietyLifecycleVersionsQuery(lifecycleId), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(detailFound.IsSuccess, Is.True);
            Assert.That(detailFound.Value, Is.SameAs(detailDto));
            Assert.That(queries.LastDetailOwnerId, Is.EqualTo(ownerId));
            Assert.That(queries.LastDetailId, Is.EqualTo(lifecycleId));

            Assert.That(byVarietyFound.IsSuccess, Is.True);
            Assert.That(byVarietyFound.Value, Is.SameAs(detailDto));
            Assert.That(queries.LastByVarietyOwnerId, Is.EqualTo(ownerId));
            Assert.That(queries.LastByVarietyId, Is.EqualTo(varietyId));

            Assert.That(versionsFound.IsSuccess, Is.True);
            Assert.That(versionsFound.Value, Is.SameAs(versionsList));
            Assert.That(queries.LastVersionsOwnerId, Is.EqualTo(ownerId));
            Assert.That(queries.LastVersionsId, Is.EqualTo(lifecycleId));

            Assert.That(pagedFound.IsSuccess, Is.True);
            Assert.That(pagedFound.Value, Is.SameAs(summaryPage));
            Assert.That(queries.LastPagedOwnerId, Is.EqualTo(ownerId));
            Assert.That(queries.LastPagedVarietyId, Is.EqualTo(varietyId));
            Assert.That(queries.LastPagedPageNumber, Is.EqualTo(1));
            Assert.That(queries.LastPagedPageSize, Is.EqualTo(20));

            Assert.That(detailNull.IsFailure, Is.True);
            Assert.That(detailNull.Error.Type, Is.EqualTo(ErrorType.NotFound));
            Assert.That(detailNull.Error.Code, Is.EqualTo(VarietyLifecycleErrors.NotFoundCode));

            Assert.That(byVarietyNull.IsFailure, Is.True);
            Assert.That(byVarietyNull.Error.Type, Is.EqualTo(ErrorType.NotFound));
            Assert.That(byVarietyNull.Error.Code, Is.EqualTo(VarietyLifecycleErrors.NotFoundCode));

            Assert.That(versionsNull.IsFailure, Is.True);
            Assert.That(versionsNull.Error.Type, Is.EqualTo(ErrorType.NotFound));
            Assert.That(versionsNull.Error.Code, Is.EqualTo(VarietyLifecycleErrors.NotFoundCode));
        });

        // Query validators
        new GetVarietyLifecycleDetailQueryValidator()
            .TestValidate(new GetVarietyLifecycleDetailQuery(Guid.Empty))
            .ShouldHaveValidationErrorFor(x => x.Id)
            .WithErrorCode(VarietyLifecycleValidationCodes.IdRequired);
        new GetVarietyLifecycleVersionsQueryValidator()
            .TestValidate(new GetVarietyLifecycleVersionsQuery(Guid.Empty))
            .ShouldHaveValidationErrorFor(x => x.Id)
            .WithErrorCode(VarietyLifecycleValidationCodes.IdRequired);
        new GetVarietyLifecycleByVarietyQueryValidator()
            .TestValidate(new GetVarietyLifecycleByVarietyQuery(Guid.Empty))
            .ShouldHaveValidationErrorFor(x => x.VarietyId)
            .WithErrorCode(VarietyLifecycleValidationCodes.VarietyIdRequired);

        var pagedValidator = new GetVarietyLifecyclesPagedQueryValidator();
        pagedValidator.TestValidate(new GetVarietyLifecyclesPagedQuery(null, PageNumber: 0, PageSize: 20))
            .ShouldHaveValidationErrorFor(x => x.PageNumber)
            .WithErrorCode(CommonValidationCodes.PageNumberOutOfRange);
        pagedValidator.TestValidate(new GetVarietyLifecyclesPagedQuery(null, PageNumber: 1, PageSize: 0))
            .ShouldHaveValidationErrorFor(x => x.PageSize)
            .WithErrorCode(CommonValidationCodes.PageSizeOutOfRange);
        pagedValidator.TestValidate(new GetVarietyLifecyclesPagedQuery(null, PageNumber: 1, PageSize: 101))
            .ShouldHaveValidationErrorFor(x => x.PageSize)
            .WithErrorCode(CommonValidationCodes.PageSizeOutOfRange);

        // Reason validation + handler normalization on Update
        var updateValidator = new UpdateVarietyLifecycleCommandValidator();
        var exact500 = new string('R', 500);
        (string? Reason, string? ChangeSummary, string? ExpectedAudit)[] reasonCases =
        [
            (null, null, null),
            ("   ", "   ", null),
            (null, "  Annual revision summary  ", "Annual revision summary"),
            ("  Improve care  ", "Annual revision summary", "Improve care"),
            (exact500, null, exact500)
        ];

        var inputProduct = InputProduct.Create("Organic Fertilizer", "Fertilizer", "Bag 25kg");
        foreach (var (inputReason, changeSummary, expectedAuditReason) in reasonCases)
        {
            var orchard = MemberOrchard.Create("Orchard R", "Addr", ownerId: ownerId);
            var v1 = VarietyLifecycle.CreatePublished(
                varietyId, "VG-MANGO", "Mango VietGAP Protocol", new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 1),
                ownerId, "Cooperative Representative", "Chief Agronomist", "VG-CERT-001", _vlcUtcNow,
                changeSummary: "Updated protocol revision").Value;
            SetRowVersion(v1, _validRowVersionBytes);
            var orchardRepo = new FakeMemberOrchardRepository();
            orchardRepo.Orchards.Add(orchard);
            var lifecycleRepo = new FakeVarietyLifecycleRepository();
            lifecycleRepo.Lifecycles.Add(v1);
            var varietyQueries = new FakeVarietyQueries();
            varietyQueries.Varieties[varietyId] = ActiveVariety(varietyId);
            var inputProductRepo = new FakeInputProductRepository();
            inputProductRepo.Products.Add(inputProduct);
            var historyRepo = new FakeChangeHistoryRepository();

            var updateHandler = new UpdateVarietyLifecycleCommandHandler(
                orchardRepo, lifecycleRepo, new FakeProtocolAdoptionRepository(), varietyQueries,
                inputProductRepo, new FakeLifecycleUserRepository(), new FakeLifecycleNotificationRepository(), historyRepo,
                new FakeCurrentUser(ownerId, roles: [Roles.CooperativeRepresentative]), new FakeClientIpProvider("127.0.0.1"), new FakeTimeProvider(_vlcUtcNow));

            var command = BuildTwoStageUpdateCommand(v1.Id, reason: inputReason, stages: BuildTwoStageMangoStages(inputProduct.Id))
                with { ChangeSummary = changeSummary };
            updateValidator.TestValidate(command).ShouldNotHaveAnyValidationErrors();
            var updateResult = await updateHandler.Handle(command, CancellationToken.None);

            Assert.That(updateResult.IsSuccess, Is.True);
            Assert.That(historyRepo.Entries.Single().Reason, Is.EqualTo(expectedAuditReason));
        }

        updateValidator.TestValidate(BuildTwoStageUpdateCommand(reason: new string('R', 501), stages: BuildTwoStageMangoStages(inputProduct.Id)))
            .ShouldHaveValidationErrorFor(x => x.Reason)
            .WithErrorCode(VarietyLifecycleValidationCodes.ReasonTooLong);
    }

    // UT-VLC-017
    [Test]
    public void UpdateVarietyLifecycleValidator_NestedNullCollectionsAndElements_ReportExactPaths()
    {
        var validator = new UpdateVarietyLifecycleCommandValidator();

        // B-02.1-U: Stages = [null]
        validator.TestValidate(BuildTwoStageUpdateCommand(stages: [null!]))
            .ShouldHaveValidationErrorFor(x => x.Stages)
            .WithErrorCode(VarietyLifecycleValidationCodes.StagesElementRequired);

        // B-02.3-U: Stages[0].SeasonalStages = null
        var sNullSeasonal = BuildTwoStageMangoStages();
        sNullSeasonal[0] = sNullSeasonal[0] with { SeasonalStages = null };
        validator.TestValidate(BuildTwoStageUpdateCommand(stages: sNullSeasonal))
            .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages")
            .WithErrorCode(VarietyLifecycleValidationCodes.SeasonalStagesNotNull);

        // B-02.4-U: Stages[0].SeasonalStages = [null]
        var sNullSeasonalElem = BuildTwoStageMangoStages();
        sNullSeasonalElem[0] = sNullSeasonalElem[0] with { SeasonalStages = [null!] };
        validator.TestValidate(BuildTwoStageUpdateCommand(stages: sNullSeasonalElem))
            .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages")
            .WithErrorCode(VarietyLifecycleValidationCodes.SeasonalStagesElementRequired);

        // B-02.6-U: Stages[0].SeasonalStages[1].CareActions = null
        var sNullActions = BuildTwoStageMangoStages();
        sNullActions[0] = sNullActions[0] with
        {
            SeasonalStages = [sNullActions[0].SeasonalStages![0], sNullActions[0].SeasonalStages![1] with { CareActions = null }]
        };
        validator.TestValidate(BuildTwoStageUpdateCommand(stages: sNullActions))
            .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].CareActions")
            .WithErrorCode(VarietyLifecycleValidationCodes.CareActionsNotNull);

        // B-02.7-U: Stages[0].SeasonalStages[1].CareActions = [null]
        var sNullActionElem = BuildTwoStageMangoStages();
        sNullActionElem[0] = sNullActionElem[0] with
        {
            SeasonalStages = [sNullActionElem[0].SeasonalStages![0], sNullActionElem[0].SeasonalStages![1] with { CareActions = [null!] }]
        };
        validator.TestValidate(BuildTwoStageUpdateCommand(stages: sNullActionElem))
            .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].CareActions")
            .WithErrorCode(VarietyLifecycleValidationCodes.CareActionsElementRequired);
    }

    // UT-VLC-018
    [Test]
    public void VarietyLifecycleValidators_StageOrderAndCrossParentParity_MatchAll11LedgerVariants()
    {
        var createValidator = new CreateVarietyLifecycleCommandValidator();
        var updateValidator = new UpdateVarietyLifecycleCommandValidator();

        // B-03.2-P & B-03.2-U: Stages[0].StageOrder = null
        var rootNullOrder = BuildTwoStageMangoStages();
        rootNullOrder[0] = rootNullOrder[0] with { StageOrder = null };
        createValidator.TestValidate(BuildTwoStageCreateCommand(stages: rootNullOrder))
            .ShouldHaveValidationErrorFor("Stages[0].StageOrder")
            .WithErrorCode(VarietyLifecycleValidationCodes.StageOrderInvalid);
        updateValidator.TestValidate(BuildTwoStageUpdateCommand(stages: rootNullOrder))
            .ShouldHaveValidationErrorFor("Stages[0].StageOrder")
            .WithErrorCode(VarietyLifecycleValidationCodes.StageOrderInvalid);

        // B-03.3-U & B-03.4-U: Update Stages[0].StageOrder = 0, -1
        foreach (var invalidOrder in _nonPositiveStageOrders)
        {
            var rootBadOrder = BuildTwoStageMangoStages();
            rootBadOrder[0] = rootBadOrder[0] with { StageOrder = invalidOrder };
            updateValidator.TestValidate(BuildTwoStageUpdateCommand(stages: rootBadOrder))
                .ShouldHaveValidationErrorFor("Stages[0].StageOrder")
                .WithErrorCode(VarietyLifecycleValidationCodes.StageOrderInvalid);
        }

        // B-03.6-P & B-03.6-U: Stages[0].SeasonalStages[1].StageOrder = null
        var seasonalNullOrder = BuildTwoStageMangoStages();
        seasonalNullOrder[0] = seasonalNullOrder[0] with
        {
            SeasonalStages = [seasonalNullOrder[0].SeasonalStages![0], seasonalNullOrder[0].SeasonalStages![1] with { StageOrder = null }]
        };
        createValidator.TestValidate(BuildTwoStageCreateCommand(stages: seasonalNullOrder))
            .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].StageOrder")
            .WithErrorCode(VarietyLifecycleValidationCodes.SeasonalStageOrderInvalid);
        updateValidator.TestValidate(BuildTwoStageUpdateCommand(stages: seasonalNullOrder))
            .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].StageOrder")
            .WithErrorCode(VarietyLifecycleValidationCodes.SeasonalStageOrderInvalid);

        // B-03.7-U & B-03.8-U: Update Stages[0].SeasonalStages[1].StageOrder = 0, -1
        foreach (var invalidOrder in _nonPositiveStageOrders)
        {
            var seasonalBadOrder = BuildTwoStageMangoStages();
            seasonalBadOrder[0] = seasonalBadOrder[0] with
            {
                SeasonalStages = [seasonalBadOrder[0].SeasonalStages![0], seasonalBadOrder[0].SeasonalStages![1] with { StageOrder = invalidOrder }]
            };
            updateValidator.TestValidate(BuildTwoStageUpdateCommand(stages: seasonalBadOrder))
                .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].StageOrder")
                .WithErrorCode(VarietyLifecycleValidationCodes.SeasonalStageOrderInvalid);
        }

        // B-03.10-U: Update duplicate seasonal orders 10, 10 inside Stages[0].SeasonalStages
        var dupSeasonal = BuildTwoStageMangoStages();
        dupSeasonal[0] = dupSeasonal[0] with
        {
            SeasonalStages =
            [
                dupSeasonal[0].SeasonalStages![0] with { StageOrder = 10 },
                dupSeasonal[0].SeasonalStages![1] with { StageOrder = 10 }
            ]
        };
        updateValidator.TestValidate(BuildTwoStageUpdateCommand(stages: dupSeasonal))
            .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages")
            .WithErrorCode(VarietyLifecycleValidationCodes.SeasonalStageOrderDuplicate);

        // B-03.11-P & B-03.11-U: Cross-parent positive controls (both parents have seasonal order 10)
        var crossParentStages = BuildTwoStageMangoStages();
        crossParentStages[1] = crossParentStages[1] with
        {
            SeasonalStages =
            [
                new CreateSeasonalStageInput { StageOrder = 10, StageName = "Seedling", CareActions = [] }
            ]
        };
        createValidator.TestValidate(BuildTwoStageCreateCommand(stages: crossParentStages)).ShouldNotHaveAnyValidationErrors();
        updateValidator.TestValidate(BuildTwoStageUpdateCommand(stages: crossParentStages)).ShouldNotHaveAnyValidationErrors();
    }

    // UT-VLC-019
    [Test]
    public void VarietyLifecycleValidators_TwoLevelStageNameParity_MatchAll14LedgerVariants()
    {
        var createValidator = new CreateVarietyLifecycleCommandValidator();
        var updateValidator = new UpdateVarietyLifecycleCommandValidator();

        // B-04.2-P/U, B-04.3-P/U, B-04.4-U (root StageName null, "", "   ")
        foreach (var blank in _nullEmptyWhitespaceValues)
        {
            var stages = BuildTwoStageMangoStages();
            stages[0] = stages[0] with { StageName = blank };

            if (blank is null || blank.Length == 0)
            {
                createValidator.TestValidate(BuildTwoStageCreateCommand(stages: stages))
                    .ShouldHaveValidationErrorFor("Stages[0].StageName")
                    .WithErrorCode(VarietyLifecycleValidationCodes.StageNameRequired);
            }

            updateValidator.TestValidate(BuildTwoStageUpdateCommand(stages: stages))
                .ShouldHaveValidationErrorFor("Stages[0].StageName")
                .WithErrorCode(VarietyLifecycleValidationCodes.StageNameRequired);
        }

        // B-04.5-U & B-04.6-U (Update root StageName 100 valid, 101 TooLong)
        var root100 = BuildTwoStageMangoStages();
        root100[0] = root100[0] with { StageName = new string('A', 100) };
        updateValidator.TestValidate(BuildTwoStageUpdateCommand(stages: root100)).ShouldNotHaveAnyValidationErrors();

        var root101 = BuildTwoStageMangoStages();
        root101[0] = root101[0] with { StageName = new string('A', 101) };
        updateValidator.TestValidate(BuildTwoStageUpdateCommand(stages: root101))
            .ShouldHaveValidationErrorFor("Stages[0].StageName")
            .WithErrorCode(VarietyLifecycleValidationCodes.StageNameTooLong);

        // B-04.8-P/U, B-04.9-P/U, B-04.10-U (seasonal StageName null, "", "   ")
        foreach (var blank in _nullEmptyWhitespaceValues)
        {
            var stages = BuildTwoStageMangoStages();
            stages[0] = stages[0] with
            {
                SeasonalStages = [stages[0].SeasonalStages![0], stages[0].SeasonalStages![1] with { StageName = blank }]
            };

            if (blank is null || blank.Length == 0)
            {
                createValidator.TestValidate(BuildTwoStageCreateCommand(stages: stages))
                    .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].StageName")
                    .WithErrorCode(VarietyLifecycleValidationCodes.SeasonalStageNameRequired);
            }

            updateValidator.TestValidate(BuildTwoStageUpdateCommand(stages: stages))
                .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].StageName")
                .WithErrorCode(VarietyLifecycleValidationCodes.SeasonalStageNameRequired);
        }

        // B-04.11-U & B-04.12-U (Update seasonal StageName 100 valid, 101 TooLong)
        var seasonal100 = BuildTwoStageMangoStages();
        seasonal100[0] = seasonal100[0] with
        {
            SeasonalStages = [seasonal100[0].SeasonalStages![0], seasonal100[0].SeasonalStages![1] with { StageName = new string('A', 100) }]
        };
        updateValidator.TestValidate(BuildTwoStageUpdateCommand(stages: seasonal100)).ShouldNotHaveAnyValidationErrors();

        var seasonal101 = BuildTwoStageMangoStages();
        seasonal101[0] = seasonal101[0] with
        {
            SeasonalStages = [seasonal101[0].SeasonalStages![0], seasonal101[0].SeasonalStages![1] with { StageName = new string('A', 101) }]
        };
        updateValidator.TestValidate(BuildTwoStageUpdateCommand(stages: seasonal101))
            .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].StageName")
            .WithErrorCode(VarietyLifecycleValidationCodes.SeasonalStageNameTooLong);
    }

    // UT-VLC-020
    [Test]
    public void UpdateVarietyLifecycleValidator_GlobalEmptySeasonalStagesAndMixedEmptyControl_MatchLedger()
    {
        var validator = new UpdateVarietyLifecycleCommandValidator();

        // B-05.1-U: All lifecycle stages have SeasonalStages = []
        var allEmpty = BuildTwoStageMangoStages();
        allEmpty[0] = allEmpty[0] with { SeasonalStages = [] };
        allEmpty[1] = allEmpty[1] with { SeasonalStages = [] };
        validator.TestValidate(BuildTwoStageUpdateCommand(stages: allEmpty))
            .ShouldHaveValidationErrorFor(x => x.Stages)
            .WithErrorCode(VarietyLifecycleValidationCodes.SeasonalStagesRequired);

        // B-05.2-U: Mixed-empty valid control
        validator.TestValidate(BuildTwoStageUpdateCommand(stages: BuildTwoStageMangoStages()))
            .ShouldNotHaveAnyValidationErrors();
    }

    // UT-VLC-021
    [Test]
    public void VarietyLifecycleValidators_CareTypeAndRecurrenceParity_MatchAll17LedgerVariants()
    {
        var createValidator = new CreateVarietyLifecycleCommandValidator();
        var updateValidator = new UpdateVarietyLifecycleCommandValidator();

        // CareType null, "", "   " (6 variants: B-06.2-P/U, B-06.3-P/U, B-06.4-P/U)
        foreach (var blank in _nullEmptyWhitespaceValues)
        {
            var stages = MutateCareActionZero(a => a with { CareType = blank });
            createValidator.TestValidate(BuildTwoStageCreateCommand(stages: stages))
                .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].CareActions[0].CareType")
                .WithErrorCode(VarietyLifecycleValidationCodes.CareTypeRequired);
            updateValidator.TestValidate(BuildTwoStageUpdateCommand(stages: stages))
                .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].CareActions[0].CareType")
                .WithErrorCode(VarietyLifecycleValidationCodes.CareTypeRequired);
        }

        // CareType 100 'C' valid (B-06.5-P/U) & 101 'C' TooLong (B-06.6-P/U)
        var careType100 = MutateCareActionZero(a => a with { CareType = new string('C', 100) });
        createValidator.TestValidate(BuildTwoStageCreateCommand(stages: careType100)).ShouldNotHaveAnyValidationErrors();
        updateValidator.TestValidate(BuildTwoStageUpdateCommand(stages: careType100)).ShouldNotHaveAnyValidationErrors();

        var careType101 = MutateCareActionZero(a => a with { CareType = new string('C', 101) });
        createValidator.TestValidate(BuildTwoStageCreateCommand(stages: careType101))
            .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].CareActions[0].CareType")
            .WithErrorCode(VarietyLifecycleValidationCodes.CareTypeTooLong);
        updateValidator.TestValidate(BuildTwoStageUpdateCommand(stages: careType101))
            .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].CareActions[0].CareType")
            .WithErrorCode(VarietyLifecycleValidationCodes.CareTypeTooLong);

        // Recurrence null, "", "   " on Create & Update (6 variants: B-06.8-P/U..B-06.10-P/U)
        foreach (var blankRecurrence in _nullEmptyWhitespaceValues)
        {
            var stages = MutateCareActionZero(a => a with { Recurrence = blankRecurrence });
            var cRes = createValidator.TestValidate(BuildTwoStageCreateCommand(stages: stages));
            var uRes = updateValidator.TestValidate(BuildTwoStageUpdateCommand(stages: stages));

            Assert.Multiple(() =>
            {
                cRes.ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].CareActions[0].Recurrence")
                    .WithErrorCode(VarietyLifecycleValidationCodes.RecurrenceInvalid);
                Assert.That(cRes.Errors.Select(e => e.ErrorCode),
                    Does.Not.Contain(VarietyLifecycleValidationCodes.RecurringRuleInvalid)
                        .And.Not.Contain(VarietyLifecycleValidationCodes.OneTimeRuleInvalid));

                uRes.ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].CareActions[0].Recurrence")
                    .WithErrorCode(VarietyLifecycleValidationCodes.RecurrenceInvalid);
                Assert.That(uRes.Errors.Select(e => e.ErrorCode),
                    Does.Not.Contain(VarietyLifecycleValidationCodes.RecurringRuleInvalid)
                        .And.Not.Contain(VarietyLifecycleValidationCodes.OneTimeRuleInvalid));
            });
        }

        // B-06.11-U: Recurrence = "InvalidType" on Update
        var invalidTypeStages = MutateCareActionZero(a => a with { Recurrence = "InvalidType" });
        var invalidTypeResult = updateValidator.TestValidate(BuildTwoStageUpdateCommand(stages: invalidTypeStages));
        invalidTypeResult.ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].CareActions[0].Recurrence")
            .WithErrorCode(VarietyLifecycleValidationCodes.RecurrenceInvalid);
        Assert.That(invalidTypeResult.Errors.Select(e => e.ErrorCode),
            Does.Not.Contain(VarietyLifecycleValidationCodes.RecurringRuleInvalid)
                .And.Not.Contain(VarietyLifecycleValidationCodes.OneTimeRuleInvalid));
    }

    // UT-VLC-022
    [Test]
    public void UpdateVarietyLifecycleValidator_RecurringRuleParity_MatchAll5LedgerVariants()
    {
        var validator = new UpdateVarietyLifecycleCommandValidator();

        (int? Days, string? Milestone)[] invalidCases =
        [
            (null, null),       // B-07.2-U
            (0, null),          // B-07.3-U
            (-1, null),         // B-07.4-U
            (7, "Planting")     // B-07.5-U
        ];

        foreach (var (days, milestone) in invalidCases)
        {
            var stages = MutateCareActionZero(a => a with { CycleIntervalDays = days, Milestone = milestone });
            validator.TestValidate(BuildTwoStageUpdateCommand(stages: stages))
                .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].CareActions[0]")
                .WithErrorCode(VarietyLifecycleValidationCodes.RecurringRuleInvalid);
        }

        // B-07.6-U: CycleIntervalDays = 1, Milestone = null
        var validStages = MutateCareActionZero(a => a with { CycleIntervalDays = 1, Milestone = null });
        validator.TestValidate(BuildTwoStageUpdateCommand(stages: validStages)).ShouldNotHaveAnyValidationErrors();
    }

    // UT-VLC-023
    [Test]
    public void VarietyLifecycleValidators_OneTimeRuleParity_MatchAll8LedgerVariants()
    {
        var createValidator = new CreateVarietyLifecycleCommandValidator();
        var updateValidator = new UpdateVarietyLifecycleCommandValidator();

        // B-08.2-P/U (null), B-08.3-P/U ("")
        string?[] createAndUpdateInvalidMilestones = [null, string.Empty];
        foreach (var milestone in createAndUpdateInvalidMilestones)
        {
            var stages = MutateCareActionZero(a => a with { Recurrence = "OneTime", CycleIntervalDays = null, Milestone = milestone });
            createValidator.TestValidate(BuildTwoStageCreateCommand(stages: stages))
                .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].CareActions[0]")
                .WithErrorCode(VarietyLifecycleValidationCodes.OneTimeRuleInvalid);
            updateValidator.TestValidate(BuildTwoStageUpdateCommand(stages: stages))
                .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].CareActions[0]")
                .WithErrorCode(VarietyLifecycleValidationCodes.OneTimeRuleInvalid);
        }

        // B-08.4-U: Update Milestone = "   "
        var wsStages = MutateCareActionZero(a => a with { Recurrence = "OneTime", CycleIntervalDays = null, Milestone = "   " });
        updateValidator.TestValidate(BuildTwoStageUpdateCommand(stages: wsStages))
            .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].CareActions[0]")
            .WithErrorCode(VarietyLifecycleValidationCodes.OneTimeRuleInvalid);

        // B-08.5-U: Update Milestone = 150 'M' valid
        var valid150Stages = MutateCareActionZero(a => a with { Recurrence = "OneTime", CycleIntervalDays = null, Milestone = new string('M', 150) });
        updateValidator.TestValidate(BuildTwoStageUpdateCommand(stages: valid150Stages)).ShouldNotHaveAnyValidationErrors();

        // B-08.6-U: Update Milestone = 151 'M'
        var invalid151Stages = MutateCareActionZero(a => a with { Recurrence = "OneTime", CycleIntervalDays = null, Milestone = new string('M', 151) });
        updateValidator.TestValidate(BuildTwoStageUpdateCommand(stages: invalid151Stages))
            .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].CareActions[0]")
            .WithErrorCode(VarietyLifecycleValidationCodes.OneTimeRuleInvalid);

        // B-08.7-U: Update Milestone = "Day 14", CycleIntervalDays = 1
        var bothSetStages = MutateCareActionZero(a => a with { Recurrence = "OneTime", CycleIntervalDays = 1, Milestone = "Day 14" });
        updateValidator.TestValidate(BuildTwoStageUpdateCommand(stages: bothSetStages))
            .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].CareActions[0]")
            .WithErrorCode(VarietyLifecycleValidationCodes.OneTimeRuleInvalid);
    }

    // UT-VLC-024
    [Test]
    public void UpdateVarietyLifecycleValidator_DefaultInputProductIdEmptyGuid_ReturnsInvalid()
    {
        var validator = new UpdateVarietyLifecycleCommandValidator();
        var stages = MutateCareActionZero(a => a with { DefaultInputProductId = Guid.Empty });

        validator.TestValidate(BuildTwoStageUpdateCommand(stages: stages))
            .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].CareActions[0].DefaultInputProductId")
            .WithErrorCode(VarietyLifecycleValidationCodes.DefaultInputProductIdInvalid);
    }

    // UT-VLC-025
    [Test]
    public void UpdateVarietyLifecycleValidator_DefaultQuantityDecimalBoundaries_MatchAll8LedgerVariants()
    {
        var validator = new UpdateVarietyLifecycleCommandValidator();

        foreach (var invalidQty in _invalidQuantityValues)
        {
            var stages = MutateCareActionZero(a => a with { DefaultQuantity = invalidQty });
            var res = validator.TestValidate(BuildTwoStageUpdateCommand(stages: stages));
            res.ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].CareActions[0].DefaultQuantity")
                .WithErrorCode(VarietyLifecycleValidationCodes.DefaultQuantityInvalid);
            Assert.That(res.Errors.Select(e => e.ErrorCode), Does.Not.Contain(VarietyLifecycleValidationCodes.DefaultQuantityScalePrecision));
        }

        // B-10.6-U: 5 decimal places
        var scaleStages = MutateCareActionZero(a => a with { DefaultQuantity = 1.12345m });
        validator.TestValidate(BuildTwoStageUpdateCommand(stages: scaleStages))
            .ShouldHaveValidationErrorFor("Stages[0].SeasonalStages[1].CareActions[0].DefaultQuantity")
            .WithErrorCode(VarietyLifecycleValidationCodes.DefaultQuantityScalePrecision);

        // B-10.7-U & B-10.8-U: valid 4-decimal boundary controls
        foreach (var validQty in _validQuantityValues)
        {
            var stages = MutateCareActionZero(a => a with { DefaultQuantity = validQty });
            validator.TestValidate(BuildTwoStageUpdateCommand(stages: stages)).ShouldNotHaveAnyValidationErrors();
        }
    }

    // =========================================================================
    // Crop-Season-Management (UT-CSN-001..004, UT-CSN-006..015)
    // =========================================================================

    // UT-CSN-001
    [Test]
    public async Task CreateCropSeasonHandler_ValidCommandWithAndWithoutEndDate_CreatesSeasonAndAudit()
    {
        var ownerA = Guid.NewGuid();
        var orchardA = MemberOrchard.Create("Orchard A", "Addr", ownerId: ownerA);
        var zone1 = CreateZoneForOrchard(orchardA, "Zone 1");
        var varietyId = Guid.NewGuid();
        var (baseline, lStage, sStage1, _, _, _) = BuildCropSeasonBaseline(orchardA.Id, varietyId);
        var utcNow = new DateTimeOffset(2026, 11, 15, 8, 30, 0, TimeSpan.Zero);

        async Task<(Result<CreateCropSeasonResponseDto> Result, FakeCropSeasonRepository Repo, FakeChangeHistoryRepository History)> RunAsync(DateOnly? endDate)
        {
            var cropSeasonRepo = new FakeCropSeasonRepository();
            var cropSeasonQueries = new RecordingCropSeasonQueries { HasActivePlantsResult = true };
            var orchardRepo = new FakeMemberOrchardRepository();
            orchardRepo.Orchards.Add(orchardA);
            var zoneRepo = new FakeZoneRepository();
            zoneRepo.Zones.Add(zone1);
            var varietyQueries = new FakeVarietyQueries();
            varietyQueries.Varieties[varietyId] = ActiveVariety(varietyId);
            var lifecycleRepo = new FakeVarietyLifecycleRepository();
            lifecycleRepo.Lifecycles.Add(baseline);
            var historyRepo = new FakeChangeHistoryRepository();

            var handler = new CreateCropSeasonCommandHandler(
                cropSeasonRepo,
                cropSeasonQueries,
                orchardRepo,
                zoneRepo,
                varietyQueries,
                lifecycleRepo,
                historyRepo,
                new FakeCurrentUser(ownerA),
                new FakeTimeProvider(utcNow),
                new FakeClientIpProvider("192.0.2.55"));

            var cmd = BuildValidCreateCropSeasonCommand(
                orchardA.Id, zone1.Id, varietyId, lStage.Id, baseline.Id, sStage1.Id,
                endDate: endDate,
                seasonName: "  Spring Mango Season 2026  ");

            var result = await handler.Handle(cmd, CancellationToken.None);
            return (result, cropSeasonRepo, historyRepo);
        }

        var expectedEndDate = new DateOnly(2027, 5, 15);
        var (resWithEnd, repoWithEnd, historyWithEnd) = await RunAsync(expectedEndDate);
        var (resNullEnd, repoNullEnd, historyNullEnd) = await RunAsync(null);

        Assert.That(resWithEnd.IsSuccess, Is.True);
        Assert.That(resNullEnd.IsSuccess, Is.True);
        Assert.That(historyWithEnd.Entries, Has.Count.EqualTo(1));
        Assert.That(historyNullEnd.Entries, Has.Count.EqualTo(1));

        var entry = historyWithEnd.Entries[0];
        using var newDoc = JsonDocument.Parse(entry.NewValues!);

        Assert.Multiple(() =>
        {
            Assert.That(resWithEnd.Value.Status, Is.EqualTo("Active"));
            Assert.That(resWithEnd.Value.SeasonName, Is.EqualTo("Spring Mango Season 2026"));
            Assert.That(resWithEnd.Value.StartDate, Is.EqualTo(new DateOnly(2026, 11, 15)));
            Assert.That(resWithEnd.Value.EndDate, Is.EqualTo(expectedEndDate));
            Assert.That(resWithEnd.Value.BaselineLifecycleId, Is.EqualTo(baseline.Id));
            Assert.That(resWithEnd.Value.InitialSeasonalStageId, Is.EqualTo(sStage1.Id));
            Assert.That(repoWithEnd.CropSeasons, Has.Count.EqualTo(1));
            Assert.That(repoWithEnd.CropSeasons[0].Id, Is.EqualTo(resWithEnd.Value.Id));

            Assert.That(resNullEnd.Value.Status, Is.EqualTo("Active"));
            Assert.That(resNullEnd.Value.SeasonName, Is.EqualTo("Spring Mango Season 2026"));
            Assert.That(resNullEnd.Value.EndDate, Is.Null);
            Assert.That(repoNullEnd.CropSeasons, Has.Count.EqualTo(1));

            Assert.That(entry.EntityType, Is.EqualTo("CropSeason"));
            Assert.That(entry.EntityId, Is.EqualTo(resWithEnd.Value.Id));
            Assert.That(entry.Action, Is.EqualTo("Create"));
            Assert.That(entry.ChangedBy, Is.EqualTo(ownerA));
            Assert.That(entry.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(entry.ChangedAt, Is.EqualTo(utcNow));
            Assert.That(entry.ClientIp, Is.EqualTo("192.0.2.55"));
            Assert.That(newDoc.RootElement.GetProperty("seasonName").GetString(), Is.EqualTo("Spring Mango Season 2026"));
            Assert.That(newDoc.RootElement.GetProperty("status").GetString(), Is.EqualTo("Active"));
        });
    }

    // UT-CSN-002
    [Test]
    public async Task CreateCropSeasonHandler_MissingForeignOrCrossOrchardReferences_FailWithoutWrites()
    {
        var ownerA = Guid.NewGuid();
        var ownerB = Guid.NewGuid();
        var orchardA = MemberOrchard.Create("Orchard A", "Addr", ownerId: ownerA);
        var otherOwnedOrchard = MemberOrchard.Create("Other Owned Orchard", "Addr", ownerId: ownerA);
        var orchardB = MemberOrchard.Create("Orchard B", "Addr", ownerId: ownerB);
        var varietyId = Guid.NewGuid();

        var zoneA = CreateZoneForOrchard(orchardA, "Zone A");
        var zoneOtherOwned = CreateZoneForOrchard(otherOwnedOrchard, "Zone A2");
        var zoneB = CreateZoneForOrchard(orchardB, "Zone B");

        var (baselineA, lStageA, sStageA, _, _, _) = BuildCropSeasonBaseline(orchardA.Id, varietyId);
        var effectiveDate = new DateOnly(2026, 1, 1);
        var draft = VarietyLifecycle.CreateDraft(varietyId, "VG-MANGO-DRAFT", "Draft Mango Protocol", effectiveDate).Value;
        var draftStage = draft.AddLifecycleStage(10, "Productive tree").Value;
        var draftSeasonal = draftStage.AddSeasonalStage(10, "Flowering").Value;
        var designatedProtocol = VarietyLifecycle.CreatePublished(
            varietyId, "VG-MANGO-DESIGNATED", "Designated Mango Protocol", effectiveDate, effectiveDate,
            Guid.NewGuid(), "Cooperative Representative", "Chief Agronomist", "VG-CERT-001", _vlcUtcNow,
            scopeType: ProtocolScopeType.DesignatedOrchards).Value;
        var designatedStage = designatedProtocol.AddLifecycleStage(10, "Productive tree").Value;
        var designatedSeasonal = designatedStage.AddSeasonalStage(10, "Flowering").Value;

        async Task<Result<CreateCropSeasonResponseDto>> ExecuteCaseAsync(
            Guid orchardId, Guid zoneId, Guid varId, Guid lStageId, Guid baselineId, Guid sStageId, bool includeVariety = true)
        {
            var cropSeasonRepo = new FakeCropSeasonRepository();
            var cropSeasonQueries = new RecordingCropSeasonQueries { HasActivePlantsResult = true };
            var orchardRepo = new FakeMemberOrchardRepository();
            orchardRepo.Orchards.AddRange([orchardA, otherOwnedOrchard, orchardB]);
            var zoneRepo = new FakeZoneRepository();
            zoneRepo.Zones.AddRange([zoneA, zoneOtherOwned, zoneB]);
            var varietyQueries = new FakeVarietyQueries();
            if (includeVariety)
            {
                varietyQueries.Varieties[varId] = ActiveVariety(varId);
            }

            var lifecycleRepo = new FakeVarietyLifecycleRepository();
            lifecycleRepo.Lifecycles.AddRange([baselineA, draft, designatedProtocol]);
            var adoptionRepo = new FakeProtocolAdoptionRepository();
            adoptionRepo.Adoptions.Add(ProtocolAdoption.Create(designatedProtocol.Id, orchardB.Id, _vlcUtcNow));
            var historyRepo = new FakeChangeHistoryRepository();

            var handler = new CreateCropSeasonCommandHandler(
                cropSeasonRepo, cropSeasonQueries, orchardRepo, zoneRepo, varietyQueries, lifecycleRepo, historyRepo,
                new FakeCurrentUser(ownerA), new FakeTimeProvider(_vlcUtcNow), new FakeClientIpProvider("127.0.0.1"), adoptionRepo);

            var result = await handler.Handle(
                BuildValidCreateCropSeasonCommand(orchardId, zoneId, varId, lStageId, baselineId, sStageId),
                CancellationToken.None);

            Assert.That(cropSeasonRepo.CropSeasons, Is.Empty);
            Assert.That(historyRepo.Entries, Is.Empty);
            return result;
        }

        var missingOrchardId = Guid.NewGuid();
        var missingVarietyId = Guid.NewGuid();
        var missingZoneId = Guid.NewGuid();
        var missingBaselineId = Guid.NewGuid();

        var r1 = await ExecuteCaseAsync(missingOrchardId, zoneA.Id, varietyId, lStageA.Id, baselineA.Id, sStageA.Id);
        var r2 = await ExecuteCaseAsync(orchardB.Id, zoneB.Id, varietyId, designatedStage.Id, designatedProtocol.Id, designatedSeasonal.Id);
        var r3 = await ExecuteCaseAsync(orchardA.Id, zoneA.Id, missingVarietyId, lStageA.Id, baselineA.Id, sStageA.Id, includeVariety: false);
        var r4 = await ExecuteCaseAsync(orchardA.Id, missingZoneId, varietyId, lStageA.Id, baselineA.Id, sStageA.Id);
        var r5 = await ExecuteCaseAsync(orchardA.Id, zoneB.Id, varietyId, lStageA.Id, baselineA.Id, sStageA.Id);
        var r6 = await ExecuteCaseAsync(orchardA.Id, zoneOtherOwned.Id, varietyId, lStageA.Id, baselineA.Id, sStageA.Id);
        var r7 = await ExecuteCaseAsync(orchardA.Id, zoneA.Id, varietyId, lStageA.Id, missingBaselineId, sStageA.Id);
        var r8 = await ExecuteCaseAsync(orchardA.Id, zoneA.Id, varietyId, designatedStage.Id, designatedProtocol.Id, designatedSeasonal.Id);
        var r9 = await ExecuteCaseAsync(orchardA.Id, zoneA.Id, varietyId, draftStage.Id, draft.Id, draftSeasonal.Id);

        Assert.Multiple(() =>
        {
            Assert.That(r1.IsFailure, Is.True);
            Assert.That(r1.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFoundCode));
            Assert.That(r2.IsFailure, Is.True);
            Assert.That(r2.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFoundCode));
            Assert.That(r3.IsFailure, Is.True);
            Assert.That(r3.Error.Code, Is.EqualTo(VarietyErrors.NotFoundCode));
            Assert.That(r4.IsFailure, Is.True);
            Assert.That(r4.Error.Code, Is.EqualTo(ZoneErrors.NotFoundCode));
            Assert.That(r5.IsFailure, Is.True);
            Assert.That(r5.Error.Code, Is.EqualTo(ZoneErrors.NotFoundCode));
            Assert.That(r6.IsFailure, Is.True);
            Assert.That(r6.Error, Is.EqualTo(CropSeasonErrors.CrossOrchardExpense));
            Assert.That(r7.IsFailure, Is.True);
            Assert.That(r7.Error.Code, Is.EqualTo(VarietyLifecycleErrors.NotFoundCode));
            Assert.That(r8.IsFailure, Is.True);
            Assert.That(r8.Error, Is.EqualTo(CropSeasonErrors.ProtocolScopeExcluded));
            Assert.That(r9.IsFailure, Is.True);
            Assert.That(r9.Error, Is.EqualTo(CropSeasonErrors.ProtocolNotPublished));
        });
    }

    // UT-CSN-003
    [Test]
    public async Task CreateCropSeasonHandler_BusinessRuleFailures_ReturnExactCodesWithoutWrites()
    {
        var ownerA = Guid.NewGuid();
        var orchardA = MemberOrchard.Create("Orchard A", "Addr", ownerId: ownerA);
        var zone1 = CreateZoneForOrchard(orchardA, "Zone 1");
        var mangoVarietyId = Guid.NewGuid();
        var pomeloVarietyId = Guid.NewGuid();
        var (mangoBaseline, mangoLStage, mangoSStage1, _, _, _) = BuildCropSeasonBaseline(orchardA.Id, mangoVarietyId);
        var (pomeloBaseline, pomeloLStage, pomeloSStage1, _, _, _) = BuildCropSeasonBaseline(orchardA.Id, pomeloVarietyId);

        async Task<Result<CreateCropSeasonResponseDto>> ExecuteCaseAsync(
            bool hasActiveSeason = false,
            bool hasActivePlants = true,
            Guid? baselineId = null,
            Guid? lifecycleStageId = null,
            Guid? initialSeasonalStageId = null,
            DateOnly? endDate = null)
        {
            var cropSeasonRepo = new FakeCropSeasonRepository { HasActiveSeasonResult = hasActiveSeason };
            var cropSeasonQueries = new RecordingCropSeasonQueries { HasActivePlantsResult = hasActivePlants };
            var orchardRepo = new FakeMemberOrchardRepository();
            orchardRepo.Orchards.Add(orchardA);
            var zoneRepo = new FakeZoneRepository();
            zoneRepo.Zones.Add(zone1);
            var varietyQueries = new FakeVarietyQueries();
            varietyQueries.Varieties[mangoVarietyId] = ActiveVariety(mangoVarietyId, "Mango");
            varietyQueries.Varieties[pomeloVarietyId] = ActiveVariety(pomeloVarietyId, "Pomelo");
            var lifecycleRepo = new FakeVarietyLifecycleRepository();
            lifecycleRepo.Lifecycles.AddRange([mangoBaseline, pomeloBaseline]);
            var historyRepo = new FakeChangeHistoryRepository();

            var handler = new CreateCropSeasonCommandHandler(
                cropSeasonRepo, cropSeasonQueries, orchardRepo, zoneRepo, varietyQueries, lifecycleRepo, historyRepo,
                new FakeCurrentUser(ownerA), new FakeTimeProvider(_vlcUtcNow), new FakeClientIpProvider("127.0.0.1"));

            var cmd = BuildValidCreateCropSeasonCommand(
                orchardA.Id,
                zone1.Id,
                mangoVarietyId,
                lifecycleStageId ?? mangoLStage.Id,
                baselineId ?? mangoBaseline.Id,
                initialSeasonalStageId ?? mangoSStage1.Id,
                endDate: endDate);

            var result = await handler.Handle(cmd, CancellationToken.None);
            Assert.That(cropSeasonRepo.CropSeasons, Is.Empty);
            Assert.That(historyRepo.Entries, Is.Empty);
            return result;
        }

        var r1 = await ExecuteCaseAsync(hasActiveSeason: true);
        var r2 = await ExecuteCaseAsync(hasActivePlants: false);
        var r3 = await ExecuteCaseAsync(baselineId: pomeloBaseline.Id, lifecycleStageId: pomeloLStage.Id, initialSeasonalStageId: pomeloSStage1.Id);
        var r4 = await ExecuteCaseAsync(lifecycleStageId: Guid.NewGuid());
        var r5 = await ExecuteCaseAsync(initialSeasonalStageId: Guid.NewGuid());
        var r6 = await ExecuteCaseAsync(endDate: new DateOnly(2026, 11, 14));

        Assert.Multiple(() =>
        {
            Assert.That(r1.IsFailure, Is.True);
            Assert.That(r1.Error, Is.EqualTo(CropSeasonErrors.ActiveSeasonAlreadyExists));
            Assert.That(r2.IsFailure, Is.True);
            Assert.That(r2.Error, Is.EqualTo(CropSeasonErrors.NoActivePlantsInZone));
            Assert.That(r3.IsFailure, Is.True);
            Assert.That(r3.Error.Code, Is.EqualTo(CropSeasonErrors.VarietyMismatch.Code));
            Assert.That(r4.IsFailure, Is.True);
            Assert.That(r4.Error.Code, Is.EqualTo(CropSeasonErrors.LifecycleStageNotFound.Code));
            Assert.That(r5.IsFailure, Is.True);
            Assert.That(r5.Error, Is.EqualTo(CropSeasonErrors.InitialSeasonalStageMismatch));
            Assert.That(r6.IsFailure, Is.True);
            Assert.That(r6.Error, Is.EqualTo(CropSeasonErrors.InvalidDates));
        });
    }

    // UT-CSN-004
    [Test]
    public void CreateCropSeasonValidator_GuidEmptyWhitespaceAndBoundaryControls_ValidateCorrectly()
    {
        var validator = new CreateCropSeasonCommandValidator();
        var validCmd = BuildValidCreateCropSeasonCommand(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            endDate: new DateOnly(2027, 5, 15));

        validator.TestValidate(validCmd with { MemberOrchardId = Guid.Empty })
            .ShouldHaveValidationErrorFor(x => x.MemberOrchardId)
            .WithErrorCode(CropSeasonValidationCodes.MemberOrchardIdRequired);
        validator.TestValidate(validCmd with { ZoneId = Guid.Empty })
            .ShouldHaveValidationErrorFor(x => x.ZoneId)
            .WithErrorCode(CropSeasonValidationCodes.ZoneIdRequired);
        validator.TestValidate(validCmd with { VarietyId = Guid.Empty })
            .ShouldHaveValidationErrorFor(x => x.VarietyId)
            .WithErrorCode(CropSeasonValidationCodes.VarietyIdRequired);
        validator.TestValidate(validCmd with { CurrentLifecycleStageId = Guid.Empty })
            .ShouldHaveValidationErrorFor(x => x.CurrentLifecycleStageId)
            .WithErrorCode(CropSeasonValidationCodes.CurrentLifecycleStageIdRequired);
        validator.TestValidate(validCmd with { BaselineLifecycleId = Guid.Empty })
            .ShouldHaveValidationErrorFor(x => x.BaselineLifecycleId)
            .WithErrorCode(CropSeasonValidationCodes.BaselineLifecycleIdRequired);
        validator.TestValidate(validCmd with { InitialSeasonalStageId = Guid.Empty })
            .ShouldHaveValidationErrorFor(x => x.InitialSeasonalStageId)
            .WithErrorCode(CropSeasonValidationCodes.InitialSeasonalStageIdRequired);

        foreach (var blankName in _nullEmptyWhitespaceValues)
        {
            var res = validator.TestValidate(validCmd with { SeasonName = blankName });
            res.ShouldHaveValidationErrorFor(x => x.SeasonName)
                .WithErrorCode(CropSeasonValidationCodes.SeasonNameRequired);
            Assert.That(res.Errors.Select(e => e.ErrorCode), Does.Not.Contain(CropSeasonValidationCodes.SeasonNameTooLong));
        }

        validator.TestValidate(validCmd with { SeasonName = new string('S', 150) }).ShouldNotHaveAnyValidationErrors();
        validator.TestValidate(validCmd with { EndDate = validCmd.StartDate }).ShouldNotHaveAnyValidationErrors();
        validator.TestValidate(validCmd with { EndDate = null }).ShouldNotHaveAnyValidationErrors();
    }

    // UT-CSN-006
    [Test]
    public async Task ApplySeasonalCarePlanHandler_ValidAndZeroActionCases_AppliesPinnedBaselineAndAudits()
    {
        var ownerA = Guid.NewGuid();
        var orchardA = MemberOrchard.Create("Orchard A", "Addr", ownerId: ownerA);
        var zone1 = CreateZoneForOrchard(orchardA, "Zone 1");
        var varietyId = Guid.NewGuid();

        // Standard 2-stage fixture pinning V1 while V2 also exists
        var (v1, lStage1, sStage1, sStage2, recAction, oneTimeAction) = BuildCropSeasonBaseline(orchardA.Id, varietyId, version: 1);
        var (v2, _, _, _, _, _) = BuildCropSeasonBaseline(orchardA.Id, varietyId, version: 2);
        var season1 = CreateSeededCropSeason(zone1, v1, lStage1, sStage1, new DateOnly(2026, 11, 15), new DateOnly(2027, 5, 15));

        var repo1 = new FakeCropSeasonRepository();
        repo1.CropSeasons.Add(season1);
        var history1 = new FakeChangeHistoryRepository();
        var handler1 = new ApplySeasonalCarePlanCommandHandler(
            repo1, history1, new FakeCurrentUser(ownerA),
            new FakeTimeProvider(_csnVietnamApplyUtcNow), new FakeClientIpProvider("192.0.2.66"));

        var oneTimeDate = new DateOnly(2026, 11, 20);
        var result1 = await handler1.Handle(
            new ApplySeasonalCarePlanCommand(
                season1.Id,
                _validRowVersion,
                new Dictionary<Guid, DateOnly> { [oneTimeAction.Id] = oneTimeDate },
                null),
            CancellationToken.None);

        // Zero care actions in initial stage fixture
        var (vZero, lZero, sZero1, _, _, _) = BuildCropSeasonBaseline(orchardA.Id, varietyId, version: 1, includeInitialActions: false);
        var seasonZero = CreateSeededCropSeason(zone1, vZero, lZero, sZero1, new DateOnly(2026, 11, 15), new DateOnly(2027, 5, 15));

        var repo2 = new FakeCropSeasonRepository();
        repo2.CropSeasons.Add(seasonZero);
        var history2 = new FakeChangeHistoryRepository();
        var handler2 = new ApplySeasonalCarePlanCommandHandler(
            repo2, history2, new FakeCurrentUser(ownerA),
            new FakeTimeProvider(_csnVietnamApplyUtcNow), new FakeClientIpProvider("192.0.2.66"));

        var result2 = await handler2.Handle(
            new ApplySeasonalCarePlanCommand(seasonZero.Id, _validRowVersion, null, null),
            CancellationToken.None);

        Assert.That(result1.IsSuccess, Is.True);
        Assert.That(result2.IsSuccess, Is.True);
        Assert.That(history1.Entries, Has.Count.EqualTo(1));

        var activeStageEntity = season1.Stages.First(s => s.SeasonalStageId == sStage1.Id);
        var nextStageEntity = season1.Stages.First(s => s.SeasonalStageId == sStage2.Id);
        var entry1 = history1.Entries[0];
        using var newDoc = JsonDocument.Parse(entry1.NewValues!);

        Assert.Multiple(() =>
        {
            Assert.That(v2.Version, Is.EqualTo(2));
            Assert.That(result1.Value.CropSeasonId, Is.EqualTo(season1.Id));
            Assert.That(result1.Value.PlanId, Is.EqualTo(season1.CarePlan!.Id));
            Assert.That(result1.Value.LifecycleVersion, Is.EqualTo(1));
            Assert.That(result1.Value.AppliedDate, Is.EqualTo(_csnVietnamApplyDate));
            Assert.That(result1.Value.Warnings, Is.EqualTo(_applyExpectedWarningsEmpty));

            Assert.That(result1.Value.ActiveStage.StageId, Is.EqualTo(activeStageEntity.Id).And.Not.EqualTo(sStage1.Id));
            Assert.That(result1.Value.ActiveStage.Status, Is.EqualTo("Active"));
            Assert.That(result1.Value.ActiveStage.ExpectedReviewDate, Is.EqualTo(new DateOnly(2027, 5, 15)));
            Assert.That(result1.Value.ActiveStage.ExpectedCares, Has.Count.EqualTo(2));
            Assert.That(result1.Value.ActiveStage.ExpectedCares.Single(e => e.CareActionId == recAction.Id).ExpectedDate,
                Is.EqualTo(new DateOnly(2026, 11, 15)));
            Assert.That(result1.Value.ActiveStage.ExpectedCares.Single(e => e.CareActionId == oneTimeAction.Id).ExpectedDate,
                Is.EqualTo(oneTimeDate));

            Assert.That(nextStageEntity.Status, Is.EqualTo(CropSeasonStageStatus.NotStarted));
            Assert.That(repo1.LastOriginalRowVersion, Is.EqualTo(_validRowVersionBytes));
            Assert.That(repo1.TrackedCarePlans, Has.Count.EqualTo(1));
            Assert.That(repo1.TrackedCarePlans[0].Season, Is.SameAs(season1));
            Assert.That(repo1.TrackedCarePlans[0].NewStages, Has.Count.EqualTo(2));

            Assert.That(entry1.EntityType, Is.EqualTo("CropSeason"));
            Assert.That(entry1.EntityId, Is.EqualTo(season1.Id));
            Assert.That(entry1.Action, Is.EqualTo("Update"));
            Assert.That(entry1.ChangedFields, Is.EqualTo("CarePlanId,ActiveCropSeasonStageId,ExpectedCaresCount"));
            Assert.That(entry1.Reason, Is.Null);
            Assert.That(entry1.ChangedBy, Is.EqualTo(ownerA));
            Assert.That(entry1.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(entry1.ChangedAt, Is.EqualTo(_csnVietnamApplyUtcNow));
            Assert.That(entry1.ClientIp, Is.EqualTo("192.0.2.66"));
            Assert.That(newDoc.RootElement.GetProperty("expectedCaresCount").GetInt32(), Is.EqualTo(2));

            Assert.That(result2.Value.Warnings, Is.EqualTo(_applyExpectedWarningsNoActions));
            Assert.That(result2.Value.ActiveStage.ExpectedCares, Is.Empty);
        });
    }

    // UT-CSN-007
    [Test]
    public async Task ApplySeasonalCarePlanHandler_GuardPrecedence_EnforcesNotFoundConflictAlreadyAppliedAndInactive()
    {
        var ownerA = Guid.NewGuid();
        var ownerB = Guid.NewGuid();
        var orchardA = MemberOrchard.Create("Orchard A", "Addr", ownerId: ownerA);
        var orchardB = MemberOrchard.Create("Orchard B", "Addr", ownerId: ownerB);
        var zoneA = CreateZoneForOrchard(orchardA, "Zone A");
        var zoneB = CreateZoneForOrchard(orchardB, "Zone B");
        var varietyId = Guid.NewGuid();

        var (baselineA, lStageA, sStageA, _, _, oneTimeA) = BuildCropSeasonBaseline(orchardA.Id, varietyId);
        var (baselineB, lStageB, sStageB, _, _, _) = BuildCropSeasonBaseline(orchardB.Id, varietyId);

        async Task<Result<ApplySeasonalCarePlanResponseDto>> ExecuteCaseAsync(
            CropSeason? season, Guid targetId, string? rowVersion)
        {
            var repo = new FakeCropSeasonRepository();
            if (season is not null)
            {
                repo.CropSeasons.Add(season);
            }

            var history = new FakeChangeHistoryRepository();
            var handler = new ApplySeasonalCarePlanCommandHandler(
                repo, history, new FakeCurrentUser(ownerA),
                new FakeTimeProvider(_csnVietnamApplyUtcNow), new FakeClientIpProvider("127.0.0.1"));

            var res = await handler.Handle(
                new ApplySeasonalCarePlanCommand(targetId, rowVersion, new Dictionary<Guid, DateOnly> { [oneTimeA.Id] = new DateOnly(2026, 11, 20) }),
                CancellationToken.None);

            Assert.That(repo.TrackedCarePlans, Is.Empty);
            Assert.That(history.Entries, Is.Empty);
            return res;
        }

        // (1) Missing & foreign season with stale token
        var missingResult = await ExecuteCaseAsync(null, Guid.NewGuid(), _staleRowVersion);
        var foreignSeason = CreateSeededCropSeason(zoneB, baselineB, lStageB, sStageB);
        var foreignResult = await ExecuteCaseAsync(foreignSeason, foreignSeason.Id, _staleRowVersion);

        // (2) Owned applied/closed season with mismatched 8-byte token
        var appliedStaleSeason = CreateSeededCropSeason(zoneA, baselineA, lStageA, sStageA);
        Assert.That(appliedStaleSeason.ApplyCarePlan(
            baselineA, new DateOnly(2026, 11, 16), new Dictionary<Guid, DateOnly> { [oneTimeA.Id] = new DateOnly(2026, 11, 20) }).IsSuccess, Is.True);
        Assert.That(appliedStaleSeason.CloseSeason(new DateOnly(2027, 5, 15), allTasksFinishedOrCancelled: true).IsSuccess, Is.True);
        var staleResult = await ExecuteCaseAsync(appliedStaleSeason, appliedStaleSeason.Id, _staleRowVersion);

        // (3) Owned applied season with matching token (even if closed)
        var appliedSeason = CreateSeededCropSeason(zoneA, baselineA, lStageA, sStageA);
        Assert.That(appliedSeason.ApplyCarePlan(
            baselineA, new DateOnly(2026, 11, 16), new Dictionary<Guid, DateOnly> { [oneTimeA.Id] = new DateOnly(2026, 11, 20) }).IsSuccess, Is.True);
        var alreadyAppliedResult = await ExecuteCaseAsync(appliedSeason, appliedSeason.Id, _validRowVersion);

        // (4) Owned unapplied Closed season with matching token -> SeasonNotActive
        var closedUnapplied = CreateSeededCropSeason(zoneA, baselineA, lStageA, sStageA);
        Assert.That(closedUnapplied.CloseSeason(new DateOnly(2027, 5, 15), allTasksFinishedOrCancelled: true).IsSuccess, Is.True);
        var closedUnappliedResult = await ExecuteCaseAsync(closedUnapplied, closedUnapplied.Id, _validRowVersion);

        // (5) Unparseable RowVersion directly at handler -> Common.ConcurrencyConflict
        var activeUnapplied = CreateSeededCropSeason(zoneA, baselineA, lStageA, sStageA);
        var badTokenResult = await ExecuteCaseAsync(activeUnapplied, activeUnapplied.Id, "not-base64!");

        Assert.Multiple(() =>
        {
            Assert.That(missingResult.IsFailure, Is.True);
            Assert.That(missingResult.Error.Type, Is.EqualTo(ErrorType.NotFound));
            Assert.That(missingResult.Error.Code, Is.EqualTo(CropSeasonErrors.NotFoundCode));

            Assert.That(foreignResult.IsFailure, Is.True);
            Assert.That(foreignResult.Error.Type, Is.EqualTo(ErrorType.NotFound));
            Assert.That(foreignResult.Error.Code, Is.EqualTo(CropSeasonErrors.NotFoundCode));

            Assert.That(staleResult.IsFailure, Is.True);
            Assert.That(staleResult.Error, Is.EqualTo(CommonErrors.ConcurrencyConflict));

            Assert.That(alreadyAppliedResult.IsFailure, Is.True);
            Assert.That(alreadyAppliedResult.Error, Is.EqualTo(CropSeasonErrors.CarePlanAlreadyApplied));

            Assert.That(closedUnappliedResult.IsFailure, Is.True);
            Assert.That(closedUnappliedResult.Error, Is.EqualTo(CropSeasonErrors.SeasonNotActive));

            Assert.That(badTokenResult.IsFailure, Is.True);
            Assert.That(badTokenResult.Error, Is.EqualTo(CommonErrors.ConcurrencyConflict));
        });
    }

    // UT-CSN-008
    [Test]
    public async Task ApplySeasonalCarePlanHandler_BaselineAndDateFailures_ReturnExactCodesWithoutWrites()
    {
        var ownerA = Guid.NewGuid();
        var orchardA = MemberOrchard.Create("Orchard A", "Addr", ownerId: ownerA);
        var zone1 = CreateZoneForOrchard(orchardA, "Zone 1");
        var varietyId = Guid.NewGuid();
        var startDate = new DateOnly(2026, 11, 15);
        var endDate = new DateOnly(2027, 5, 15);

        async Task<Result<ApplySeasonalCarePlanResponseDto>> RunWithFixtureAsync(
            Action<CropSeason, VarietyLifecycle, LifecycleStage, SeasonalStage, SeasonalStage, CareAction, CareAction>? customize,
            Func<CareAction, CareAction, SeasonalStage, SeasonalStage, (IReadOnlyDictionary<Guid, DateOnly>? OneTime, IReadOnlyDictionary<Guid, DateOnly>? Review)> buildInputs)
        {
            var (baseline, lStage, sStage1, sStage2, recAction, oneTimeAction) = BuildCropSeasonBaseline(orchardA.Id, varietyId);
            var season = CreateSeededCropSeason(zone1, baseline, lStage, sStage1, startDate, endDate);
            customize?.Invoke(season, baseline, lStage, sStage1, sStage2, recAction, oneTimeAction);

            var (oneTimeDates, expectedReviewDates) = buildInputs(recAction, oneTimeAction, sStage1, sStage2);
            var repo = new FakeCropSeasonRepository();
            repo.CropSeasons.Add(season);
            var history = new FakeChangeHistoryRepository();
            var handler = new ApplySeasonalCarePlanCommandHandler(
                repo, history, new FakeCurrentUser(ownerA),
                new FakeTimeProvider(_csnVietnamApplyUtcNow), new FakeClientIpProvider("127.0.0.1"));

            var result = await handler.Handle(
                new ApplySeasonalCarePlanCommand(season.Id, _validRowVersion, oneTimeDates, expectedReviewDates),
                CancellationToken.None);

            Assert.That(repo.TrackedCarePlans, Is.Empty);
            Assert.That(history.Entries, Is.Empty);
            return result;
        }

        // (1) Missing BaselineLifecycle
        var r1 = await RunWithFixtureAsync(
            (season, _, _, _, _, _, _) =>
                typeof(CropSeason).GetProperty(nameof(CropSeason.BaselineLifecycle))!.SetValue(season, null),
            (_, ot, _, _) => (new Dictionary<Guid, DateOnly> { [ot.Id] = startDate.AddDays(5) }, null));

        // (2) Missing CurrentLifecycleStageId in baseline
        var r2 = await RunWithFixtureAsync(
            (season, _, _, _, _, _, _) =>
            {
                var emptyBaseline = VarietyLifecycle.Create(orchardA.Id, varietyId, new DateOnly(2026, 1, 1)).Value;
                typeof(CropSeason).GetProperty(nameof(CropSeason.BaselineLifecycle))!.SetValue(season, emptyBaseline);
            },
            (_, ot, _, _) => (new Dictionary<Guid, DateOnly> { [ot.Id] = startDate.AddDays(5) }, null));

        // (3) CurrentLifecycleStage has 0 SeasonalStages
        var r3 = await RunWithFixtureAsync(
            (season, _, _, _, _, _, _) =>
            {
                var altBaseline = VarietyLifecycle.Create(orchardA.Id, varietyId, new DateOnly(2026, 1, 1)).Value;
                var altLStage = altBaseline.AddLifecycleStage(10, "Empty Stage").Value;
                SetId(altLStage, season.CurrentLifecycleStageId);
                typeof(CropSeason).GetProperty(nameof(CropSeason.BaselineLifecycle))!.SetValue(season, altBaseline);
            },
            (_, ot, _, _) => (new Dictionary<Guid, DateOnly> { [ot.Id] = startDate.AddDays(5) }, null));

        // (4) Missing InitialSeasonalStageId in CurrentLifecycleStage
        var r4 = await RunWithFixtureAsync(
            (season, _, _, _, _, _, _) =>
            {
                var altBaseline = VarietyLifecycle.Create(orchardA.Id, varietyId, new DateOnly(2026, 1, 1)).Value;
                var altLStage = altBaseline.AddLifecycleStage(10, "Stage").Value;
                SetId(altLStage, season.CurrentLifecycleStageId);
                altLStage.AddSeasonalStage(10, "Different Seasonal");
                typeof(CropSeason).GetProperty(nameof(CropSeason.BaselineLifecycle))!.SetValue(season, altBaseline);
            },
            (_, ot, _, _) => (new Dictionary<Guid, DateOnly> { [ot.Id] = startDate.AddDays(5) }, null));

        // (5) oneTimeDates contains unknown ID, other-stage OneTime action ID, or Recurring action ID
        var r5Unknown = await RunWithFixtureAsync(
            null,
            (_, _, _, _) => (new Dictionary<Guid, DateOnly> { [Guid.NewGuid()] = startDate.AddDays(5) }, null));
        var otherStageOneTimeId = Guid.Empty;
        var r5OtherStage = await RunWithFixtureAsync(
            (_, _, _, _, s2, _, _) =>
            {
                otherStageOneTimeId = s2.AddCareAction("Harvest prep", CareActionRecurrence.OneTime, null, "Pre-harvest").Value.Id;
            },
            (_, _, _, _) => (new Dictionary<Guid, DateOnly> { [otherStageOneTimeId] = startDate.AddDays(5) }, null));
        var r5Recurring = await RunWithFixtureAsync(
            null,
            (rec, _, _, _) => (new Dictionary<Guid, DateOnly> { [rec.Id] = startDate.AddDays(5) }, null));

        // (6) Missing required OneTime action ID
        var r6 = await RunWithFixtureAsync(null, (_, _, _, _) => (null, null));

        // (7) expectedReviewDates contains unknown seasonal stage ID or other-lifecycle-stage ID
        var r7 = await RunWithFixtureAsync(
            null,
            (_, ot, _, _) => (
                new Dictionary<Guid, DateOnly> { [ot.Id] = startDate.AddDays(5) },
                new Dictionary<Guid, DateOnly> { [Guid.NewGuid()] = startDate.AddDays(20) }));
        var otherLifecycleSeasonalId = Guid.Empty;
        var r7OtherLifecycleStage = await RunWithFixtureAsync(
            (_, b, _, _, _, _, _) =>
            {
                var otherLStage = b.AddLifecycleStage(20, "Mature tree").Value;
                otherLifecycleSeasonalId = otherLStage.AddSeasonalStage(10, "Post-harvest").Value.Id;
            },
            (_, ot, _, _) => (
                new Dictionary<Guid, DateOnly> { [ot.Id] = startDate.AddDays(5) },
                new Dictionary<Guid, DateOnly> { [otherLifecycleSeasonalId] = startDate.AddDays(20) }));

        // (8) oneTimeDates or expectedReviewDates outside [StartDate, EndDate]
        var r8OneTimeBefore = await RunWithFixtureAsync(
            null,
            (_, ot, _, _) => (new Dictionary<Guid, DateOnly> { [ot.Id] = startDate.AddDays(-1) }, null));
        var r8OneTimeAfter = await RunWithFixtureAsync(
            null,
            (_, ot, _, _) => (new Dictionary<Guid, DateOnly> { [ot.Id] = endDate.AddDays(1) }, null));
        var r8ReviewBefore = await RunWithFixtureAsync(
            null,
            (_, ot, s1, _) => (
                new Dictionary<Guid, DateOnly> { [ot.Id] = startDate.AddDays(5) },
                new Dictionary<Guid, DateOnly> { [s1.Id] = startDate.AddDays(-1) }));
        var r8ReviewAfter = await RunWithFixtureAsync(
            null,
            (_, ot, _, s2) => (
                new Dictionary<Guid, DateOnly> { [ot.Id] = startDate.AddDays(5) },
                new Dictionary<Guid, DateOnly> { [s2.Id] = endDate.AddDays(1) }));

        Assert.Multiple(() =>
        {
            Assert.That(r1.IsFailure, Is.True);
            Assert.That(r1.Error.Code, Is.EqualTo(VarietyLifecycleErrors.NotFoundCode));

            Assert.That(r2.IsFailure, Is.True);
            Assert.That(r2.Error.Code, Is.EqualTo(CropSeasonErrors.LifecycleStageNotFound.Code));

            Assert.That(r3.IsFailure, Is.True);
            Assert.That(r3.Error, Is.EqualTo(VarietyLifecycleErrors.SeasonalStagesRequired));

            Assert.That(r4.IsFailure, Is.True);
            Assert.That(r4.Error, Is.EqualTo(CropSeasonErrors.InitialSeasonalStageMismatch));

            Assert.That(r5Unknown.IsFailure, Is.True);
            Assert.That(r5Unknown.Error, Is.EqualTo(CropSeasonErrors.InvalidCareActionInOneTimeDates));

            Assert.That(r5OtherStage.IsFailure, Is.True);
            Assert.That(r5OtherStage.Error, Is.EqualTo(CropSeasonErrors.InvalidCareActionInOneTimeDates));

            Assert.That(r5Recurring.IsFailure, Is.True);
            Assert.That(r5Recurring.Error, Is.EqualTo(CropSeasonErrors.InvalidCareActionInOneTimeDates));

            Assert.That(r6.IsFailure, Is.True);
            Assert.That(r6.Error, Is.EqualTo(CropSeasonErrors.OneTimeExpectedDateRequired));

            Assert.That(r7.IsFailure, Is.True);
            Assert.That(r7.Error, Is.EqualTo(CropSeasonErrors.InvalidSeasonalStageInExpectedReviewDates));

            Assert.That(r7OtherLifecycleStage.IsFailure, Is.True);
            Assert.That(r7OtherLifecycleStage.Error, Is.EqualTo(CropSeasonErrors.InvalidSeasonalStageInExpectedReviewDates));

            Assert.That(r8OneTimeBefore.IsFailure, Is.True);
            Assert.That(r8OneTimeBefore.Error, Is.EqualTo(CropSeasonErrors.InvalidDates));

            Assert.That(r8OneTimeAfter.IsFailure, Is.True);
            Assert.That(r8OneTimeAfter.Error, Is.EqualTo(CropSeasonErrors.InvalidDates));

            Assert.That(r8ReviewBefore.IsFailure, Is.True);
            Assert.That(r8ReviewBefore.Error, Is.EqualTo(CropSeasonErrors.InvalidDates));

            Assert.That(r8ReviewAfter.IsFailure, Is.True);
            Assert.That(r8ReviewAfter.Error, Is.EqualTo(CropSeasonErrors.InvalidDates));
        });
    }

    // UT-CSN-009
    [Test]
    public async Task ApplySeasonalCarePlanHandler_BoundaryPositiveInputs_SucceedWithPartialReviewsAndDateBounds()
    {
        var ownerA = Guid.NewGuid();
        var orchardA = MemberOrchard.Create("Orchard A", "Addr", ownerId: ownerA);
        var zone1 = CreateZoneForOrchard(orchardA, "Zone 1");
        var varietyId = Guid.NewGuid();
        var startDate = new DateOnly(2026, 11, 15);
        var endDate = new DateOnly(2027, 5, 15);

        // Build recurring-only baseline
        (VarietyLifecycle Baseline, LifecycleStage LStage, SeasonalStage SStage1) CreateRecurringOnlyBaseline()
        {
            var b = VarietyLifecycle.Create(orchardA.Id, varietyId, new DateOnly(2026, 1, 1)).Value;
            var ls = b.AddLifecycleStage(10, "Productive").Value;
            var ss1 = ls.AddSeasonalStage(10, "Flowering").Value;
            ss1.AddCareAction("Watering", CareActionRecurrence.Recurring, 7, null);
            return (b, ls, ss1);
        }

        // (1) oneTimeDates = null on Recurring-only stage
        var (b1, ls1, ss1) = CreateRecurringOnlyBaseline();
        var seasonNullOt = CreateSeededCropSeason(zone1, b1, ls1, ss1, startDate, endDate);
        var repo1 = new FakeCropSeasonRepository();
        repo1.CropSeasons.Add(seasonNullOt);
        var resNullOt = await new ApplySeasonalCarePlanCommandHandler(
            repo1, new FakeChangeHistoryRepository(), new FakeCurrentUser(ownerA),
            new FakeTimeProvider(_csnVietnamApplyUtcNow), new FakeClientIpProvider("127.0.0.1"))
            .Handle(new ApplySeasonalCarePlanCommand(seasonNullOt.Id, _validRowVersion, null, null), CancellationToken.None);

        // (2) oneTimeDates = {} on Recurring-only stage
        var (b2, ls2, ss2) = CreateRecurringOnlyBaseline();
        var seasonEmptyOt = CreateSeededCropSeason(zone1, b2, ls2, ss2, startDate, endDate);
        var repo2 = new FakeCropSeasonRepository();
        repo2.CropSeasons.Add(seasonEmptyOt);
        var resEmptyOt = await new ApplySeasonalCarePlanCommandHandler(
            repo2, new FakeChangeHistoryRepository(), new FakeCurrentUser(ownerA),
            new FakeTimeProvider(_csnVietnamApplyUtcNow), new FakeClientIpProvider("127.0.0.1"))
            .Handle(new ApplySeasonalCarePlanCommand(seasonEmptyOt.Id, _validRowVersion, new Dictionary<Guid, DateOnly>(), null), CancellationToken.None);

        // (3) Partial expectedReviewDates + EndDate = null default StartDate.AddDays(30)
        var (b3, ls3, s3Stage1, s3Stage2, _, ot3) = BuildCropSeasonBaseline(orchardA.Id, varietyId);
        var seasonOpenEnd = CreateSeededCropSeason(zone1, b3, ls3, s3Stage1, startDate, endDate: null);
        var repo3 = new FakeCropSeasonRepository();
        repo3.CropSeasons.Add(seasonOpenEnd);
        var explicitStage1Review = startDate.AddDays(45);
        var resPartial = await new ApplySeasonalCarePlanCommandHandler(
            repo3, new FakeChangeHistoryRepository(), new FakeCurrentUser(ownerA),
            new FakeTimeProvider(_csnVietnamApplyUtcNow), new FakeClientIpProvider("127.0.0.1"))
            .Handle(
                new ApplySeasonalCarePlanCommand(
                    seasonOpenEnd.Id,
                    _validRowVersion,
                    new Dictionary<Guid, DateOnly> { [ot3.Id] = startDate },
                    new Dictionary<Guid, DateOnly> { [s3Stage1.Id] = explicitStage1Review }),
                CancellationToken.None);

        // (4) Exact StartDate and EndDate boundaries
        var (b4, ls4, s4Stage1, s4Stage2, _, ot4) = BuildCropSeasonBaseline(orchardA.Id, varietyId);
        var seasonBounded = CreateSeededCropSeason(zone1, b4, ls4, s4Stage1, startDate, endDate);
        var repo4 = new FakeCropSeasonRepository();
        repo4.CropSeasons.Add(seasonBounded);
        var resBounded = await new ApplySeasonalCarePlanCommandHandler(
            repo4, new FakeChangeHistoryRepository(), new FakeCurrentUser(ownerA),
            new FakeTimeProvider(_csnVietnamApplyUtcNow), new FakeClientIpProvider("127.0.0.1"))
            .Handle(
                new ApplySeasonalCarePlanCommand(
                    seasonBounded.Id,
                    _validRowVersion,
                    new Dictionary<Guid, DateOnly> { [ot4.Id] = endDate },
                    new Dictionary<Guid, DateOnly> { [s4Stage1.Id] = startDate, [s4Stage2.Id] = endDate }),
                CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(resNullOt.IsSuccess, Is.True);
            Assert.That(resEmptyOt.IsSuccess, Is.True);

            Assert.That(resPartial.IsSuccess, Is.True);
            Assert.That(seasonOpenEnd.Stages.First(s => s.SeasonalStageId == s3Stage1.Id).ExpectedReviewDate,
                Is.EqualTo(explicitStage1Review));
            Assert.That(seasonOpenEnd.Stages.First(s => s.SeasonalStageId == s3Stage2.Id).ExpectedReviewDate,
                Is.EqualTo(startDate.AddDays(30)));

            Assert.That(resBounded.IsSuccess, Is.True);
            Assert.That(seasonBounded.Stages.First(s => s.SeasonalStageId == s4Stage1.Id).ExpectedReviewDate,
                Is.EqualTo(startDate));
            Assert.That(seasonBounded.Stages.First(s => s.SeasonalStageId == s4Stage2.Id).ExpectedReviewDate,
                Is.EqualTo(endDate));
        });
    }

    // UT-CSN-010
    [Test]
    public void ApplySeasonalCarePlanValidator_EmptyAndWhitespaceRowVersion_ReturnOnlyRequired()
    {
        var validator = new ApplySeasonalCarePlanCommandValidator();
        string[] blankVersions = [string.Empty, "   "];

        foreach (var blank in blankVersions)
        {
            var res = validator.TestValidate(new ApplySeasonalCarePlanCommand(Guid.NewGuid(), blank));
            res.ShouldHaveValidationErrorFor(x => x.RowVersion)
                .WithErrorCode(CropSeasonValidationCodes.RowVersionRequired);
            Assert.That(res.Errors.Select(e => e.ErrorCode), Does.Not.Contain(CropSeasonValidationCodes.RowVersionInvalidFormat));
        }
    }

    // UT-CSN-011
    [Test]
    public async Task GetCropSeasonDetailHandler_PreAndPostApplyOwnedSeasons_ReturnDtosAndForwardOwner()
    {
        var ownerA = Guid.NewGuid();
        var orchardAId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var lStageId = Guid.NewGuid();
        var baselineId = Guid.NewGuid();
        var initialSeasonalId = Guid.NewGuid();

        var preApplyDto = new CropSeasonDetailDto
        {
            Id = Guid.NewGuid(),
            MemberOrchardId = orchardAId,
            ZoneId = zoneId,
            ZoneName = "Zone 1",
            VarietyId = varietyId,
            VarietyName = "Mango",
            SeasonName = "Pre-Apply Season",
            Status = "Active",
            StartDate = new DateOnly(2026, 11, 15),
            EndDate = null,
            CurrentLifecycleStageId = lStageId,
            CurrentLifecycleStageName = "Productive tree",
            BaselineLifecycleId = baselineId,
            BaselineLifecycleVersion = 1,
            InitialSeasonalStageId = initialSeasonalId,
            HasCarePlan = false,
            Stages = [],
            RowVersion = _validRowVersion
        };

        var postApplyDto = preApplyDto with
        {
            Id = Guid.NewGuid(),
            SeasonName = "Post-Apply Season",
            HasCarePlan = true,
            Stages =
            [
                new CropSeasonStageDto
                {
                    StageId = Guid.NewGuid(),
                    StageName = "Flowering",
                    StageOrder = 1,
                    Status = "Active",
                    StartDate = new DateOnly(2026, 11, 15),
                    ExpectedReviewDate = new DateOnly(2026, 12, 15),
                    ExpectedCares =
                    [
                        new ExpectedCareDto
                        {
                            ExpectedCareId = Guid.NewGuid(),
                            CareActionId = Guid.NewGuid(),
                            CareType = "Watering",
                            Recurrence = "Recurring",
                            ExpectedDate = new DateOnly(2026, 11, 15)
                        }
                    ]
                },
                new CropSeasonStageDto
                {
                    StageId = Guid.NewGuid(),
                    StageName = "Fruit development",
                    StageOrder = 2,
                    Status = "NotStarted",
                    StartDate = null,
                    ExpectedReviewDate = new DateOnly(2027, 1, 15),
                    ExpectedCares = []
                }
            ]
        };

        var queries = new RecordingCropSeasonQueries();
        var handler = new GetCropSeasonDetailQueryHandler(queries, new FakeCurrentUser(ownerA));

        queries.DetailResponse = preApplyDto;
        var resPre = await handler.Handle(new GetCropSeasonDetailQuery(preApplyDto.Id), CancellationToken.None);

        Assert.That(resPre.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(resPre.Value, Is.SameAs(preApplyDto));
            Assert.That(resPre.Value.HasCarePlan, Is.False);
            Assert.That(resPre.Value.Stages, Is.Empty);
            Assert.That(resPre.Value.InitialSeasonalStageId, Is.EqualTo(initialSeasonalId));
            Assert.That(queries.LastGetByIdCropSeasonId, Is.EqualTo(preApplyDto.Id));
            Assert.That(queries.LastGetByIdOwnerId, Is.EqualTo(ownerA));
        });

        queries.DetailResponse = postApplyDto;
        var resPost = await handler.Handle(new GetCropSeasonDetailQuery(postApplyDto.Id), CancellationToken.None);

        Assert.That(resPost.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(resPost.Value, Is.SameAs(postApplyDto));
            Assert.That(resPost.Value.HasCarePlan, Is.True);
            Assert.That(resPost.Value.Stages, Has.Count.EqualTo(2));
            Assert.That(resPost.Value.Stages[0].ExpectedCares, Has.Count.EqualTo(1));
            Assert.That(queries.LastGetByIdCropSeasonId, Is.EqualTo(postApplyDto.Id));
            Assert.That(queries.LastGetByIdOwnerId, Is.EqualTo(ownerA));
        });
    }

    // UT-CSN-012
    [Test]
    public async Task GetCropSeasonDetailHandler_MissingForeignOrEmptyId_ReturnsNotFoundAndForwardsOwner()
    {
        var ownerA = Guid.NewGuid();
        var missingOrForeignId = Guid.NewGuid();
        var queries = new RecordingCropSeasonQueries { DetailResponse = null };
        var handler = new GetCropSeasonDetailQueryHandler(queries, new FakeCurrentUser(ownerA));

        var resMissing = await handler.Handle(new GetCropSeasonDetailQuery(missingOrForeignId), CancellationToken.None);
        var missingCapturedId = queries.LastGetByIdCropSeasonId;
        var missingCapturedOwner = queries.LastGetByIdOwnerId;

        var resEmpty = await handler.Handle(new GetCropSeasonDetailQuery(Guid.Empty), CancellationToken.None);
        var emptyCapturedId = queries.LastGetByIdCropSeasonId;
        var emptyCapturedOwner = queries.LastGetByIdOwnerId;

        Assert.Multiple(() =>
        {
            Assert.That(resMissing.IsFailure, Is.True);
            Assert.That(resMissing.Error.Type, Is.EqualTo(ErrorType.NotFound));
            Assert.That(resMissing.Error.Code, Is.EqualTo(CropSeasonErrors.NotFoundCode));
            Assert.That(missingCapturedId, Is.EqualTo(missingOrForeignId));
            Assert.That(missingCapturedOwner, Is.EqualTo(ownerA));

            Assert.That(resEmpty.IsFailure, Is.True);
            Assert.That(resEmpty.Error.Type, Is.EqualTo(ErrorType.NotFound));
            Assert.That(resEmpty.Error.Code, Is.EqualTo(CropSeasonErrors.NotFoundCode));
            Assert.That(emptyCapturedId, Is.EqualTo(Guid.Empty));
            Assert.That(emptyCapturedOwner, Is.EqualTo(ownerA));
        });
    }

    // UT-CSN-013
    [Test]
    public async Task GetCropSeasonsPagedHandler_OwnedOrchard_ForwardsFiltersAndReturnsConfiguredPage()
    {
        var ownerA = Guid.NewGuid();
        var orchardA = MemberOrchard.Create("Orchard A", "Addr", ownerId: ownerA);
        var zoneId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchardA);

        var expectedPage = new PaginatedList<CropSeasonSummaryDto>(
            [
                new CropSeasonSummaryDto
                {
                    Id = Guid.NewGuid(),
                    SeasonName = "Spring Mango",
                    ZoneId = zoneId,
                    ZoneName = "Zone 1",
                    VarietyName = "Mango",
                    Status = "Active",
                    StartDate = new DateOnly(2026, 11, 15),
                    EndDate = null,
                    HasCarePlan = true,
                    ActiveStageName = "Flowering",
                    RowVersion = _validRowVersion
                }
            ],
            count: 3,
            pageNumber: 1,
            pageSize: 10);

        var queries = new RecordingCropSeasonQueries { PagedResponse = expectedPage };
        var handler = new GetCropSeasonsPagedQueryHandler(queries, orchardRepo, new FakeCurrentUser(ownerA));

        var query = new GetCropSeasonsPagedQuery(orchardA.Id, zoneId, varietyId, "Active", PageNumber: 1, PageSize: 10);
        var result = await handler.Handle(query, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Value, Is.SameAs(expectedPage));
            Assert.That(result.Value.Metadata.TotalCount, Is.EqualTo(3));
            Assert.That(queries.GetPagedCallCount, Is.EqualTo(1));
            Assert.That(queries.LastPagedOwnerId, Is.EqualTo(ownerA));
            Assert.That(queries.LastPagedQuery, Is.EqualTo(query));
        });
    }

    // UT-CSN-014
    [Test]
    public async Task GetCropSeasonsPagedHandler_MissingOrForeignOrchard_ReturnsNotFoundWithoutQuerying()
    {
        var ownerA = Guid.NewGuid();
        var ownerB = Guid.NewGuid();
        var orchardB = MemberOrchard.Create("Orchard B", "Addr", ownerId: ownerB);

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchardB);
        var queries = new RecordingCropSeasonQueries();
        var handler = new GetCropSeasonsPagedQueryHandler(queries, orchardRepo, new FakeCurrentUser(ownerA));

        var missingRes = await handler.Handle(
            new GetCropSeasonsPagedQuery(Guid.NewGuid(), PageNumber: 1, PageSize: 10), CancellationToken.None);
        var foreignRes = await handler.Handle(
            new GetCropSeasonsPagedQuery(orchardB.Id, PageNumber: 1, PageSize: 10), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(missingRes.IsFailure, Is.True);
            Assert.That(missingRes.Error.Type, Is.EqualTo(ErrorType.NotFound));
            Assert.That(missingRes.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFoundCode));

            Assert.That(foreignRes.IsFailure, Is.True);
            Assert.That(foreignRes.Error.Type, Is.EqualTo(ErrorType.NotFound));
            Assert.That(foreignRes.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFoundCode));

            Assert.That(queries.GetPagedCallCount, Is.Zero);
        });
    }

    // UT-CSN-015
    [Test]
    public void GetCropSeasonsPagedValidator_WhitespaceStatusAndPageSizeBounds_PassValidation()
    {
        var validator = new GetCropSeasonsPagedQueryValidator();

        validator.TestValidate(new GetCropSeasonsPagedQuery(Guid.NewGuid(), Status: "   ", PageNumber: 1, PageSize: 10))
            .ShouldNotHaveAnyValidationErrors();
        validator.TestValidate(new GetCropSeasonsPagedQuery(Guid.NewGuid(), PageNumber: 1, PageSize: 1))
            .ShouldNotHaveAnyValidationErrors();
        validator.TestValidate(new GetCropSeasonsPagedQuery(Guid.NewGuid(), PageNumber: 1, PageSize: 100))
            .ShouldNotHaveAnyValidationErrors();
    }

    // =========================================================================
    // Sealed internal test doubles
    // =========================================================================

    private sealed class RecordingVarietyLifecycleQueries : IVarietyLifecycleQueries
    {
        public VarietyLifecycleDetailDto? DetailByIdResult { get; set; }
        public VarietyLifecycleDetailDto? CurrentByVarietyResult { get; set; }
        public PaginatedList<VarietyLifecycleSummaryDto>? PagedSummaryResult { get; set; }
        public IReadOnlyList<VarietyLifecycleVersionDto>? VersionsResult { get; set; }

        public Guid LastDetailOwnerId { get; private set; }
        public Guid LastDetailId { get; private set; }
        public Guid LastByVarietyOwnerId { get; private set; }
        public Guid LastByVarietyId { get; private set; }
        public Guid LastPagedOwnerId { get; private set; }
        public Guid? LastPagedVarietyId { get; private set; }
        public int LastPagedPageNumber { get; private set; }
        public int LastPagedPageSize { get; private set; }
        public Guid LastVersionsOwnerId { get; private set; }
        public Guid LastVersionsId { get; private set; }

        public Task<VarietyLifecycleDetailDto?> GetDetailByIdAsync(
            Guid actorUserId, bool isCooperativeRepresentative, Guid id, Guid? orchardId = null, CancellationToken ct = default)
        {
            LastDetailOwnerId = actorUserId;
            LastDetailId = id;
            return Task.FromResult(DetailByIdResult);
        }

        public Task<VarietyLifecycleDetailDto?> GetCurrentByVarietyAsync(
            Guid actorUserId, bool isCooperativeRepresentative, Guid varietyId, Guid? orchardId = null, CancellationToken ct = default)
        {
            LastByVarietyOwnerId = actorUserId;
            LastByVarietyId = varietyId;
            return Task.FromResult(CurrentByVarietyResult);
        }

        public Task<PaginatedList<VarietyLifecycleSummaryDto>> GetPagedSummaryAsync(
            Guid actorUserId, bool isCooperativeRepresentative, Guid? varietyId, ProtocolLifecycleStatus? status,
            int pageNumber, int pageSize, CancellationToken ct = default)
        {
            LastPagedOwnerId = actorUserId;
            LastPagedVarietyId = varietyId;
            LastPagedPageNumber = pageNumber;
            LastPagedPageSize = pageSize;
            return Task.FromResult(PagedSummaryResult ?? new PaginatedList<VarietyLifecycleSummaryDto>([], 0, pageNumber, pageSize));
        }

        public Task<IReadOnlyList<VarietyLifecycleVersionDto>?> GetVersionsByLifecycleIdAsync(
            Guid actorUserId, bool isCooperativeRepresentative, Guid id, CancellationToken ct = default)
        {
            LastVersionsOwnerId = actorUserId;
            LastVersionsId = id;
            return Task.FromResult(VersionsResult);
        }

        public Task<PaginatedList<ProtocolExceptionItemDto>> GetProtocolExceptionsPagedAsync(
            CarePlanAdjustmentApprovalStatus? approvalStatus, Guid? varietyId, Guid? memberOrchardId,
            int pageNumber, int pageSize, CancellationToken ct = default)
        {
            return Task.FromResult(new PaginatedList<ProtocolExceptionItemDto>([], 0, pageNumber, pageSize));
        }
    }

    private sealed class FakeCropSeasonRepository : ICropSeasonRepository
    {
        public List<CropSeason> CropSeasons { get; } = [];
        public List<(CropSeason Season, SeasonalCarePlan Plan, IReadOnlyList<CropSeasonStage> NewStages)> TrackedCarePlans { get; } = [];
        public byte[]? LastOriginalRowVersion { get; private set; }
        public bool HasActiveSeasonResult { get; set; }

        public Task<CropSeason?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult(CropSeasons.FirstOrDefault(x => x.Id == id));

        public Task<CropSeason?> GetWithPlanAndStagesByIdAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult(CropSeasons.FirstOrDefault(x => x.Id == id));

        public Task<CropSeason?> GetWithPlanAndStagesForUpdateAsync(Guid id, byte[] originalRowVersion, CancellationToken ct = default)
        {
            LastOriginalRowVersion = originalRowVersion.ToArray();
            return Task.FromResult(CropSeasons.FirstOrDefault(x => x.Id == id));
        }

        public Task<CropSeason?> GetActiveByZoneAndVarietyAsync(Guid zoneId, Guid varietyId, CancellationToken ct = default) =>
            Task.FromResult(CropSeasons.FirstOrDefault(x => x.ZoneId == zoneId && x.VarietyId == varietyId && x.Status == CropSeasonStatus.Active));

        public Task<bool> HasActiveSeasonAsync(Guid zoneId, Guid varietyId, CancellationToken ct = default) =>
            Task.FromResult(HasActiveSeasonResult);

        public Task AddAsync(CropSeason cropSeason, CancellationToken ct = default)
        {
            CropSeasons.Add(cropSeason);
            return Task.CompletedTask;
        }

        public void TrackNewCarePlan(CropSeason season, SeasonalCarePlan plan, IReadOnlyList<CropSeasonStage> newStages) =>
            TrackedCarePlans.Add((season, plan, newStages));
    }

    private sealed class RecordingCropSeasonQueries : ICropSeasonQueries
    {
        public bool HasActivePlantsResult { get; set; } = true;
        public CropSeasonDetailDto? DetailResponse { get; set; }
        public PaginatedList<CropSeasonSummaryDto>? PagedResponse { get; set; }

        public Guid LastGetByIdCropSeasonId { get; private set; }
        public Guid LastGetByIdOwnerId { get; private set; }
        public int GetPagedCallCount { get; private set; }
        public GetCropSeasonsPagedQuery? LastPagedQuery { get; private set; }
        public Guid LastPagedOwnerId { get; private set; }

        public Task<CropSeasonDetailDto?> GetByIdAsync(Guid id, Guid ownerId, CancellationToken ct = default)
        {
            LastGetByIdCropSeasonId = id;
            LastGetByIdOwnerId = ownerId;
            return Task.FromResult(DetailResponse);
        }

        public Task<PaginatedList<CropSeasonSummaryDto>> GetPagedAsync(
            GetCropSeasonsPagedQuery query, Guid ownerId, CancellationToken ct = default)
        {
            GetPagedCallCount++;
            LastPagedQuery = query;
            LastPagedOwnerId = ownerId;
            return Task.FromResult(PagedResponse ?? new PaginatedList<CropSeasonSummaryDto>([], 0, query.PageNumber, query.PageSize));
        }

        public Task<bool> HasActivePlantsInZoneAsync(Guid zoneId, Guid varietyId, CancellationToken ct = default) =>
            Task.FromResult(HasActivePlantsResult);
    }
}
