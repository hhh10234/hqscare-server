using System.Collections.Concurrent;
using System.Data;
using System.Data.Common;
using System.Net;
using HQSCare.Api.IntegrationTests.Common;
#if !NAME_KEY_DROP
using HQSCare.Application.Features.FruitTypes;
using HQSCare.Application.Features.Varieties;
using HQSCare.Infrastructure.Persistence.Repositories;
#endif
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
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
    [TestCase(3, Category = CanonicalRuntime)]
    [TestCase(4, Category = CanonicalRuntime)]
    public async Task CanonicalLookup_ReservedInactiveName_RejectsBeforeSaving(int tableValue)
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        var table = (NameKeyTable)tableValue;
        var shape = HttpShape.For(table);
        var capture = new LookupCapture();
        using var baseFactory = new CustomWebApplicationFactory();
        using var factory = CreateLookupFactory(baseFactory, capture);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", await client.GetAdminTokenAsync(baseFactory));
        await using var db = OpenContext();
        var parents = await SeedHttpParentsAsync(db, table, Guid.NewGuid(), ct);
        var suffix = Guid.NewGuid();
        var storedName = $"Reserved {suffix:N}";
        var candidate = $"RESERVED  {suffix:N}";
        var key = NormalizedNameKey.Encode(candidate);
        Assert.That(key, Is.EqualTo(NormalizedNameKey.Encode(storedName)));
        var reserved = await AddLookupSeedAsync(db, table, parents.Fruit, storedName, retire: true, ct);
        Assert.That(await CountLookupDisplayMatchesAsync(db, table, parents.Fruit, candidate, ct), Is.Zero);
        var original = await BuildHttpWriteAsync(db, table, parents, Guid.Empty, candidate, false, 0, ct, useOriginalRoute: true);
        var byName = await BuildHttpWriteAsync(db, table, parents, Guid.Empty, candidate, false, 0, ct);
        var rename = await BuildHttpWriteAsync(db, table, parents, Guid.Empty, candidate, true, 0, ct);
#if !NAME_KEY_DROP
        Assert.That((await IsolatedNameKeyEnforce.TryApplyAsync(db, null, ct)).Applied, Is.True);
        try
#endif
        {
            var reservedBefore = await ReadControlStateAsync(db, shape, reserved, ct);
            var targetBefore = await ReadControlStateAsync(db, shape, rename.Id!.Value, ct);
            foreach (var write in new[] { original, byName, rename })
            {
                capture.Commands.Clear();
                using var response = await SendCatalogWriteAsync(client, write, ct);
                await AssertControlProblemAsync(response, HttpStatusCode.Conflict, $"{shape.Entity.Name}.NameAlreadyExists", ct);
                var body = await response.Content.ReadAsStringAsync(ct);
#if NAME_KEY_DROP
                Assert.That(body, Does.Contain(storedName));
#else
                Assert.That(body, Does.Not.Contain(reservedBefore.Code).IgnoreCase);
#endif
                Assert.That(capture.Commands.Any(c => IsMutation(c.Sql)), Is.False, "Precheck must reject the committed duplicate without sending DML.");
                AssertBinaryLookup(capture, table, parents.Fruit, write.Id, key);
            }
            Assert.That(await ReadControlStateAsync(db, shape, reserved, ct), Is.EqualTo(reservedBefore));
            Assert.That(await ReadControlStateAsync(db, shape, rename.Id.Value, ct), Is.EqualTo(targetBefore));
        }
#if !NAME_KEY_DROP
        finally
        {
            Assert.That(await IsolatedNameKeyEnforce.TryRestoreBridgeSchemaAsync(db, CancellationToken.None), Is.True);
        }
