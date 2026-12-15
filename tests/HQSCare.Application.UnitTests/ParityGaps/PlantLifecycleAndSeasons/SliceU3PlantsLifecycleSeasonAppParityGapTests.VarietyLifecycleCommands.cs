using System.Text.Json;
using HQSCare.Application.Features.VarietyLifecycles.Commands.CreateVarietyLifecycle;
using HQSCare.Application.Features.VarietyLifecycles.Commands.UpdateVarietyLifecycle;
using HQSCare.Application.Features.VarietyLifecycles.Contracts;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Application.UnitTests.Features.VarietyLifecycles;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;
using FakeInventoryItemRepository = HQSCare.Application.UnitTests.Features.VarietyLifecycles.FakeInventoryItemRepository;

namespace HQSCare.Application.UnitTests.ParityGaps;

public sealed partial class SliceU3PlantsLifecycleSeasonAppParityGapTests
{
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
}
