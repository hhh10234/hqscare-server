using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Domain.Constants;
using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Persistence.NameKeys;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

public sealed partial class NameKeyEnforceIntegrationTests
{
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(4)]
    public async Task HttpControl_SameKeyUnderDifferentParents_CreatesBothRows(int tableValue)
    {
        var table = (NameKeyTable)tableValue;
        var shape = HttpShape.For(table);
        var ct = TestContext.CurrentContext.CancellationToken;
        using var factory = new CustomWebApplicationFactory();
        using var first = factory.CreateClient();
        using var second = factory.CreateClient();
        var (firstToken, _, _, _, firstOwner) = await first.CreateAndLoginUserAsync(factory, Roles.OrchardOwner);
        var (secondToken, _, _, _, secondOwner) = await first.CreateAndLoginUserAsync(factory, Roles.OrchardOwner);
        var adminToken = await first.GetAdminTokenAsync(factory);
        first.DefaultRequestHeaders.Authorization = new("Bearer", shape.Spatial ? firstToken : adminToken);
        second.DefaultRequestHeaders.Authorization = new("Bearer", shape.Spatial ? secondToken : adminToken);

        await using var db = OpenContext();
        var leftParents = await SeedHttpParentsAsync(db, table, firstOwner, ct);
        var rightParents = await SeedHttpParentsAsync(db, table, secondOwner, ct);
        var name = $"Scoped {Guid.NewGuid():N}";
        var spelling = name.Replace("Scoped ", "SCOPED  ", StringComparison.Ordinal);
        var left = await BuildHttpWriteAsync(db, table, leftParents, firstOwner, name, false, 0, ct);
        var right = await BuildHttpWriteAsync(db, table, rightParents, secondOwner, spelling, false, 0, ct);
        Assert.That((await IsolatedNameKeyEnforce.TryApplyAsync(db, null, ct)).Applied, Is.True);
        try
        {
            var firstId = await CreateControlRowAsync(first, left, ct);
            var secondId = await CreateControlRowAsync(second, right, ct);
            var parentProperty = table switch
            {
                NameKeyTable.Zones => "MemberOrchardId",
                NameKeyTable.PlantingRows => "ZoneId",
                NameKeyTable.Varieties => "FruitTypeId",
                _ => throw new ArgumentOutOfRangeException(nameof(tableValue)),
            };
            var firstRow = await db.FindAsync(shape.Entity, [firstId], ct);
            var secondRow = await db.FindAsync(shape.Entity, [secondId], ct);
            Assert.That(firstRow, Is.Not.Null);
            Assert.That(secondRow, Is.Not.Null);
            var firstEntry = db.Entry(firstRow!);
            var secondEntry = db.Entry(secondRow!);
            var scope = RaceScope.For(table);
            var histories = await db.ChangeHistories.AsNoTracking().Where(h => h.EntityType == shape.Entity.Name &&
                (h.EntityId == firstId || h.EntityId == secondId)).Select(h => h.EntityId).ToArrayAsync(ct);
            Assert.Multiple(() =>
            {
                Assert.That(firstId, Is.Not.EqualTo(secondId));
                Assert.That(firstEntry.Property(parentProperty).CurrentValue, Is.EqualTo(scope.Parent(leftParents)));
                Assert.That(secondEntry.Property(parentProperty).CurrentValue, Is.EqualTo(scope.Parent(rightParents)));
                Assert.That(firstEntry.Property("NormalizedNameKey").CurrentValue, Is.EqualTo(NormalizedNameKey.Encode(name)));
                Assert.That(secondEntry.Property("NormalizedNameKey").CurrentValue, Is.EqualTo(NormalizedNameKey.Encode(name)));
                Assert.That(histories, Is.EquivalentTo((Guid[])[firstId, secondId]));
            });
        }
        finally
        {
            Assert.That(await IsolatedNameKeyEnforce.TryRestoreBridgeSchemaAsync(db, CancellationToken.None), Is.True);
        }
    }

    [TestCase(0, "MemberOrchard.NameAlreadyExists")]
    [TestCase(1, "Zone.NameAlreadyExists")]
    [TestCase(2, "PlantingRow.NameAlreadyExists")]
    [TestCase(3, "FruitType.NameAlreadyExists")]
    [TestCase(4, "Variety.NameAlreadyExists")]
    public async Task HttpControl_CreateWithObsoleteJsonMember_IgnoresValueAndConflictsByName(int tableValue, string errorCode)
    {
        var table = (NameKeyTable)tableValue;
        var shape = HttpShape.For(table);
        var ct = TestContext.CurrentContext.CancellationToken;
        using var factory = new CustomWebApplicationFactory();
        using var client = factory.CreateClient();
        var (token, _, _, _, owner) = await client.CreateAndLoginUserAsync(factory, Roles.OrchardOwner);
        var (_, _, _, _, otherOwner) = await client.CreateAndLoginUserAsync(factory, Roles.OrchardOwner);
        client.DefaultRequestHeaders.Authorization = new("Bearer", shape.Spatial ? token : await client.GetAdminTokenAsync(factory));

        await using var db = OpenContext();
        var parents = await SeedHttpParentsAsync(db, table, owner, ct);
        var name = $"Legacy {Guid.NewGuid():N}";
        var spelling = name.Replace("Legacy ", "LEGACY  ", StringComparison.Ordinal);
        var code = $"CT-{Guid.NewGuid():N}"[..20];
        var first = await BuildHttpWriteAsync(db, table, parents, owner, name, false, 0, ct, code: code);
        var second = await BuildHttpWriteAsync(db, table, parents, otherOwner, spelling, false, table == NameKeyTable.Zones ? 1 : 0, ct, code: code);
        Assert.That((await IsolatedNameKeyEnforce.TryApplyAsync(db, null, ct)).Applied, Is.True);
        try
        {
            using var created = await SendCatalogWriteAsync(client, first, ct);
            var body = await created.Content.ReadAsStringAsync(ct);
            Assert.That(created.StatusCode, Is.EqualTo(HttpStatusCode.Created), body);
            using var json = JsonDocument.Parse(body);
            var id = json.RootElement.GetProperty("id").GetGuid();
            var before = await ReadControlStateAsync(db, shape, id, ct);
            using var rejected = await SendCatalogWriteAsync(client, second, ct);
            await AssertControlProblemAsync(rejected, HttpStatusCode.Conflict, errorCode, ct);
            var problem = await rejected.Content.ReadAsStringAsync(ct);
            Assert.Multiple(() =>
            {
                Assert.That(created.Headers.Location?.OriginalString, Does.EndWith(id.ToString()));
                Assert.That(json.RootElement.TryGetProperty(JsonNamingPolicy.CamelCase.ConvertName(shape.CodeProperty), out _), Is.False);
                Assert.That(before.Code, Is.Not.EqualTo(code).IgnoreCase);
                Assert.That(before.Key, Is.EqualTo(Convert.ToHexString(NormalizedNameKey.Encode(spelling))));
                Assert.That(problem, Does.Not.Contain(before.Code).IgnoreCase);
                Assert.That(problem, Does.Not.Contain(code).IgnoreCase);
            });
            Assert.That(await ReadControlStateAsync(db, shape, id, ct), Is.EqualTo(before));
        }
        finally
        {
            Assert.That(await IsolatedNameKeyEnforce.TryRestoreBridgeSchemaAsync(db, CancellationToken.None), Is.True);
        }
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    [TestCase(4)]
    public async Task HttpControl_RenameToReservedKey_StillRequiresAuthorizationAndCurrentVersion(int tableValue)
    {
        var table = (NameKeyTable)tableValue;
        var shape = HttpShape.For(table);
        var ct = TestContext.CurrentContext.CancellationToken;
        using var factory = new CustomWebApplicationFactory();
        using var anonymous = factory.CreateClient();
        using var allowed = factory.CreateClient();
        using var wrongRole = factory.CreateClient();
        using var wrongOwner = factory.CreateClient();
        var (ownerToken, _, _, _, owner) = await allowed.CreateAndLoginUserAsync(factory, Roles.OrchardOwner);
        var (otherToken, _, _, _, otherOwner) = await allowed.CreateAndLoginUserAsync(factory, Roles.OrchardOwner);
        var adminToken = await allowed.GetAdminTokenAsync(factory);
        allowed.DefaultRequestHeaders.Authorization = new("Bearer", shape.Spatial ? ownerToken : adminToken);
        wrongRole.DefaultRequestHeaders.Authorization = new("Bearer", shape.Spatial ? adminToken : ownerToken);
        wrongOwner.DefaultRequestHeaders.Authorization = new("Bearer", otherToken);

        await using var db = OpenContext();
        var parents = await SeedHttpParentsAsync(db, table, owner, ct);
        var name = $"Reserved {Guid.NewGuid():N}";
        var create = await BuildHttpWriteAsync(db, table, parents, owner, name, false, 0, ct);
        var stale = Convert.ToBase64String(new byte[8]);
        var rename = await BuildHttpWriteAsync(db, table, parents, otherOwner, name, true,
            table == NameKeyTable.Zones ? 1 : 0, ct, requestVersion: stale);
        Assert.That(rename.Version, Is.Not.EqualTo(stale));
        Assert.That((await IsolatedNameKeyEnforce.TryApplyAsync(db, null, ct)).Applied, Is.True);
        try
        {
            var winnerId = await CreateControlRowAsync(allowed, create, ct);
            var candidateId = rename.Id!.Value;
            var winnerBefore = await ReadControlStateAsync(db, shape, winnerId, ct);
            var candidateBefore = await ReadControlStateAsync(db, shape, candidateId, ct);
            using var unauthorized = await SendCatalogWriteAsync(anonymous, rename, ct);
            await AssertControlProblemAsync(unauthorized, HttpStatusCode.Unauthorized, "Auth.Unauthorized", ct);
            using var forbidden = await SendCatalogWriteAsync(wrongRole, rename, ct);
            await AssertControlProblemAsync(forbidden, HttpStatusCode.Forbidden, "Auth.Forbidden", ct);
            if (shape.Spatial)
            {
                using var foreign = await SendCatalogWriteAsync(wrongOwner, rename, ct);
                await AssertControlProblemAsync(foreign, HttpStatusCode.NotFound, "MemberOrchard.NotFound", ct);
            }
            using var conflict = await SendCatalogWriteAsync(allowed, rename, ct);
            await AssertControlProblemAsync(conflict, HttpStatusCode.Conflict, "Common.ConcurrencyConflict", ct);
            Assert.That(await ReadControlStateAsync(db, shape, winnerId, ct), Is.EqualTo(winnerBefore));
            Assert.That(await ReadControlStateAsync(db, shape, candidateId, ct), Is.EqualTo(candidateBefore));
        }
        finally
        {
            Assert.That(await IsolatedNameKeyEnforce.TryRestoreBridgeSchemaAsync(db, CancellationToken.None), Is.True);
        }
    }

    private static async Task<Guid> CreateControlRowAsync(HttpClient client, CatalogWrite write, CancellationToken ct)
    {
        using var response = await SendCatalogWriteAsync(client, write, ct);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created), await response.Content.ReadAsStringAsync(ct));
        Assert.That(response.Headers.Location, Is.Not.Null);
        return (await response.Content.ReadFromJsonAsync<CreatedCatalogRow>(ct))!.Id;
    }

    private static async Task AssertControlProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code, CancellationToken ct)
    {
        var payload = await response.Content.ReadAsStringAsync(ct);
        Assert.That(response.StatusCode, Is.EqualTo(status), payload);
        using var json = JsonDocument.Parse(payload);
        Assert.Multiple(() =>
        {
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
            Assert.That(json.RootElement.GetProperty("type").GetString(), Is.EqualTo("https://datatracker.ietf.org/doc/html/rfc9457"));
            Assert.That(json.RootElement.GetProperty("status").GetInt32(), Is.EqualTo((int)status));
            Assert.That(json.RootElement.GetProperty("traceId").GetString(), Does.Match("^[0-9a-f]{32}$"));
            Assert.That(json.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(code));
        });
    }

    private static async Task<ControlState> ReadControlStateAsync(ApplicationDbContext db, HttpShape shape, Guid id, CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        var row = await db.FindAsync(shape.Entity, [id], ct);
        Assert.That(row, Is.Not.Null);
        var entry = db.Entry(row!);
        var historyCount = await db.ChangeHistories.AsNoTracking().CountAsync(h => h.EntityType == shape.Entity.Name, ct);
#if NAME_KEY_DROP
        Assert.That(entry.Metadata.FindProperty(shape.CodeProperty), Is.Null);
        const string code = "";
#else
        var code = (string)entry.Property(shape.CodeProperty).CurrentValue!;
#endif
        return new((string)entry.Property(shape.NameProperty).CurrentValue!, code,
            Convert.ToHexString((byte[])entry.Property("NormalizedNameKey").CurrentValue!),
            Convert.ToBase64String((byte[])entry.Property("RowVersion").CurrentValue!), historyCount);
    }

    private sealed record ControlState(string Name, string Code, string Key, string Version, int HistoryCount);
}