#endif
    }

    [TestCase(3, Category = CanonicalRuntime)]
    [TestCase(4, Category = CanonicalRuntime)]
    public async Task CanonicalLookup_DistinctKeysAndScopedOrSelfMatches_KeepExistingPrecedence(int tableValue)
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        var table = (NameKeyTable)tableValue;
        var shape = HttpShape.For(table);
        var capture = new LookupCapture();
        using var baseFactory = new CustomWebApplicationFactory();
        using var factory = CreateLookupFactory(baseFactory, capture);
        using var client = factory.CreateClient();
        using var anonymous = factory.CreateClient();
        using var forbiddenClient = factory.CreateClient();
        var (ownerToken, _, _, _, _) = await forbiddenClient.CreateAndLoginUserAsync(baseFactory, Roles.OrchardOwner);
        forbiddenClient.DefaultRequestHeaders.Authorization = new("Bearer", ownerToken);
        client.DefaultRequestHeaders.Authorization = new("Bearer", await client.GetAdminTokenAsync(baseFactory));
        await using var db = OpenContext();
        var parents = await SeedHttpParentsAsync(db, table, Guid.NewGuid(), ct);
        var otherParents = await SeedHttpParentsAsync(db, table, Guid.NewGuid(), ct);
        var suffix = Guid.NewGuid();
        var display = $"Display {suffix:N}";
        var seed = await AddLookupSeedAsync(db, table, parents.Fruit, display, retire: false, ct);
        var candidates = new[] { $"Dis​play {suffix:N}", $"Dis­play {suffix:N}", $"Ｄisplay {suffix:N}", $"Dİsplay {suffix:N}", $"Dísplay {suffix:N}" };
        string? equivalent = null;
        foreach (var candidate in candidates)
        {
            if (!NormalizedNameKey.Encode(candidate).AsSpan().SequenceEqual(NormalizedNameKey.Encode(display)) &&
                await CountLookupDisplayMatchesAsync(db, table, parents.Fruit, candidate, ct) == 1)
            {
                equivalent = candidate;
                break;
            }
        }
        Assert.That(equivalent, Is.Not.Null, "The actual display collation must equate a pair of distinct V1 keys.");
        var reservedSpelling = $"DISPLAY  {suffix:N}";
        var stale = Convert.ToBase64String(new byte[8]);
        var staleRename = await BuildHttpWriteAsync(db, table, parents, Guid.Empty, reservedSpelling, true, 0, ct, requestVersion: stale);
        var unknown = Guid.NewGuid();
        var path = table == NameKeyTable.FruitTypes ? "/api/fruit-types" : "/api/varieties";
        var unknownTarget = new CatalogWrite($"{path}/{unknown}", new { Name = reservedSpelling, RowVersion = stale }, reservedSpelling, unknown);
#if !NAME_KEY_DROP
        Assert.That((await IsolatedNameKeyEnforce.TryApplyAsync(db, null, ct)).Applied, Is.True);
#endif
#if !NAME_KEY_DROP
        Guid? equivalentId = null;
        try
