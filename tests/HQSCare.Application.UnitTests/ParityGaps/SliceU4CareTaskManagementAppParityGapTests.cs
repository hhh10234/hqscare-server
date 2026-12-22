using System.Globalization;
using FluentValidation.TestHelper;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.CareTasks.Commands.CancelCareTask;
using HQSCare.Application.Features.CareTasks.Commands.CreateRoutineCareTask;
using HQSCare.Application.Features.CareTasks.Commands.RescheduleCareTask;
using HQSCare.Application.Features.CareTasks.Commands.UpdateCareTaskDetails;
using HQSCare.Application.Features.CareTasks.Commands.UpdateCareTaskNotes;
using HQSCare.Application.Features.CareTasks.Common;
using HQSCare.Application.Features.CareTasks.Contracts;
using HQSCare.Application.Features.CareTasks.Queries.GetCareTasksPaged;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.ParityGaps;

[TestFixture]
public sealed class SliceU4CareTaskManagementAppParityGapTests
{
    private static readonly GeometryFactory _geometryFactory = new(new PrecisionModel(), 4326);
    private static readonly byte[] _initialRowVersion = [1, 2, 3, 4, 5, 6, 7, 8];
    private static readonly byte[] _staleRowVersion = [9, 9, 9, 9, 9, 9, 9, 9];
    private static readonly byte[] _committedRowVersion = [8, 7, 6, 5, 4, 3, 2, 1];
    private static readonly string _validRowVersionBase64 = RowVersionHelper.ToBase64(_initialRowVersion);
    private static readonly string _staleRowVersionBase64 = RowVersionHelper.ToBase64(_staleRowVersion);
    private static readonly string[] _expectedBlankRowVersionCodes =
    [
        CareTaskValidationCodes.RowVersionRequired,
        CareTaskValidationCodes.RowVersionInvalid
    ];
    private static readonly PlannedResourceInput[] _nullElementPlannedResources = [null!];

    private static Polygon CreatePolygon(double x1, double y1, double x2, double y2) =>
        _geometryFactory.CreatePolygon([
            new Coordinate(x1, y1),
            new Coordinate(x2, y1),
            new Coordinate(x2, y2),
            new Coordinate(x1, y2),
            new Coordinate(x1, y1)
        ]);

    private static LineString CreateLineString(double x1, double y1, double x2, double y2) =>
        _geometryFactory.CreateLineString([
            new Coordinate(x1, y1),
            new Coordinate(x2, y2)
        ]);

    private static Point CreatePoint(double x, double y) =>
        _geometryFactory.CreatePoint(new Coordinate(x, y));

    private static void LinkPlantHierarchy(PlantingRow row, Zone zone, PlantPosition position, Plant plant)
    {
        typeof(PlantingRow).GetProperty(nameof(PlantingRow.Zone))!.SetValue(row, zone);
        typeof(PlantPosition).GetProperty(nameof(PlantPosition.PlantingRow))!.SetValue(position, row);
        typeof(Plant).GetProperty(nameof(Plant.PlantPosition))!.SetValue(plant, position);
    }

