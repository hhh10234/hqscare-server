using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

public sealed partial class NameKeyEnforceIntegrationTests
{
    [Test]
    public async Task EnforcedFruitType_CreateByNameRace_ReturnsSpecificProblemAndCommitsOnlyOneAudit()
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        var suffix = Guid.NewGuid().ToString("N");
        var name = $"Race {suffix}";
        var competingName = $"RACE  {suffix}";
        Assert.That(NormalizedNameKey.Encode(competingName), Is.EqualTo(NormalizedNameKey.Encode(name)));
        var gate = new FruitTypeSaveGate(name, competingName);
        using var baseFactory = new CustomWebApplicationFactory();
        using var factory = baseFactory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.AddSingleton<IInterceptor>(gate)));
        using var first = factory.CreateClient();
        using var second = factory.CreateClient();
        var token = await first.GetAdminTokenAsync(baseFactory);
        first.DefaultRequestHeaders.Authorization = new("Bearer", token);
        second.DefaultRequestHeaders.Authorization = new("Bearer", token);

        await using var db = OpenContext();
        Assert.That((await IsolatedNameKeyEnforce.TryApplyAsync(db, null, ct)).Applied, Is.True);
        try
        {
            var responses = await Task.WhenAll(
                first.PostAsJsonAsync("/api/fruit-types/by-name", new { Name = name }, ct),
                second.PostAsJsonAsync("/api/fruit-types/by-name", new { Name = competingName }, ct));
            using var firstResponse = responses[0];
            using var secondResponse = responses[1];
            HttpStatusCode[] expectedStatuses = [HttpStatusCode.Created, HttpStatusCode.Conflict];
            Assert.That(responses.Select(r => r.StatusCode), Is.EquivalentTo(expectedStatuses));
            using var receipt = JsonDocument.Parse(await responses.Single(r => r.StatusCode == HttpStatusCode.Created).Content.ReadAsStringAsync(ct));
            var winner = receipt.RootElement.GetProperty("id").GetGuid();
            var rejected = responses.Single(r => r.StatusCode == HttpStatusCode.Conflict);
            var payload = await rejected.Content.ReadAsStringAsync(ct);
            using var problem = JsonDocument.Parse(payload);
            var candidates = gate.Candidates.ToArray();
            Assert.That(candidates, Has.Length.EqualTo(2));
            var ids = candidates.Select(c => c.Id).ToArray();
            var persisted = await db.FruitTypes.AsNoTracking().Where(f => ids.Contains(f.Id)).Select(f => f.Id).ToArrayAsync(ct);
            var histories = await db.ChangeHistories.AsNoTracking()
                .Where(h => h.EntityType == nameof(FruitType) && ids.Contains(h.EntityId))
                .Select(h => h.EntityId).ToArrayAsync(ct);
            Assert.Multiple(() =>
            {
                Assert.That(gate.TargetViolations, Is.EqualTo(1));
                Assert.That(persisted, Is.EqualTo(new[] { winner }));
                Assert.That(histories, Is.EqualTo(new[] { winner }));
                Assert.That(rejected.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
                Assert.That(problem.RootElement.GetProperty("type").GetString(), Is.EqualTo("https://datatracker.ietf.org/doc/html/rfc9457"));
                Assert.That(problem.RootElement.GetProperty("status").GetInt32(), Is.EqualTo(409));
                Assert.That(problem.RootElement.GetProperty("traceId").GetString(), Does.Match("^[0-9a-f]{32}$"));
                Assert.That(candidates.Any(c => payload.Contains(c.Code, StringComparison.OrdinalIgnoreCase)), Is.False,
                    "Neither generated code may be disclosed.");
                Assert.That(problem.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("FruitType.NameAlreadyExists"));
            });
        }
        finally
        {
            Assert.That(await IsolatedNameKeyEnforce.TryRestoreBridgeSchemaAsync(db, CancellationToken.None), Is.True);
        }
    }

    private sealed class FruitTypeSaveGate(string first, string second) : SaveChangesInterceptor
    {
        private readonly TaskCompletionSource _bothReady = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _arrivals;
        private int _targetViolations;

        internal ConcurrentQueue<(Guid Id, string Code)> Candidates { get; } = new();
        internal int TargetViolations => Volatile.Read(ref _targetViolations);

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            var entry = eventData.Context?.ChangeTracker.Entries<FruitType>().SingleOrDefault(e =>
                e.State == EntityState.Added && (e.Entity.Name == first || e.Entity.Name == second));
            if (entry is not null)
            {
                Candidates.Enqueue((entry.Entity.Id, entry.Property<string>("Code").CurrentValue!));
                if (Interlocked.Increment(ref _arrivals) == 2)
                {
                    _bothReady.SetResult();
                }

                await _bothReady.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
            }

            return result;
        }

        public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
        {
            if (eventData.Exception is DbUpdateException { InnerException: SqlException { Number: 2601 or 2627 } error }
                && error.Message.Contains("'UX_FruitTypes_NormalizedNameKey'", StringComparison.Ordinal))
            {
                Interlocked.Increment(ref _targetViolations);
            }

            return base.SaveChangesFailedAsync(eventData, cancellationToken);
        }
    }
}