#endif
        {
            var before = await ReadControlStateAsync(db, shape, seed, ct);
            var targetBefore = await ReadControlStateAsync(db, shape, staleRename.Id!.Value, ct);
#if NAME_KEY_DROP
            var obsoleteCode = $"OLD-{Guid.NewGuid():N}";
#else
            var obsoleteCode = before.Code;
#endif
            var duplicateWithObsoleteCode = await BuildHttpWriteAsync(db, table, parents, Guid.Empty, reservedSpelling, false, 0, ct, code: obsoleteCode);
            var reservedKey = NormalizedNameKey.Encode(display);
            capture.Commands.Clear();
            using var unauthenticated = await SendCatalogWriteAsync(anonymous, staleRename, ct);
            await AssertControlProblemAsync(unauthenticated, HttpStatusCode.Unauthorized, "Auth.Unauthorized", ct);
            using var forbidden = await SendCatalogWriteAsync(forbiddenClient, staleRename, ct);
            await AssertControlProblemAsync(forbidden, HttpStatusCode.Forbidden, "Auth.Forbidden", ct);
            using var missing = await SendCatalogWriteAsync(client, unknownTarget, ct);
            await AssertControlProblemAsync(missing, HttpStatusCode.NotFound, $"{shape.Entity.Name}.NotFound", ct);
            using var outdated = await SendCatalogWriteAsync(client, staleRename, ct);
            await AssertControlProblemAsync(outdated, HttpStatusCode.Conflict, "Common.ConcurrencyConflict", ct);
            Assert.That(capture.Commands.Any(c => IsMutation(c.Sql)), Is.False);
            Assert.That(capture.Commands.SelectMany(c => c.Parameters).Any(p => p.Value is byte[] bytes &&
                bytes.AsSpan().SequenceEqual(reservedKey)), Is.False, "Authorization, missing target and stale version must take precedence over name lookup.");

            capture.Commands.Clear();
            using var duplicate = await SendCatalogWriteAsync(client, duplicateWithObsoleteCode, ct);
            await AssertControlProblemAsync(duplicate, HttpStatusCode.Conflict, $"{shape.Entity.Name}.NameAlreadyExists", ct);
            Assert.That(await duplicate.Content.ReadAsStringAsync(ct), Does.Not.Contain(obsoleteCode).IgnoreCase);
            Assert.That(capture.Commands.Any(c => IsMutation(c.Sql)), Is.False);
            AssertBinaryLookup(capture, table, parents.Fruit, null, reservedKey);
            Assert.That(await ReadControlStateAsync(db, shape, seed, ct), Is.EqualTo(before));
            Assert.That(await ReadControlStateAsync(db, shape, staleRename.Id.Value, ct), Is.EqualTo(targetBefore));

            var create = await BuildHttpWriteAsync(db, table, parents, Guid.Empty, equivalent!, false, 0, ct);
            var createdId = await CreateControlRowAsync(client, create, ct);
#if !NAME_KEY_DROP
            equivalentId = createdId;
#endif
            var created = await ReadControlStateAsync(db, shape, createdId, ct);
#if NAME_KEY_DROP
            var history = await db.ChangeHistories.AsNoTracking().SingleAsync(h =>
                h.EntityType == shape.Entity.Name && h.EntityId == createdId && h.Action == "Create", ct);
            var adminId = await db.Users.Where(u => u.Username == baseFactory.SeedAdminUsername).Select(u => u.Id).SingleAsync(ct);
            using var values = System.Text.Json.JsonDocument.Parse(history.NewValues!);
            Assert.Multiple(() =>
            {
                Assert.That(history.ChangedBy, Is.EqualTo(adminId));
                Assert.That(values.RootElement.GetProperty("Name").GetString(), Is.EqualTo(equivalent));
                Assert.That(values.RootElement.TryGetProperty("Code", out _), Is.False);
            });
#endif
            Assert.That(created.Name, Is.EqualTo(equivalent));
            Assert.That(created.Key, Is.EqualTo(Convert.ToHexString(NormalizedNameKey.Encode(equivalent!))));
            Assert.That(created.HistoryCount, Is.EqualTo(before.HistoryCount + 1));

            capture.Commands.Clear();
            var self = new CatalogWrite($"{path}/{seed}", new { Name = reservedSpelling, RowVersion = before.Version }, reservedSpelling, seed);
            using var updated = await SendCatalogWriteAsync(client, self, ct);
            Assert.That(updated.StatusCode, Is.EqualTo(HttpStatusCode.OK), await updated.Content.ReadAsStringAsync(ct));
            AssertBinaryLookup(capture, table, parents.Fruit, seed, NormalizedNameKey.Encode(display));
            var renamed = await ReadControlStateAsync(db, shape, seed, ct);
            Assert.Multiple(() =>
            {
                Assert.That(renamed.Name, Is.EqualTo(reservedSpelling));
                Assert.That(renamed.Key, Is.EqualTo(before.Key));
#if !NAME_KEY_DROP
                Assert.That(renamed.Code, Is.EqualTo(before.Code));
#endif
                Assert.That(renamed.Version, Is.Not.EqualTo(before.Version));
                Assert.That(renamed.HistoryCount, Is.EqualTo(created.HistoryCount + 1));
            });
            if (table == NameKeyTable.Varieties)
            {
                var other = await BuildHttpWriteAsync(db, table, otherParents, Guid.Empty, reservedSpelling, false, 0, ct);
                var otherId = await CreateControlRowAsync(client, other, ct);
                var otherState = await ReadControlStateAsync(db, shape, otherId, ct);
                Assert.That(await db.Varieties.Where(v => v.Id == otherId).Select(v => v.FruitTypeId).SingleAsync(ct), Is.EqualTo(otherParents.Fruit));
                Assert.That(otherState.Key, Is.EqualTo(renamed.Key));
                Assert.That(otherState.HistoryCount, Is.EqualTo(renamed.HistoryCount + 1));
            }
        }
