using System.Data.Common;
using System.Text.Json;
using System.Text.Json.Serialization;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Time;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using NetTopologySuite.Geometries;
using NUnit.Framework;
using Serilog.Core;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public sealed partial class CareTasksControllerTests
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private static readonly DateTimeOffset FixedBaseUtc = new(2026, 11, 9, 10, 0, 0, TimeSpan.Zero);
    private static readonly GeometryFactory GeometryFactory = new(new PrecisionModel(), 4326);

    private sealed class SettableTimeProvider(DateTimeOffset initialUtcNow) : TimeProvider
    {
        private DateTimeOffset _utcNow = initialUtcNow;

        public void SetUtcNow(DateTimeOffset utcNow) => _utcNow = utcNow;

        public override DateTimeOffset GetUtcNow() => _utcNow;
    }

    private SettableTimeProvider _timeProvider = null!;
    private CareTaskTestInterceptor _interceptor = null!;
    private CustomWebApplicationFactory _factory = null!;
    private WebApplicationFactory<Program> _testFactory = null!;
    private InMemoryLogSink _requestLogs = null!;
    private HttpClient _client = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        _timeProvider = new SettableTimeProvider(FixedBaseUtc);
        _interceptor = new CareTaskTestInterceptor();
        _factory = new CustomWebApplicationFactory(timeProvider: _timeProvider);
    }

    [SetUp]
    public void SetUp()
    {
        _timeProvider.SetUtcNow(FixedBaseUtc);
        _interceptor.Reset();
        _requestLogs = new InMemoryLogSink();
        var observeRoutineFailure = TestContext.CurrentContext.Test.MethodName
            == nameof(CreateRoutine_CycleAdjustments_AllText_FallsBackToBaseline);
        _testFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<IInterceptor>(_interceptor);
                services.AddSingleton<ILogEventSink>(_requestLogs);
                if (observeRoutineFailure)
                {
                    RequestFailureDiagnostics.Register(services, static context =>
                        HttpMethods.IsPost(context.Request.Method)
                        && string.Equals(context.Request.Path.Value, "/api/care-tasks", StringComparison.Ordinal));
                }

                services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
                {
                    options.TokenValidationParameters.LifetimeValidator = (notBefore, expires, _, parameters) =>
                    {
                        if (!parameters.ValidateLifetime)
                        {
                            return true;
                        }

                        if (!expires.HasValue)
                        {
                            return false;
                        }

                        var now = _timeProvider.GetUtcNow().UtcDateTime;
                        var skew = parameters.ClockSkew;

                        if (notBefore.HasValue && notBefore.Value > now + skew)
                        {
                            return false;
                        }

                        if (expires.Value < now - skew)
                        {
                            return false;
                        }

                        return true;
                    };
                });
            });
        });
        _client = _testFactory.CreateClient();
    }

    [TearDown]
    public async Task TearDownAsync()
    {
        _client.Dispose();
        await _testFactory.DisposeAsync();
    }

    [OneTimeTearDown]
    public async Task OneTimeTearDownAsync()
    {
        await _factory.DisposeAsync();
    }

    // R1: Authentication, Authorization, Validation, Multi-Tenancy Masking

    private static void AddAdjustment(
        ApplicationDbContext db,
        SeasonalCarePlan plan,
        Guid targetCropSeasonStageId,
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
        var adjustment = (CarePlanAdjustment)method!.Invoke(
            plan, [careActionId, originalRule, adjustedRule, reason, effectiveDate, newCycleIntervalDays, null])!;
        var assignStageMethod = typeof(CarePlanAdjustment).GetMethod(
            "AssignLegacyTargetStage",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        assignStageMethod!.Invoke(adjustment, [targetCropSeasonStageId]);
        db.CarePlanAdjustments.Add(adjustment);
    }

    private sealed record TestCareTaskEnvironment(
        Guid OrchardId,
        Guid ZoneId,
        Guid RowId,
        Guid PlantId,
        Guid VarietyId,
        CropSeason Season,
        CropSeasonStage Stage,
        Guid ToolItemId,
        Guid MaterialItemId,
        Plant Plant,
        PlantingRow Row,
        Zone Zone,
        Guid CropSeasonId,
        Guid CropSeasonStageId,
        Guid ForeignToolItemId = default,
        Guid ForeignPlantId = default,
        Guid ToolProductId = default,
        Guid MaterialProductId = default);

    private async Task<TestCareTaskEnvironment> SeedEnvironmentAsync(Guid ownerId)
    {
        var seededPlant = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, ownerId);
        var foreignUsername = $"foreign_{Guid.NewGuid():N}"[..18];
        var foreignEmail = $"{foreignUsername}@hqscare.com";
        var foreignOwnerId = await TestAuthHelpers.SeedUserAsync(_factory, foreignUsername, foreignEmail, "ForeignPass123!");
        var seededForeign = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, foreignOwnerId);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var today = _timeProvider.GetVietnamToday();
        var now = _timeProvider.GetUtcNow();

        var plant = await db.Plants
            .Include(p => p.PlantPosition!).ThenInclude(pp => pp.PlantingRow!).ThenInclude(r => r.Zone)
            .SingleAsync(p => p.Id == seededPlant.PlantId);
        var row = plant.PlantPosition!.PlantingRow!;
        var zone = row.Zone!;

        var lifecycle = VarietyLifecycle.Create(seededPlant.OrchardId, seededPlant.VarietyId, today, 1).Value;
        var lifecycleStage = lifecycle.AddLifecycleStage(10, "Productive").Value;
        var seasonalStage = lifecycleStage.AddSeasonalStage(10, "Flowering").Value;

        var recurringCare = seasonalStage.AddCareAction("Tỉa cành", CareActionRecurrence.Recurring, 14, null).Value;
        var oneTimeCare = seasonalStage.AddCareAction("Bón lót đợt 1", CareActionRecurrence.OneTime, null, "Giai đoạn ra nụ").Value;

        var season = CropSeason.Create(zone.Id, seededPlant.VarietyId, lifecycleStage.Id, lifecycle.Id, seasonalStage.Id,
            $"Season {suffix}", today, baselineLifecycle: lifecycle, zone: zone).Value;

        var oneTimeDates = new Dictionary<Guid, DateOnly>
        {
            [oneTimeCare.Id] = today.AddDays(7)
        };
        var planResult = season.ApplyCarePlan(lifecycle, today, oneTimeDates);
        Assert.That(planResult.IsSuccess, Is.True, $"ApplyCarePlan must succeed: {planResult.Error?.Code} - {planResult.Error?.Description}");

        var stage = season.Stages.First(s => s.SeasonalStageId == seasonalStage.Id);
        Assert.That(stage.Status, Is.EqualTo(CropSeasonStageStatus.Active), "Initial seasonal stage must be Active.");
        Assert.That(stage.ExpectedCares.Count, Is.GreaterThanOrEqualTo(2), "Initial stage must contain baseline expected cares.");

        var pieceUnit = Unit.Create($"PC_{suffix}", "Piece", "Countable item");
        var kgUnit = Unit.Create($"KG_{suffix}", "Kilogram", "Weight in kg");

        var toolProduct = InputProduct.Create($"Kéo tỉa {suffix}", "Tool", "Cái");
        var materialProduct = InputProduct.Create($"Phân bón {suffix}", "Fertilizer", "Bao");

        var tool = InventoryItem.CreateReusableTool(seededPlant.OrchardId, $"Kéo tỉa {suffix}", pieceUnit.Id, inputProductId: toolProduct.Id).Value;
        tool.RecordToolPurchase(3, 150000m, now);

        var material = InventoryItem.CreateConsumableMaterial(seededPlant.OrchardId, $"Phân bón {suffix}", kgUnit.Id, inputProductId: materialProduct.Id).Value;
        material.RecordStockReceipt(7m, 50000m, now);

        var foreignTool = InventoryItem.CreateReusableTool(seededForeign.OrchardId, $"Kéo vườn khác {suffix}", pieceUnit.Id).Value;
        foreignTool.RecordToolPurchase(3, 150000m, now);

        await db.InputProducts.AddRangeAsync(toolProduct, materialProduct);
        db.VarietyLifecycles.Add(lifecycle);
        db.CropSeasons.Add(season);
        await db.Units.AddRangeAsync(pieceUnit, kgUnit);
        await db.InventoryItems.AddRangeAsync(tool, material, foreignTool);
        await db.SaveChangesAsync();

        return new TestCareTaskEnvironment(
            seededPlant.OrchardId,
            zone.Id,
            row.Id,
            plant.Id,
            seededPlant.VarietyId,
            season,
            stage,
            tool.Id,
            material.Id,
            plant,
            row,
            zone,
            season.Id,
            stage.Id,
            foreignTool.Id,
            seededForeign.PlantId,
            toolProduct.Id,
            materialProduct.Id);
    }

    private async Task<Plant> SeedSecondPlantInSameZoneAsync(TestCareTaskEnvironment env)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var today = _timeProvider.GetVietnamToday();

        var position = PlantPosition.Create(env.RowId, 2, GeometryFactory.CreatePoint(new Coordinate(106.18, 10.18)));
        var plant = Plant.Create(position.Id, env.VarietyId, today.AddDays(-30), today).Value;

        db.PlantPositions.Add(position);
        db.Plants.Add(plant);
        await db.SaveChangesAsync();

        var reloadedPlant = await db.Plants
            .Include(p => p.PlantPosition!).ThenInclude(pp => pp.PlantingRow!).ThenInclude(r => r.Zone)
            .SingleAsync(p => p.Id == plant.Id);

        return reloadedPlant;
    }

    private async Task<CareTask> SeedRoutineTaskAsync(
        TestCareTaskEnvironment env,
        CareTaskTargetScope scope,
        DateOnly executionDate,
        CareTaskStatus status = CareTaskStatus.Scheduled,
        IReadOnlyCollection<Plant>? specificPlants = null,
        bool addResources = false,
        decimal? toolQuantity = null,
        decimal? materialQuantity = null)
    {
        using var scopeServices = _factory.Services.CreateScope();
        var db = scopeServices.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var result = scope switch
        {
            CareTaskTargetScope.Plant => CareTask.CreateRoutine(
                env.OrchardId, env.CropSeasonId, env.CropSeasonStageId, scope, executionDate,
                cropSeason: env.Season, cropSeasonStage: env.Stage, targetPlantId: env.PlantId, targetPlant: env.Plant),
            CareTaskTargetScope.SpecificPlants => CareTask.CreateRoutine(
                env.OrchardId, env.CropSeasonId, env.CropSeasonStageId, scope, executionDate,
                cropSeason: env.Season, cropSeasonStage: env.Stage, targetZoneId: env.ZoneId, targetZone: env.Zone,
                specificPlants: specificPlants ?? [env.Plant]),
            CareTaskTargetScope.Row => CareTask.CreateRoutine(
                env.OrchardId, env.CropSeasonId, env.CropSeasonStageId, scope, executionDate,
                cropSeason: env.Season, cropSeasonStage: env.Stage,
                targetRowId: env.RowId, targetRow: env.Row, targetRowZone: env.Zone),
            CareTaskTargetScope.Zone => CareTask.CreateRoutine(
                env.OrchardId, env.CropSeasonId, env.CropSeasonStageId, scope, executionDate,
                cropSeason: env.Season, cropSeasonStage: env.Stage, targetZoneId: env.ZoneId, targetZone: env.Zone),
            _ => throw new ArgumentOutOfRangeException(nameof(scope), scope, null)
        };

        Assert.That(result.IsSuccess, Is.True,
            () => $"CareTask factory must succeed: {result.Error.Code} - {result.Error.Description}");

        var task = result.Value;

        if (addResources || toolQuantity.HasValue || materialQuantity.HasValue)
        {
            var tool = await db.InventoryItems.SingleAsync(i => i.Id == env.ToolItemId);
            var material = await db.InventoryItems.SingleAsync(i => i.Id == env.MaterialItemId);
            var now = _timeProvider.GetUtcNow();
            task.AddPlannedResource(tool, toolQuantity ?? 5m, now);
            task.AddPlannedResource(material, materialQuantity ?? 10m, now);
        }

        db.CareTasks.Add(task);
        await db.SaveChangesAsync();

        if (status != CareTaskStatus.Scheduled)
        {
            db.Entry(task).Property(t => t.Status).CurrentValue = status;
            await db.SaveChangesAsync();
        }

        return task;
    }

    private async Task<TestCareTaskEnvironment> SeedForeignEnvironmentAsync()
    {
        var foreignUsername = $"for_owner_{Guid.NewGuid():N}"[..18];
        var foreignEmail = $"{foreignUsername}@hqscare.com";
        var foreignOwnerId = await TestAuthHelpers.SeedUserAsync(_factory, foreignUsername, foreignEmail, "ForeignPass123!");
        return await SeedEnvironmentAsync(foreignOwnerId);
    }

    private async Task<CareTask> SeedInProgressTaskAsync(
        TestCareTaskEnvironment env,
        DateOnly executionDate,
        bool addResources = false,
        decimal? toolQuantity = null,
        decimal? materialQuantity = null)
    {
        var task = await SeedRoutineTaskAsync(
            env,
            CareTaskTargetScope.Zone,
            executionDate,
            addResources: addResources,
            toolQuantity: toolQuantity,
            materialQuantity: materialQuantity);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var dbTask = await db.CareTasks.Include(t => t.Resources).SingleAsync(t => t.Id == task.Id);

        var now = _timeProvider.GetUtcNow();
        var startResult = dbTask.Start(now.AddHours(-1));
        Assert.That(startResult.IsSuccess, Is.True, $"Start must succeed: {startResult.Error.Code}");

        await db.SaveChangesAsync();
        return dbTask;
    }

    private async Task<CareTask> SeedCompletedTaskAsync(
        TestCareTaskEnvironment env,
        DateOnly executionDate,
        bool addResources = false,
        decimal? toolQuantity = null,
        decimal? materialQuantity = null,
        int? cycleIntervalDays = null)
    {
        var task = await SeedRoutineTaskAsync(
            env,
            CareTaskTargetScope.Zone,
            executionDate,
            addResources: addResources,
            toolQuantity: toolQuantity,
            materialQuantity: materialQuantity);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var dbTask = await db.CareTasks.Include(t => t.Resources).SingleAsync(t => t.Id == task.Id);

        if (cycleIntervalDays.HasValue)
        {
            typeof(CareTask).GetProperty(nameof(CareTask.CycleIntervalDays))!.SetValue(dbTask, cycleIntervalDays.Value);
        }

        var now = _timeProvider.GetUtcNow();
        var startResult = dbTask.Start(now.AddHours(-2));
        Assert.That(startResult.IsSuccess, Is.True, $"Start must succeed: {startResult.Error.Code}");

        var completeResult = dbTask.ReportCompletion(now.AddHours(-1), [Guid.NewGuid()], "Seeded completion notes");
        Assert.That(completeResult.IsSuccess, Is.True, $"ReportCompletion must succeed: {completeResult.Error.Code}");

        await db.SaveChangesAsync();
        return dbTask;
    }


    // Test-Local Interceptor

    private sealed class CareTaskTestInterceptor : DbCommandInterceptor, ISaveChangesInterceptor, IDbTransactionInterceptor
    {
        private readonly object _sync = new();
        public List<string> ReadCommands { get; } = new();
        public List<string> WriteCommands { get; } = new();
        public int SaveChangesCalls { get; private set; }
        public bool FailNextCommit { get; set; }
        public int PrecommitFaultHitCount { get; private set; }

        public bool EnableConcurrencyBarrier { get; set; }
        public TaskCompletionSource<bool>? Contender1Arrived { get; set; }
        public TaskCompletionSource<bool>? Contender2Arrived { get; set; }
        public List<Guid> ArrivedTaskIds { get; } = new();
        public List<Guid> ArrivedInventoryItemIds { get; } = new();
        private int _savingChangesCount;

        public void Reset()
        {
            lock (_sync)
            {
                ReadCommands.Clear();
                WriteCommands.Clear();
                SaveChangesCalls = 0;
                FailNextCommit = false;
                PrecommitFaultHitCount = 0;
                EnableConcurrencyBarrier = false;
                Contender1Arrived = null;
                Contender2Arrived = null;
                ArrivedTaskIds.Clear();
                ArrivedInventoryItemIds.Clear();
                _savingChangesCount = 0;
            }
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            lock (_sync)
            {
                var text = command.CommandText;
                if (IsWriteCommand(text))
                {
                    WriteCommands.Add(text);
                }
                else
                {
                    ReadCommands.Add(text);
                }
            }

            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            lock (_sync)
            {
                WriteCommands.Add(command.CommandText);
            }

            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }

        public async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            TaskCompletionSource<bool>? signal1 = null;
            TaskCompletionSource<bool>? wait2 = null;

            if (eventData.Context is not null)
            {
                var tasks = eventData.Context.ChangeTracker.Entries<CareTask>().Select(e => e.Entity.Id).ToList();
                var items = eventData.Context.ChangeTracker.Entries<InventoryItem>().Select(e => e.Entity.Id).ToList();
                lock (_sync)
                {
                    ArrivedTaskIds.AddRange(tasks);
                    ArrivedInventoryItemIds.AddRange(items);
                }
            }

            lock (_sync)
            {
                SaveChangesCalls++;
                if (EnableConcurrencyBarrier)
                {
                    _savingChangesCount++;
                    if (_savingChangesCount == 1)
                    {
                        signal1 = Contender1Arrived;
                        wait2 = Contender2Arrived;
                    }
                    else if (_savingChangesCount >= 2)
                    {
                        Contender2Arrived?.TrySetResult(true);
                    }
                }
            }

            if (signal1 is not null && wait2 is not null)
            {
                signal1.TrySetResult(true);
                // Fail-closed barrier: do not swallow TimeoutException or OperationCanceledException.
                // If contender 2 fails to arrive within 5s, throw and fail the test.
                await wait2.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
            }

            return result;
        }

        public InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
        {
            lock (_sync)
            {
                SaveChangesCalls++;
            }

            return result;
        }

        public ValueTask<int> SavedChangesAsync(
            SaveChangesCompletedEventData eventData,
            int result,
            CancellationToken cancellationToken = default)
        {
            return new ValueTask<int>(result);
        }

        public int SavedChanges(SaveChangesCompletedEventData eventData, int result)
        {
            return result;
        }

        public ValueTask<InterceptionResult> TransactionCommittingAsync(
            DbTransaction transaction,
            TransactionEventData eventData,
            InterceptionResult result,
            CancellationToken cancellationToken = default)
        {
            lock (_sync)
            {
                if (FailNextCommit)
                {
                    FailNextCommit = false;
                    PrecommitFaultHitCount++;
                    throw new InvalidOperationException("Simulated database transaction commit failure");
                }
            }

            return new ValueTask<InterceptionResult>(result);
        }

        public InterceptionResult TransactionCommitting(
            DbTransaction transaction,
            TransactionEventData eventData,
            InterceptionResult result)
        {
            lock (_sync)
            {
                if (FailNextCommit)
                {
                    FailNextCommit = false;
                    PrecommitFaultHitCount++;
                    throw new InvalidOperationException("Simulated database transaction commit failure");
                }
            }

            return result;
        }

        private static bool IsWriteCommand(string sql)
        {
            var trimmed = sql.TrimStart();
            return trimmed.StartsWith("INSERT", StringComparison.OrdinalIgnoreCase) ||
                   trimmed.StartsWith("UPDATE", StringComparison.OrdinalIgnoreCase) ||
                   trimmed.StartsWith("DELETE", StringComparison.OrdinalIgnoreCase) ||
                   trimmed.StartsWith("MERGE", StringComparison.OrdinalIgnoreCase);
        }
    }
}
