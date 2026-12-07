using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using HQSCare.Api.Controllers;
using HQSCare.Api.Errors;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.InventoryItems.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public class StockAdjustmentsSafetyIntegrationTests
{
    private static readonly DateTimeOffset SeedDate = new(2026, 11, 1, 1, 0, 0, TimeSpan.Zero);

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly List<HttpClient> _disposables = [];
    private CustomWebApplicationFactory _factory = null!;
    private HttpClient _client = null!;
    private TimeProvider Clock => _factory.Services.GetRequiredService<TimeProvider>();

    [OneTimeSetUp]
    public void OneTimeSetUp() => _factory = new CustomWebApplicationFactory();

    [SetUp]
    public void SetUp()
    {
        _disposables.Clear();
        _client = _factory.CreateClient();
    }

    [TearDown]
    public void TearDown()
    {
        _client.Dispose();
        foreach (var client in _disposables)
        {
            client.Dispose();
        }
        _disposables.Clear();
    }

    [OneTimeTearDown]
    public void OneTimeTearDown() => _factory.Dispose();

    private async Task<(HttpClient Client, Guid OrchardId, Guid OwnerId, string Token)> SetupOwnerAsync(string? role = null)
    {
        var targetRole = role ?? Roles.OrchardOwner;
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, targetRole);
        var client = _factory.CreateClient();
        _disposables.Add(client);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var orchardLegacyCode = $"INV_{suffix}".Trim().ToUpperInvariant();
        var orchard = MemberOrchard.Create(
            $"Inventory orchard {suffix}",
            "Test Address",
            ownerId: ownerId);
        db.MemberOrchards.Add(orchard);
        db.Entry(orchard).SetLegacyCatalogCode("OrchardCode", orchardLegacyCode);
        await db.SaveChangesAsync();

        return (client, orchard.Id, ownerId, token);
    }

    private async Task<Guid> SeedUnitAsync(bool active = true)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var unit = Unit.Create($"U{Guid.NewGuid():N}"[..10], $"Unit {Guid.NewGuid():N}"[..20]);
        if (!active)
        {
            Assert.That(unit.Retire().IsSuccess, Is.True, "Test unit must retire.");
        }
        db.Units.Add(unit);
        await db.SaveChangesAsync();
        return unit.Id;
    }

    private static async Task<InventoryItemDto> CreateMaterialItemAsync(
        HttpClient client, Guid orchardId, Guid unitId, string name = "Test Material")
    {
        var request = new CreateLocalMaterialRequest(name, unitId, 1.0m, null);
        using var response = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/materials", request);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var created = await response.Content.ReadFromJsonAsync<LocalInventoryItemDto>(JsonOptions);
        Assert.That(created, Is.Not.Null);

        using var getResponse = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{created!.Id}");
        Assert.That(getResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var detail = await getResponse.Content.ReadFromJsonAsync<InventoryItemDto>(JsonOptions);
        Assert.That(detail, Is.Not.Null);
        return detail!;
    }

    private async Task SeedStockAsync(Guid itemId, Func<InventoryItem, Result> mutate)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var item = await db.InventoryItems.SingleAsync(i => i.Id == itemId);
        var result = mutate(item);
        Assert.That(result.IsSuccess, Is.True, "Mutate must succeed.");
        await db.SaveChangesAsync();
    }

    private static async Task<InventoryItemDto> GetItemAsync(HttpClient client, Guid orchardId, Guid itemId)
    {
        using var response = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{itemId}");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var detail = await response.Content.ReadFromJsonAsync<InventoryItemDto>(JsonOptions);
        Assert.That(detail, Is.Not.Null);
        return detail!;
    }

    private static async Task<string> AssertProblemAsync(
        HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.That(response.StatusCode, Is.EqualTo(status));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(body.RootElement.GetProperty("status").GetInt32(), Is.EqualTo((int)status));
        Assert.That(body.RootElement.GetProperty("type").GetString(), Is.EqualTo("https://datatracker.ietf.org/doc/html/rfc9457"));
        Assert.That(body.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(code));
        Assert.That(body.RootElement.GetProperty("traceId").GetString(), Does.Match("^[0-9a-f]{32}$"));
        if (body.RootElement.TryGetProperty("detail", out var detailProp))
        {
            return detailProp.GetString() ?? string.Empty;
        }
        return string.Empty;
    }

    // =========================================================================
    // 1. DETERMINISTIC CONCURRENT WRITES (TC71-10)
    // =========================================================================

    [Test]
    public async Task Safety_DeterministicConcurrentWrites_OnlyOneSucceedsAndOneReturns409()
    {
        var (client, orchardId, _, token) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var material = await CreateMaterialItemAsync(client, orchardId, unitId, "Concurrent Safety Material");

        var barrierState = new StockAdjustmentBarrierState();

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
                        return new StockAdjustmentBarrierInventoryItemRepository(inner, barrierState);
                    });
                }
            });
        });

        using var client1 = factory.CreateClient();
        using var client2 = factory.CreateClient();
        client1.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        client2.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var req1 = new RecordStockAdjustmentRequest(11m, StockAdjustmentReason.CountDifference, "Req1_WinnerOrLoser", material.RowVersion);
        var req2 = new RecordStockAdjustmentRequest(13m, StockAdjustmentReason.CountDifference, "Req2_WinnerOrLoser", material.RowVersion);

        var task1 = client1.PostAsJsonAsync($"/api/orchards/{orchardId}/inventory-items/{material.Id}/adjustments", req1, JsonOptions);
        var task2 = client2.PostAsJsonAsync($"/api/orchards/{orchardId}/inventory-items/{material.Id}/adjustments", req2, JsonOptions);

        var responses = await Task.WhenAll(task1, task2);
        try
        {
            Assert.That(barrierState.ArrivedBeforeRelease, Is.EqualTo(2),
                "Barrier must confirm exactly 2 concurrent requests reached GetForUpdateAsync before release.");

            var statusCodes = responses.Select(r => r.StatusCode).ToList();
            Assert.Multiple(() =>
            {
                Assert.That(statusCodes, Does.Contain(HttpStatusCode.OK), "Exactly one request must succeed with 200 OK.");
                Assert.That(statusCodes, Does.Contain(HttpStatusCode.Conflict), "The colliding request must fail with 409 Conflict.");
            });

            var conflictResponse = responses.Single(r => r.StatusCode == HttpStatusCode.Conflict);
            Assert.That(conflictResponse.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));

            using var doc = JsonDocument.Parse(await conflictResponse.Content.ReadAsStringAsync());
            var root = doc.RootElement;
            Assert.Multiple(() =>
            {
                Assert.That(root.GetProperty("status").GetInt32(), Is.EqualTo((int)HttpStatusCode.Conflict));
                Assert.That(root.GetProperty("type").GetString(), Is.EqualTo("https://datatracker.ietf.org/doc/html/rfc9457"));
                Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo(CommonErrors.ConcurrencyConflict.Code));
                Assert.That(root.GetProperty("traceId").GetString(), Does.Match("^[0-9a-f]{32}$"));
            });

            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var reloaded = await db.InventoryItems.AsNoTracking().Include(i => i.Movements).SingleAsync(i => i.Id == material.Id);
            var updateHistories = await db.ChangeHistories.AsNoTracking().Where(h => h.EntityId == material.Id && h.Action == "Update").ToListAsync();

            var req1Won = responses[0].StatusCode == HttpStatusCode.OK;
            var expectedQty = req1Won ? 11m : 13m;
            var expectedNote = req1Won ? "Req1_WinnerOrLoser" : "Req2_WinnerOrLoser";

            Assert.Multiple(() =>
            {
                Assert.That(reloaded.OnHandQuantity, Is.EqualTo(expectedQty));
                Assert.That(reloaded.Movements, Has.Count.EqualTo(1));
                Assert.That(reloaded.Movements.Single().Quantity, Is.EqualTo(expectedQty));
                Assert.That(reloaded.Movements.Single().Note, Is.EqualTo(expectedNote));
                Assert.That(updateHistories, Has.Count.EqualTo(1));
            });
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }
    }

    // =========================================================================
    // 2. PRE-COMMIT FAULT ROLLBACK (TC71-11)
    // =========================================================================

    [Test]
    [NonParallelizable]
    public async Task Safety_PreCommitFault_RollsBackItemAndMovementAndAudit()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var material = await CreateMaterialItemAsync(client, orchardId, unitId, "Rollback Safety Material");

        await SeedStockAsync(material.Id, m => m.RecordStockReceipt(10m, 50000m, SeedDate));
        var freshDto = await GetItemAsync(client, orchardId, material.Id);

        _factory.PublicationInterceptor.Reset();

        var itemSqlWriteObserved = false;
        var movementSqlWriteObserved = false;
        var auditSqlWriteObserved = false;
        var faultTriggered = false;

        _factory.PublicationInterceptor.OnTransactionCommittingAsync = _ =>
        {
            lock (_factory.PublicationInterceptor.ExecutedCommands)
            {
                itemSqlWriteObserved = _factory.PublicationInterceptor.ExecutedCommands
                    .Any(cmd => cmd.Contains("InventoryItems", StringComparison.OrdinalIgnoreCase) &&
                                cmd.Contains("UPDATE", StringComparison.OrdinalIgnoreCase));

                movementSqlWriteObserved = _factory.PublicationInterceptor.ExecutedCommands
                    .Any(cmd => cmd.Contains("InventoryMovements", StringComparison.OrdinalIgnoreCase) &&
                                cmd.Contains("INSERT", StringComparison.OrdinalIgnoreCase));

                auditSqlWriteObserved = _factory.PublicationInterceptor.ExecutedCommands
                    .Any(cmd => cmd.Contains("ChangeHistories", StringComparison.OrdinalIgnoreCase) &&
                                cmd.Contains("INSERT", StringComparison.OrdinalIgnoreCase));
            }

            if (itemSqlWriteObserved && movementSqlWriteObserved && auditSqlWriteObserved)
            {
                faultTriggered = true;
                throw new InvalidOperationException("Simulated pre-commit database transaction fault after SQL write.");
            }

            return Task.CompletedTask;
        };

        try
        {
            var request = new RecordStockAdjustmentRequest(
                4m, StockAdjustmentReason.CountDifference, "Fault simulated adjustment", freshDto.RowVersion);

            using var response = await client.PostAsJsonAsync(
                $"/api/orchards/{orchardId}/inventory-items/{material.Id}/adjustments", request, JsonOptions);

            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));

            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var root = doc.RootElement;
            Assert.Multiple(() =>
            {
                Assert.That(root.GetProperty("status").GetInt32(), Is.EqualTo((int)HttpStatusCode.InternalServerError));
                Assert.That(root.GetProperty("type").GetString(), Is.EqualTo("https://datatracker.ietf.org/doc/html/rfc9457"));
                Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo(ApiErrorCodes.UnexpectedError));
                Assert.That(root.GetProperty("traceId").GetString(), Does.Match("^[0-9a-f]{32}$"));
            });

            Assert.Multiple(() =>
            {
                Assert.That(itemSqlWriteObserved, Is.True, "Item SQL UPDATE command must have executed in transaction before fault.");
                Assert.That(movementSqlWriteObserved, Is.True, "Movement SQL INSERT command must have executed in transaction before fault.");
                Assert.That(auditSqlWriteObserved, Is.True, "Audit SQL INSERT command must have executed in transaction before fault.");
                Assert.That(faultTriggered, Is.True, "Fault must have been triggered prior to transaction commit.");
            });

            using var verifyScope = _factory.Services.CreateScope();
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var reloaded = await verifyDb.InventoryItems.AsNoTracking().Include(i => i.Movements).SingleAsync(i => i.Id == material.Id);
            var historiesCount = await verifyDb.ChangeHistories.AsNoTracking().CountAsync(h => h.EntityId == material.Id);

            Assert.Multiple(() =>
            {
                Assert.That(reloaded.RowVersion, Is.EqualTo(freshDto.RowVersion), "RowVersion must be completely unchanged.");
                Assert.That(reloaded.OnHandQuantity, Is.EqualTo(10m), "OnHandQuantity must be rolled back to 10m.");
                Assert.That(reloaded.WeightedAverageCost, Is.EqualTo(50000m), "WAC must be preserved.");
                Assert.That(reloaded.Movements, Has.Count.EqualTo(1), "Only initial Receipt movement must exist.");
                Assert.That(historiesCount, Is.EqualTo(1), "Only initial Create history must exist.");
            });
        }
        finally
        {
            _factory.PublicationInterceptor.Reset();
        }
    }

    // =========================================================================
    // 3. AUDIT WITH SERVER CLOCK, REASON AND CLIENT IP (TC71-12)
    // =========================================================================

    [Test]
    public async Task Safety_Audit_UsesServerClockReasonAndClientIpWithoutLeakage()
    {
        const string expectedIp = "198.51.100.71";
        var (client, orchardId, ownerId, token) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var material = await CreateMaterialItemAsync(client, orchardId, unitId, "Audit IP Material");

        await SeedStockAsync(material.Id, m => m.RecordStockReceipt(10m, 50000m, SeedDate));
        var freshDto = await GetItemAsync(client, orchardId, material.Id);

        using var factory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IClientIpProvider>();
                services.AddScoped<IClientIpProvider>(_ => new FixedClientIpProvider(expectedIp));
            });
        });

        using var testClient = factory.CreateClient();
        testClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var request = new RecordStockAdjustmentRequest(
            4m, StockAdjustmentReason.Spoilage, "IP audit note", freshDto.RowVersion);

        var before = Clock.GetUtcNow();
        using var response = await testClient.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{material.Id}/adjustments", request, JsonOptions);
        var after = Clock.GetUtcNow();

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var responseBody = await response.Content.ReadAsStringAsync();
        Assert.That(responseBody, Does.Not.Contain(expectedIp));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var reloaded = await db.InventoryItems.AsNoTracking().Include(i => i.Movements).SingleAsync(i => i.Id == material.Id);
        var history = await db.ChangeHistories.AsNoTracking().SingleAsync(h => h.EntityId == material.Id && h.Action == "Update");
        var adjustmentMovement = reloaded.Movements.Single(m => m.MovementType == MovementType.Adjustment);

        Assert.Multiple(() =>
        {
            Assert.That(history.ClientIp, Is.EqualTo(expectedIp));
            Assert.That(history.Reason, Is.EqualTo(nameof(StockAdjustmentReason.Spoilage)));
            Assert.That(history.ChangedFields, Is.EqualTo(nameof(InventoryItem.OnHandQuantity)));
            Assert.That(history.ChangedBy, Is.EqualTo(ownerId));
            Assert.That(history.ActorType, Is.EqualTo(ActorType.User));

            Assert.That(adjustmentMovement.MovementDate, Is.GreaterThanOrEqualTo(before));
            Assert.That(adjustmentMovement.MovementDate, Is.LessThanOrEqualTo(after));
            Assert.That(adjustmentMovement.MovementDate, Is.EqualTo(history.ChangedAt));

            Assert.That(history.OldValues, Does.Not.Contain(expectedIp));
            Assert.That(history.NewValues, Does.Not.Contain(expectedIp));

            using var newValuesDoc = JsonDocument.Parse(history.NewValues!);
            var root = newValuesDoc.RootElement;
            Assert.That(root.GetProperty("AdjustmentMovementId").GetGuid(), Is.EqualTo(adjustmentMovement.Id));
            Assert.That(root.GetProperty("Delta").GetDecimal(), Is.EqualTo(-6m));
            Assert.That(root.GetProperty("OnHandQuantity").GetDecimal(), Is.EqualTo(4m));
        });
    }

    // =========================================================================
    // 4. VALUE OUT OF RANGE (TC71-08)
    // =========================================================================

    [Test]
    public async Task Safety_ValueOutOfRange_Returns400WithoutWriting()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var material = await CreateMaterialItemAsync(client, orchardId, unitId, "Range Safety Material");

        using (var seedScope = _factory.Services.CreateScope())
        {
            var seedDb = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbItem = await seedDb.InventoryItems.SingleAsync(i => i.Id == material.Id);
            seedDb.Entry(dbItem).Property(x => x.OnHandQuantity).CurrentValue = -99999999999999.9999m;
            await seedDb.SaveChangesAsync();
        }

        var freshDto = await GetItemAsync(client, orchardId, material.Id);
        Assert.That(freshDto.OnHandQuantity, Is.EqualTo(-99999999999999.9999m));

        var request = new RecordStockAdjustmentRequest(
            1m, StockAdjustmentReason.CountDifference, "Extreme delta adjustment attempt", freshDto.RowVersion);

        using var response = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{material.Id}/adjustments", request, JsonOptions);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, InventoryItemErrors.AdjustmentValueOutOfRange.Code);

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var reloaded = await verifyDb.InventoryItems.AsNoTracking().Include(i => i.Movements).SingleAsync(i => i.Id == material.Id);
        var updateHistoriesCount = await verifyDb.ChangeHistories.AsNoTracking().CountAsync(h => h.EntityId == material.Id && h.Action == "Update");

        Assert.Multiple(() =>
        {
            Assert.That(reloaded.OnHandQuantity, Is.EqualTo(-99999999999999.9999m));
            Assert.That(reloaded.Movements, Is.Empty);
            Assert.That(updateHistoriesCount, Is.EqualTo(0));
        });
    }

    private sealed class FixedClientIpProvider(string clientIp) : IClientIpProvider
    {
        public string ClientIp => clientIp;
    }

    public sealed class StockAdjustmentBarrierState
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

    public sealed class StockAdjustmentBarrierInventoryItemRepository(
        IInventoryItemRepository inner,
        StockAdjustmentBarrierState barrierState) : IInventoryItemRepository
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