#if !NAME_KEY_DROP
        finally
        {
            if (table == NameKeyTable.FruitTypes && equivalentId is Guid id)
            {
                await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM dbo.FruitTypes WHERE Id = {id}", CancellationToken.None);
            }
            Assert.That(await IsolatedNameKeyEnforce.TryRestoreBridgeSchemaAsync(db, CancellationToken.None), Is.True);
        }
#endif
    }

#if NAME_KEY_DROP
    [TestCase(false, Category = CanonicalRuntime)]
    [TestCase(true, Category = CanonicalRuntime)]
    public async Task CanonicalLookup_DropRepository_MatchesV1WithoutDisplayFallback(bool excludeMatchingId)
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        using var factory = new CustomWebApplicationFactory();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var suffix = Guid.NewGuid();
        var name = $"Stored {suffix:N}";
        var spelling = $"STORED  {suffix:N}";
        var parent = await AddLookupSeedAsync(db, NameKeyTable.FruitTypes, Guid.Empty, name, retire: false, ct);
        var variety = await AddLookupSeedAsync(db, NameKeyTable.Varieties, parent, name, retire: false, ct);
        Assert.That(await CountLookupDisplayMatchesAsync(db, NameKeyTable.FruitTypes, Guid.Empty, spelling, ct), Is.Zero);
        Assert.That(await CountLookupDisplayMatchesAsync(db, NameKeyTable.Varieties, parent, spelling, ct), Is.Zero);
        var fruits = scope.ServiceProvider.GetRequiredService<HQSCare.Domain.Repositories.IFruitTypeRepository>();
        var varieties = scope.ServiceProvider.GetRequiredService<HQSCare.Domain.Repositories.IVarietyRepository>();
        var fruitMatch = await fruits.FindConflictingNameAsync(spelling, excludeMatchingId ? parent : Guid.NewGuid(), ct);
        var varietyMatch = await varieties.FindConflictingNameAsync(parent, spelling, excludeMatchingId ? variety : Guid.NewGuid(), ct);
        Assert.That(fruitMatch, Is.EqualTo(excludeMatchingId ? null : name));
        Assert.That(varietyMatch, Is.EqualTo(excludeMatchingId ? null : name));
        Assert.That(await varieties.FindConflictingNameAsync(Guid.NewGuid(), spelling, null, ct), Is.Null);
    }
#else
    [TestCase(false)]
    [TestCase(true)]
    public async Task CanonicalLookup_BridgeWithMissingOrStaleKeys_StillUsesDisplay(bool missing)
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        await using var db = OpenContext();
        var suffix = Guid.NewGuid();
        var name = $"Bridge {suffix:N}";
        var spelling = $"BRIDGE  {suffix:N}";
        var fruit = await AddFruitAsync(db, name, ct);
        var variety = await AddLookupSeedAsync(db, NameKeyTable.Varieties, fruit, name, retire: false, ct);
        var value = new SqlParameter("@key", SqlDbType.VarBinary, 1683) { Value = missing ? DBNull.Value : NormalizedNameKey.Encode("Stale") };
        await db.Database.ExecuteSqlRawAsync("UPDATE dbo.FruitTypes SET NormalizedNameKey = @key WHERE Id = @fruit; UPDATE dbo.Varieties SET NormalizedNameKey = @key WHERE Id = @variety;",
            [value, new SqlParameter("@fruit", fruit), new SqlParameter("@variety", variety)], ct);
        try
        {
            var fruits = new FruitTypeRepository(db);
            var varieties = new VarietyRepository(db);
            Assert.That((await fruits.FindByNameAsync(name, null, ct))?.Name, Is.EqualTo(name));
            Assert.That((await varieties.FindByNameAsync(fruit, name, null, ct))?.Name, Is.EqualTo(name));
            Assert.That(await fruits.FindByNameAsync(spelling, null, ct), Is.Null);
            Assert.That(await varieties.FindByNameAsync(fruit, spelling, null, ct), Is.Null);
        }
        finally
        {
            var key = NormalizedNameKey.Encode(name);
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE dbo.FruitTypes SET NormalizedNameKey = {key} WHERE Id = {fruit}; UPDATE dbo.Varieties SET NormalizedNameKey = {key} WHERE Id = {variety};", CancellationToken.None);
        }
    }

#endif

    private static Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> CreateLookupFactory(CustomWebApplicationFactory factory, LookupCapture capture) =>
        factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.AddSingleton<IInterceptor>(capture);
