using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentValidation;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Api.Controllers;
using HQSCare.Application;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.InventoryItems.Commands.RecordMaterialStockReceipt;
using HQSCare.Application.Features.InventoryItems.DTOs;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Repositories;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using NetTopologySuite;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

public partial class MaterialStockReceiptsIntegrationTests
{
    private static readonly NtsGeometryServices _geometryServices = NtsGeometryServices.Instance;
    private static readonly GeometryFactory _geometryFactory = _geometryServices.CreateGeometryFactory(srid: 4326);

    private static Polygon CreatePolygon(double x1, double y1, double x2, double y2)
    {
        return _geometryFactory.CreatePolygon([
            new Coordinate(x1, y1),
            new Coordinate(x2, y1),
            new Coordinate(x2, y2),
            new Coordinate(x1, y2),
            new Coordinate(x1, y1)
        ]);
    }

    [Test]
    public async Task Safety_AuditHistoryFailure_RollsBackItemAndMovementsAndReturns500()
    {
        var (client, orchardId, _, token) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var item = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, "Rollback Safety Item", unitId, null, null, null));

        using var factory = _factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.Replace(ServiceDescriptor.Scoped<IChangeHistoryRepository, InvalidHistoryRepository>())));
        using var testClient = factory.CreateClient();
        testClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var request = new RecordMaterialStockReceiptRequest(
            Clock.GetUtcNow().AddMinutes(-5),
            10m,
            20000m,
            MovementSourceType.PrivatePurchase,
            "History failure test",
            item.RowVersion);

        using var response = await testClient.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{item.Id}/receipts", request, JsonOptions);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));

        // Verify fresh context: item, movements, history are completely unchanged
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var reloaded = await db.InventoryItems.AsNoTracking().Include(i => i.Movements).SingleAsync(i => i.Id == item.Id);
        var historiesCount = await db.ChangeHistories.AsNoTracking().CountAsync(h => h.EntityId == item.Id);

        Assert.Multiple(() =>
        {
            Assert.That(reloaded.RowVersion, Is.EqualTo(item.RowVersion));
            Assert.That(reloaded.OnHandQuantity, Is.EqualTo(0m));
            Assert.That(reloaded.WeightedAverageCost, Is.Null);
            Assert.That(reloaded.Movements, Is.Empty);
            Assert.That(historiesCount, Is.EqualTo(1)); // only initial Create history
        });
    }

    [Test]
    public async Task Safety_DeterministicConcurrentWrites_OnlyOneSucceedsAndOneReturns409()
    {
        var (client, orchardId, _, token) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var item = await CreateItemAsync(client, orchardId, new CreateInventoryItemRequest(
            InventoryItemType.ConsumableMaterial, "Concurrent Safety Item", unitId, null, null, null));

        var barrierState = new ConcurrencyBarrierState();

        using var factory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                var descriptor = services.FirstOrDefault(s => s.ServiceType == typeof(IInventoryItemRepository));
                if (descriptor is not null)
                {
                    services.Remove(descriptor);
                    services.AddScoped<IInventoryItemRepository>(sp =>
                    {
                        var inner = (IInventoryItemRepository)ActivatorUtilities.GetServiceOrCreateInstance(sp, descriptor.ImplementationType!);
                        return new ConcurrencyBarrierInventoryItemRepository(inner, barrierState);
                    });
                }
            });
        });

        using var client1 = factory.CreateClient();
        using var client2 = factory.CreateClient();
        client1.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        client2.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var req1 = new RecordMaterialStockReceiptRequest(
            Clock.GetUtcNow().AddMinutes(-5), 10m, 10000m, MovementSourceType.PrivatePurchase, "Req1_WinnerOrLoser", item.RowVersion);
        var req2 = new RecordMaterialStockReceiptRequest(
            Clock.GetUtcNow().AddMinutes(-5), 20m, 20000m, MovementSourceType.PrivatePurchase, "Req2_WinnerOrLoser", item.RowVersion);

        var task1 = client1.PostAsJsonAsync($"/api/orchards/{orchardId}/inventory-items/{item.Id}/receipts", req1, JsonOptions);
        var task2 = client2.PostAsJsonAsync($"/api/orchards/{orchardId}/inventory-items/{item.Id}/receipts", req2, JsonOptions);

        var responses = await Task.WhenAll(task1, task2);

        Assert.That(barrierState.ArrivedBeforeRelease, Is.EqualTo(2),
            "Barrier must confirm exactly 2 concurrent requests reached GetForUpdateAsync before release.");

        var statusCodes = responses.Select(r => r.StatusCode).ToList();
        Assert.Multiple(() =>
        {
            Assert.That(statusCodes, Does.Contain(HttpStatusCode.OK), "Exactly one request must succeed with 200 OK.");
            Assert.That(statusCodes, Does.Contain(HttpStatusCode.Conflict), "The colliding request must fail with 409 Conflict.");
        });

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var reloaded = await db.InventoryItems.AsNoTracking().Include(i => i.Movements).SingleAsync(i => i.Id == item.Id);
        var updateHistories = await db.ChangeHistories.AsNoTracking().Where(h => h.EntityId == item.Id && h.Action == "Update").ToListAsync();

        var req1Won = responses[0].StatusCode == HttpStatusCode.OK;
        var expectedQty = req1Won ? 10m : 20m;
        var expectedWac = req1Won ? 10000m : 20000m;
        var expectedNote = req1Won ? "Req1_WinnerOrLoser" : "Req2_WinnerOrLoser";

        Assert.Multiple(() =>
        {
            Assert.That(reloaded.OnHandQuantity, Is.EqualTo(expectedQty));
            Assert.That(reloaded.WeightedAverageCost, Is.EqualTo(expectedWac));
            Assert.That(reloaded.Movements, Has.Count.EqualTo(1));
            Assert.That(reloaded.Movements.Single().Note, Is.EqualTo(expectedNote));
            Assert.That(updateHistories, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task Safety_ValidatorDependencyInjection_PrefersInjectedClockOverParameterlessConstructor()
    {
        var fakeNow = new DateTimeOffset(2030, 1, 1, 12, 0, 0, TimeSpan.Zero);
        var fakeClock = new FakeTimeProvider(fakeNow);

        var services = new ServiceCollection();
        services.AddSingleton<TimeProvider>(fakeClock);
        services.AddApplication();

        var serviceProviderOptions = new ServiceProviderOptions
        {
            ValidateOnBuild = false,
            ValidateScopes = true
        };
        using var serviceProvider = services.BuildServiceProvider(serviceProviderOptions);
        using var scope = serviceProvider.CreateScope();

        var validator = scope.ServiceProvider.GetRequiredService<IValidator<RecordMaterialStockReceiptCommand>>();

        var validCommand = new RecordMaterialStockReceiptCommand(
            Guid.NewGuid(),
            Guid.NewGuid(),
            fakeNow.AddMinutes(-1),
            10m,
            20000m,
            MovementSourceType.PrivatePurchase,
            "Valid DI regression receipt",
            null,
            null,
            [1, 2, 3, 4, 5, 6, 7, 8]);

        var futureCommand = validCommand with
        {
            ReceivedAt = fakeNow.AddMinutes(1)
        };

        var validResult = await validator.ValidateAsync(validCommand);
        var futureResult = await validator.ValidateAsync(futureCommand);

        Assert.Multiple(() =>
        {
            Assert.That(validResult.IsValid, Is.True, "Valid otherwise-complete command at fakeNow-minus-minute must pass.");
            Assert.That(futureResult.IsValid, Is.False, "Command at fakeNow-plus-minute must fail.");
            Assert.That(futureResult.Errors.Select(e => e.ErrorCode), Does.Contain(InventoryItemValidationCodes.ReceivedAtOutOfRange));
        });
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Safety_BackdatedReceipt_DoesNotRevalueClosedTask(bool knownInitialCost)
    {
        var (client, orchardId, ownerId, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();

        Guid materialId = Guid.Empty;
        Guid taskId = Guid.Empty;
        Guid photoId = Guid.Empty;
        var now = Clock.GetUtcNow();
        var today = DateOnly.FromDateTime(now.DateTime);

        try
        {
            using (var setupScope = _factory.Services.CreateScope())
            {
                var db = setupScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

                var createMatRes = InventoryItem.CreateConsumableMaterial(
                    orchardId,
                    knownInitialCost ? "Task Care Material Known" : "Task Care Material Unknown",
                    unitId);
                Assert.That(createMatRes.IsSuccess, Is.True);
                var material = createMatRes.Value;

                if (knownInitialCost)
                {
                    // 1. Material seeded with 10 units @ 10 (WAC = 10, OnHand = 10)
                    var recRes = material.RecordStockReceipt(10m, 10m, now.AddDays(-5));
                    Assert.That(recRes.IsSuccess, Is.True);
                }
                else
                {
                    // 1. Material seeded with 10 units via legitimate AdjustStock (WAC = null, OnHand = 10)
                    var adjRes = material.AdjustStock(10m, "Initial count without known cost", now.AddDays(-5));
                    Assert.That(adjRes.IsSuccess, Is.True);
                }

                await db.InventoryItems.AddAsync(material);

                // 2. Zone & Finding
                var polygon = CreatePolygon(106, 10, 106.1, 10.1);
                var zoneLegacyCode = ($"Z_{Guid.NewGuid():N}"[..10]).Trim().ToUpperInvariant();
                var zone = Zone.Create(orchardId, "Task Zone", polygon);
                await db.Zones.AddAsync(zone);
                db.Entry(zone).SetLegacyCatalogCode("ZoneCode", zoneLegacyCode);

                var findingRes = Finding.Create(
                    orchardId,
                    today.AddDays(-5),
                    InspectionScope.Zone,
                    "Foliage spotting",
                    affectedZoneId: zone.Id,
                    affectedZone: zone);
                Assert.That(findingRes.IsSuccess, Is.True);
                var finding = findingRes.Value;
                await db.Findings.AddAsync(finding);

                // 3. Corrective CareTask
                var taskRes = CareTask.CreateCorrective(
                    orchardId,
                    finding.Id,
                    "Foliage nutrition spray",
                    CareTaskTargetScope.Zone,
                    today.AddDays(-4),
                    CareTaskExecutionMethod.Personal,
                    finding: finding,
                    targetZoneId: zone.Id,
                    targetZone: zone);
                Assert.That(taskRes.IsSuccess, Is.True);
                var careTask = taskRes.Value;
                taskId = careTask.Id;

                // 4. Reserve 2 units of material
                var addPlanRes = careTask.AddPlannedResource(material, 2m, now.AddDays(-4));
                Assert.That(addPlanRes.IsSuccess, Is.True);

                // 5. Start task
                var startRes = careTask.Start(now.AddDays(-3));
                Assert.That(startRes.IsSuccess, Is.True);

                // 6. Report completion with photo attachment
                var photo = Attachment.Create(
                    "CareTask",
                    careTask.Id,
                    FileType.Photo,
                    DocumentKind.CompletionPhoto,
                    "https://storage.hqscare.com/photo.jpg",
                    "photo.jpg",
                    "image/jpeg",
                    2048,
                    ownerId,
                    ActorType.User,
                    now.AddDays(-2));
                photoId = photo.Id;
                await db.Attachments.AddAsync(photo);

                var compRes = careTask.ReportCompletion(now.AddDays(-2), [photo.Id], "Spray applied successfully");
                Assert.That(compRes.IsSuccess, Is.True);

                // 7. Verify task: cost basis at posting locked to 10m (if known) or null (if unknown), actual usage 2m
                var verifyRes = careTask.Verify(
                    actorUserId: ownerId,
                    orchardOwnerUserId: ownerId,
                    verifiedAt: now.AddDays(-1),
                    resourceVerifications: [TaskResourceVerificationInput.ForMaterial(material, 2m)],
                    actualVerifiedDate: today.AddDays(-1),
                    totalLaborCost: 50000m);
                Assert.That(verifyRes.IsSuccess, Is.True);

                await db.CareTasks.AddAsync(careTask);
                await db.SaveChangesAsync();

                materialId = material.Id;
            }

            // Get fresh material DTO with current rowVersion
            using var getResp = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{materialId}");
            Assert.That(getResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            var matDto = await getResp.Content.ReadFromJsonAsync<InventoryItemDto>(JsonOptions);
            Assert.That(matDto, Is.Not.Null);

            // POST historical/backdated receipt: 4 units @ 20, receivedAt 3 days ago (before old task verification 1 day ago)
            var receiptReq = new RecordMaterialStockReceiptRequest(
                now.AddDays(-3),
                4m,
                20m,
                MovementSourceType.PrivatePurchase,
                "Late backdated receipt entry",
                matDto!.RowVersion);

            using var postResp = await client.PostAsJsonAsync(
                $"/api/orchards/{orchardId}/inventory-items/{materialId}/receipts", receiptReq, JsonOptions);

            Assert.That(postResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

            // Reload fresh context: item is updated prospective, closed task is unchanged
            using var verifyScope = _factory.Services.CreateScope();
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var reloadedMat = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == materialId);
            var reloadedTask = await verifyDb.CareTasks.AsNoTracking().Include(t => t.Resources).SingleAsync(t => t.Id == taskId);

            var expectedWac = knownInitialCost ? 13.3333m : 20m;
            decimal? expectedCostBasis = knownInitialCost ? 10m : null;

            Assert.Multiple(() =>
            {
                // OnHand = (10 - 2) + 4 = 12m
                // Known WAC = (8 * 10 + 4 * 20) / 12 = 160 / 12 = 13.3333m
                // Unknown WAC: previousOnHand = 8, previousWac = null => Math.Round(20, 4) = 20m
                Assert.That(reloadedMat.OnHandQuantity, Is.EqualTo(12m));
                Assert.That(reloadedMat.WeightedAverageCost, Is.EqualTo(expectedWac));

                // Closed task must not be mutated or revalued
                Assert.That(reloadedTask.Status, Is.EqualTo(CareTaskStatus.Verified));
                Assert.That(reloadedTask.TotalLaborCost, Is.EqualTo(50000m));

                var taskMatRes = reloadedTask.Resources.Single(r => r.InventoryItemId == materialId);
                Assert.That(taskMatRes.CostBasisAtPosting, Is.EqualTo(expectedCostBasis),
                    knownInitialCost ? "Task resource CostBasisAtPosting must remain 10m." : "Task resource CostBasisAtPosting must remain null.");
                Assert.That(taskMatRes.ActualQuantityUsed, Is.EqualTo(2m));
                Assert.That(taskMatRes.ReservedQuantity, Is.EqualTo(0m));
            });
        }
        finally
        {
            using var cleanupScope = _factory.Services.CreateScope();
            var cleanupDb = cleanupScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            if (taskId != Guid.Empty)
            {
                await cleanupDb.TaskResources.Where(r => r.CareTaskId == taskId).ExecuteDeleteAsync();
                await cleanupDb.CareTasks.Where(t => t.Id == taskId).ExecuteDeleteAsync();
            }

            if (photoId != Guid.Empty)
            {
                await cleanupDb.Attachments.Where(a => a.Id == photoId).ExecuteDeleteAsync();
            }
        }
    }

    private sealed class InvalidHistoryRepository(ApplicationDbContext context) : IChangeHistoryRepository
    {
        public async Task AddAsync(ChangeHistory history, CancellationToken ct = default)
        {
            var invalid = ChangeHistory.Create(
                history.EntityType,
                history.EntityId,
                history.Action,
                history.ChangedFields,
                history.OldValues,
                history.NewValues,
                history.Reason,
                Guid.NewGuid(), // Nonexistent user ID triggers FK constraint violation on save
                history.ActorType,
                history.ChangedAt);
            await context.ChangeHistories.AddAsync(invalid, ct);
        }

        public async Task AddRangeAsync(IEnumerable<ChangeHistory> histories, CancellationToken ct = default)
        {
            foreach (var history in histories)
            {
                await AddAsync(history, ct);
            }
        }
    }

    public sealed class ConcurrencyBarrierState
    {
        private int _totalCallCount;
        private int _arrivedCount;
        private readonly TaskCompletionSource _bothArrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly object _lock = new();

        public int TotalCallCount => _totalCallCount;
        public int ArrivedCount => _arrivedCount;
        public int ArrivedBeforeRelease { get; private set; }

        public bool ShouldWait() => Interlocked.Increment(ref _totalCallCount) <= 2;

        public async Task SignalAndWaitAsync(TimeSpan timeout, CancellationToken cancellationToken = default)
        {
            Task waitTask;
            lock (_lock)
            {
                _arrivedCount++;
                if (_arrivedCount == 2)
                {
                    ArrivedBeforeRelease = _arrivedCount;
                    _bothArrived.TrySetResult();
                }

                waitTask = _bothArrived.Task;
            }

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var completedTask = await Task.WhenAny(waitTask, Task.Delay(timeout, cts.Token));

            if (completedTask != waitTask)
            {
                throw new TimeoutException($"Barrier timed out after {timeout.TotalSeconds}s waiting for 2 concurrent requests to arrive at GetForUpdateAsync.");
            }

            await cts.CancelAsync();
        }
    }

    public sealed class ConcurrencyBarrierInventoryItemRepository(
        IInventoryItemRepository inner,
        ConcurrencyBarrierState barrierState) : IInventoryItemRepository
    {
        public Task<InventoryItem?> GetByIdAsync(Guid id, CancellationToken ct = default)
            => inner.GetByIdAsync(id, ct);

        public Task<InventoryItem?> GetWithMovementsByIdAsync(Guid id, CancellationToken ct = default)
            => inner.GetWithMovementsByIdAsync(id, ct);

        public Task<IReadOnlyList<InventoryItem>> GetByIdsAsync(IEnumerable<Guid> ids, CancellationToken ct = default)
            => inner.GetByIdsAsync(ids, ct);

        public async Task<InventoryItem?> GetForUpdateAsync(Guid id, byte[] originalRowVersion, CancellationToken ct = default)
        {
            var item = await inner.GetForUpdateAsync(id, originalRowVersion, ct);
            if (barrierState.ShouldWait())
            {
                await barrierState.SignalAndWaitAsync(TimeSpan.FromSeconds(20), ct);
            }
            return item;
        }

        public Task<bool> HasMovementsAsync(Guid id, CancellationToken ct = default)
            => inner.HasMovementsAsync(id, ct);

        public Task<bool> ExistsForInputProductAsync(
            Guid memberOrchardId, Guid inputProductId, Guid? excludedItemId = null, CancellationToken ct = default)
            => inner.ExistsForInputProductAsync(memberOrchardId, inputProductId, excludedItemId, ct);

        public Task<bool> HasReceiptMovementsAsync(Guid id, CancellationToken ct = default)
            => inner.HasReceiptMovementsAsync(id, ct);

        public Task<bool> ExistsActiveWithNameAsync(
            Guid memberOrchardId, string normalizedName, Guid? excludedItemId = null, CancellationToken ct = default)
            => inner.ExistsActiveWithNameAsync(memberOrchardId, normalizedName, excludedItemId, ct);

        public Task AddAsync(InventoryItem item, CancellationToken ct = default)
            => inner.AddAsync(item, ct);
    }
}
