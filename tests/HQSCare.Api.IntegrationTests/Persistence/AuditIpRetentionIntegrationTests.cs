using System.Data.Common;
using System.Text.RegularExpressions;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Persistence.Repositories;
using HQSCare.Infrastructure.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Persistence;

[TestFixture]
public sealed class AuditIpRetentionIntegrationTests
{
    private TestRetentionFactory _factory = null!;

    [SetUp]
    public void SetUp()
    {
        _factory = new TestRetentionFactory();
    }

    [TearDown]
    public async Task TearDownAsync()
    {
        await _factory.DisposeAsync();
    }

    [Test]
    public async Task ClearExpiredBatchAsync_ClearsOnlyExpiredRowsWithClientIp_PreservesAllOtherFields()
    {
        var cutoff = DateTimeOffset.UtcNow.AddDays(-30);
        var entityId = Guid.NewGuid();
        var actorId = await TestAuthHelpers.SeedUserAsync(
            _factory,
            $"actor_{Guid.NewGuid():N}"[..20],
            $"actor_{Guid.NewGuid():N}@hqscare.com",
            "StrongPassword123!");

        var expiredWithIp = ChangeHistory.Create(
            "Plant", entityId, "Update", "VarietyId,PlantingDate",
            "{\"varietyId\":\"11111111-1111-1111-1111-111111111111\"}",
            "{\"varietyId\":\"22222222-2222-2222-2222-222222222222\"}",
            "Correction", actorId, ActorType.User, cutoff.AddDays(-1), "192.0.2.1");

        var activeWithIp = ChangeHistory.Create(
            "Plant", entityId, "Update", "VarietyId",
            "{}", "{}", "New plant", actorId, ActorType.User, cutoff.AddDays(1), "192.0.2.2");

        var expiredWithoutIp = ChangeHistory.Create(
            "Plant", entityId, "Update", "Notes",
            null, null, null, null, ActorType.BackgroundJob, cutoff.AddDays(-1));

        using (var scope = _factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await context.ChangeHistories.AddRangeAsync(expiredWithIp, activeWithIp, expiredWithoutIp);
            await context.SaveChangesAsync();

            var store = new AuditIpRetentionStore(context);
            var cleared = await store.ClearExpiredBatchAsync(cutoff, CancellationToken.None);
            Assert.That(cleared, Is.GreaterThanOrEqualTo(1));
        }

        // Verify with fresh scope and AsNoTracking() so change tracker cache does not mask DB state.
        using (var verifyScope = _factory.Services.CreateScope())
        {
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var reloadedExpired = await verifyDb.ChangeHistories.AsNoTracking().SingleAsync(h => h.Id == expiredWithIp.Id);
            var reloadedActive = await verifyDb.ChangeHistories.AsNoTracking().SingleAsync(h => h.Id == activeWithIp.Id);
            var reloadedNoIp = await verifyDb.ChangeHistories.AsNoTracking().SingleAsync(h => h.Id == expiredWithoutIp.Id);

            Assert.Multiple(() =>
            {
                Assert.That(reloadedExpired.ClientIp, Is.Null);
                Assert.That(reloadedExpired.EntityType, Is.EqualTo("Plant"));
                Assert.That(reloadedExpired.EntityId, Is.EqualTo(entityId));
                Assert.That(reloadedExpired.Action, Is.EqualTo("Update"));
                Assert.That(reloadedExpired.ChangedFields, Is.EqualTo("VarietyId,PlantingDate"));
                Assert.That(reloadedExpired.OldValues, Is.EqualTo("{\"varietyId\":\"11111111-1111-1111-1111-111111111111\"}"));
                Assert.That(reloadedExpired.NewValues, Is.EqualTo("{\"varietyId\":\"22222222-2222-2222-2222-222222222222\"}"));
                Assert.That(reloadedExpired.Reason, Is.EqualTo("Correction"));
                Assert.That(reloadedExpired.ChangedBy, Is.EqualTo(actorId));
                Assert.That(reloadedExpired.ActorType, Is.EqualTo(ActorType.User));
                Assert.That(reloadedExpired.ChangedAt, Is.EqualTo(expiredWithIp.ChangedAt));

                Assert.That(reloadedActive.ClientIp, Is.EqualTo("192.0.2.2"));
                Assert.That(reloadedNoIp.ClientIp, Is.Null);
            });
        }
    }