#if !NAME_KEY_DROP
            services.AddScoped<IFruitTypeLegacyCodes>(sp => new FruitTypeRepository(sp.GetRequiredService<ApplicationDbContext>(), CatalogNameLookupProfile.Enforce));
            services.AddScoped<IVarietyLegacyCodes>(sp => new VarietyRepository(sp.GetRequiredService<ApplicationDbContext>(), CatalogNameLookupProfile.Enforce));
#endif
        }));

    private static async Task<Guid> AddLookupSeedAsync(ApplicationDbContext db, NameKeyTable table, Guid parent, string name, bool retire, CancellationToken ct)
    {
        if (table == NameKeyTable.FruitTypes)
        {
            var fruit = FruitType.Create(name);
            if (retire) { Assert.That(fruit.Retire().IsSuccess, Is.True); }
            await AddCatalogSeedAsync(db, fruit, "Code", ct);
            return fruit.Id;
        }
        var variety = Variety.Create(parent, name);
        if (retire) { Assert.That(variety.Retire().IsSuccess, Is.True); }
        await AddCatalogSeedAsync(db, variety, "Code", ct);
        return variety.Id;
    }

    private static Task<int> CountLookupDisplayMatchesAsync(ApplicationDbContext db, NameKeyTable table, Guid parent, string name, CancellationToken ct) =>
        table == NameKeyTable.FruitTypes ? MatchesDisplayNameAsync(db, name, ct)
            : db.Database.SqlQuery<int>($"SELECT COUNT(*) AS [Value] FROM dbo.Varieties WHERE FruitTypeId = {parent} AND Name = {name}").SingleAsync(ct);

    private static bool IsMutation(string sql) => sql.Contains("INSERT INTO", StringComparison.OrdinalIgnoreCase) ||
        sql.Contains("UPDATE [", StringComparison.OrdinalIgnoreCase) || sql.Contains("DELETE FROM", StringComparison.OrdinalIgnoreCase);

    private static void AssertBinaryLookup(LookupCapture capture, NameKeyTable table, Guid parent, Guid? excluded, byte[] key)
    {
        var nameQuery = capture.Commands.Single(c => c.Sql.StartsWith("SELECT", StringComparison.Ordinal) &&
            c.Sql.Contains("[NormalizedNameKey] =", StringComparison.Ordinal));
        var binary = nameQuery.Parameters.Single(p => p.Type == SqlDbType.VarBinary);
        Assert.Multiple(() =>
        {
            Assert.That(binary.Value, Is.EqualTo(key));
#if NAME_KEY_DROP
            Assert.That(nameQuery.Sql, Does.Match(@"SELECT TOP\(1\) \[\w+\]\.\[Name\]\s+FROM"));
#else
            Assert.That(nameQuery.Sql, Does.Match(@"SELECT TOP\(1\) \[\w+\]\.\[Name\], \[\w+\]\.\[Code\]\s+FROM"));
#endif
            Assert.That(nameQuery.Sql, Does.Contain($"[NormalizedNameKey] = {binary.Name}"));
            if (table == NameKeyTable.Varieties)
            {
                var scope = nameQuery.Parameters.Single(p => Equals(p.Value, parent));
                Assert.That(nameQuery.Sql, Does.Contain($"[FruitTypeId] = {scope.Name}"));
            }
            if (excluded is Guid id)
            {
                var exclusion = nameQuery.Parameters.Single(p => Equals(p.Value, id));
                Assert.That(nameQuery.Sql, Does.Contain($"[Id] <> {exclusion.Name}"));
            }
        });
    }

    private sealed class LookupCapture : DbCommandInterceptor
    {
        internal ConcurrentQueue<CapturedLookupCommand> Commands { get; } = new();

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData,
            InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            Capture(command);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            Capture(command);
            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }

        private void Capture(DbCommand command) => Commands.Enqueue(new(command.CommandText,
            command.Parameters.OfType<SqlParameter>().Select(p => new LookupParameter(p.ParameterName, p.SqlDbType, p.Value)).ToArray()));
    }

    private sealed record CapturedLookupCommand(string Sql, LookupParameter[] Parameters);
    private sealed record LookupParameter(string Name, SqlDbType Type, object? Value);
}
