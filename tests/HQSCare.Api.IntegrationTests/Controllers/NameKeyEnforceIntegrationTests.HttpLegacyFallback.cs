using System.Net;
using System.Net.Http.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Domain.Constants;
using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Persistence.NameKeys;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

public sealed partial class NameKeyEnforceIntegrationTests
{
    [TestCase(0, "IX_MemberOrchards_OrchardCode", "MemberOrchard.NameAlreadyExists")]
    [TestCase(3, "IX_FruitTypes_Code", "FruitType.NameAlreadyExists")]
    [TestCase(4, "UQ_Varieties_FruitType_Code", "Variety.NameAlreadyExists")]
    public async Task HttpLegacyFallback_ConcurrentNameOnlyCreates_WhenSqlReportsNameIndex_ReturnsNameConflict(int tableValue, string codeIndex, string errorCode)
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        var table = (NameKeyTable)tableValue;
        var shape = HttpShape.For(table);
        var scope = RaceScope.For(table);
        var suffix = Guid.NewGuid().ToString("N");
        var firstName = $"Fallback {suffix}";
        var secondName = $"FALLBACK  {suffix}";
        var key = Convert.ToHexString(NormalizedNameKey.Encode(firstName));
        Assert.That(Convert.ToHexString(NormalizedNameKey.Encode(secondName)), Is.EqualTo(key));
        var gate = new CatalogSaveGate(shape, scope.Index, firstName, secondName, codeIndex);
        using var baseFactory = new CustomWebApplicationFactory();
        using var factory = baseFactory.WithWebHostBuilder(builder => builder.ConfigureServices(services => services.AddSingleton<IInterceptor>(gate)));
        using var first = factory.CreateClient();
        using var second = factory.CreateClient();
        var (_, _, _, _, firstOwner) = await first.CreateAndLoginUserAsync(baseFactory, Roles.OrchardOwner);
        var (_, _, _, _, secondOwner) = await first.CreateAndLoginUserAsync(baseFactory, Roles.OrchardOwner);
        var token = await first.GetAdminTokenAsync(baseFactory);
        first.DefaultRequestHeaders.Authorization = new("Bearer", token);
        second.DefaultRequestHeaders.Authorization = new("Bearer", token);