    private static void AddAdjustment(
        SeasonalCarePlan plan,
        Guid careActionId,
        string originalRule,
        string adjustedRule,
        string reason,
        DateOnly effectiveDate,
        int? newCycleIntervalDays = null)
    {
        var method = typeof(SeasonalCarePlan).GetMethod(
            "AddAdjustment",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        method!.Invoke(plan, [careActionId, originalRule, adjustedRule, reason, effectiveDate, newCycleIntervalDays, null]);
    }

    private static void AssertRowVersionBlankEmitsRequiredAndInvalid<T>(TestValidationResult<T> result, string propertyName)
    {
        string[] rowVersionErrors =
        [
            .. result.Errors
                .Where(e => e.PropertyName == propertyName)
                .Select(e => e.ErrorCode)
        ];

        Assert.That(rowVersionErrors, Has.Length.EqualTo(2));
        Assert.That(rowVersionErrors, Is.EquivalentTo(_expectedBlankRowVersionCodes));
    }

    private sealed class CareTaskAppHarness
    {
        private CareTaskAppHarness()
        {
        }

        public Guid OwnerId { get; private set; }
        public DateOnly SeasonStart { get; private set; }
        public DateTimeOffset UtcNow { get; private set; }
        public MemberOrchard Orchard { get; private set; } = null!;
        public Zone Zone { get; private set; } = null!;
        public VarietyLifecycle Baseline { get; private set; } = null!;
        public CareAction RecurringAction { get; private set; } = null!;
        public CropSeason Season { get; private set; } = null!;
        public CropSeasonStage Stage1 { get; private set; } = null!;
        public CropSeasonStage Stage2 { get; private set; } = null!;
        public ExpectedCare RecurringExpectedCare { get; private set; } = null!;
        public ExpectedCare OneTimeExpectedCare { get; private set; } = null!;
        public InventoryItem DefaultMaterial { get; private set; } = null!;

        public FakeCareTaskRepository CareTaskRepo { get; } = new();
        public FakeCropSeasonRepository CropSeasonRepo { get; } = new();
        public FakeMemberOrchardRepository OrchardRepo { get; } = new();
        public FakeZoneRepository ZoneRepo { get; } = new();
        public FakePlantingRowRepository PlantingRowRepo { get; } = new();
        public FakePlantRepository PlantRepo { get; } = new();
        public FakeInventoryItemRepository InventoryRepo { get; } = new();
        public FakeChangeHistoryRepository HistoryRepo { get; } = new();
        public FakeCurrentUser CurrentUser { get; private set; } = null!;
        public CountingTimeProvider TimeProvider { get; private set; } = null!;
        public FakeClientIpProvider ClientIpProvider { get; } = new("192.168.1.100");

        public static CareTaskAppHarness Create(
            DateOnly? seasonStart = null,
            DateTimeOffset? utcNow = null,
            int recurringCycleIntervalDays = 14,
            decimal defaultMaterialQuantity = 5.0000m,
            bool recurringUsesDefaultMaterial = true)
        {
            var ownerId = Guid.NewGuid();
            var start = seasonStart ?? new DateOnly(2026, 10, 1);
            var now = utcNow ?? new DateTimeOffset(2026, 10, 31, 17, 0, 0, TimeSpan.Zero); // 2026-11-01 00:00 +07:00

            var harness = new CareTaskAppHarness
            {
                OwnerId = ownerId,
                SeasonStart = start,
                UtcNow = now,
                CurrentUser = new FakeCurrentUser(ownerId),
                TimeProvider = new CountingTimeProvider(now)
            };

            harness.Orchard = MemberOrchard.Create("Vườn Thử Nghiệm", "Bến Tre");
            Assert.That(harness.Orchard.AssignOwner(ownerId).IsSuccess, Is.True);
            harness.OrchardRepo.Orchards.Add(harness.Orchard);

            harness.Zone = Zone.Create(harness.Orchard.Id, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));
            harness.ZoneRepo.Zones.Add(harness.Zone);

            var defaultProduct = InputProduct.Create("MaterialFertilizer", "Fertilizer", "Bao 25kg");
            harness.DefaultMaterial = InventoryItem.CreateConsumableMaterial(
                harness.Orchard.Id, "MaterialFertilizer", Guid.NewGuid(), inputProductId: defaultProduct.Id).Value;
            Assert.That(harness.DefaultMaterial.RecordStockReceipt(50.0000m, 10000m, now).IsSuccess, Is.True);
            harness.InventoryRepo.Items.Add(harness.DefaultMaterial);

            var varietyId = Guid.NewGuid();
            harness.Baseline = VarietyLifecycle.Create(harness.Orchard.Id, varietyId, start, 1).Value;
            var lifecycleStage = harness.Baseline.AddLifecycleStage(10, "Kinh doanh").Value;
            var seasonalStage1 = lifecycleStage.AddSeasonalStage(10, "Ra hoa").Value;
            harness.RecurringAction = seasonalStage1.AddCareAction(
                recurringUsesDefaultMaterial ? "Bón phân định kỳ" : "Recurring pruning",
                CareActionRecurrence.Recurring,
                recurringCycleIntervalDays,
                null,
                defaultInputProductId: recurringUsesDefaultMaterial ? defaultProduct.Id : null,
                defaultQuantity: recurringUsesDefaultMaterial ? defaultMaterialQuantity : null,
                defaultInputProduct: recurringUsesDefaultMaterial ? defaultProduct : null).Value;
            var oneTimeAction = seasonalStage1.AddCareAction(
                "Tỉa cành một lần",
                CareActionRecurrence.OneTime,
                null,
                "Sau thu hoạch").Value;
            var seasonalStage2 = lifecycleStage.AddSeasonalStage(20, "Đậu trái").Value;
            var stage2ActionResult = seasonalStage2.AddCareAction("Tưới dưỡng trái", CareActionRecurrence.Recurring, 7, null);
            Assert.That(stage2ActionResult.IsSuccess, Is.True);

            var seasonResult = CropSeason.Create(
                harness.Zone.Id,
                varietyId,
                lifecycleStage.Id,
                harness.Baseline.Id,
                seasonalStage1.Id,
                "Mùa vụ 2026",
                start,
                baselineLifecycle: harness.Baseline,
                zone: harness.Zone);
            Assert.That(seasonResult.IsSuccess, Is.True);
            harness.Season = seasonResult.Value;

            var applyResult = harness.Season.ApplyCarePlan(
                harness.Baseline,
                start,
                new Dictionary<Guid, DateOnly> { [oneTimeAction.Id] = start.AddDays(5) });
            Assert.That(applyResult.IsSuccess, Is.True);

            harness.Stage1 = harness.Season.Stages.First(s => s.SeasonalStageId == seasonalStage1.Id);
            harness.Stage2 = harness.Season.Stages.First(s => s.SeasonalStageId == seasonalStage2.Id);
            harness.RecurringExpectedCare = harness.Stage1.ExpectedCares.First(e => e.CareActionId == harness.RecurringAction.Id);
            harness.OneTimeExpectedCare = harness.Stage1.ExpectedCares.First(e => e.CareActionId == oneTimeAction.Id);

            harness.CropSeasonRepo.Seasons.Add(harness.Season);
            return harness;
        }

        public CreateRoutineCareTaskCommandHandler CreateRoutineHandler(FakeCurrentUser? currentUserOverride = null) =>
            new(
                CareTaskRepo,
                CropSeasonRepo,
                OrchardRepo,
                ZoneRepo,
                PlantingRowRepo,
                PlantRepo,
                InventoryRepo,
                HistoryRepo,
                currentUserOverride ?? CurrentUser,
                TimeProvider,
                ClientIpProvider,
                NoOpStageLockTransactionManager.Instance);

        public UpdateCareTaskDetailsCommandHandler CreateUpdateDetailsHandler(FakeCurrentUser? currentUserOverride = null) =>
            new(
                CareTaskRepo,
                OrchardRepo,
                InventoryRepo,
                HistoryRepo,
                currentUserOverride ?? CurrentUser,
                TimeProvider,
                ClientIpProvider);

        public UpdateCareTaskNotesCommandHandler CreateUpdateNotesHandler(FakeCurrentUser? currentUserOverride = null) =>
            new(
                CareTaskRepo,
                OrchardRepo,
                HistoryRepo,
                currentUserOverride ?? CurrentUser,
                TimeProvider,
                ClientIpProvider);

        public RescheduleCareTaskCommandHandler CreateRescheduleHandler(FakeCurrentUser? currentUserOverride = null) =>
            new(
                CareTaskRepo,
                OrchardRepo,
                HistoryRepo,
                currentUserOverride ?? CurrentUser,
                TimeProvider,
                ClientIpProvider,
                CropSeasonRepo,
                NoOpStageLockTransactionManager.Instance,
                new RoutineCareTaskScheduling(CareTaskRepo, ZoneRepo, PlantingRowRepo, PlantRepo, InventoryRepo,
                    HistoryRepo, currentUserOverride ?? CurrentUser, TimeProvider, ClientIpProvider, null, null));

        public CancelCareTaskCommandHandler CreateCancelHandler(FakeCurrentUser? currentUserOverride = null) =>
            new(
                CareTaskRepo,
                OrchardRepo,
                InventoryRepo,
                HistoryRepo,
                currentUserOverride ?? CurrentUser,
                TimeProvider,
                ClientIpProvider);

        public CareTask AddRoutineTask(
            DateOnly? executionDate = null,
            CareTaskExecutionMethod executionMethod = CareTaskExecutionMethod.Personal,
            string? workInstructions = "Initial instructions",
            string? notes = "Old note",
            int? cycleIntervalDays = 14)
        {
            var taskResult = CareTask.CreateRoutine(
                Orchard.Id,
                Season.Id,
                Stage1.Id,
                CareTaskTargetScope.Zone,
                executionDate ?? new DateOnly(2026, 11, 3),
                executionMethod,
                cropSeason: Season,
                cropSeasonStage: Stage1,
                targetZoneId: Zone.Id,
                targetZone: Zone,
                workInstructions: workInstructions,
                notes: notes,
                cycleIntervalDays: cycleIntervalDays);
            Assert.That(taskResult.IsSuccess, Is.True);
            var task = taskResult.Value;
            FakeCareTaskRepository.SetRowVersion(task, _initialRowVersion);
            CareTaskRepo.Tasks.Add(task);
            return task;
        }

        private sealed class NoOpStageLockTransactionManager : IStageLockTransactionManager
        {
            public static NoOpStageLockTransactionManager Instance { get; } = new();

            public Task<IStageLockTransactionScope> BeginStageLockAsync(Guid cropSeasonStageId, CancellationToken ct = default) =>
                Task.FromResult<IStageLockTransactionScope>(NoOpStageLockTransactionScope.Instance);
        }

        private sealed class NoOpStageLockTransactionScope : IStageLockTransactionScope
        {
            public static NoOpStageLockTransactionScope Instance { get; } = new();

            public Task CommitAsync(CancellationToken ct = default) => Task.CompletedTask;

            public Task RollbackAsync(CancellationToken ct = default) => Task.CompletedTask;

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }

    [Test]
    public async Task UT_CTK_002_GetCareTasksPaged_MissingOrForeignOrchard_ShouldNeverReadTimeProviderOrCallQueries()
    {
        var ownerAId = Guid.NewGuid();
        var ownerBId = Guid.NewGuid();
        var orchardRepo = new FakeMemberOrchardRepository();
        var foreignOrchard = MemberOrchard.Create("Vườn B", "Tiền Giang");
        Assert.That(foreignOrchard.AssignOwner(ownerBId).IsSuccess, Is.True);
        orchardRepo.Orchards.Add(foreignOrchard);

        var queries = new FakeCareTaskQueries
        {
            PagedResponse = new PaginatedList<CareTaskSummaryResponse>([], 0, 1, 10)
        };
        var currentUser = new FakeCurrentUser(ownerAId);
        var timeProvider = new CountingTimeProvider(new DateTimeOffset(2026, 10, 31, 17, 0, 0, TimeSpan.Zero));
        var handler = new GetCareTasksPagedQueryHandler(new FakeOrchardQueries { OwnershipOrchards = orchardRepo.Orchards }, queries, currentUser, timeProvider);

        var missingResult = await handler.Handle(new GetCareTasksPagedQuery(Guid.NewGuid()), CancellationToken.None);
        var foreignResult = await handler.Handle(new GetCareTasksPagedQuery(foreignOrchard.Id), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(missingResult.IsFailure, Is.True);
            Assert.That(missingResult.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFoundCode));
            Assert.That(foreignResult.IsFailure, Is.True);
            Assert.That(foreignResult.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFoundCode));
            Assert.That(queries.GetPagedCallCount, Is.EqualTo(0));
            Assert.That(timeProvider.ReadCount, Is.EqualTo(0));
        });
    }

    [Test]
    public void UT_CTK_004_GetCareTasksPagedValidator_ValidAndOverflowBoundaries_ShouldEnforceRange()
    {
        var validator = new GetCareTasksPagedQueryValidator();
        var orchardId = Guid.NewGuid();

        var minValid = validator.TestValidate(new GetCareTasksPagedQuery(orchardId, PageNumber: 1, PageSize: 1));
        var maxValid = validator.TestValidate(new GetCareTasksPagedQuery(orchardId, PageNumber: 1, PageSize: 100));
        var overflowResult = validator.TestValidate(new GetCareTasksPagedQuery(orchardId, PageNumber: int.MaxValue, PageSize: 2));
        var negativePageSizeResult = validator.TestValidate(new GetCareTasksPagedQuery(orchardId, PageNumber: 1, PageSize: -5));

        minValid.ShouldNotHaveAnyValidationErrors();
        maxValid.ShouldNotHaveAnyValidationErrors();
        overflowResult.ShouldHaveValidationErrorFor(x => x.PageNumber)
            .WithErrorCode(CommonValidationCodes.PageNumberOutOfRange);
        negativePageSizeResult.ShouldHaveValidationErrorFor(x => x.PageSize)
            .WithErrorCode(CommonValidationCodes.PageSizeOutOfRange);
    }

    [Test]
    public async Task UT_CTK_009_CreateRoutineCareTask_LinkedWithDefaultResource_ShouldTrimNotesSnapshotIntervalAndRecordHistory()
    {
        var harness = CareTaskAppHarness.Create();
        var handler = harness.CreateRoutineHandler();
        var executionDate = new DateOnly(2026, 11, 2);
        harness.RecurringExpectedCare.UpdateDate(executionDate);

        var command = new CreateRoutineCareTaskCommand(
            CareTaskTargetScope.Zone,
            harness.Zone.Id,
            null,
            null,
            null,
            executionDate,
            CareTaskExecutionMethod.Personal,
            harness.Season.Id,
            harness.Stage1.Id,
            harness.RecurringExpectedCare.Id,
            WorkInstructions: "  Irrigate evenly  ",
            Notes: "  Initial prep  ",
            PlannedResources: null);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(harness.CareTaskRepo.Tasks, Has.Count.EqualTo(1));
        Assert.That(harness.HistoryRepo.Histories, Has.Count.EqualTo(1));

        var createdTask = harness.CareTaskRepo.Tasks[0];
        var history = harness.HistoryRepo.Histories[0];
        FakeCareTaskRepository.SetRowVersion(createdTask, _committedRowVersion);

        Assert.Multiple(() =>
        {
            Assert.That(result.Value.Status, Is.EqualTo(CareTaskStatus.Scheduled));
            Assert.That(result.Value.RowVersion, Is.EqualTo(RowVersionHelper.ToBase64(_committedRowVersion)));
            Assert.That(createdTask.TaskType, Is.EqualTo(CareTaskType.RoutineCare));
            Assert.That(createdTask.WorkInstructions, Is.EqualTo("Irrigate evenly"));
            Assert.That(createdTask.Notes, Is.EqualTo("Initial prep"));
            Assert.That(createdTask.CycleIntervalDays, Is.EqualTo(14));
            Assert.That(createdTask.Resources, Has.Count.EqualTo(1));
            var defaultRes = createdTask.Resources.Single();
            Assert.That(defaultRes.InventoryItemId, Is.EqualTo(harness.DefaultMaterial.Id));
            Assert.That(defaultRes.PlannedQuantity, Is.EqualTo(5.0000m));
            Assert.That(defaultRes.ReservedQuantity, Is.EqualTo(5.0000m));
            Assert.That(harness.DefaultMaterial.ReservedQuantity, Is.EqualTo(5.0000m));
            Assert.That(harness.TimeProvider.ReadCount, Is.EqualTo(1));

            Assert.That(history.Action, Is.EqualTo("Create"));
            Assert.That(history.ChangedFields, Is.EqualTo("TaskType,TargetScope,Status,ExecutionDate"));
            Assert.That(history.OldValues, Is.Null);
            Assert.That(history.NewValues, Is.EqualTo("{\"Status\":\"Scheduled\",\"ExecutionDate\":\"2026-11-02\"}"));
            Assert.That(history.ChangedBy, Is.EqualTo(harness.OwnerId));
            Assert.That(history.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(history.ClientIp, Is.EqualTo("192.168.1.100"));
        });
    }

    [Test]
    public async Task UT_CTK_010_CreateRoutineCareTask_ResourceOverrideCombinations_ShouldApplyPolicyAccurately()
    {
        var emptyOverrideHarness = CareTaskAppHarness.Create();
        emptyOverrideHarness.RecurringExpectedCare.UpdateDate(new DateOnly(2026, 11, 2));
        var emptyOverrideResult = await emptyOverrideHarness.CreateRoutineHandler().Handle(
            new CreateRoutineCareTaskCommand(
                CareTaskTargetScope.Zone,
                emptyOverrideHarness.Zone.Id,
                null,
                null,
                null,
                new DateOnly(2026, 11, 2),
                CareTaskExecutionMethod.Personal,
                emptyOverrideHarness.Season.Id,
                emptyOverrideHarness.Stage1.Id,
                emptyOverrideHarness.RecurringExpectedCare.Id,
                null,
                null,
                PlannedResources: []),
            CancellationToken.None);

        Assert.That(emptyOverrideResult.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(emptyOverrideHarness.CareTaskRepo.Tasks[0].Resources, Is.Empty);
            Assert.That(emptyOverrideHarness.CareTaskRepo.Tasks[0].CycleIntervalDays, Is.EqualTo(14));
            Assert.That(emptyOverrideHarness.DefaultMaterial.ReservedQuantity, Is.EqualTo(0m));
        });

        var explicitOverrideHarness = CareTaskAppHarness.Create();
        explicitOverrideHarness.RecurringExpectedCare.UpdateDate(new DateOnly(2026, 11, 2));
        var toolSprayer = InventoryItem.CreateReusableTool(explicitOverrideHarness.Orchard.Id, "ToolSprayer", Guid.NewGuid()).Value;
        Assert.That(toolSprayer.RecordToolPurchase(5, 100000m, explicitOverrideHarness.UtcNow).IsSuccess, Is.True);
        explicitOverrideHarness.InventoryRepo.Items.Add(toolSprayer);

        var explicitOverrideResult = await explicitOverrideHarness.CreateRoutineHandler().Handle(
            new CreateRoutineCareTaskCommand(
                CareTaskTargetScope.Zone,
                explicitOverrideHarness.Zone.Id,
                null,
                null,
                null,
                new DateOnly(2026, 11, 2),
                CareTaskExecutionMethod.Personal,
                explicitOverrideHarness.Season.Id,
                explicitOverrideHarness.Stage1.Id,
                explicitOverrideHarness.RecurringExpectedCare.Id,
                null,
                null,
                PlannedResources: [new PlannedResourceInput { InventoryItemId = toolSprayer.Id, PlannedQuantity = 2m }]),
            CancellationToken.None);

        Assert.That(explicitOverrideResult.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            var created = explicitOverrideHarness.CareTaskRepo.Tasks[0];
            Assert.That(created.Resources, Has.Count.EqualTo(1));
            Assert.That(created.Resources.Single().InventoryItemId, Is.EqualTo(toolSprayer.Id));
            Assert.That(toolSprayer.ReservedQuantity, Is.EqualTo(2m));
            Assert.That(explicitOverrideHarness.DefaultMaterial.ReservedQuantity, Is.EqualTo(0m));
        });

        var unlinkedHarness = CareTaskAppHarness.Create();
        var unlinkedResult = await unlinkedHarness.CreateRoutineHandler().Handle(
            new CreateRoutineCareTaskCommand(
                CareTaskTargetScope.Zone,
                unlinkedHarness.Zone.Id,
                null,
                null,
                null,
                new DateOnly(2026, 11, 2),
                CareTaskExecutionMethod.Personal,
                unlinkedHarness.Season.Id,
                unlinkedHarness.Stage1.Id,
                ExpectedCareId: null,
                null,
                null,
                PlannedResources: null),
            CancellationToken.None);

        Assert.That(unlinkedResult.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(unlinkedHarness.CareTaskRepo.Tasks[0].Resources, Is.Empty);
            Assert.That(unlinkedHarness.CareTaskRepo.Tasks[0].CycleIntervalDays, Is.Null);
        });
    }

    [Test]
    public async Task UT_CTK_011_CreateRoutineCareTask_MissingOrForeignDependencies_ShouldFailFastWithZeroWrites()
    {
        var h1 = CareTaskAppHarness.Create();
        var missingExpectedCare = await h1.CreateRoutineHandler().Handle(
            new CreateRoutineCareTaskCommand(
                CareTaskTargetScope.Zone, h1.Zone.Id, null, null, null,
                new DateOnly(2026, 11, 2), CareTaskExecutionMethod.Personal,
                h1.Season.Id, h1.Stage1.Id, Guid.NewGuid(), null, null, null),
            CancellationToken.None);
        Assert.Multiple(() =>
        {
            Assert.That(missingExpectedCare.IsFailure, Is.True);
            Assert.That(missingExpectedCare.Error.Code, Is.EqualTo(CropSeasonErrors.CareActionNotFound.Code));
            Assert.That(h1.CareTaskRepo.Tasks, Is.Empty);
            Assert.That(h1.HistoryRepo.Histories, Is.Empty);
        });

        var h2 = CareTaskAppHarness.Create();
        var transitionRes = h2.Season.ReviewStageTransition(
            h2.Stage1.Id,
            h2.SeasonStart.AddDays(10),
            "Chuyển sang giai đoạn 2",
            StageReviewDecision.Transition,
            reason: null,
            nextReviewDate: null,
            allTasksFinishedOrCancelled: true,
            baselineLifecycle: h2.Baseline);
        Assert.That(transitionRes.IsSuccess, Is.True);
        Assert.That(h2.Stage2.Status, Is.EqualTo(CropSeasonStageStatus.Active));

        var wrongStageResult = await h2.CreateRoutineHandler().Handle(
            new CreateRoutineCareTaskCommand(
                CareTaskTargetScope.Zone, h2.Zone.Id, null, null, null,
                new DateOnly(2026, 11, 2), CareTaskExecutionMethod.Personal,
                h2.Season.Id, h2.Stage2.Id, h2.RecurringExpectedCare.Id, null, null, null),
            CancellationToken.None);
        Assert.Multiple(() =>
        {
            Assert.That(wrongStageResult.IsFailure, Is.True);
            Assert.That(wrongStageResult.Error.Code, Is.EqualTo(CareTaskErrors.CrossOrchardTarget.Code));
            Assert.That(h2.CareTaskRepo.Tasks, Is.Empty);
            Assert.That(h2.HistoryRepo.Histories, Is.Empty);
        });

        var h3 = CareTaskAppHarness.Create();
        var foreignZone = Zone.Create(Guid.NewGuid(), "Zone F", CreatePolygon(107.0, 11.0, 107.1, 11.1));
        h3.ZoneRepo.Zones.Add(foreignZone);
        var foreignRow = PlantingRow.Create(foreignZone.Id, "Row F", CreateLineString(107.01, 11.01, 107.02, 11.02));
        h3.PlantingRowRepo.PlantingRows.Add(foreignRow);

        var missingRowRes = await h3.CreateRoutineHandler().Handle(
            new CreateRoutineCareTaskCommand(
                CareTaskTargetScope.Row, null, Guid.NewGuid(), null, null,
                new DateOnly(2026, 11, 2), CareTaskExecutionMethod.Personal,
                h3.Season.Id, h3.Stage1.Id, null, null, null, null),
            CancellationToken.None);
        var foreignRowRes = await h3.CreateRoutineHandler().Handle(
            new CreateRoutineCareTaskCommand(
                CareTaskTargetScope.Row, null, foreignRow.Id, null, null,
                new DateOnly(2026, 11, 2), CareTaskExecutionMethod.Personal,
                h3.Season.Id, h3.Stage1.Id, null, null, null, null),
            CancellationToken.None);

        var foreignPosition = PlantPosition.Create(foreignRow.Id, 1, CreatePoint(107.015, 11.015));
        var foreignPlant = Plant.Create(foreignPosition.Id, h3.Baseline.VarietyId, h3.SeasonStart, h3.SeasonStart).Value;
        LinkPlantHierarchy(foreignRow, foreignZone, foreignPosition, foreignPlant);
        h3.PlantRepo.Plants.Add(foreignPlant);

        var missingPlantRes = await h3.CreateRoutineHandler().Handle(
            new CreateRoutineCareTaskCommand(
                CareTaskTargetScope.Plant, null, null, Guid.NewGuid(), null,
                new DateOnly(2026, 11, 2), CareTaskExecutionMethod.Personal,
                h3.Season.Id, h3.Stage1.Id, null, null, null, null),
            CancellationToken.None);
        var foreignPlantRes = await h3.CreateRoutineHandler().Handle(
            new CreateRoutineCareTaskCommand(
                CareTaskTargetScope.Plant, null, null, foreignPlant.Id, null,
                new DateOnly(2026, 11, 2), CareTaskExecutionMethod.Personal,
                h3.Season.Id, h3.Stage1.Id, null, null, null, null),
            CancellationToken.None);
        var missingSpecificPlantRes = await h3.CreateRoutineHandler().Handle(
            new CreateRoutineCareTaskCommand(
                CareTaskTargetScope.SpecificPlants, h3.Zone.Id, null, null, [Guid.NewGuid()],
                new DateOnly(2026, 11, 2), CareTaskExecutionMethod.Personal,
                h3.Season.Id, h3.Stage1.Id, null, null, null, null),
            CancellationToken.None);
        var foreignSpecificPlantRes = await h3.CreateRoutineHandler().Handle(
            new CreateRoutineCareTaskCommand(
                CareTaskTargetScope.SpecificPlants, h3.Zone.Id, null, null, [foreignPlant.Id],
                new DateOnly(2026, 11, 2), CareTaskExecutionMethod.Personal,
                h3.Season.Id, h3.Stage1.Id, null, null, null, null),
            CancellationToken.None);

        var foreignItem = InventoryItem.CreateConsumableMaterial(Guid.NewGuid(), "ForeignItem", Guid.NewGuid()).Value;
        h3.InventoryRepo.Items.Add(foreignItem);
        var missingItemRes = await h3.CreateRoutineHandler().Handle(
            new CreateRoutineCareTaskCommand(
                CareTaskTargetScope.Zone, h3.Zone.Id, null, null, null,
                new DateOnly(2026, 11, 2), CareTaskExecutionMethod.Personal,
                h3.Season.Id, h3.Stage1.Id, null, null, null,
                [new PlannedResourceInput { InventoryItemId = Guid.NewGuid(), PlannedQuantity = 1m }]),
            CancellationToken.None);
        var foreignItemRes = await h3.CreateRoutineHandler().Handle(
            new CreateRoutineCareTaskCommand(
                CareTaskTargetScope.Zone, h3.Zone.Id, null, null, null,
                new DateOnly(2026, 11, 2), CareTaskExecutionMethod.Personal,
                h3.Season.Id, h3.Stage1.Id, null, null, null,
                [new PlannedResourceInput { InventoryItemId = foreignItem.Id, PlannedQuantity = 1m }]),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(missingRowRes.IsFailure, Is.True);
            Assert.That(missingRowRes.Error.Code, Is.EqualTo(PlantingRowErrors.NotFoundCode));
            Assert.That(foreignRowRes.IsFailure, Is.True);
            Assert.That(foreignRowRes.Error.Code, Is.EqualTo(PlantingRowErrors.NotFoundCode));
            Assert.That(missingPlantRes.IsFailure, Is.True);
            Assert.That(missingPlantRes.Error.Code, Is.EqualTo(PlantErrors.NotFoundCode));
            Assert.That(foreignPlantRes.IsFailure, Is.True);
            Assert.That(foreignPlantRes.Error.Code, Is.EqualTo(PlantErrors.NotFoundCode));
            Assert.That(missingSpecificPlantRes.IsFailure, Is.True);
            Assert.That(missingSpecificPlantRes.Error.Code, Is.EqualTo(PlantErrors.NotFoundCode));
            Assert.That(foreignSpecificPlantRes.IsFailure, Is.True);
            Assert.That(foreignSpecificPlantRes.Error.Code, Is.EqualTo(PlantErrors.NotFoundCode));
            Assert.That(missingItemRes.IsFailure, Is.True);
            Assert.That(missingItemRes.Error.Code, Is.EqualTo(InventoryItemErrors.NotFoundCode));
            Assert.That(foreignItemRes.IsFailure, Is.True);
            Assert.That(foreignItemRes.Error.Code, Is.EqualTo(InventoryItemErrors.NotFoundCode));
            Assert.That(h3.CareTaskRepo.Tasks, Is.Empty);
            Assert.That(h3.HistoryRepo.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task UT_CTK_012_CreateRoutineCareTask_TargetScopeAndPlantZoneMismatches_ShouldFailWithCrossOrchardTargetAndZeroWrites()
    {
        var harness = CareTaskAppHarness.Create();
        var rowInZone = PlantingRow.Create(harness.Zone.Id, "Row 1", CreateLineString(106.01, 10.01, 106.02, 10.02));
        harness.PlantingRowRepo.PlantingRows.Add(rowInZone);

        var rowWithZonePopulatedResult = await harness.CreateRoutineHandler().Handle(
            new CreateRoutineCareTaskCommand(
                CareTaskTargetScope.Row,
                TargetZoneId: harness.Zone.Id,
                TargetRowId: rowInZone.Id,
                TargetPlantId: null,
                SpecificPlantIds: null,
                new DateOnly(2026, 11, 2),
                CareTaskExecutionMethod.Personal,
                harness.Season.Id,
                harness.Stage1.Id,
                null,
                null,
                null,
                null),
            CancellationToken.None);

        var rowWithoutRowIdResult = await harness.CreateRoutineHandler().Handle(
            new CreateRoutineCareTaskCommand(
                CareTaskTargetScope.Row,
                TargetZoneId: null,
                TargetRowId: null,
                TargetPlantId: null,
                SpecificPlantIds: null,
                new DateOnly(2026, 11, 2),
                CareTaskExecutionMethod.Personal,
                harness.Season.Id,
                harness.Stage1.Id,
                null,
                null,
                null,
                null),
            CancellationToken.None);

        var zoneSouth = Zone.Create(harness.Orchard.Id, "Zone South", CreatePolygon(106.2, 10.2, 106.3, 10.3));
        harness.ZoneRepo.Zones.Add(zoneSouth);
        var rowSouth = PlantingRow.Create(zoneSouth.Id, "Row South", CreateLineString(106.21, 10.21, 106.22, 10.22));
        var posSouth = PlantPosition.Create(rowSouth.Id, 1, CreatePoint(106.215, 10.215));
        var plantInOtherZone = Plant.Create(posSouth.Id, harness.Baseline.VarietyId, harness.SeasonStart, harness.SeasonStart).Value;
        LinkPlantHierarchy(rowSouth, zoneSouth, posSouth, plantInOtherZone);
        harness.PlantRepo.Plants.Add(plantInOtherZone);

        var crossZoneSpecificPlantResult = await harness.CreateRoutineHandler().Handle(
            new CreateRoutineCareTaskCommand(
                CareTaskTargetScope.SpecificPlants,
                TargetZoneId: harness.Zone.Id,
                TargetRowId: null,
                TargetPlantId: null,
                SpecificPlantIds: [plantInOtherZone.Id],
                new DateOnly(2026, 11, 2),
                CareTaskExecutionMethod.Personal,
                harness.Season.Id,
                harness.Stage1.Id,
                null,
                null,
                null,
                null),
            CancellationToken.None);

        var toolSprayer = InventoryItem.CreateReusableTool(harness.Orchard.Id, "ToolSprayer", Guid.NewGuid()).Value;
        Assert.That(toolSprayer.RecordToolPurchase(5, 100000m, harness.UtcNow).IsSuccess, Is.True);
        harness.InventoryRepo.Items.Add(toolSprayer);

        var fractionalToolResult = await harness.CreateRoutineHandler().Handle(
            new CreateRoutineCareTaskCommand(
                CareTaskTargetScope.Zone,
                TargetZoneId: harness.Zone.Id,
                TargetRowId: null,
                TargetPlantId: null,
                SpecificPlantIds: null,
                new DateOnly(2026, 11, 2),
                CareTaskExecutionMethod.Personal,
                harness.Season.Id,
                harness.Stage1.Id,
                null,
                null,
                null,
                [new PlannedResourceInput { InventoryItemId = toolSprayer.Id, PlannedQuantity = 1.5m }]),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(rowWithZonePopulatedResult.IsFailure, Is.True);
            Assert.That(rowWithZonePopulatedResult.Error.Code, Is.EqualTo(CareTaskErrors.CrossOrchardTarget.Code));
            Assert.That(rowWithoutRowIdResult.IsFailure, Is.True);
            Assert.That(rowWithoutRowIdResult.Error.Code, Is.EqualTo(CareTaskErrors.CrossOrchardTarget.Code));
            Assert.That(crossZoneSpecificPlantResult.IsFailure, Is.True);
            Assert.That(crossZoneSpecificPlantResult.Error.Code, Is.EqualTo(CareTaskErrors.CrossOrchardTarget.Code));
            Assert.That(fractionalToolResult.IsFailure, Is.True);
            Assert.That(fractionalToolResult.Error.Code, Is.EqualTo(CareTaskErrors.InvalidResourceQuantity.Code));
            Assert.That(harness.CareTaskRepo.Tasks, Is.Empty);
            Assert.That(harness.HistoryRepo.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task UT_CTK_013_CreateRoutineCareTask_CycleIntervalAdjustmentHistoryAndOneTime_ShouldResolveSnapshot()
    {
        var today = new DateOnly(2026, 11, 1);
        var seasonStart = today.AddDays(-20);
        var utcNow = new DateTimeOffset(2026, 10, 31, 17, 0, 0, TimeSpan.Zero); // 2026-11-01 VN

        var hA = CareTaskAppHarness.Create(seasonStart, utcNow, recurringCycleIntervalDays: 14, recurringUsesDefaultMaterial: false);
        Assert.That(hA.Season.AdjustCarePlan(hA.RecurringAction.Id, "14d", "14d", "Structural 14", today.AddDays(-10), 14).IsSuccess, Is.True);
        Assert.That(hA.Season.AdjustCarePlan(hA.RecurringAction.Id, "14d", "7d", "Structural 7", today.AddDays(-5), 7).IsSuccess, Is.True);
        Assert.That(hA.Season.AdjustCarePlan(hA.RecurringAction.Id, "7d", "Text note", "Text only", today, null).IsSuccess, Is.True);

        hA.RecurringExpectedCare.UpdateDate(today);
        var resA = await hA.CreateRoutineHandler().Handle(
            new CreateRoutineCareTaskCommand(
                CareTaskTargetScope.Zone, hA.Zone.Id, null, null, null,
                today, CareTaskExecutionMethod.Personal,
                hA.Season.Id, hA.Stage1.Id, hA.RecurringExpectedCare.Id, null, null, []),
            CancellationToken.None);

        var hB = CareTaskAppHarness.Create(seasonStart, utcNow, recurringCycleIntervalDays: 14, recurringUsesDefaultMaterial: false);
        Assert.That(hB.Season.AdjustCarePlan(hB.RecurringAction.Id, "14d", "Text note", "Text only", today.AddDays(-3), null).IsSuccess, Is.True);

        hB.RecurringExpectedCare.UpdateDate(today);
        var resB = await hB.CreateRoutineHandler().Handle(
            new CreateRoutineCareTaskCommand(
                CareTaskTargetScope.Zone, hB.Zone.Id, null, null, null,
                today, CareTaskExecutionMethod.Personal,
                hB.Season.Id, hB.Stage1.Id, hB.RecurringExpectedCare.Id, null, null, []),
            CancellationToken.None);

        var hC = CareTaskAppHarness.Create(seasonStart, utcNow, recurringCycleIntervalDays: 14);
        hC.OneTimeExpectedCare.UpdateDate(today);
        var resC = await hC.CreateRoutineHandler().Handle(
            new CreateRoutineCareTaskCommand(
                CareTaskTargetScope.Zone, hC.Zone.Id, null, null, null,
                today, CareTaskExecutionMethod.Personal,
                hC.Season.Id, hC.Stage1.Id, hC.OneTimeExpectedCare.Id, null, null, []),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(resA.IsSuccess, Is.True);
            Assert.That(hA.CareTaskRepo.Tasks[0].CycleIntervalDays, Is.EqualTo(7));
            Assert.That(resB.IsSuccess, Is.True);
            Assert.That(hB.CareTaskRepo.Tasks[0].CycleIntervalDays, Is.EqualTo(14));
            Assert.That(resC.IsSuccess, Is.True);
            Assert.That(hC.CareTaskRepo.Tasks[0].CycleIntervalDays, Is.Null);
        });
    }

    [Test]
    public async Task UT_CTK_014_CreateRoutineCareTask_EffectiveDateUtcPlus7MidnightBoundary_ShouldFilterFutureAdjustments()
    {
        var seasonStart = new DateOnly(2026, 10, 1);

        var atMidnightHarness = CareTaskAppHarness.Create(
            seasonStart,
            new DateTimeOffset(2026, 10, 31, 17, 0, 0, TimeSpan.Zero), // 2026-11-01 00:00 +07:00
            recurringCycleIntervalDays: 14,
            recurringUsesDefaultMaterial: false);
        Assert.That(atMidnightHarness.Season.AdjustCarePlan(atMidnightHarness.RecurringAction.Id, "14d", "10d", "Effective Nov 1", new DateOnly(2026, 11, 1), 10).IsSuccess, Is.True);
        Assert.That(atMidnightHarness.Season.AdjustCarePlan(atMidnightHarness.RecurringAction.Id, "10d", "30d", "Effective Nov 2", new DateOnly(2026, 11, 2), 30).IsSuccess, Is.True);

        atMidnightHarness.RecurringExpectedCare.UpdateDate(new DateOnly(2026, 11, 1));
        var midnightResult = await atMidnightHarness.CreateRoutineHandler().Handle(
            new CreateRoutineCareTaskCommand(
                CareTaskTargetScope.Zone, atMidnightHarness.Zone.Id, null, null, null,
                new DateOnly(2026, 11, 1), CareTaskExecutionMethod.Personal,
                atMidnightHarness.Season.Id, atMidnightHarness.Stage1.Id, atMidnightHarness.RecurringExpectedCare.Id,
                null, null, []),
            CancellationToken.None);

        var beforeMidnightHarness = CareTaskAppHarness.Create(
            seasonStart,
            new DateTimeOffset(2026, 10, 31, 16, 59, 59, TimeSpan.Zero), // 2026-10-31 23:59:59 +07:00
            recurringCycleIntervalDays: 14,
            recurringUsesDefaultMaterial: false);
        Assert.That(beforeMidnightHarness.Season.AdjustCarePlan(beforeMidnightHarness.RecurringAction.Id, "14d", "10d", "Effective Nov 1", new DateOnly(2026, 11, 1), 10).IsSuccess, Is.True);

        beforeMidnightHarness.RecurringExpectedCare.UpdateDate(new DateOnly(2026, 10, 31));
        var beforeMidnightResult = await beforeMidnightHarness.CreateRoutineHandler().Handle(
            new CreateRoutineCareTaskCommand(
                CareTaskTargetScope.Zone, beforeMidnightHarness.Zone.Id, null, null, null,
                new DateOnly(2026, 10, 31), CareTaskExecutionMethod.Personal,
                beforeMidnightHarness.Season.Id, beforeMidnightHarness.Stage1.Id, beforeMidnightHarness.RecurringExpectedCare.Id,
                null, null, []),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(midnightResult.IsSuccess, Is.True);
            Assert.That(atMidnightHarness.CareTaskRepo.Tasks[0].CycleIntervalDays, Is.EqualTo(10));
            Assert.That(atMidnightHarness.TimeProvider.ReadCount, Is.EqualTo(1));

            Assert.That(beforeMidnightResult.IsSuccess, Is.True);
            Assert.That(beforeMidnightHarness.CareTaskRepo.Tasks[0].CycleIntervalDays, Is.EqualTo(14));
            Assert.That(beforeMidnightHarness.TimeProvider.ReadCount, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task UT_CTK_015_CreateRoutineCareTask_InvalidAndAmbiguousAdjustments_ShouldEnforcePrecedenceAndFutureFilter()
    {
        var today = new DateOnly(2026, 11, 1);
        var seasonStart = today.AddDays(-10);
        var utcNow = new DateTimeOffset(2026, 10, 31, 17, 0, 0, TimeSpan.Zero);

        var hNeg = CareTaskAppHarness.Create(seasonStart, utcNow, 14, recurringUsesDefaultMaterial: false);
        AddAdjustment(hNeg.Season.CarePlan!, hNeg.RecurringAction.Id, "14d", "-1d", "Negative", today, -1);
        hNeg.RecurringExpectedCare.UpdateDate(today);
        var negRes = await hNeg.CreateRoutineHandler().Handle(
            new CreateRoutineCareTaskCommand(
                CareTaskTargetScope.Zone, hNeg.Zone.Id, null, null, null,
                today, CareTaskExecutionMethod.Personal,
                hNeg.Season.Id, hNeg.Stage1.Id, hNeg.RecurringExpectedCare.Id, null, null, []),
            CancellationToken.None);

        var hZeroWithPositiveTie = CareTaskAppHarness.Create(seasonStart, utcNow, 14, recurringUsesDefaultMaterial: false);
        AddAdjustment(hZeroWithPositiveTie.Season.CarePlan!, hZeroWithPositiveTie.RecurringAction.Id, "14d", "0d", "Zero", today, 0);
        AddAdjustment(hZeroWithPositiveTie.Season.CarePlan!, hZeroWithPositiveTie.RecurringAction.Id, "14d", "14d", "Positive", today, 14);
        hZeroWithPositiveTie.RecurringExpectedCare.UpdateDate(today);
        var zeroRes = await hZeroWithPositiveTie.CreateRoutineHandler().Handle(
            new CreateRoutineCareTaskCommand(
                CareTaskTargetScope.Zone, hZeroWithPositiveTie.Zone.Id, null, null, null,
                today, CareTaskExecutionMethod.Personal,
                hZeroWithPositiveTie.Season.Id, hZeroWithPositiveTie.Stage1.Id, hZeroWithPositiveTie.RecurringExpectedCare.Id, null, null, []),
            CancellationToken.None);

        var hTie = CareTaskAppHarness.Create(seasonStart, utcNow, 14, recurringUsesDefaultMaterial: false);
        AddAdjustment(hTie.Season.CarePlan!, hTie.RecurringAction.Id, "14d", "14d", "Tie 1", today, 14);
        AddAdjustment(hTie.Season.CarePlan!, hTie.RecurringAction.Id, "14d", "21d", "Tie 2", today, 21);
        hTie.RecurringExpectedCare.UpdateDate(today);
        var tieRes = await hTie.CreateRoutineHandler().Handle(
            new CreateRoutineCareTaskCommand(
                CareTaskTargetScope.Zone, hTie.Zone.Id, null, null, null,
                today, CareTaskExecutionMethod.Personal,
                hTie.Season.Id, hTie.Stage1.Id, hTie.RecurringExpectedCare.Id, null, null, []),
            CancellationToken.None);

        var hFutureInvalid = CareTaskAppHarness.Create(seasonStart, utcNow, 14, recurringUsesDefaultMaterial: false);
        Assert.That(hFutureInvalid.Season.AdjustCarePlan(hFutureInvalid.RecurringAction.Id, "14d", "7d", "Valid today", today, 7).IsSuccess, Is.True);
        AddAdjustment(hFutureInvalid.Season.CarePlan!, hFutureInvalid.RecurringAction.Id, "7d", "0d", "Invalid future", today.AddDays(1), 0);
        hFutureInvalid.RecurringExpectedCare.UpdateDate(today);
        var futureRes = await hFutureInvalid.CreateRoutineHandler().Handle(
            new CreateRoutineCareTaskCommand(
                CareTaskTargetScope.Zone, hFutureInvalid.Zone.Id, null, null, null,
                today, CareTaskExecutionMethod.Personal,
                hFutureInvalid.Season.Id, hFutureInvalid.Stage1.Id, hFutureInvalid.RecurringExpectedCare.Id, null, null, []),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(negRes.IsFailure, Is.True);
            Assert.That(negRes.Error.Code, Is.EqualTo(CareTaskErrors.InvalidStructuralAdjustmentInterval.Code));
            Assert.That(hNeg.CareTaskRepo.Tasks, Is.Empty);
            Assert.That(hNeg.HistoryRepo.Histories, Is.Empty);

            Assert.That(zeroRes.IsFailure, Is.True);
            Assert.That(zeroRes.Error.Code, Is.EqualTo(CareTaskErrors.InvalidStructuralAdjustmentInterval.Code));
            Assert.That(hZeroWithPositiveTie.CareTaskRepo.Tasks, Is.Empty);
            Assert.That(hZeroWithPositiveTie.HistoryRepo.Histories, Is.Empty);

            Assert.That(tieRes.IsFailure, Is.True);
            Assert.That(tieRes.Error.Code, Is.EqualTo(CareTaskErrors.AmbiguousCarePlanAdjustment.Code));
            Assert.That(hTie.CareTaskRepo.Tasks, Is.Empty);
            Assert.That(hTie.HistoryRepo.Histories, Is.Empty);

            Assert.That(futureRes.IsSuccess, Is.True);
            Assert.That(hFutureInvalid.CareTaskRepo.Tasks[0].CycleIntervalDays, Is.EqualTo(7));
        });
    }

    [Test]
    public void UT_CTK_016_CreateRoutineCareTaskValidator_EmptyScopeIdsAndEmptySpecificPlants_ShouldFail()
    {
        var validator = new CreateRoutineCareTaskCommandValidator();
        var executionDate = new DateOnly(2026, 11, 10);
        var seasonId = Guid.NewGuid();
        var stageId = Guid.NewGuid();

        var zoneEmpty = validator.TestValidate(new CreateRoutineCareTaskCommand(
            CareTaskTargetScope.Zone, Guid.Empty, null, null, null, executionDate, CareTaskExecutionMethod.Personal, seasonId, stageId, null, null, null, null));
        var rowEmpty = validator.TestValidate(new CreateRoutineCareTaskCommand(
            CareTaskTargetScope.Row, null, Guid.Empty, null, null, executionDate, CareTaskExecutionMethod.Personal, seasonId, stageId, null, null, null, null));
        var plantEmpty = validator.TestValidate(new CreateRoutineCareTaskCommand(
            CareTaskTargetScope.Plant, null, null, Guid.Empty, null, executionDate, CareTaskExecutionMethod.Personal, seasonId, stageId, null, null, null, null));
        var specificZoneEmpty = validator.TestValidate(new CreateRoutineCareTaskCommand(
            CareTaskTargetScope.SpecificPlants, Guid.Empty, null, null, [Guid.NewGuid()], executionDate, CareTaskExecutionMethod.Personal, seasonId, stageId, null, null, null, null));
        var specificPlantsEmptyList = validator.TestValidate(new CreateRoutineCareTaskCommand(
            CareTaskTargetScope.SpecificPlants, Guid.NewGuid(), null, null, [], executionDate, CareTaskExecutionMethod.Personal, seasonId, stageId, null, null, null, null));

        Assert.Multiple(() =>
        {
            zoneEmpty.ShouldHaveValidationErrorFor(x => x.TargetZoneId).WithErrorCode(CareTaskValidationCodes.TargetZoneIdRequired);
            rowEmpty.ShouldHaveValidationErrorFor(x => x.TargetRowId).WithErrorCode(CareTaskValidationCodes.TargetRowIdRequired);
            plantEmpty.ShouldHaveValidationErrorFor(x => x.TargetPlantId).WithErrorCode(CareTaskValidationCodes.TargetPlantIdRequired);
            specificZoneEmpty.ShouldHaveValidationErrorFor(x => x.TargetZoneId).WithErrorCode(CareTaskValidationCodes.TargetZoneIdRequired);
            specificPlantsEmptyList.ShouldHaveValidationErrorFor(x => x.SpecificPlantIds).WithErrorCode(CareTaskValidationCodes.SpecificPlantIdsRequired);
        });
    }

    [Test]
    public void UT_CTK_017_CreateRoutineCareTaskValidator_PlannedResourcesAndBoundaryLimits_ShouldValidateAccurately()
    {
        var validator = new CreateRoutineCareTaskCommandValidator();
        var zoneId = Guid.NewGuid();
        var seasonId = Guid.NewGuid();
        var stageId = Guid.NewGuid();
        var executionDate = new DateOnly(2026, 11, 10);

        var nullElementResult = validator.TestValidate(new CreateRoutineCareTaskCommand(
            CareTaskTargetScope.Zone, zoneId, null, null, null, executionDate, CareTaskExecutionMethod.Personal, seasonId, stageId, null, null, null,
            _nullElementPlannedResources));
        nullElementResult.ShouldHaveValidationErrorFor("PlannedResources[0]")
            .WithErrorCode(CareTaskValidationCodes.PlannedResourcesElementRequired);

        var emptyItemIdResult = validator.TestValidate(new CreateRoutineCareTaskCommand(
            CareTaskTargetScope.Zone, zoneId, null, null, null, executionDate, CareTaskExecutionMethod.Personal, seasonId, stageId, null, null, null,
            [new PlannedResourceInput { InventoryItemId = Guid.Empty, PlannedQuantity = 1m }]));
        emptyItemIdResult.ShouldHaveValidationErrorFor("PlannedResources[0]")
            .WithErrorCode(CareTaskValidationCodes.PlannedResourcesItemIdRequired);

        var zeroQtyResult = validator.TestValidate(new CreateRoutineCareTaskCommand(
            CareTaskTargetScope.Zone, zoneId, null, null, null, executionDate, CareTaskExecutionMethod.Personal, seasonId, stageId, null, null, null,
            [new PlannedResourceInput { InventoryItemId = Guid.NewGuid(), PlannedQuantity = 0m }]));
        zeroQtyResult.ShouldHaveValidationErrorFor("PlannedResources[0]")
            .WithErrorCode(CareTaskValidationCodes.PlannedResourcesInvalidQuantity);

        var negativeQtyResult = validator.TestValidate(new CreateRoutineCareTaskCommand(
            CareTaskTargetScope.Zone, zoneId, null, null, null, executionDate, CareTaskExecutionMethod.Personal, seasonId, stageId, null, null, null,
            [new PlannedResourceInput { InventoryItemId = Guid.NewGuid(), PlannedQuantity = -1m }]));
        negativeQtyResult.ShouldHaveValidationErrorFor("PlannedResources[0]")
            .WithErrorCode(CareTaskValidationCodes.PlannedResourcesInvalidQuantity);

        var validBoundaryResult = validator.TestValidate(new CreateRoutineCareTaskCommand(
            CareTaskTargetScope.Zone,
            zoneId,
            null,
            null,
            null,
            executionDate,
            CareTaskExecutionMethod.Personal,
            seasonId,
            stageId,
            null,
            WorkInstructions: new string('W', 2000),
            Notes: new string('N', 1000),
            PlannedResources: [new PlannedResourceInput { InventoryItemId = Guid.NewGuid(), PlannedQuantity = 0.0001m }]));
        validBoundaryResult.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public async Task UT_CTK_020_UpdateCareTaskDetails_WhitespaceNormalizationResourceSwapAndChangeHistory_ShouldSucceed()
    {
        var harness = CareTaskAppHarness.Create();
        var task = harness.AddRoutineTask();

        var toolSprayer = InventoryItem.CreateReusableTool(harness.Orchard.Id, "ToolSprayer", Guid.NewGuid()).Value;
        Assert.That(toolSprayer.RecordToolPurchase(3, 100000m, harness.UtcNow).IsSuccess, Is.True);
        harness.InventoryRepo.Items.Add(toolSprayer);

        var materialFertilizer = InventoryItem.CreateConsumableMaterial(harness.Orchard.Id, "MaterialFertilizer", Guid.NewGuid()).Value;
        Assert.That(materialFertilizer.RecordStockReceipt(20m, 10000m, harness.UtcNow).IsSuccess, Is.True);
        harness.InventoryRepo.Items.Add(materialFertilizer);

        var toolPruner = InventoryItem.CreateReusableTool(harness.Orchard.Id, "ToolPruner", Guid.NewGuid()).Value;
        Assert.That(toolPruner.RecordToolPurchase(2, 50000m, harness.UtcNow).IsSuccess, Is.True);
        harness.InventoryRepo.Items.Add(toolPruner);

        Assert.That(task.AddPlannedResource(toolSprayer, 1m, harness.UtcNow).IsSuccess, Is.True);
        Assert.That(task.AddPlannedResource(materialFertilizer, 3m, harness.UtcNow).IsSuccess, Is.True);

        var result = await harness.CreateUpdateDetailsHandler().Handle(
            new UpdateCareTaskDetailsCommand(
                task.Id,
                WorkInstructions: "   ",
                Notes: "   ",
                CareTaskExecutionMethod.Worker,
                PlannedResources:
                [
                    new PlannedResourceInput { InventoryItemId = materialFertilizer.Id, PlannedQuantity = 4m },
                    new PlannedResourceInput { InventoryItemId = toolPruner.Id, PlannedQuantity = 1m }
                ],
                _validRowVersionBase64),
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(harness.HistoryRepo.Histories, Has.Count.EqualTo(1));
        var history = harness.HistoryRepo.Histories[0];
        Assert.Multiple(() =>
        {
            Assert.That(task.WorkInstructions, Is.Null);
            Assert.That(task.Notes, Is.Null);
            Assert.That(task.ExecutionMethod, Is.EqualTo(CareTaskExecutionMethod.Worker));
            Assert.That(task.Resources, Has.Count.EqualTo(2));
            Assert.That(toolSprayer.ReservedQuantity, Is.EqualTo(0m));
            Assert.That(toolSprayer.AvailableQuantity, Is.EqualTo(3m));
            Assert.That(materialFertilizer.ReservedQuantity, Is.EqualTo(4m));
            Assert.That(toolPruner.ReservedQuantity, Is.EqualTo(1m));

            Assert.That(history.Action, Is.EqualTo("Update"));
            Assert.That(history.ChangedFields, Is.EqualTo("WorkInstructions,Notes,ExecutionMethod,Resources"));
            Assert.That(history.OldValues, Is.Null);
            Assert.That(history.NewValues, Is.EqualTo("{\"ExecutionMethod\":\"Worker\"}"));
            Assert.That(history.ClientIp, Is.EqualTo("192.168.1.100"));
        });
    }

    [Test]
    public async Task UT_CTK_021_UpdateCareTaskDetails_MalformedTokenTerminalStatusesAndMissingItem_ShouldFailWithZeroHistory()
    {
        var harness = CareTaskAppHarness.Create();
        var scheduledTask = harness.AddRoutineTask();

        var malformedResult = await harness.CreateUpdateDetailsHandler().Handle(
            new UpdateCareTaskDetailsCommand(scheduledTask.Id, "New", "New", CareTaskExecutionMethod.Worker, null, "bad!"),
            CancellationToken.None);

        var foreignResult = await harness.CreateUpdateDetailsHandler(new FakeCurrentUser(Guid.NewGuid())).Handle(
            new UpdateCareTaskDetailsCommand(scheduledTask.Id, "New", "New", CareTaskExecutionMethod.Worker, null, _validRowVersionBase64),
            CancellationToken.None);

        var inProgressTask = harness.AddRoutineTask();
        Assert.That(inProgressTask.Start(harness.UtcNow).IsSuccess, Is.True);
        var inProgressResult = await harness.CreateUpdateDetailsHandler().Handle(
            new UpdateCareTaskDetailsCommand(inProgressTask.Id, "New", "New", CareTaskExecutionMethod.Worker, null, _validRowVersionBase64),
            CancellationToken.None);

        var completedTask = harness.AddRoutineTask();
        Assert.That(completedTask.Start(harness.UtcNow).IsSuccess, Is.True);
        Assert.That(completedTask.ReportCompletion(harness.UtcNow.AddHours(1), [Guid.NewGuid()], "Done").IsSuccess, Is.True);
        var completedResult = await harness.CreateUpdateDetailsHandler().Handle(
            new UpdateCareTaskDetailsCommand(completedTask.Id, "New", "New", CareTaskExecutionMethod.Worker, null, _validRowVersionBase64),
            CancellationToken.None);

        var verifiedTask = harness.AddRoutineTask();
        Assert.That(verifiedTask.Start(harness.UtcNow).IsSuccess, Is.True);
        Assert.That(verifiedTask.ReportCompletion(harness.UtcNow.AddHours(1), [Guid.NewGuid()], "Done").IsSuccess, Is.True);
        Assert.That(verifiedTask.Verify(harness.OwnerId, harness.OwnerId, harness.UtcNow.AddHours(2)).IsSuccess, Is.True);
        var verifiedResult = await harness.CreateUpdateDetailsHandler().Handle(
            new UpdateCareTaskDetailsCommand(verifiedTask.Id, "New", "New", CareTaskExecutionMethod.Worker, null, _validRowVersionBase64),
            CancellationToken.None);

        var cancelledTask = harness.AddRoutineTask();
        Assert.That(cancelledTask.Cancel("Cancelled", harness.UtcNow).IsSuccess, Is.True);
        var cancelledResult = await harness.CreateUpdateDetailsHandler().Handle(
            new UpdateCareTaskDetailsCommand(cancelledTask.Id, "New", "New", CareTaskExecutionMethod.Worker, null, _validRowVersionBase64),
            CancellationToken.None);

        var missingItemTask = harness.AddRoutineTask();
        var missingItemResult = await harness.CreateUpdateDetailsHandler().Handle(
            new UpdateCareTaskDetailsCommand(
                missingItemTask.Id,
                "Keep",
                "Keep",
                CareTaskExecutionMethod.Personal,
                [new PlannedResourceInput { InventoryItemId = Guid.NewGuid(), PlannedQuantity = 2m }],
                _validRowVersionBase64),
            CancellationToken.None);

        var foreignItem = InventoryItem.CreateConsumableMaterial(Guid.NewGuid(), "ForeignItem", Guid.NewGuid()).Value;
        harness.InventoryRepo.Items.Add(foreignItem);
        var foreignItemResult = await harness.CreateUpdateDetailsHandler().Handle(
            new UpdateCareTaskDetailsCommand(
                missingItemTask.Id,
                "Keep",
                "Keep",
                CareTaskExecutionMethod.Personal,
                [new PlannedResourceInput { InventoryItemId = foreignItem.Id, PlannedQuantity = 2m }],
                _validRowVersionBase64),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(malformedResult.IsFailure, Is.True);
            Assert.That(malformedResult.Error.Code, Is.EqualTo(CommonErrors.ConcurrencyConflict.Code));
            Assert.That(foreignResult.IsFailure, Is.True);
            Assert.That(foreignResult.Error.Code, Is.EqualTo(CareTaskErrors.NotFoundCode));
            Assert.That(scheduledTask.WorkInstructions, Is.EqualTo("Initial instructions"));

            Assert.That(inProgressResult.IsFailure, Is.True);
            Assert.That(inProgressResult.Error.Code, Is.EqualTo(CareTaskErrors.DetailsLockedAfterStart.Code));
            Assert.That(completedResult.IsFailure, Is.True);
            Assert.That(completedResult.Error.Code, Is.EqualTo(CareTaskErrors.DetailsLockedAfterStart.Code));
            Assert.That(verifiedResult.IsFailure, Is.True);
            Assert.That(verifiedResult.Error.Code, Is.EqualTo(CareTaskErrors.DetailsLockedAfterStart.Code));
            Assert.That(cancelledResult.IsFailure, Is.True);
            Assert.That(cancelledResult.Error.Code, Is.EqualTo(CareTaskErrors.DetailsLockedAfterStart.Code));

            Assert.That(missingItemResult.IsFailure, Is.True);
            Assert.That(missingItemResult.Error.Code, Is.EqualTo(InventoryItemErrors.NotFoundCode));
            Assert.That(foreignItemResult.IsFailure, Is.True);
            Assert.That(foreignItemResult.Error.Code, Is.EqualTo(InventoryItemErrors.NotFoundCode));
            Assert.That(missingItemTask.Resources, Is.Empty);
            Assert.That(harness.HistoryRepo.Histories, Is.Empty);
        });
    }

    [Test]
    public void UT_CTK_022_UpdateCareTaskDetailsValidator_WhitespaceRowVersionResourceElementsAndBoundaries_ShouldValidate()
    {
        var validator = new UpdateCareTaskDetailsCommandValidator();
        var taskId = Guid.NewGuid();

        var emptyRowVersionResult = validator.TestValidate(new UpdateCareTaskDetailsCommand(
            taskId, null, null, CareTaskExecutionMethod.Personal, null, string.Empty));
        AssertRowVersionBlankEmitsRequiredAndInvalid(emptyRowVersionResult, nameof(UpdateCareTaskDetailsCommand.RowVersion));

        var whitespaceRowVersionResult = validator.TestValidate(new UpdateCareTaskDetailsCommand(
            taskId, null, null, CareTaskExecutionMethod.Personal, null, "   "));
        AssertRowVersionBlankEmitsRequiredAndInvalid(whitespaceRowVersionResult, nameof(UpdateCareTaskDetailsCommand.RowVersion));

        var fourByteRowVersionResult = validator.TestValidate(new UpdateCareTaskDetailsCommand(
            taskId, null, null, CareTaskExecutionMethod.Personal, null, "AQIDBA=="));
        fourByteRowVersionResult.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(CareTaskValidationCodes.RowVersionInvalid);

        var nullElementResult = validator.TestValidate(new UpdateCareTaskDetailsCommand(
            taskId, null, null, CareTaskExecutionMethod.Personal, _nullElementPlannedResources, _validRowVersionBase64));
        nullElementResult.ShouldHaveValidationErrorFor("PlannedResources[0]")
            .WithErrorCode(CareTaskValidationCodes.PlannedResourcesElementRequired);

        var emptyItemResult = validator.TestValidate(new UpdateCareTaskDetailsCommand(
            taskId, null, null, CareTaskExecutionMethod.Personal,
            [new PlannedResourceInput { InventoryItemId = Guid.Empty, PlannedQuantity = 1m }],
            _validRowVersionBase64));
        emptyItemResult.ShouldHaveValidationErrorFor("PlannedResources[0]")
            .WithErrorCode(CareTaskValidationCodes.PlannedResourcesItemIdRequired);

        var zeroQtyResult = validator.TestValidate(new UpdateCareTaskDetailsCommand(
            taskId, null, null, CareTaskExecutionMethod.Personal,
            [new PlannedResourceInput { InventoryItemId = Guid.NewGuid(), PlannedQuantity = 0m }],
            _validRowVersionBase64));
        zeroQtyResult.ShouldHaveValidationErrorFor("PlannedResources[0]")
            .WithErrorCode(CareTaskValidationCodes.PlannedResourcesInvalidQuantity);

        var negativeQtyResult = validator.TestValidate(new UpdateCareTaskDetailsCommand(
            taskId, null, null, CareTaskExecutionMethod.Personal,
            [new PlannedResourceInput { InventoryItemId = Guid.NewGuid(), PlannedQuantity = -1m }],
            _validRowVersionBase64));
        negativeQtyResult.ShouldHaveValidationErrorFor("PlannedResources[0]")
            .WithErrorCode(CareTaskValidationCodes.PlannedResourcesInvalidQuantity);

        var validBoundaryResult = validator.TestValidate(new UpdateCareTaskDetailsCommand(
            taskId,
            WorkInstructions: new string('W', 2000),
            Notes: new string('N', 1000),
            CareTaskExecutionMethod.Personal,
            [new PlannedResourceInput { InventoryItemId = Guid.NewGuid(), PlannedQuantity = 0.0001m }],
            _validRowVersionBase64));
        validBoundaryResult.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public async Task UT_CTK_023_UpdateCareTaskNotes_TrimmingClearingAndHistoryPayload_ShouldSerializeOldAndNewValues()
    {
        var harness = CareTaskAppHarness.Create();
        var scheduledTask = harness.AddRoutineTask(notes: "Old note");

        var trimResult = await harness.CreateUpdateNotesHandler().Handle(
            new UpdateCareTaskNotesCommand(scheduledTask.Id, "  Updated note  ", _validRowVersionBase64),
            CancellationToken.None);

        Assert.That(trimResult.IsSuccess, Is.True);
        Assert.That(harness.HistoryRepo.Histories, Has.Count.EqualTo(1));
        var h1 = harness.HistoryRepo.Histories[0];
        Assert.Multiple(() =>
        {
            Assert.That(scheduledTask.Notes, Is.EqualTo("Updated note"));
            Assert.That(trimResult.Value.Notes, Is.EqualTo("Updated note"));
            Assert.That(h1.Action, Is.EqualTo("Update"));
            Assert.That(h1.ChangedFields, Is.EqualTo("Notes"));
            Assert.That(h1.OldValues, Is.EqualTo("{\"Notes\":\"Old note\"}"));
            Assert.That(h1.NewValues, Is.EqualTo("{\"Notes\":\"Updated note\"}"));
            Assert.That(h1.ClientIp, Is.EqualTo("192.168.1.100"));
        });

        var inProgressWhitespaceTask = harness.AddRoutineTask(notes: "Old note");
        Assert.That(inProgressWhitespaceTask.Start(harness.UtcNow).IsSuccess, Is.True);
        var clearByWhitespace = await harness.CreateUpdateNotesHandler().Handle(
            new UpdateCareTaskNotesCommand(inProgressWhitespaceTask.Id, "   ", _validRowVersionBase64),
            CancellationToken.None);

        Assert.That(clearByWhitespace.IsSuccess, Is.True);
        Assert.That(harness.HistoryRepo.Histories, Has.Count.EqualTo(2));
        var h2 = harness.HistoryRepo.Histories[1];
        Assert.Multiple(() =>
        {
            Assert.That(inProgressWhitespaceTask.Notes, Is.Null);
            Assert.That(clearByWhitespace.Value.Notes, Is.Null);
            Assert.That(h2.OldValues, Is.EqualTo("{\"Notes\":\"Old note\"}"));
            Assert.That(h2.NewValues, Is.Null);
        });

        var inProgressNullTask = harness.AddRoutineTask(notes: "Old note");
        Assert.That(inProgressNullTask.Start(harness.UtcNow).IsSuccess, Is.True);
        var clearByNull = await harness.CreateUpdateNotesHandler().Handle(
            new UpdateCareTaskNotesCommand(inProgressNullTask.Id, null, _validRowVersionBase64),
            CancellationToken.None);

        Assert.That(clearByNull.IsSuccess, Is.True);
        Assert.That(harness.HistoryRepo.Histories, Has.Count.EqualTo(3));
        var h3 = harness.HistoryRepo.Histories[2];
        Assert.Multiple(() =>
        {
            Assert.That(inProgressNullTask.Notes, Is.Null);
            Assert.That(h3.OldValues, Is.EqualTo("{\"Notes\":\"Old note\"}"));
            Assert.That(h3.NewValues, Is.Null);
        });
    }

    [Test]
    public async Task UT_CTK_024_UpdateCareTaskNotes_HandlerAndValidatorGuards_ShouldRejectInvalidRequestsAndPreserveState()
    {
        var harness = CareTaskAppHarness.Create();
        var scheduledTask = harness.AddRoutineTask(notes: "Original note");

        var malformedResult = await harness.CreateUpdateNotesHandler().Handle(
            new UpdateCareTaskNotesCommand(scheduledTask.Id, "Blocked", "bad!"),
            CancellationToken.None);

        var missingResult = await harness.CreateUpdateNotesHandler().Handle(
            new UpdateCareTaskNotesCommand(Guid.NewGuid(), "Blocked", _validRowVersionBase64),
            CancellationToken.None);

        var foreignResult = await harness.CreateUpdateNotesHandler(new FakeCurrentUser(Guid.NewGuid())).Handle(
            new UpdateCareTaskNotesCommand(scheduledTask.Id, "Blocked", _validRowVersionBase64),
            CancellationToken.None);

        var completedTask = harness.AddRoutineTask(notes: "Completed note");
        Assert.That(completedTask.Start(harness.UtcNow).IsSuccess, Is.True);
        Assert.That(completedTask.ReportCompletion(harness.UtcNow.AddHours(1), [Guid.NewGuid()], "Done").IsSuccess, Is.True);
        var completedResult = await harness.CreateUpdateNotesHandler().Handle(
            new UpdateCareTaskNotesCommand(completedTask.Id, "Blocked", _validRowVersionBase64),
            CancellationToken.None);

        var verifiedTask = harness.AddRoutineTask(notes: "Verified note");
        Assert.That(verifiedTask.Start(harness.UtcNow).IsSuccess, Is.True);
        Assert.That(verifiedTask.ReportCompletion(harness.UtcNow.AddHours(1), [Guid.NewGuid()], "Done").IsSuccess, Is.True);
        Assert.That(verifiedTask.Verify(harness.OwnerId, harness.OwnerId, harness.UtcNow.AddHours(2)).IsSuccess, Is.True);
        var verifiedResult = await harness.CreateUpdateNotesHandler().Handle(
            new UpdateCareTaskNotesCommand(verifiedTask.Id, "Blocked", _validRowVersionBase64),
            CancellationToken.None);

        var cancelledTask = harness.AddRoutineTask(notes: "Cancelled note");
        Assert.That(cancelledTask.Cancel("Cancelled", harness.UtcNow).IsSuccess, Is.True);
        var cancelledResult = await harness.CreateUpdateNotesHandler().Handle(
            new UpdateCareTaskNotesCommand(cancelledTask.Id, "Blocked", _validRowVersionBase64),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(malformedResult.IsFailure, Is.True);
            Assert.That(malformedResult.Error.Code, Is.EqualTo(CommonErrors.ConcurrencyConflict.Code));
            Assert.That(scheduledTask.Notes, Is.EqualTo("Original note"));

            Assert.That(missingResult.IsFailure, Is.True);
            Assert.That(missingResult.Error.Code, Is.EqualTo(CareTaskErrors.NotFoundCode));
            Assert.That(foreignResult.IsFailure, Is.True);
            Assert.That(foreignResult.Error.Code, Is.EqualTo(CareTaskErrors.NotFoundCode));

            Assert.That(completedResult.IsFailure, Is.True);
            Assert.That(completedResult.Error.Code, Is.EqualTo(CareTaskErrors.InvalidStatusTransition.Code));
            Assert.That(completedTask.Notes, Is.EqualTo("Completed note"));

            Assert.That(verifiedResult.IsFailure, Is.True);
            Assert.That(verifiedResult.Error.Code, Is.EqualTo(CareTaskErrors.InvalidStatusTransition.Code));
            Assert.That(verifiedTask.Notes, Is.EqualTo("Verified note"));

            Assert.That(cancelledResult.IsFailure, Is.True);
            Assert.That(cancelledResult.Error.Code, Is.EqualTo(CareTaskErrors.InvalidStatusTransition.Code));
            Assert.That(cancelledTask.Notes, Is.EqualTo("Cancelled note"));

            Assert.That(harness.HistoryRepo.Histories, Is.Empty);
        });

        var validator = new UpdateCareTaskNotesCommandValidator();
        var whitespaceRowVersionResult = validator.TestValidate(new UpdateCareTaskNotesCommand(Guid.NewGuid(), null, "   "));
        AssertRowVersionBlankEmitsRequiredAndInvalid(whitespaceRowVersionResult, nameof(UpdateCareTaskNotesCommand.RowVersion));

        var validValidatorResult = validator.TestValidate(new UpdateCareTaskNotesCommand(Guid.NewGuid(), new string('N', 1000), _validRowVersionBase64));
        validValidatorResult.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public async Task UT_CTK_025_RescheduleCareTask_SameDayAndFuture_ShouldReadClockTwiceAndRecordHistory()
    {
        var todayInVietnam = new DateOnly(2026, 11, 1);
        var sameDayHarness = CareTaskAppHarness.Create(
            new DateOnly(2026, 10, 1),
            new DateTimeOffset(2026, 10, 31, 17, 0, 0, TimeSpan.Zero));
        var task = sameDayHarness.AddRoutineTask(executionDate: todayInVietnam.AddDays(2), cycleIntervalDays: 14);

        var sameDayResult = await sameDayHarness.CreateRescheduleHandler().Handle(
            new RescheduleCareTaskCommand(task.Id, todayInVietnam, "Heavy rain forecast", _validRowVersionBase64),
            CancellationToken.None);

        Assert.That(sameDayResult.IsSuccess, Is.True);
        Assert.That(sameDayHarness.HistoryRepo.Histories, Has.Count.EqualTo(1));
        var h = sameDayHarness.HistoryRepo.Histories[0];
        var expectedOldValues = string.Format(
            CultureInfo.InvariantCulture,
            "{{\"ExecutionDate\":\"{0}\"}}",
            todayInVietnam.AddDays(2).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        var expectedNewValues = string.Format(
            CultureInfo.InvariantCulture,
            "{{\"ExecutionDate\":\"{0}\"}}",
            todayInVietnam.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

        Assert.Multiple(() =>
        {
            Assert.That(task.ExecutionDate, Is.EqualTo(todayInVietnam));
            Assert.That(sameDayResult.Value.ExecutionDate, Is.EqualTo(todayInVietnam));
            Assert.That(task.CycleIntervalDays, Is.EqualTo(14));
            Assert.That(sameDayHarness.TimeProvider.ReadCount, Is.EqualTo(2));
            Assert.That(h.ChangedFields, Is.EqualTo("ExecutionDate"));
            Assert.That(h.OldValues, Is.EqualTo(expectedOldValues));
            Assert.That(h.NewValues, Is.EqualTo(expectedNewValues));
            Assert.That(h.Reason, Is.EqualTo("Heavy rain forecast"));
            Assert.That(h.ClientIp, Is.EqualTo("192.168.1.100"));
        });

        var futureHarness = CareTaskAppHarness.Create(
            new DateOnly(2026, 10, 1),
            new DateTimeOffset(2026, 10, 31, 17, 0, 0, TimeSpan.Zero));
        var futureTask = futureHarness.AddRoutineTask(executionDate: todayInVietnam.AddDays(2), cycleIntervalDays: 14);
        var targetDate = todayInVietnam.AddDays(5);

        var futureResult = await futureHarness.CreateRescheduleHandler().Handle(
            new RescheduleCareTaskCommand(futureTask.Id, targetDate, "Heavy rain forecast", _validRowVersionBase64),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(futureResult.IsSuccess, Is.True);
            Assert.That(futureTask.ExecutionDate, Is.EqualTo(targetDate));
            Assert.That(futureTask.CycleIntervalDays, Is.EqualTo(14));
            Assert.That(futureHarness.TimeProvider.ReadCount, Is.EqualTo(2));
            Assert.That(futureHarness.HistoryRepo.Histories, Has.Count.EqualTo(1));
            Assert.That(futureHarness.HistoryRepo.Histories[0].OldValues, Is.EqualTo(expectedOldValues));
        });
    }

    [Test]
    public async Task UT_CTK_026_RescheduleCareTask_MalformedTokenForeignAndNonScheduledStatuses_ShouldFailWithZeroHistory()
    {
        var todayInVietnam = new DateOnly(2026, 11, 1);
        var harness = CareTaskAppHarness.Create(
            new DateOnly(2026, 10, 1),
            new DateTimeOffset(2026, 10, 31, 17, 0, 0, TimeSpan.Zero));

        var initialDate = todayInVietnam.AddDays(2);
        var scheduledTask = harness.AddRoutineTask(executionDate: initialDate);

        var malformedResult = await harness.CreateRescheduleHandler().Handle(
            new RescheduleCareTaskCommand(scheduledTask.Id, todayInVietnam.AddDays(4), "Reason", "bad!"),
            CancellationToken.None);

        var staleResult = await harness.CreateRescheduleHandler().Handle(
            new RescheduleCareTaskCommand(scheduledTask.Id, todayInVietnam.AddDays(4), "Reason", _staleRowVersionBase64),
            CancellationToken.None);

        var foreignResult = await harness.CreateRescheduleHandler(new FakeCurrentUser(Guid.NewGuid())).Handle(
            new RescheduleCareTaskCommand(scheduledTask.Id, todayInVietnam.AddDays(4), "Reason", _validRowVersionBase64),
            CancellationToken.None);

        var pastDateResult = await harness.CreateRescheduleHandler().Handle(
            new RescheduleCareTaskCommand(scheduledTask.Id, todayInVietnam.AddDays(-1), "Reason", _validRowVersionBase64),
            CancellationToken.None);

        var inProgressTask = harness.AddRoutineTask(executionDate: initialDate);
        Assert.That(inProgressTask.Start(harness.UtcNow).IsSuccess, Is.True);
        var inProgressResult = await harness.CreateRescheduleHandler().Handle(
            new RescheduleCareTaskCommand(inProgressTask.Id, todayInVietnam.AddDays(4), "Reason", _validRowVersionBase64),
            CancellationToken.None);

        var completedTask = harness.AddRoutineTask(executionDate: initialDate);
        Assert.That(completedTask.Start(harness.UtcNow).IsSuccess, Is.True);
        Assert.That(completedTask.ReportCompletion(harness.UtcNow.AddHours(1), [Guid.NewGuid()], "Done").IsSuccess, Is.True);
        var completedResult = await harness.CreateRescheduleHandler().Handle(
            new RescheduleCareTaskCommand(completedTask.Id, todayInVietnam.AddDays(4), "Reason", _validRowVersionBase64),
            CancellationToken.None);

        var verifiedTask = harness.AddRoutineTask(executionDate: initialDate);
        Assert.That(verifiedTask.Start(harness.UtcNow).IsSuccess, Is.True);
        Assert.That(verifiedTask.ReportCompletion(harness.UtcNow.AddHours(1), [Guid.NewGuid()], "Done").IsSuccess, Is.True);
        Assert.That(verifiedTask.Verify(harness.OwnerId, harness.OwnerId, harness.UtcNow.AddHours(2)).IsSuccess, Is.True);
        var verifiedResult = await harness.CreateRescheduleHandler().Handle(
            new RescheduleCareTaskCommand(verifiedTask.Id, todayInVietnam.AddDays(4), "Reason", _validRowVersionBase64),
            CancellationToken.None);

        var cancelledTask = harness.AddRoutineTask(executionDate: initialDate);
        Assert.That(cancelledTask.Cancel("Cancelled", harness.UtcNow).IsSuccess, Is.True);
        var cancelledResult = await harness.CreateRescheduleHandler().Handle(
            new RescheduleCareTaskCommand(cancelledTask.Id, todayInVietnam.AddDays(4), "Reason", _validRowVersionBase64),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(malformedResult.IsFailure, Is.True);
            Assert.That(malformedResult.Error.Code, Is.EqualTo(CommonErrors.ConcurrencyConflict.Code));
            Assert.That(staleResult.IsFailure, Is.True);
            Assert.That(staleResult.Error.Code, Is.EqualTo(CommonErrors.ConcurrencyConflict.Code));
            Assert.That(foreignResult.IsFailure, Is.True);
            Assert.That(foreignResult.Error.Code, Is.EqualTo(CareTaskErrors.NotFoundCode));
            Assert.That(pastDateResult.IsFailure, Is.True);
            Assert.That(pastDateResult.Error.Code, Is.EqualTo(CareTaskErrors.PastExecutionDateNotAllowed.Code));

            Assert.That(inProgressResult.IsFailure, Is.True);
            Assert.That(inProgressResult.Error.Code, Is.EqualTo(CareTaskErrors.DetailsLockedAfterStart.Code));
            Assert.That(completedResult.IsFailure, Is.True);
            Assert.That(completedResult.Error.Code, Is.EqualTo(CareTaskErrors.DetailsLockedAfterStart.Code));
            Assert.That(verifiedResult.IsFailure, Is.True);
            Assert.That(verifiedResult.Error.Code, Is.EqualTo(CareTaskErrors.DetailsLockedAfterStart.Code));
            Assert.That(cancelledResult.IsFailure, Is.True);
            Assert.That(cancelledResult.Error.Code, Is.EqualTo(CareTaskErrors.DetailsLockedAfterStart.Code));

            Assert.That(scheduledTask.ExecutionDate, Is.EqualTo(initialDate));
            Assert.That(inProgressTask.ExecutionDate, Is.EqualTo(initialDate));
            Assert.That(completedTask.ExecutionDate, Is.EqualTo(initialDate));
            Assert.That(verifiedTask.ExecutionDate, Is.EqualTo(initialDate));
            Assert.That(cancelledTask.ExecutionDate, Is.EqualTo(initialDate));
            Assert.That(harness.HistoryRepo.Histories, Is.Empty);
        });
    }

    [Test]
    public void UT_CTK_027_RescheduleCareTaskValidator_RowVersionAndReasonBoundaries_ShouldEnforce500CharLimit()
    {
        var validator = new RescheduleCareTaskCommandValidator();
        var taskId = Guid.NewGuid();
        var targetDate = new DateOnly(2026, 11, 15);

        var emptyRowVersion = validator.TestValidate(new RescheduleCareTaskCommand(taskId, targetDate, null, string.Empty));
        AssertRowVersionBlankEmitsRequiredAndInvalid(emptyRowVersion, nameof(RescheduleCareTaskCommand.RowVersion));

        var whitespaceRowVersion = validator.TestValidate(new RescheduleCareTaskCommand(taskId, targetDate, null, "   "));
        AssertRowVersionBlankEmitsRequiredAndInvalid(whitespaceRowVersion, nameof(RescheduleCareTaskCommand.RowVersion));

        var fourByteRowVersion = validator.TestValidate(new RescheduleCareTaskCommand(taskId, targetDate, null, "AQIDBA=="));
        fourByteRowVersion.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(CareTaskValidationCodes.RowVersionInvalid);

        var nullReason = validator.TestValidate(new RescheduleCareTaskCommand(taskId, targetDate, null, _validRowVersionBase64));
        var emptyReason = validator.TestValidate(new RescheduleCareTaskCommand(taskId, targetDate, string.Empty, _validRowVersionBase64));
        var max500Reason = validator.TestValidate(new RescheduleCareTaskCommand(taskId, targetDate, new string('R', 500), _validRowVersionBase64));
        var over501Reason = validator.TestValidate(new RescheduleCareTaskCommand(taskId, targetDate, new string('R', 501), _validRowVersionBase64));

        nullReason.ShouldNotHaveAnyValidationErrors();
        emptyReason.ShouldNotHaveAnyValidationErrors();
        max500Reason.ShouldNotHaveAnyValidationErrors();
        over501Reason.ShouldHaveValidationErrorFor(x => x.Reason)
            .WithErrorCode(CareTaskValidationCodes.ReasonTooLong);
    }

    [Test]
    public async Task UT_CTK_028_CancelCareTask_WhenInProgressWithMultipleTasksSharingPool_ShouldIsolateReleasesAndTrimReason()
    {
        var harness = CareTaskAppHarness.Create();

        var toolSprayer = InventoryItem.CreateReusableTool(harness.Orchard.Id, "ToolSprayer", Guid.NewGuid()).Value;
        Assert.That(toolSprayer.RecordToolPurchase(5, 100000m, harness.UtcNow).IsSuccess, Is.True);
        harness.InventoryRepo.Items.Add(toolSprayer);

        var materialFertilizer = InventoryItem.CreateConsumableMaterial(harness.Orchard.Id, "MaterialFertilizer", Guid.NewGuid()).Value;
        Assert.That(materialFertilizer.RecordStockReceipt(20m, 10000m, harness.UtcNow).IsSuccess, Is.True);
        harness.InventoryRepo.Items.Add(materialFertilizer);

        var taskAlpha = harness.AddRoutineTask(executionMethod: CareTaskExecutionMethod.Worker, cycleIntervalDays: 7);
        Assert.That(taskAlpha.ActivateInvitation("hash", "protected").IsSuccess, Is.True);
        Assert.That(taskAlpha.AddPlannedResource(toolSprayer, 2m, harness.UtcNow).IsSuccess, Is.True);
        Assert.That(taskAlpha.AddPlannedResource(materialFertilizer, 3m, harness.UtcNow).IsSuccess, Is.True);
        Assert.That(taskAlpha.Start(harness.UtcNow).IsSuccess, Is.True);

        var taskBeta = harness.AddRoutineTask(executionMethod: CareTaskExecutionMethod.Personal, cycleIntervalDays: 14);
        Assert.That(taskBeta.AddPlannedResource(toolSprayer, 1m, harness.UtcNow).IsSuccess, Is.True);
        Assert.That(taskBeta.AddPlannedResource(materialFertilizer, 2m, harness.UtcNow).IsSuccess, Is.True);

        var result = await harness.CreateCancelHandler().Handle(
            new CancelCareTaskCommand(taskAlpha.Id, "  Weather delay  ", _validRowVersionBase64),
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(harness.HistoryRepo.Histories, Has.Count.EqualTo(1));
        var h = harness.HistoryRepo.Histories[0];

        Assert.Multiple(() =>
        {
            Assert.That(taskAlpha.Status, Is.EqualTo(CareTaskStatus.Cancelled));
            Assert.That(taskAlpha.CancellationReason, Is.EqualTo("Weather delay"));
            Assert.That(result.Value.CancellationReason, Is.EqualTo("Weather delay"));
            Assert.That(taskAlpha.IsInvitationActive, Is.False);
            Assert.That(taskAlpha.CycleIntervalDays, Is.EqualTo(7));
            Assert.That(taskAlpha.Resources.All(r => r.ReservedQuantity == 0m), Is.True);

            Assert.That(toolSprayer.ReservedQuantity, Is.EqualTo(1m));
            Assert.That(toolSprayer.AvailableQuantity, Is.EqualTo(4m));
            Assert.That(materialFertilizer.ReservedQuantity, Is.EqualTo(2m));
            Assert.That(materialFertilizer.MaterialAvailableQuantity, Is.EqualTo(18m));

            Assert.That(taskBeta.Resources.Single(r => r.InventoryItemId == toolSprayer.Id).ReservedQuantity, Is.EqualTo(1m));
            Assert.That(taskBeta.Resources.Single(r => r.InventoryItemId == materialFertilizer.Id).ReservedQuantity, Is.EqualTo(2m));

            Assert.That(h.ChangedFields, Is.EqualTo("Status,CancellationReason"));
            Assert.That(h.OldValues, Is.Null);
            Assert.That(h.NewValues, Is.EqualTo("{\"Status\":\"Cancelled\",\"CancellationReason\":\"Weather delay\"}"));
            Assert.That(h.Reason, Is.EqualTo("Weather delay"));
            Assert.That(h.ClientIp, Is.EqualTo("192.168.1.100"));
        });
    }

    [Test]
    public async Task UT_CTK_029_CancelCareTask_MalformedTokenForeignAndTerminalStatuses_ShouldFailWithoutReleaseOrHistory()
    {
        var harness = CareTaskAppHarness.Create();
        var material = InventoryItem.CreateConsumableMaterial(harness.Orchard.Id, "Material", Guid.NewGuid()).Value;
        Assert.That(material.RecordStockReceipt(50m, 10000m, harness.UtcNow).IsSuccess, Is.True);
        harness.InventoryRepo.Items.Add(material);

        var scheduledTask = harness.AddRoutineTask();
        Assert.That(scheduledTask.AddPlannedResource(material, 5m, harness.UtcNow).IsSuccess, Is.True);

        var malformedResult = await harness.CreateCancelHandler().Handle(
            new CancelCareTaskCommand(scheduledTask.Id, "Reason", "bad!"),
            CancellationToken.None);

        var foreignResult = await harness.CreateCancelHandler(new FakeCurrentUser(Guid.NewGuid())).Handle(
            new CancelCareTaskCommand(scheduledTask.Id, "Reason", _validRowVersionBase64),
            CancellationToken.None);

        var completedTask = harness.AddRoutineTask();
        Assert.That(completedTask.AddPlannedResource(material, 4m, harness.UtcNow).IsSuccess, Is.True);
        Assert.That(completedTask.Start(harness.UtcNow).IsSuccess, Is.True);
        Assert.That(completedTask.ReportCompletion(harness.UtcNow.AddHours(1), [Guid.NewGuid()], "Done").IsSuccess, Is.True);
        var completedResult = await harness.CreateCancelHandler().Handle(
            new CancelCareTaskCommand(completedTask.Id, "Reason", _validRowVersionBase64),
            CancellationToken.None);

        var verifiedTask = harness.AddRoutineTask();
        Assert.That(verifiedTask.Start(harness.UtcNow).IsSuccess, Is.True);
        Assert.That(verifiedTask.ReportCompletion(harness.UtcNow.AddHours(1), [Guid.NewGuid()], "Done").IsSuccess, Is.True);
        Assert.That(verifiedTask.Verify(harness.OwnerId, harness.OwnerId, harness.UtcNow.AddHours(2)).IsSuccess, Is.True);
        var verifiedResult = await harness.CreateCancelHandler().Handle(
            new CancelCareTaskCommand(verifiedTask.Id, "Reason", _validRowVersionBase64),
            CancellationToken.None);

        var cancelledTask = harness.AddRoutineTask();
        Assert.That(cancelledTask.Cancel("Initial cancel", harness.UtcNow).IsSuccess, Is.True);
        var cancelledResult = await harness.CreateCancelHandler().Handle(
            new CancelCareTaskCommand(cancelledTask.Id, "Retry cancel", _validRowVersionBase64),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(malformedResult.IsFailure, Is.True);
            Assert.That(malformedResult.Error.Code, Is.EqualTo(CommonErrors.ConcurrencyConflict.Code));
            Assert.That(foreignResult.IsFailure, Is.True);
            Assert.That(foreignResult.Error.Code, Is.EqualTo(CareTaskErrors.NotFoundCode));
            Assert.That(completedResult.IsFailure, Is.True);
            Assert.That(completedResult.Error.Code, Is.EqualTo(CareTaskErrors.InvalidStatusTransition.Code));
            Assert.That(verifiedResult.IsFailure, Is.True);
            Assert.That(verifiedResult.Error.Code, Is.EqualTo(CareTaskErrors.InvalidStatusTransition.Code));
            Assert.That(cancelledResult.IsFailure, Is.True);
            Assert.That(cancelledResult.Error.Code, Is.EqualTo(CareTaskErrors.InvalidStatusTransition.Code));

            Assert.That(material.ReservedQuantity, Is.EqualTo(9m));
            Assert.That(scheduledTask.Status, Is.EqualTo(CareTaskStatus.Scheduled));
            Assert.That(completedTask.Status, Is.EqualTo(CareTaskStatus.Completed));
            Assert.That(verifiedTask.Status, Is.EqualTo(CareTaskStatus.Verified));
            Assert.That(cancelledTask.Status, Is.EqualTo(CareTaskStatus.Cancelled));
            Assert.That(harness.HistoryRepo.Histories, Is.Empty);
        });
    }

    [Test]
    public void UT_CTK_030_CancelCareTaskValidator_BlankReason500CharValidAndRowVersionBoundaries_ShouldValidate()
    {
        var validator = new CancelCareTaskCommandValidator();
        var taskId = Guid.NewGuid();

        var nullReason = validator.TestValidate(new CancelCareTaskCommand(taskId, null!, _validRowVersionBase64));
        var whitespaceReason = validator.TestValidate(new CancelCareTaskCommand(taskId, "   ", _validRowVersionBase64));
        var emptyRowVersion = validator.TestValidate(new CancelCareTaskCommand(taskId, "Valid reason", string.Empty));
        var whitespaceRowVersion = validator.TestValidate(new CancelCareTaskCommand(taskId, "Valid reason", "   "));
        var fourByteRowVersion = validator.TestValidate(new CancelCareTaskCommand(taskId, "Valid reason", "AQIDBA=="));
        var valid500Reason = validator.TestValidate(new CancelCareTaskCommand(taskId, new string('C', 500), _validRowVersionBase64));

        nullReason.ShouldHaveValidationErrorFor(x => x.CancellationReason)
            .WithErrorCode(CareTaskValidationCodes.CancellationReasonRequired);
        whitespaceReason.ShouldHaveValidationErrorFor(x => x.CancellationReason)
            .WithErrorCode(CareTaskValidationCodes.CancellationReasonRequired);
        AssertRowVersionBlankEmitsRequiredAndInvalid(emptyRowVersion, nameof(CancelCareTaskCommand.RowVersion));
        AssertRowVersionBlankEmitsRequiredAndInvalid(whitespaceRowVersion, nameof(CancelCareTaskCommand.RowVersion));
        fourByteRowVersion.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(CareTaskValidationCodes.RowVersionInvalid);
        valid500Reason.ShouldNotHaveAnyValidationErrors();
    }
}
