using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentValidation;
using HQSCare.Api.Errors;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.InventoryItems.Commands.RecordToolPurchase;
using HQSCare.Application.Features.InventoryItems.Contracts;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using NetTopologySuite;
using NetTopologySuite.Geometries;
using NUnit.Framework;
using HQSCare.Application.Features.InventoryItems.Validation;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public class ToolPurchasesSafetyIntegrationTests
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

        var validator = scope.ServiceProvider.GetRequiredService<IValidator<RecordToolPurchaseCommand>>();

        var validCommand = new RecordToolPurchaseCommand(
            Guid.NewGuid(),
            Guid.NewGuid(),
            fakeNow.AddMinutes(-1),
            5,
            100000m,
            "Valid DI tool purchase receipt",
            [1, 2, 3, 4, 5, 6, 7, 8]);

        var exactNowCommand = validCommand with
        {
            PurchasedAt = fakeNow
        };

        var futureCommand = validCommand with
        {
            PurchasedAt = fakeNow.AddMinutes(1)
        };

        var pastResult = await validator.ValidateAsync(validCommand);
        var exactResult = await validator.ValidateAsync(exactNowCommand);
        var futureResult = await validator.ValidateAsync(futureCommand);

        Assert.Multiple(() =>
        {
            Assert.That(pastResult.IsValid, Is.True, "Valid command at fakeNow - 1 min must pass even though in future vs machine clock.");
            Assert.That(exactResult.IsValid, Is.True, "Valid command at exact fakeNow must pass.");
            Assert.That(futureResult.IsValid, Is.False, "Command at fakeNow + 1 min must fail.");
            Assert.That(futureResult.Errors.Select(e => e.ErrorCode), Does.Contain(InventoryItemValidationCodes.PurchasedAtOutOfRange));
        });
    }

    [Test]
    public async Task Safety_DeterministicConcurrentWrites_OnlyOneSucceedsAndOneReturns409()
    {
        var (client, orchardId, _, token) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var tool = await CreateToolItemAsync(client, orchardId, unitId, "Concurrent Safety Tool");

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

        var req1 = new RecordToolPurchaseRequest(
            Clock.GetUtcNow().AddMinutes(-5), 2, 20000m, "Req1_WinnerOrLoser", tool.RowVersion);
        var req2 = new RecordToolPurchaseRequest(
            Clock.GetUtcNow().AddMinutes(-5), 3, 30000m, "Req2_WinnerOrLoser", tool.RowVersion);

        var task1 = client1.PostAsJsonAsync($"/api/orchards/{orchardId}/inventory-items/{tool.Id}/tool-purchases", req1, JsonOptions);
        var task2 = client2.PostAsJsonAsync($"/api/orchards/{orchardId}/inventory-items/{tool.Id}/tool-purchases", req2, JsonOptions);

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
            var reloaded = await db.InventoryItems.AsNoTracking().Include(i => i.Movements).SingleAsync(i => i.Id == tool.Id);
            var updateHistories = await db.ChangeHistories.AsNoTracking().Where(h => h.EntityId == tool.Id && h.Action == "Update").ToListAsync();

            var req1Won = responses[0].StatusCode == HttpStatusCode.OK;
            var expectedQty = req1Won ? 2 : 3;
            var expectedAmount = req1Won ? 20000m : 30000m;
            var expectedNote = req1Won ? "Req1_WinnerOrLoser" : "Req2_WinnerOrLoser";

            Assert.Multiple(() =>
            {
                Assert.That(reloaded.AvailableQuantity, Is.EqualTo(expectedQty));
                Assert.That(reloaded.Movements, Has.Count.EqualTo(1));
                Assert.That(reloaded.Movements.Single().Quantity, Is.EqualTo(expectedQty));
                Assert.That(reloaded.Movements.Single().Amount, Is.EqualTo(expectedAmount));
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

    [Test]
    [NonParallelizable]
    public async Task Safety_PreCommitFault_RollsBackItemAndMovementsAndAudit()
    {
        var (client, orchardId, _, _) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var tool = await CreateToolItemAsync(client, orchardId, unitId, "Rollback Safety Tool");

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
            var request = new RecordToolPurchaseRequest(
                Clock.GetUtcNow().AddMinutes(-2),
                5,
                150000m,
                "Fault simulated purchase",
                tool.RowVersion);

            using var response = await client.PostAsJsonAsync(
                $"/api/orchards/{orchardId}/inventory-items/{tool.Id}/tool-purchases", request, JsonOptions);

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

            var reloaded = await verifyDb.InventoryItems.AsNoTracking().Include(i => i.Movements).SingleAsync(i => i.Id == tool.Id);
            var historiesCount = await verifyDb.ChangeHistories.AsNoTracking().CountAsync(h => h.EntityId == tool.Id);

            Assert.Multiple(() =>
            {
                Assert.That(reloaded.RowVersion, Is.EqualTo(tool.RowVersion), "RowVersion must be completely unchanged.");
                Assert.That(reloaded.AvailableQuantity, Is.EqualTo(tool.AvailableQuantity), "AvailableQuantity must be rolled back.");
                Assert.That(reloaded.OnHandQuantity, Is.EqualTo(0m), "OnHandQuantity must be unchanged.");
                Assert.That(reloaded.WeightedAverageCost, Is.Null, "WAC must be null and unchanged.");
                Assert.That(reloaded.ReservedQuantity, Is.EqualTo(0m), "ReservedQuantity must be unchanged.");
                Assert.That(reloaded.DamagedQuantity, Is.EqualTo(0m), "DamagedQuantity must be unchanged.");
                Assert.That(reloaded.LostQuantity, Is.EqualTo(0m), "LostQuantity must be unchanged.");
                Assert.That(reloaded.RetiredQuantity, Is.EqualTo(0m), "RetiredQuantity must be unchanged.");
                Assert.That(reloaded.Movements, Has.Count.EqualTo(0), "Movements must be rolled back and empty.");
                Assert.That(historiesCount, Is.EqualTo(1), "Only initial Create history must exist.");
            });
        }
        finally
        {
            _factory.PublicationInterceptor.Reset();
        }
    }

    [Test]
    public async Task Safety_AuditHistory_CapturesClientIpFromProviderWithoutLeakage()
    {
        const string expectedIp = "198.51.100.42";
        var (client, orchardId, _, token) = await SetupOwnerAsync();
        var unitId = await SeedUnitAsync();
        var tool = await CreateToolItemAsync(client, orchardId, unitId, "IP Test Tool");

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

        var request = new RecordToolPurchaseRequest(
            Clock.GetUtcNow().AddMinutes(-5),
            2,
            50000m,
            "IP provider capture note",
            tool.RowVersion);

        using var response = await testClient.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/{tool.Id}/tool-purchases", request, JsonOptions);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var responseBody = await response.Content.ReadAsStringAsync();
        Assert.That(responseBody, Does.Not.Contain(expectedIp));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var history = await db.ChangeHistories.AsNoTracking().SingleAsync(h => h.EntityId == tool.Id && h.Action == "Update");

        Assert.Multiple(() =>
        {
            Assert.That(history.ClientIp, Is.EqualTo(expectedIp));
            Assert.That(history.OldValues, Does.Not.Contain(expectedIp));
            Assert.That(history.NewValues, Does.Not.Contain(expectedIp));
            Assert.That(history.Reason, Is.Null);
            Assert.That(history.Reason ?? string.Empty, Does.Not.Contain(expectedIp));
        });
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Safety_BackdatedToolPurchase_DoesNotRevalueVerifiedTask(bool knownInitialCost)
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
                    // Material seeded with 10 units @ 10 (WAC = 10, OnHand = 10)
                    var recRes = material.RecordStockReceipt(10m, 10m, now.AddDays(-5));
                    Assert.That(recRes.IsSuccess, Is.True);
                }
                else
                {
                    // Material seeded with 10 units via legitimate AdjustStock (WAC = null, OnHand = 10)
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

            // Create a SEPARATE reusable tool in the same orchard
            var tool = await CreateToolItemAsync(client, orchardId, unitId, "Separate Safety Tool");

            // Purchase tool via HTTP with PurchasedAt BEFORE old task verification (e.g. now.AddDays(-3) < now.AddDays(-1))
            var purchaseRequest = new RecordToolPurchaseRequest(
                now.AddDays(-3),
                3,
                75000m,
                "Backdated tool purchase entry",
                tool.RowVersion);

            using var postResp = await client.PostAsJsonAsync(
                $"/api/orchards/{orchardId}/inventory-items/{tool.Id}/tool-purchases", purchaseRequest, JsonOptions);

            Assert.That(postResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

            // Reload fresh DbContext: tool is updated prospective, closed task and material are unchanged
            using var verifyScope = _factory.Services.CreateScope();
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var reloadedTool = await verifyDb.InventoryItems.AsNoTracking().Include(i => i.Movements).SingleAsync(i => i.Id == tool.Id);
            var reloadedMat = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == materialId);
            var reloadedTask = await verifyDb.CareTasks.AsNoTracking().Include(t => t.Resources).SingleAsync(t => t.Id == taskId);
            var operationalExpensesCount = await verifyDb.OperationalExpenses.AsNoTracking().CountAsync(o => o.MemberOrchardId == orchardId);

            decimal? expectedWac = knownInitialCost ? 10m : null;
            decimal? expectedCostBasis = knownInitialCost ? 10m : null;

            Assert.Multiple(() =>
            {
                // Tool updated
                Assert.That(reloadedTool.AvailableQuantity, Is.EqualTo(tool.AvailableQuantity + 3));
                Assert.That(reloadedTool.OnHandQuantity, Is.EqualTo(0m));
                Assert.That(reloadedTool.WeightedAverageCost, Is.Null, "Tool must not have WAC.");
                Assert.That(reloadedTool.Movements, Has.Count.EqualTo(1));
                Assert.That(reloadedTool.Movements.Single().Amount, Is.EqualTo(75000m), "ToolPurchaseAmount must be exact.");
                Assert.That(reloadedTool.Movements.Single().Quantity, Is.EqualTo(3));

                // Material OnHand = 10 - 2 = 8, WAC unchanged
                Assert.That(reloadedMat.OnHandQuantity, Is.EqualTo(8m));
                Assert.That(reloadedMat.WeightedAverageCost, Is.EqualTo(expectedWac));

                // Closed task must not be mutated or revalued
                Assert.That(reloadedTask.Status, Is.EqualTo(CareTaskStatus.Verified));
                Assert.That(reloadedTask.TotalLaborCost, Is.EqualTo(50000m));

                var taskMatRes = reloadedTask.Resources.Single(r => r.InventoryItemId == materialId);
                Assert.That(taskMatRes.CostBasisAtPosting, Is.EqualTo(expectedCostBasis),
                    knownInitialCost ? "Task resource CostBasisAtPosting must remain 10m." : "Task resource CostBasisAtPosting must remain null.");
                Assert.That(taskMatRes.ActualQuantityUsed, Is.EqualTo(2m));
                Assert.That(taskMatRes.ReservedQuantity, Is.EqualTo(0m));

                // No OperationalExpense added
                Assert.That(operationalExpensesCount, Is.EqualTo(0));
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

    private static async Task<InventoryItemResponse> CreateToolItemAsync(
        HttpClient client, Guid orchardId, Guid unitId, string name = "Test Pruning Tool")
    {
        var request = new CreateLocalToolRequest(name, unitId);
        using var response = await client.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/inventory-items/tools", request);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var created = await response.Content.ReadFromJsonAsync<LocalInventoryItemResponse>(JsonOptions);
        Assert.That(created, Is.Not.Null);

        using var getResponse = await client.GetAsync($"/api/orchards/{orchardId}/inventory-items/{created!.Id}");
        Assert.That(getResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var detail = await getResponse.Content.ReadFromJsonAsync<InventoryItemResponse>(JsonOptions);
        Assert.That(detail, Is.Not.Null);
        return detail!;
    }

    private sealed class FixedClientIpProvider(string clientIp) : IClientIpProvider
    {
        public string ClientIp => clientIp;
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