    [Test]
    public async Task ClearExpiredBatchAsync_CutoffBoundaryExactAndTicks_RespectsLessThanOrEqualToPredicate()
    {
        var cutoff = DateTimeOffset.UtcNow.AddDays(-30);
        var exactCutoff = ChangeHistory.Create("Plant", Guid.NewGuid(), "Update", null, null, null, null, null, ActorType.BackgroundJob, cutoff, "192.0.2.10");
        var oneTickBefore = ChangeHistory.Create("Plant", Guid.NewGuid(), "Update", null, null, null, null, null, ActorType.BackgroundJob, cutoff.AddTicks(-1), "192.0.2.11");
        var oneTickAfter = ChangeHistory.Create("Plant", Guid.NewGuid(), "Update", null, null, null, null, null, ActorType.BackgroundJob, cutoff.AddTicks(1), "192.0.2.12");

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.ChangeHistories.AddRangeAsync(exactCutoff, oneTickBefore, oneTickAfter);
            await db.SaveChangesAsync();

            var store = new AuditIpRetentionStore(db);
            await store.ClearExpiredBatchAsync(cutoff, CancellationToken.None);
        }

        using (var verifyScope = _factory.Services.CreateScope())
        {
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var rExact = await verifyDb.ChangeHistories.AsNoTracking().SingleAsync(h => h.Id == exactCutoff.Id);
            var rBefore = await verifyDb.ChangeHistories.AsNoTracking().SingleAsync(h => h.Id == oneTickBefore.Id);
            var rAfter = await verifyDb.ChangeHistories.AsNoTracking().SingleAsync(h => h.Id == oneTickAfter.Id);

            Assert.Multiple(() =>
            {
                Assert.That(rExact.ClientIp, Is.Null);
                Assert.That(rBefore.ClientIp, Is.Null);
                Assert.That(rAfter.ClientIp, Is.EqualTo("192.0.2.12"));
            });
        }
    }

    [Test]
    public async Task ClearExpiredBatchAsync_MultiBatch_ClearsInBatchesOf500UntilExhausted()
    {
        var cutoff = DateTimeOffset.UtcNow.AddDays(-30);
        const int totalRows = 505;
        var histories = new List<ChangeHistory>(totalRows);
        for (var i = 0; i < totalRows; i++)
        {
            histories.Add(ChangeHistory.Create(
                "Plant", Guid.NewGuid(), "Update", null, null, null, null, null,
                ActorType.BackgroundJob, cutoff.AddDays(-1), $"10.0.{i / 256}.{i % 256}"));
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.ChangeHistories.AddRangeAsync(histories);
            await db.SaveChangesAsync();

            var store = new AuditIpRetentionStore(db);

            // First batch clears up to 500 rows
            var firstBatch = await store.ClearExpiredBatchAsync(cutoff, CancellationToken.None);
            Assert.That(firstBatch, Is.EqualTo(500));

            // Second batch clears remaining 5 rows
            var secondBatch = await store.ClearExpiredBatchAsync(cutoff, CancellationToken.None);
            Assert.That(secondBatch, Is.EqualTo(5));

            // Third batch has nothing left to clear
            var thirdBatch = await store.ClearExpiredBatchAsync(cutoff, CancellationToken.None);
            Assert.That(thirdBatch, Is.EqualTo(0));
        }

        using (var verifyScope = _factory.Services.CreateScope())
        {
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var ids = histories.Select(h => h.Id).ToList();
            var remainingWithIp = await verifyDb.ChangeHistories.AsNoTracking()
                .CountAsync(h => ids.Contains(h.Id) && h.ClientIp != null);

            Assert.That(remainingWithIp, Is.EqualTo(0));
        }
    }

    [Test]
    public async Task HasExpiredAsync_DetectsPresenceOfExpiredRowsWithClientIp_AndReturnsFalseWhenDrained()
    {
        var cutoff = DateTimeOffset.UtcNow.AddDays(-30);
        var expired = ChangeHistory.Create("Plant", Guid.NewGuid(), "Update", null, null, null, null, null, ActorType.BackgroundJob, cutoff.AddDays(-2), "192.0.2.3");

        using (var scope = _factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await context.ChangeHistories.AddAsync(expired);
            await context.SaveChangesAsync();

            var store = new AuditIpRetentionStore(context);
            var hasExpiredBefore = await store.HasExpiredAsync(cutoff, CancellationToken.None);
            Assert.That(hasExpiredBefore, Is.True);

            await store.ClearExpiredBatchAsync(cutoff, CancellationToken.None);

            var hasExpiredAfter = await store.HasExpiredAsync(cutoff, CancellationToken.None);
            Assert.That(hasExpiredAfter, Is.False);
        }
    }

    [Test]
    public async Task ClearExpiredBatchAsync_GuardedSql_DoesNotTouchNonPlantOrUnknownHistoryUnlessExpiredWithIp()
    {
        var cutoff = DateTimeOffset.UtcNow.AddDays(-30);
        var nonPlantExpired = ChangeHistory.Create("Orchard", Guid.NewGuid(), "Update", null, null, null, null, null, ActorType.BackgroundJob, cutoff.AddDays(-2), "192.0.2.50");
        var unknownExpired = ChangeHistory.Create("UnknownEntity", Guid.NewGuid(), "Delete", null, null, null, null, null, ActorType.BackgroundJob, cutoff.AddDays(-2), "192.0.2.51");
        var plantExpiredNullIp = ChangeHistory.Create("Plant", Guid.NewGuid(), "Update", null, null, null, null, null, ActorType.BackgroundJob, cutoff.AddDays(-2));
        var plantActiveWithIp = ChangeHistory.Create("Plant", Guid.NewGuid(), "Update", null, null, null, null, null, ActorType.BackgroundJob, cutoff.AddDays(2), "192.0.2.52");

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.ChangeHistories.AddRangeAsync(nonPlantExpired, unknownExpired, plantExpiredNullIp, plantActiveWithIp);
            await db.SaveChangesAsync();

            var store = new AuditIpRetentionStore(db);
            await store.ClearExpiredBatchAsync(cutoff, CancellationToken.None);
        }

        using (var verifyScope = _factory.Services.CreateScope())
        {
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var rNonPlant = await verifyDb.ChangeHistories.AsNoTracking().SingleAsync(h => h.Id == nonPlantExpired.Id);
            var rUnknown = await verifyDb.ChangeHistories.AsNoTracking().SingleAsync(h => h.Id == unknownExpired.Id);
            var rNullIp = await verifyDb.ChangeHistories.AsNoTracking().SingleAsync(h => h.Id == plantExpiredNullIp.Id);
            var rActive = await verifyDb.ChangeHistories.AsNoTracking().SingleAsync(h => h.Id == plantActiveWithIp.Id);

            Assert.Multiple(() =>
            {
                // Expired non-plant and unknown entities are covered by the table-wide policy and their IP is cleared
                Assert.That(rNonPlant.ClientIp, Is.Null);
                Assert.That(rUnknown.ClientIp, Is.Null);

                // Null IP remains null
                Assert.That(rNullIp.ClientIp, Is.Null);

                // Active IP within 30 days is preserved
                Assert.That(rActive.ClientIp, Is.EqualTo("192.0.2.52"));
            });
        }
    }

    [Test]
    public async Task ClearExpiredBatchAsync_ConcurrentInstances_IdempotentAndThreadSafe()
    {
        var cutoff = DateTimeOffset.UtcNow.AddDays(-30);
        var expiredList = new List<ChangeHistory>(20);
        for (var i = 0; i < 20; i++)
        {
            expiredList.Add(ChangeHistory.Create(
                "Plant", Guid.NewGuid(), "Update", null, null, null, null, null,
                ActorType.BackgroundJob, cutoff.AddDays(-1), $"198.51.100.{i + 1}"));
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.ChangeHistories.AddRangeAsync(expiredList);
            await db.SaveChangesAsync();
        }

        // Run two separate store instances concurrently
        using var scope1 = _factory.Services.CreateScope();
        using var scope2 = _factory.Services.CreateScope();
        var store1 = new AuditIpRetentionStore(scope1.ServiceProvider.GetRequiredService<ApplicationDbContext>());
        var store2 = new AuditIpRetentionStore(scope2.ServiceProvider.GetRequiredService<ApplicationDbContext>());

        var task1 = store1.ClearExpiredBatchAsync(cutoff, CancellationToken.None);
        var task2 = store2.ClearExpiredBatchAsync(cutoff, CancellationToken.None);
        await Task.WhenAll(task1, task2);

        using (var verifyScope = _factory.Services.CreateScope())
        {
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var ids = expiredList.Select(x => x.Id).ToList();
            var remainingWithIp = await verifyDb.ChangeHistories.AsNoTracking()
                .CountAsync(h => ids.Contains(h.Id) && h.ClientIp != null);

            Assert.That(remainingWithIp, Is.EqualTo(0));

            // Subsequent run is idempotent and returns 0
            var store3 = new AuditIpRetentionStore(verifyDb);
            var subsequent = await store3.ClearExpiredBatchAsync(cutoff, CancellationToken.None);
            Assert.That(subsequent, Is.EqualTo(0));
        }
    }

    [Test]
    public async Task ClearExpiredBatchAsync_ConcurrentInstances_RepeatedAndMultiWorker_DoesNotDeadlockAndDrainsAll()
    {
        var cutoff = DateTimeOffset.UtcNow.AddDays(-30);
        var activeSeed = new List<ChangeHistory>(500);
        for (var i = 0; i < 500; i++)
        {
            activeSeed.Add(ChangeHistory.Create(
                "Plant", Guid.NewGuid(), "Update", null, null, null, null, null,
                ActorType.BackgroundJob, cutoff.AddDays(5), $"192.0.2.{(i % 200) + 1}"));
        }

        using (var seedScope = _factory.Services.CreateScope())
        {
            var db = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.ChangeHistories.AddRangeAsync(activeSeed);
            await db.SaveChangesAsync();
        }

        const int rounds = 15;
        for (var round = 0; round < rounds; round++)
        {
            var batchSize = round == rounds - 1 ? 550 : 40;
            var roundExpired = new List<ChangeHistory>(batchSize);
            for (var i = 0; i < batchSize; i++)
            {
                roundExpired.Add(ChangeHistory.Create(
                    "Plant", Guid.NewGuid(), "Update", null, null, null, null, null,
                    ActorType.BackgroundJob, cutoff.AddHours(-(1 + (i % 5))), $"198.51.100.{(i % 200) + 1}"));
            }

            using (var roundScope = _factory.Services.CreateScope())
            {
                var db = roundScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                await db.ChangeHistories.AddRangeAsync(roundExpired);
                await db.SaveChangesAsync();
            }

            var totalCleared = 0;
            while (true)
            {
                var workerScopes = new AsyncServiceScope[4];
                int[] clearedCounts;
                try
                {
                    var stores = new AuditIpRetentionStore[4];
                    for (var w = 0; w < 4; w++)
                    {
                        workerScopes[w] = _factory.Services.CreateAsyncScope();
                        var db = workerScopes[w].ServiceProvider.GetRequiredService<ApplicationDbContext>();
                        await db.Database.OpenConnectionAsync();
                        stores[w] = new AuditIpRetentionStore(db);
                    }

                    var workerTasks = new Task<int>[4];
                    for (var w = 0; w < 4; w++)
                    {
                        var store = stores[w];
                        workerTasks[w] = Task.Run(() => store.ClearExpiredBatchAsync(cutoff, CancellationToken.None));
                    }

                    clearedCounts = await Task.WhenAll(workerTasks);
                }
                finally
                {
                    foreach (var workerScope in workerScopes)
                    {
                        await workerScope.DisposeAsync();
                    }
                }

                var roundSum = clearedCounts.Sum();
                totalCleared += roundSum;

                using var checkScope = _factory.Services.CreateScope();
                var checkDb = checkScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var checkStore = new AuditIpRetentionStore(checkDb);
                if (!await checkStore.HasExpiredAsync(cutoff, CancellationToken.None))
                {
                    break;
                }
            }

            Assert.That(totalCleared, Is.GreaterThanOrEqualTo(batchSize));
        }

        using (var verifyScope = _factory.Services.CreateScope())
        {
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var activeIds = activeSeed.Select(x => x.Id).ToList();
            var remainingActiveWithIp = await verifyDb.ChangeHistories.AsNoTracking()
                .CountAsync(h => activeIds.Contains(h.Id) && h.ClientIp != null);
            var anyExpiredRemaining = await new AuditIpRetentionStore(verifyDb).HasExpiredAsync(cutoff, CancellationToken.None);

            Assert.Multiple(() =>
            {
                Assert.That(remainingActiveWithIp, Is.EqualTo(activeSeed.Count));
                Assert.That(anyExpiredRemaining, Is.False);
            });
        }
    }

    [Test]
    public async Task ClearExpiredBatchAsync_ConcurrentWithActiveAuditInserts_PreservesAndDoesNotBlockNewInserts()
    {
        var cutoff = DateTimeOffset.UtcNow.AddDays(-30);
        var expiredSeed = new List<ChangeHistory>(500);
        for (var i = 0; i < 500; i++)
        {
            expiredSeed.Add(ChangeHistory.Create(
                "Plant", Guid.NewGuid(), "Update", null, null, null, null, null,
                ActorType.BackgroundJob, cutoff.AddDays(-2), $"198.51.100.{(i % 200) + 1}"));
        }

        using (var seedScope = _factory.Services.CreateScope())
        {
            var db = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.ChangeHistories.AddRangeAsync(expiredSeed);
            await db.SaveChangesAsync();
        }

        var insertedIds = new List<Guid>(10);
        var clearTask1 = Task.Run(async () =>
        {
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            return await new AuditIpRetentionStore(db).ClearExpiredBatchAsync(cutoff, CancellationToken.None);
        });
        var clearTask2 = Task.Run(async () =>
        {
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            return await new AuditIpRetentionStore(db).ClearExpiredBatchAsync(cutoff, CancellationToken.None);
        });
        var insertTasks = Enumerable.Range(0, 10).Select(i => Task.Run(async () =>
        {
            var row = ChangeHistory.Create(
                "Plant", Guid.NewGuid(), "Update", null, null, null, null, null,
                ActorType.BackgroundJob, cutoff.AddDays(30), $"192.0.2.{i + 10}");
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.ChangeHistories.AddAsync(row);
            await db.SaveChangesAsync();
            return row.Id;
        })).ToArray();

        await Task.WhenAll(clearTask1, clearTask2);
        insertedIds.AddRange(await Task.WhenAll(insertTasks));

        using (var verifyScope = _factory.Services.CreateScope())
        {
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var expiredIds = expiredSeed.Select(x => x.Id).ToList();
            var remainingExpiredWithIp = await verifyDb.ChangeHistories.AsNoTracking()
                .CountAsync(h => expiredIds.Contains(h.Id) && h.ClientIp != null);
            var preservedActiveWithIp = await verifyDb.ChangeHistories.AsNoTracking()
                .CountAsync(h => insertedIds.Contains(h.Id) && h.ClientIp != null);

            Assert.Multiple(() =>
            {
                Assert.That(remainingExpiredWithIp, Is.EqualTo(0));
                Assert.That(preservedActiveWithIp, Is.EqualTo(10));
            });
        }
    }

    [Test]
    public async Task AuditIpRetention_GeneratedSql_AssertsRelationalShape_WithoutParameterLeaks()
    {
        var interceptor = new SqlCaptureInterceptor();
        using var customFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor>(interceptor);
            });
        });

        using (var scope = customFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var store = new AuditIpRetentionStore(db);
            var cutoff = DateTimeOffset.UtcNow.AddDays(-30);

            interceptor.Commands.Clear();
            await store.ClearExpiredBatchAsync(cutoff, CancellationToken.None);
            await store.HasExpiredAsync(cutoff, CancellationToken.None);
        }

        Assert.Multiple(() =>
        {
            var clearCommand = interceptor.Commands.FirstOrDefault(c => c.CommandText.Contains("UPDATE", StringComparison.OrdinalIgnoreCase));
            Assert.That(clearCommand, Is.Not.Null, "ClearExpiredBatchAsync must execute an UPDATE command.");

            var clearSql = clearCommand!.CommandText;

            // 1. SET clause: must be strictly ClientIp = NULL and no other columns
            var setIndex = clearSql.IndexOf("SET", StringComparison.OrdinalIgnoreCase);
            var fromIndex = clearSql.IndexOf("FROM", setIndex, StringComparison.OrdinalIgnoreCase);
            if (fromIndex < 0)
            {
                fromIndex = clearSql.IndexOf("WHERE", setIndex, StringComparison.OrdinalIgnoreCase);
            }
            Assert.That(setIndex, Is.GreaterThanOrEqualTo(0), "UPDATE command must contain SET clause.");
            Assert.That(fromIndex, Is.GreaterThan(setIndex), "UPDATE command must contain FROM or WHERE clause after SET.");
            var setClause = clearSql.Substring(setIndex, fromIndex - setIndex);

            Assert.That(setClause, Does.Contain("ClientIp"));
            Assert.That(setClause, Does.Contain("NULL"));
            Assert.That(setClause, Does.Not.Contain("EntityType"));
            Assert.That(setClause, Does.Not.Contain("Action"));
            Assert.That(setClause, Does.Not.Contain("ChangedFields"));
            Assert.That(setClause, Does.Not.Contain("OldValues"));
            Assert.That(setClause, Does.Not.Contain("NewValues"));
            Assert.That(setClause, Does.Not.Contain("Reason"));
            Assert.That(setClause, Does.Not.Contain("ChangedBy"));
            Assert.That(setClause, Does.Not.Contain("ActorType"));
            Assert.That(setClause, Does.Not.Contain("ChangedAt"));
            Assert.That(setClause, Does.Not.Contain("'"), "SET clause must not set string literals or values other than NULL.");

            // 2. Separate outer WHERE and bounded subquery
            var selectSubqueryIndex = clearSql.IndexOf("SELECT", fromIndex, StringComparison.OrdinalIgnoreCase);
            Assert.That(selectSubqueryIndex, Is.GreaterThan(fromIndex), "UPDATE command must contain an inner bounded subquery.");

            var outerPart = clearSql.Substring(fromIndex, selectSubqueryIndex - fromIndex);
            var subqueryPart = clearSql.Substring(selectSubqueryIndex);

            // Outer WHERE must independently enforce cutoff and non-null ClientIp
            Assert.That(outerPart, Does.Contain("WHERE"), "Outer UPDATE must contain WHERE clause.");
            Assert.That(outerPart, Does.Contain("ClientIp").And.Contain("IS NOT NULL"), "Outer UPDATE must guard ClientIp IS NOT NULL.");
            Assert.That(outerPart, Does.Contain("ChangedAt").And.Contain("<="), "Outer UPDATE must guard ChangedAt <= cutoff.");

            // Inner subquery must independently enforce cutoff and non-null ClientIp
            Assert.That(subqueryPart, Does.Contain("WHERE"), "Inner subquery must contain WHERE clause.");
            Assert.That(subqueryPart, Does.Contain("ClientIp").And.Contain("IS NOT NULL"), "Inner subquery must guard ClientIp IS NOT NULL.");
            Assert.That(subqueryPart, Does.Contain("ChangedAt").And.Contain("<="), "Inner subquery must guard ChangedAt <= cutoff.");

            // Inner subquery must enforce order: ChangedAt THEN Id
            var orderByIndex = subqueryPart.IndexOf("ORDER BY", StringComparison.OrdinalIgnoreCase);
            Assert.That(orderByIndex, Is.GreaterThanOrEqualTo(0), "Inner subquery must contain ORDER BY clause.");
            var orderByClause = subqueryPart.Substring(orderByIndex);
            var changedAtPos = orderByClause.IndexOf("ChangedAt", StringComparison.OrdinalIgnoreCase);
            var idPos = orderByClause.IndexOf("Id", StringComparison.OrdinalIgnoreCase);
            Assert.That(changedAtPos, Is.GreaterThanOrEqualTo(0), "ORDER BY must order by ChangedAt.");
            Assert.That(idPos, Is.GreaterThan(changedAtPos), "ORDER BY must order by ChangedAt then Id.");

            // Inner subquery batch bound: strictly validate that TOP or FETCH specifies exactly operand 500
            var topMatch = Regex.Match(subqueryPart, @"\bTOP\s*\(?\s*([@\w\d]+)\s*\)?", RegexOptions.IgnoreCase);
            var fetchMatch = Regex.Match(subqueryPart, @"\bFETCH\s+(?:FIRST|NEXT)\s+([@\w\d]+)\s+ROWS\s+ONLY\b", RegexOptions.IgnoreCase);

            Assert.That(topMatch.Success || fetchMatch.Success, Is.True, "Inner subquery must specify TOP or FETCH limit.");

            var operand = topMatch.Success ? topMatch.Groups[1].Value : fetchMatch.Groups[1].Value;

            if (int.TryParse(operand, out var literalBound))
            {
                Assert.That(literalBound, Is.EqualTo(500), "Literal batch limit in subquery TOP/FETCH must be exactly 500.");
            }
            else
            {
                var param = clearCommand.Parameters.FirstOrDefault(p =>
                    string.Equals(p.ParameterName, operand, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(p.ParameterName.TrimStart('@'), operand.TrimStart('@'), StringComparison.OrdinalIgnoreCase));
                Assert.That(param.ParameterName, Is.Not.Null, $"Subquery batch limit parameter '{operand}' must exist in command parameters.");
                Assert.That(param.Value, Is.EqualTo(500), $"Subquery batch limit parameter '{operand}' must be bound to exactly 500.");
            }

            // Neither SQL nor parameter values can leak IP values
            var paramValueStrings = clearCommand.Parameters.Select(p => p.Value?.ToString() ?? "").ToList();
            Assert.That(paramValueStrings.Any(v => v.Contains("203.0.113", StringComparison.OrdinalIgnoreCase)), Is.False, "Parameters must not leak raw IP values.");
            Assert.That(paramValueStrings.Any(v => v.Contains("192.0.2", StringComparison.OrdinalIgnoreCase)), Is.False, "Parameters must not leak raw IP values.");
            Assert.That(clearSql, Does.Not.Contain("203.0.113"), "SQL command must not leak raw IP values.");
            Assert.That(clearSql, Does.Not.Contain("192.0.2"), "SQL command must not leak raw IP values.");

            // 3. HasExpiredAsync: must use EXISTS query with guards
            var hasExpiredCommand = interceptor.Commands.FirstOrDefault(c =>
                c.CommandText.Contains("EXISTS", StringComparison.OrdinalIgnoreCase) ||
                c.CommandText.Contains("CASE WHEN", StringComparison.OrdinalIgnoreCase));
            Assert.That(hasExpiredCommand, Is.Not.Null, "HasExpiredAsync must execute an EXISTS query.");
            var hasExpiredSql = hasExpiredCommand!.CommandText;

            Assert.That(hasExpiredSql, Does.Contain("EXISTS"), "HasExpiredAsync query must use EXISTS.");
            Assert.That(hasExpiredSql, Does.Contain("ClientIp").And.Contain("IS NOT NULL"), "HasExpiredAsync must guard ClientIp IS NOT NULL.");
            Assert.That(hasExpiredSql, Does.Contain("ChangedAt").And.Contain("<="), "HasExpiredAsync must guard ChangedAt <= cutoff.");
            Assert.That(hasExpiredSql, Does.Not.Contain("203.0.113"), "SQL command must not leak raw IP values.");
            Assert.That(hasExpiredSql, Does.Not.Contain("192.0.2"), "SQL command must not leak raw IP values.");

            var hasExpiredParamValues = hasExpiredCommand!.Parameters.Select(p => p.Value?.ToString() ?? "").ToList();
            Assert.That(hasExpiredParamValues.Any(v => v.Contains("203.0.113", StringComparison.OrdinalIgnoreCase)), Is.False, "HasExpiredAsync parameters must not leak raw IP values.");
            Assert.That(hasExpiredParamValues.Any(v => v.Contains("192.0.2", StringComparison.OrdinalIgnoreCase)), Is.False, "HasExpiredAsync parameters must not leak raw IP values.");
        });
    }

    private sealed class TestRetentionFactory : CustomWebApplicationFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureServices(services =>
            {
                var workerDescriptors = services.Where(d => d.ServiceType == typeof(IHostedService) && d.ImplementationType == typeof(AuditIpRetentionWorker)).ToList();
                foreach (var d in workerDescriptors)
                {
                    services.Remove(d);
                }
            });
        }
    }

    private sealed class CapturedCommand
    {
        public required string CommandText { get; init; }
        public required List<(string ParameterName, object? Value)> Parameters { get; init; }
    }

    private sealed class SqlCaptureInterceptor : DbCommandInterceptor
    {
        public List<CapturedCommand> Commands { get; } = new();

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            RecordCommand(command);
            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            RecordCommand(command);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        private void RecordCommand(DbCommand command)
        {
            lock (Commands)
            {
                var paramsList = new List<(string ParameterName, object? Value)>();
                foreach (DbParameter p in command.Parameters)
                {
                    paramsList.Add((p.ParameterName, p.Value));
                }
                Commands.Add(new CapturedCommand
                {
                    CommandText = command.CommandText,
                    Parameters = paramsList
                });
            }
        }
    }
}