        await using var db = OpenContext();
        var parents = await SeedHttpParentsAsync(db, table, firstOwner, ct);
        var left = await BuildHttpWriteAsync(db, table, parents, firstOwner, firstName, false, 0, ct, useOriginalRoute: true);
        var right = await BuildHttpWriteAsync(db, table, parents, secondOwner, secondName, false, 1, ct, useOriginalRoute: true);
        Assert.That((await IsolatedNameKeyEnforce.TryApplyAsync(db, null, ct)).Applied, Is.True);
        try
        {
            var responses = await Task.WhenAll(SendCatalogWriteAsync(first, left, ct), SendCatalogWriteAsync(second, right, ct));
            using var firstResponse = responses[0];
            using var secondResponse = responses[1];
            await TestContext.Out.WriteLineAsync($"SQL conflicts: {scope.Index}={gate.TargetViolations}; {codeIndex}={gate.CodeViolations}");
            Assert.That(responses.Select(response => response.StatusCode),
                Is.EquivalentTo((HttpStatusCode[])[HttpStatusCode.Created, HttpStatusCode.Conflict]));
            var firstWon = firstResponse.StatusCode == HttpStatusCode.Created;
            var success = firstWon ? firstResponse : secondResponse;
            var rejected = firstWon ? secondResponse : firstResponse;
            Assert.That(success.Headers.Location, Is.Not.Null);
            var winnerId = (await success.Content.ReadFromJsonAsync<CreatedCatalogRow>(ct))!.Id;
            var candidates = gate.Candidates.ToArray();
            Assert.That(candidates, Has.Length.EqualTo(2), "Both POSTs must pass precheck before either is saved.");
            Assert.That(candidates.Select(candidate => candidate.Code), Is.Unique);
            Assert.That(candidates.Count(candidate => candidate.Id == winnerId), Is.EqualTo(1));
            var loserId = candidates.Single(candidate => candidate.Id != winnerId).Id;
            var winner = await ReadControlStateAsync(db, shape, winnerId, ct);
            var loser = await db.FindAsync(shape.Entity, [loserId], ct);
            var histories = await db.ChangeHistories.AsNoTracking().Where(history => history.EntityType == shape.Entity.Name &&
                (history.EntityId == loserId || history.EntityId == winnerId)).Select(history => history.EntityId).ToArrayAsync(ct);
            await AssertControlProblemAsync(rejected, HttpStatusCode.Conflict, errorCode, ct);
            var problem = await rejected.Content.ReadAsStringAsync(ct);
            Assert.Multiple(() =>
            {
                Assert.That(gate.TargetViolations, Is.EqualTo(1), $"SQL must report {scope.Index}, not {codeIndex}.");
                Assert.That(gate.CodeViolations, Is.Zero);
                Assert.That(winner.Name, Is.EqualTo(firstWon ? firstName : secondName));
                Assert.That(winner.Code, Is.EqualTo(candidates.Single(candidate => candidate.Id == winnerId).Code));
                Assert.That(candidates.Any(candidate => problem.Contains(candidate.Code, StringComparison.OrdinalIgnoreCase)), Is.False);
                Assert.That(winner.Key, Is.EqualTo(key));
                Assert.That(loser, Is.Null);
                Assert.That(histories, Is.EqualTo((Guid[])[winnerId]));
            });
        }
        finally
        {
            Assert.That(await IsolatedNameKeyEnforce.TryRestoreBridgeSchemaAsync(db, CancellationToken.None), Is.True);
        }
    }

    [TestCase(1, "IX_Zones_MemberOrchardId_ZoneCode", "Zone.NameAlreadyExists")]
    [TestCase(2, "IX_PlantingRows_ZoneId_RowCode", "PlantingRow.NameAlreadyExists")]
    public async Task HttpLegacyFallback_SpatialWriterAfterPrecheck_WhenSqlReportsNameIndex_ReturnsNameConflict(int tableValue,
        string codeIndex, string errorCode)
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        var table = (NameKeyTable)tableValue;
        var shape = HttpShape.For(table);
        var scope = RaceScope.For(table);
        var suffix = Guid.NewGuid().ToString("N");
        var name = $"Spatial {suffix}";
        var competingName = $"SPATIAL  {suffix}";
        Assert.That(NormalizedNameKey.Encode(competingName), Is.EqualTo(NormalizedNameKey.Encode(name)));
        var code = $"FB-{suffix.ToUpperInvariant()}"[..20];
        var gate = new CatalogSaveGate(shape, scope.Index, name, competingName, codeIndex);
        using var baseFactory = new CustomWebApplicationFactory();
        using var factory = baseFactory.WithWebHostBuilder(builder => builder.ConfigureServices(services => services.AddSingleton<IInterceptor>(gate)));
        using var client = factory.CreateClient();
        var (token, _, _, _, owner) = await client.CreateAndLoginUserAsync(baseFactory, Roles.OrchardOwner);
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);

        await using var db = OpenContext();
        var parents = await SeedHttpParentsAsync(db, table, owner, ct);
        var write = await BuildHttpWriteAsync(db, table, parents, owner, name, false, 0, ct, useOriginalRoute: true);
        var winnerId = Guid.NewGuid();
        Assert.That((await IsolatedNameKeyEnforce.TryApplyAsync(db, null, ct)).Applied, Is.True);
        try
        {
            // A second HTTP request could not pass the same applock. Use an independent SQL
            // writer after the first request has passed precheck without altering its transaction.
            await using var writer = OpenContext();
            await writer.Database.OpenConnectionAsync(ct);
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
            deadline.CancelAfter(TimeSpan.FromSeconds(8));
            var pending = SendCatalogWriteAsync(client, write, ct);
            try
            {
                var session = await gate.FirstAtSave.Task.WaitAsync(deadline.Token);
                Assert.That(await db.Database.SqlQuery<int>($"""
                    SELECT COUNT(*) AS [Value] FROM sys.dm_tran_locks
                    WHERE request_session_id = {session} AND resource_type = 'APPLICATION'
                        AND request_mode = 'X' AND request_status = 'GRANT' AND request_owner_type = 'TRANSACTION'
                    """).SingleAsync(deadline.Token), Is.EqualTo(1));
                await WriteSqlAsync((SqlConnection)writer.Database.GetDbConnection(), null, scope, winnerId,
                    scope.Parent(parents), competingName, false, deadline.Token, code: code);
            }
            catch
            {
                gate.Release.TrySetResult();
                using var unused = await pending;
                throw;
            }
            gate.Release.SetResult();
            using var rejected = await pending;
            await TestContext.Out.WriteLineAsync($"SQL conflicts: {scope.Index}={gate.TargetViolations}; {codeIndex}={gate.CodeViolations}");
            var candidate = gate.Candidates.Single();
            Assert.That(candidate.Code, Is.Not.EqualTo(code).IgnoreCase);
            var winner = await ReadControlStateAsync(db, shape, winnerId, ct);
            var loser = await db.FindAsync(shape.Entity, [candidate.Id], ct);
            var histories = await db.ChangeHistories.AsNoTracking().CountAsync(history => history.EntityType == shape.Entity.Name &&
                (history.EntityId == candidate.Id || history.EntityId == winnerId), ct);
            await AssertControlProblemAsync(rejected, HttpStatusCode.Conflict, errorCode, ct);
            var problem = await rejected.Content.ReadAsStringAsync(ct);
            Assert.Multiple(() =>
            {
                Assert.That(gate.TargetViolations, Is.EqualTo(1), $"SQL must report {scope.Index}, not {codeIndex}.");
                Assert.That(gate.CodeViolations, Is.Zero);
                Assert.That(problem, Does.Not.Contain(candidate.Code).IgnoreCase);
                Assert.That(problem, Does.Not.Contain(code).IgnoreCase);
                Assert.That(winner.Name, Is.EqualTo(competingName));
                Assert.That(winner.Code, Is.EqualTo(code));
                Assert.That(winner.Key, Is.EqualTo(Convert.ToHexString(NormalizedNameKey.Encode(name))));
                Assert.That(loser, Is.Null);
                Assert.That(histories, Is.Zero, "The SQL control does not write audit; the rejected API request must not leave any.");
            });
        }
        finally
        {
            Assert.That(await IsolatedNameKeyEnforce.TryRestoreBridgeSchemaAsync(db, CancellationToken.None), Is.True);
        }
    }

}
