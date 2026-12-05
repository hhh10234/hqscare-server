using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;
using HQSCare.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
[NonParallelizable]
public sealed class NameKeyWireIntegrationTests
{
    private const string NameMarker = "__NAME__";
    private const string PolygonJson = """{"type":"Polygon","coordinates":[[[105,10],[106,10],[106,11],[105,11],[105,10]]]}""";
    private const string CompactPolygonJson = """{"type":"Polygon","coordinates":[[[105,10],[105.3,10],[105.3,10.3],[105,10.3],[105,10]]]}""";
    private const string LineJson = """{"type":"LineString","coordinates":[[105.1,10.1],[105.2,10.2]]}""";
    private static readonly GeometryFactory GeometryFactory = new(new PrecisionModel(), 4326);
    private CustomWebApplicationFactory _factory = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp() => _factory = new CustomWebApplicationFactory();

    [OneTimeTearDown]
    public void OneTimeTearDown() => _factory.Dispose();

    [Test]
    public async Task CreateAndRename_WhenBoundNameContainsUfffe_ReturnsFieldErrorWithoutWrites()
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        using var admin = _factory.CreateClient();
        admin.DefaultRequestHeaders.Authorization = new("Bearer", await admin.GetAdminTokenAsync(_factory));
        var (token, _, _, _, ownerId) = await admin.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (_, _, _, _, availableOwnerId) = await admin.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        using var owner = _factory.CreateClient();
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var anonymous = _factory.CreateClient();
        using var otherOwner = _factory.CreateClient();
        var (otherToken, _, _, _, _) = await admin.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        otherOwner.DefaultRequestHeaders.Authorization = new("Bearer", otherToken);

        var seed = await SeedAsync(ownerId, ct);
        var baseline = await ReadStateAsync(ct);
        foreach (var route in Writes(seed, availableOwnerId))
        {
            var caller = route.IsSpatial ? owner : admin;
            await AssertValidationAsync(caller, route, "A\\uFFFEZ", route.Code, ct);
            await AssertValidationAsync(caller, route, $"A{(char)0xFFFE}Z", route.Code, ct);
            await AssertAuthPrecedenceAsync(anonymous, route, ct);
        }

        // Competing failures must behave like the required-name control on the same route.
        var routes = Writes(seed, availableOwnerId).ToArray();
        var legacyFruit = routes.Single(route => route.Path == "/api/fruit-types");
        await AssertValidationAsync(admin, legacyFruit, "", "FruitType.Name.Required", ct);
        await AssertValidationAsync(admin, legacyFruit, "A\\uFFFEZ", legacyFruit.Code, ct);
        var missingFruit = routes.Single(route => route.Path == "/api/varieties/by-name");
        missingFruit = missingFruit with { Body = missingFruit.Body.Replace(seed.FruitId.ToString(), Guid.NewGuid().ToString(), StringComparison.Ordinal) };
        await AssertValidationAsync(admin, missingFruit, "", "Variety.Name.Required", ct);
        await AssertValidationAsync(admin, missingFruit, "A\\uFFFEZ", missingFruit.Code, ct);
        var staleFruit = routes.Single(route => route.Method == HttpMethod.Put && route.Path.StartsWith("/api/fruit-types/", StringComparison.Ordinal));
        await AssertValidationAsync(admin, staleFruit, "", "FruitType.Name.Required", ct);
        await AssertValidationAsync(admin, staleFruit, "A\\uFFFEZ", staleFruit.Code, ct);
        var foreignZone = routes.Single(route => route.IsSpatial && route.Method == HttpMethod.Put && route.Field == "zoneName");
        await AssertValidationAsync(otherOwner, foreignZone, "", "Zone.ZoneName.Required", ct);
        await AssertValidationAsync(otherOwner, foreignZone, "A\\uFFFEZ", foreignZone.Code, ct);
        Assert.That(await ReadStateAsync(ct), Is.EqualTo(baseline));
    }

    [Test]
    public async Task CreateByName_WithUnpairedEscapesOrValidReplacementCharacter_PreservesBinding()
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", await client.GetAdminTokenAsync(_factory));
        var route = new WriteRoute(HttpMethod.Post, "/api/fruit-types/by-name", """{"name":"__NAME__"}""", "name", "FruitType.Name.InvalidUnicode");
        var before = await ReadStateAsync(ct);
        foreach (var escape in new[] { "A\\uD800Z", "A\\uDC00Z" })
        {
            using var rejected = await SendAsync(client, route, escape, ct);
            using var body = JsonDocument.Parse(await rejected.Content.ReadAsStringAsync(ct));
            AssertProblem(rejected, body.RootElement, HttpStatusCode.BadRequest, "Common.ValidationFailed", route.Path);
            var codes = body.RootElement.GetProperty("validationErrors").EnumerateArray()
                .Select(item => item.GetProperty("code").GetString()).ToArray();
            Assert.That(codes, Does.Contain("Common.InvalidJsonFormat").Or.Contain("Common.InvalidInputType"));
            Assert.That(codes, Does.Not.Contain(route.Code));
        }
        Assert.That(await ReadStateAsync(ct), Is.EqualTo(before));

        var suffix = Guid.NewGuid().ToString("N");
        using var accepted = await SendAsync(client, route, $"A\\uFFFDZ {suffix}", ct);
        Assert.That(accepted.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        using var receipt = JsonDocument.Parse(await accepted.Content.ReadAsStringAsync(ct));
        var id = receipt.RootElement.GetProperty("id").GetGuid();
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await db.FruitTypes.Where(fruit => fruit.Id == id).Select(fruit => fruit.Name).SingleAsync(ct), Is.EqualTo($"A�Z {suffix}"));
        Assert.That(await db.ChangeHistories.CountAsync(history => history.EntityId == id, ct), Is.EqualTo(1));
    }

    [Test]
    public async Task BridgeSave_WhenTrackingNames_WritesKeysWithoutRefreshingUnchangedNames()
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        using var seedClient = _factory.CreateClient();
        var (_, _, _, _, ownerId) = await seedClient.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var seed = await SeedAsync(ownerId, ct, "BRIDGE");
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var orchard = await db.MemberOrchards.SingleAsync(x => x.Id == seed.OrchardId, ct);
        var zone = await db.Zones.SingleAsync(x => x.Id == seed.ZoneId, ct);
        var row = await db.PlantingRows.SingleAsync(x => x.Id == seed.RowId, ct);
        var fruit = await db.FruitTypes.SingleAsync(x => x.Id == seed.FruitId, ct);
        var variety = await db.Varieties.SingleAsync(x => x.Id == seed.VarietyId, ct);

        AssertKey(db, orchard, orchard.OrchardName);
        AssertKey(db, zone, zone.ZoneName);
        AssertKey(db, row, row.RowName);
        AssertKey(db, fruit, fruit.Name);
        AssertKey(db, variety, variety.Name);

        orchard.UpdateDetails("  Rename Orchard  ", orchard.Address, orchard.ApproximateArea, orchard.ContactInformation);
        zone.UpdateDetails(" Rename Zone ");
        row.UpdateDetails(" Rename Row ");
        fruit.Update(" Rename Fruit ", null);
        variety.Update(" Rename Variety ", null);
        var inserted = FruitType.Create($"Synchronous {Guid.NewGuid():N}");
        await db.FruitTypes.AddAsync(inserted, ct);
        db.Entry(inserted).SetLegacyCatalogCode("Code", "WIRE-SYNC-FRUIT");
        SaveSynchronously(db);

        db.ChangeTracker.Clear();
        var insertedId = inserted.Id;
        inserted = await db.FruitTypes.SingleAsync(x => x.Id == insertedId, ct);
        AssertKey(db, inserted, inserted.Name);
        orchard = await db.MemberOrchards.SingleAsync(x => x.Id == seed.OrchardId, ct);
        zone = await db.Zones.SingleAsync(x => x.Id == seed.ZoneId, ct);
        row = await db.PlantingRows.SingleAsync(x => x.Id == seed.RowId, ct);
        fruit = await db.FruitTypes.SingleAsync(x => x.Id == seed.FruitId, ct);
        variety = await db.Varieties.SingleAsync(x => x.Id == seed.VarietyId, ct);
        AssertKey(db, orchard, "Rename Orchard");
        AssertKey(db, zone, "Rename Zone");
        AssertKey(db, row, "Rename Row");
        AssertKey(db, fruit, "Rename Fruit");
        AssertKey(db, variety, "Rename Variety");
#if NAME_KEY_DROP
        Assert.That(db.Entry(orchard).Metadata.FindProperty("OrchardCode"), Is.Null);
        Assert.That(db.Entry(zone).Metadata.FindProperty("ZoneCode"), Is.Null);
        Assert.That(db.Entry(row).Metadata.FindProperty("RowCode"), Is.Null);
        Assert.That(db.Entry(fruit).Metadata.FindProperty("Code"), Is.Null);
        Assert.That(db.Entry(variety).Metadata.FindProperty("Code"), Is.Null);
#else
        Assert.That(db.Entry(orchard).Property<string>("OrchardCode").CurrentValue, Is.EqualTo("BRIDGE-ORCHARD"));
        Assert.That(db.Entry(zone).Property<string>("ZoneCode").CurrentValue, Is.EqualTo("BRIDGE-ZONE"));
        Assert.That(db.Entry(row).Property<string>("RowCode").CurrentValue, Is.EqualTo("BRIDGE-ROW"));
        Assert.That(db.Entry(fruit).Property<string>("Code").CurrentValue, Is.EqualTo("BRIDGE-FRUIT"));
        Assert.That(db.Entry(variety).Property<string>("Code").CurrentValue, Is.EqualTo("BRIDGE-VARIETY"));
#if !NAME_KEY_ENFORCE
        // Simulate an old writer leaving one stale key and one missing key while Bridge is deployed.
        await db.Database.ExecuteSqlAsync($"UPDATE FruitTypes SET NormalizedNameKey = 0x01 WHERE Id = {seed.FruitId}", ct);
        await db.Database.ExecuteSqlAsync($"UPDATE PlantingRows SET NormalizedNameKey = NULL WHERE Id = {seed.RowId}", ct);
        db.ChangeTracker.Clear();
        fruit = await db.FruitTypes.SingleAsync(x => x.Id == seed.FruitId, ct);
        row = await db.PlantingRows.SingleAsync(x => x.Id == seed.RowId, ct);
#endif
#endif
        Assert.That(fruit.Retire().IsSuccess, Is.True);
        Assert.That(row.UpdateGeometry(GeometryFactory.CreateLineString([new(105.1, 10.1), new(105.3, 10.3)])).IsSuccess, Is.True);
        fruit.Update(fruit.Name, "Change description only");
        db.Entry(fruit).Property(x => x.Name).IsModified = true;
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        fruit = await db.FruitTypes.SingleAsync(x => x.Id == seed.FruitId, ct);
        row = await db.PlantingRows.SingleAsync(x => x.Id == seed.RowId, ct);
#if NAME_KEY_DROP || NAME_KEY_ENFORCE
        AssertKey(db, fruit, "Rename Fruit");
        AssertKey(db, row, "Rename Row");
#else
        Assert.That(Convert.ToHexString(db.Entry(fruit).Property<byte[]>("NormalizedNameKey").CurrentValue!), Is.EqualTo("01"));
        Assert.That(db.Entry(row).Property<byte[]>("NormalizedNameKey").CurrentValue, Is.Null);
#endif

        var before = await ReadStateAsync(ct);
        db.ChangeTracker.Clear();
        db.Attach(fruit);
        fruit.Update("Unproven detached rename", null);
        Assert.That(async () => await db.SaveChangesAsync(ct), Throws.TypeOf<InvalidOperationException>());
        db.ChangeTracker.Clear();
        db.Attach(row).Property(x => x.RowName).IsModified = true;
        Assert.That(() => SaveSynchronously(db), Throws.TypeOf<InvalidOperationException>());
        Assert.That(await ReadStateAsync(ct), Is.EqualTo(before));
    }

    [Test]
    public async Task BridgeRoutes_WhenCreatingAndRenaming_PersistKeysWithoutExposingLegacyCodes()
    {
        const string versionPlaceholder = "AAAAAAAAAAA=";
        var ct = TestContext.CurrentContext.CancellationToken;
        using var admin = _factory.CreateClient();
        admin.DefaultRequestHeaders.Authorization = new("Bearer", await admin.GetAdminTokenAsync(_factory));
        var (token, _, _, _, ownerId) = await admin.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (_, _, _, _, availableOwner) = await admin.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        using var owner = _factory.CreateClient();
        owner.DefaultRequestHeaders.Authorization = new("Bearer", token);
        var seed = await SeedAsync(ownerId, ct, "MATRIX", compactZone: true);
        var index = 0;
        foreach (var route in Writes(seed, availableOwner))
        {
            index++;
            var client = route.IsSpatial ? owner : admin;
            var (type, codeProperty, seededId, parentProperty, expectedParent, geometryProperty) = route.Field switch
            {
                "orchardName" => (typeof(MemberOrchard), "OrchardCode", seed.OrchardId, "OwnerId", (Guid?)availableOwner, "Boundary"),
                "zoneName" => (typeof(Zone), "ZoneCode", seed.ZoneId, "MemberOrchardId", seed.OrchardId, "ZonePolygon"),
                "rowName" => (typeof(PlantingRow), "RowCode", seed.RowId, "ZoneId", seed.ZoneId, "RowLineGeometry"),
                "name" when route.Path.StartsWith("/api/fruit-types", StringComparison.Ordinal) =>
                    (typeof(FruitType), "Code", seed.FruitId, null, null, null),
                _ => (typeof(Variety), "Code", seed.VarietyId, "FruitTypeId", seed.FruitId, null),
            };
            var shape = new ReceiptShape(type, codeProperty, parentProperty, geometryProperty, route.Field);
            var wireCode = JsonNamingPolicy.CamelCase.ConvertName(codeProperty);
            var expectedName = $"Matrix {index} {Guid.NewGuid():N}";
            var body = route.Body.Replace("WIRE-", "MATRIX-NEW-", StringComparison.Ordinal);
            if (route.Method == HttpMethod.Post)
            {
                if (type == typeof(Zone))
                {
                    var polygon = body.Contains("zoneCode", StringComparison.Ordinal)
                        ? """{"type":"Polygon","coordinates":[[[105.4,10.4],[105.6,10.4],[105.6,10.6],[105.4,10.6],[105.4,10.4]]]}"""
                        : """{"type":"Polygon","coordinates":[[[105.7,10.7],[105.9,10.7],[105.9,10.9],[105.7,10.9],[105.7,10.7]]]}""";
                    body = body.Replace(PolygonJson, polygon, StringComparison.Ordinal);
                }

                using var created = await SendAsync(client, route with { Body = body }, $" {expectedName} ", ct);
                Assert.That(created.StatusCode, Is.EqualTo(HttpStatusCode.Created), route.Path);
                using var receipt = JsonDocument.Parse(await created.Content.ReadAsStringAsync(ct));
                var id = receipt.RootElement.GetProperty("id").GetGuid();
                var stored = await ReadNamedRowAsync(shape, id, ct);
                AssertNamedWrite(stored, expectedName, route.Path);
                Assert.That(stored.AuditCount, Is.EqualTo(1), route.Path);
                Assert.That(stored.Parent, Is.EqualTo(expectedParent), route.Path);
                if (type == typeof(Zone) || type == typeof(PlantingRow))
                {
                    Assert.That(stored.Srid, Is.EqualTo(4326), route.Path);
                }

#if !NAME_KEY_DROP
                using var requestBody = JsonDocument.Parse(body);
                if (requestBody.RootElement.TryGetProperty(wireCode, out var suppliedCode))
                {
                    Assert.That(stored.Code, Is.Not.EqualTo(suppliedCode.GetString()).IgnoreCase, route.Path);
                }
#endif

                Assert.That(receipt.RootElement.TryGetProperty(wireCode, out _), Is.False, route.Path);
#if !NAME_KEY_DROP
                Assert.That(receipt.RootElement.GetRawText(), Does.Not.Contain(stored.Code).IgnoreCase, route.Path);
#endif
                var location = created.Headers.Location;
                Assert.That(location, Is.Not.Null, route.Path);
#if NAME_KEY_DROP
                Assert.That(location!.OriginalString, Does.EndWith(id.ToString()), route.Path);
#else
                Assert.That(location!.OriginalString, Does.EndWith(id.ToString()).And.Not.Contain(stored.Code).IgnoreCase, route.Path);
#endif
                using var detail = await client.GetAsync(location, ct);
                Assert.That(detail.StatusCode, Is.EqualTo(HttpStatusCode.OK), route.Path);
                using var detailBody = JsonDocument.Parse(await detail.Content.ReadAsStringAsync(ct));
                Assert.That(detailBody.RootElement.GetProperty("id").GetGuid(), Is.EqualTo(id), route.Path);
                Assert.That(detailBody.RootElement.GetProperty(route.Field).GetString(), Is.EqualTo(expectedName), route.Path);
                Assert.That(detailBody.RootElement.TryGetProperty(wireCode, out _), Is.False, route.Path);
#if !NAME_KEY_DROP
                Assert.That(detailBody.RootElement.GetRawText(), Does.Not.Contain(stored.Code).IgnoreCase, route.Path);
#endif
            }
            else
            {
                var before = await ReadNamedRowAsync(shape, seededId, ct);
                body = body.Replace(versionPlaceholder, before.Version, StringComparison.Ordinal);
                if (type == typeof(Zone))
                {
                    body = body.Replace(PolygonJson, CompactPolygonJson, StringComparison.Ordinal);
                }

                using var renamed = await SendAsync(client, route with { Body = body }, $" {expectedName} ", ct);
                Assert.That(renamed.StatusCode, Is.EqualTo(HttpStatusCode.OK), route.Path);
                var renamePayload = await renamed.Content.ReadAsStringAsync(ct);
                if (type == typeof(Zone) || type == typeof(PlantingRow))
                {
                    using var renameBody = JsonDocument.Parse(renamePayload);
                    Assert.That(renameBody.RootElement.GetProperty("id").GetGuid(), Is.EqualTo(seededId), route.Path);
                    Assert.That(renameBody.RootElement.GetProperty(route.Field).GetString(), Is.EqualTo(expectedName), route.Path);
                    Assert.That(renameBody.RootElement.TryGetProperty(wireCode, out _), Is.False, route.Path);
                }

#if !NAME_KEY_DROP
                Assert.That(renamePayload, Does.Not.Contain(before.Code).IgnoreCase, route.Path);
#endif
                var stored = await ReadNamedRowAsync(shape, seededId, ct);
                AssertNamedWrite(stored, expectedName, route.Path);
                Assert.That(stored.Version, Is.Not.EqualTo(before.Version), route.Path);
                Assert.That(stored.AuditCount, Is.EqualTo(before.AuditCount + 1), route.Path);
                Assert.That((stored.Code, stored.Parent, stored.Geometry, stored.Srid),
                    Is.EqualTo((before.Code, before.Parent, before.Geometry, before.Srid)), route.Path);
            }
        }
    }

    [Test]
    public async Task BridgeHttp_WhenSavingOrRollingBack_KeepsNameKeyAndAuditAtomic()
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", await client.GetAdminTokenAsync(_factory));
        var suffix = Guid.NewGuid().ToString("N");
        var name = $"Â {suffix}";
        using var created = await client.PostAsJsonAsync("/api/fruit-types/by-name", new { Name = $" {name} " }, ct);
        Assert.That(created.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        using var receipt = JsonDocument.Parse(await created.Content.ReadAsStringAsync(ct));
        var id = receipt.RootElement.GetProperty("id").GetGuid();
        var before = await ReadFruitAsync(id, ct);
        Assert.That(before.Name, Is.EqualTo(name));
        Assert.That(before.Key, Is.EqualTo(ExpectedKey($"â {suffix}")));
        Assert.That(before.AuditCount, Is.EqualTo(1));

        var path = $"/api/fruit-types/{id}";
        using var renamed = await client.PutAsJsonAsync(path, new { Name = $"Rename {suffix}", RowVersion = before.Version }, ct);
        Assert.That(renamed.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var after = await ReadFruitAsync(id, ct);
        Assert.That(after.Key, Is.EqualTo(ExpectedKey($"rename {suffix}")));
        Assert.That(after.AuditCount, Is.EqualTo(2));
        Assert.That(after.Code, Is.EqualTo(before.Code));
        Assert.That(after.Version, Is.Not.EqualTo(before.Version));
        using var stale = await client.PutAsJsonAsync(path, new { Name = $"Stale {suffix}", RowVersion = before.Version }, ct);
        using var staleBody = JsonDocument.Parse(await stale.Content.ReadAsStringAsync(ct));
        AssertProblem(stale, staleBody.RootElement, HttpStatusCode.Conflict, "Common.ConcurrencyConflict", path);
        Assert.That(await ReadFruitAsync(id, ct), Is.EqualTo(after));

        var faultObserver = new AuditForeignKeyFailureObserver();
        using var faultedFactory = _factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.Replace(ServiceDescriptor.Scoped<IChangeHistoryRepository, InvalidHistoryRepository>());
            services.AddSingleton<IInterceptor>(faultObserver);
        }));
        using var faultedClient = faultedFactory.CreateClient();
        faultedClient.DefaultRequestHeaders.Authorization = new("Bearer", await faultedClient.GetAdminTokenAsync(_factory));
        var sqlBefore = await ReadStateAsync(ct);
        using var failed = await faultedClient.PutAsJsonAsync(path, new { Name = $"Failed {suffix}", RowVersion = after.Version }, ct);
        Assert.That(failed.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
        using var failedCreate = await faultedClient.PostAsJsonAsync("/api/fruit-types/by-name", new { Name = $"Failed create {suffix}" }, ct);
        Assert.That(failedCreate.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
        Assert.That(faultObserver.AuditForeignKeyFailureCount, Is.EqualTo(2));
        Assert.That(await ReadFruitAsync(id, ct), Is.EqualTo(after));
        Assert.That(await ReadStateAsync(ct), Is.EqualTo(sqlBefore));
    }

    private async Task<NamedRowReceipt> ReadNamedRowAsync(ReceiptShape shape, Guid id, CancellationToken ct)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var entity = await db.FindAsync(shape.Type, [id], ct);
        Assert.That(entity, Is.Not.Null);
        var entry = db.Entry(entity!);
        var key = (byte[]?)entry.Property("NormalizedNameKey").CurrentValue;
        var version = (byte[])entry.Property("RowVersion").CurrentValue!;
        var geometry = shape.GeometryProperty is null ? null : (Geometry?)entry.Property(shape.GeometryProperty).CurrentValue;
        var parent = shape.ParentProperty is null ? null : (Guid?)entry.Property(shape.ParentProperty).CurrentValue;
        var nameProperty = char.ToUpperInvariant(shape.Field[0]) + shape.Field[1..];
        var auditCount = await db.ChangeHistories.CountAsync(x => x.EntityId == id, ct);
#if NAME_KEY_DROP
        Assert.That(entry.Metadata.FindProperty(shape.CodeProperty), Is.Null);
        string? code = null;
#else
        var code = (string)entry.Property(shape.CodeProperty).CurrentValue!;
#endif
        return new((string)entry.Property(nameProperty).CurrentValue!, code,
            Convert.ToBase64String(version), key is null ? null : Convert.ToHexString(key), auditCount, parent, geometry?.AsText(), geometry?.SRID);
    }

    private static void AssertNamedWrite(NamedRowReceipt receipt, string name, string path)
    {
        Assert.Multiple(() =>
        {
            Assert.That(receipt.Name, Is.EqualTo(name), path);
            Assert.That(receipt.Key, Is.EqualTo(ExpectedKey(name.ToLowerInvariant())), path);
#if !NAME_KEY_DROP
            Assert.That(receipt.Code, Is.Not.Empty, path);
#endif
            Assert.That(Convert.FromBase64String(receipt.Version), Has.Length.EqualTo(8), path);
        });
    }

    private sealed record ReceiptShape(Type Type, string CodeProperty, string? ParentProperty, string? GeometryProperty, string Field);

    private sealed record NamedRowReceipt(string Name, string? Code, string Version, string? Key, int AuditCount, Guid? Parent, string? Geometry, int? Srid);

    private static void SaveSynchronously(ApplicationDbContext db) => db.SaveChanges();

    private static void AssertKey<TEntity>(ApplicationDbContext db, TEntity entity, string name) where TEntity : class
    {
        var key = db.Entry(entity).Property<byte[]>("NormalizedNameKey").CurrentValue;
        Assert.That(key, Is.Not.Null, typeof(TEntity).Name);
        Assert.That(Convert.ToHexString(key!), Is.EqualTo(ExpectedKey(name.ToLowerInvariant())), typeof(TEntity).Name);
    }

    private static string ExpectedKey(string canonicalName) => Convert.ToHexString(Encoding.Unicode.GetBytes(canonicalName)) + "01";

    private async Task<FruitReceipt> ReadFruitAsync(Guid id, CancellationToken ct)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var fruit = await db.FruitTypes.SingleAsync(x => x.Id == id, ct);
        var entry = db.Entry(fruit);
        var key = entry.Property<byte[]>("NormalizedNameKey").CurrentValue;
        var auditCount = await db.ChangeHistories.CountAsync(x => x.EntityId == id, ct);
#if NAME_KEY_DROP
        Assert.That(entry.Metadata.FindProperty("Code"), Is.Null);
        string? code = null;
#else
        var code = entry.Property<string>("Code").CurrentValue!;
#endif
        return new(fruit.Name, code, Convert.ToBase64String(fruit.RowVersion),
            key is null ? null : Convert.ToHexString(key), auditCount);
    }

    private sealed class InvalidHistoryRepository(ApplicationDbContext db) : IChangeHistoryRepository
    {
        public async Task AddAsync(ChangeHistory history, CancellationToken ct = default)
        {
            var invalid = ChangeHistory.Create(history.EntityType, history.EntityId, history.Action, history.ChangedFields,
                history.OldValues, history.NewValues, history.Reason, Guid.NewGuid(), history.ActorType, history.ChangedAt);
            await db.ChangeHistories.AddAsync(invalid, ct);
        }

        public async Task AddRangeAsync(IEnumerable<ChangeHistory> histories, CancellationToken ct = default)
        {
            foreach (var history in histories)
            {
                await AddAsync(history, ct);
            }
        }
    }

    private sealed class AuditForeignKeyFailureObserver : SaveChangesInterceptor
    {
        private int _auditForeignKeyFailureCount;

        public int AuditForeignKeyFailureCount => Volatile.Read(ref _auditForeignKeyFailureCount);

        public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
        {
            if (eventData.Exception is DbUpdateException { InnerException: SqlException { Number: 547 } sqlError }
                && sqlError.Message.Contains("FK_ChangeHistories_Users_ChangedBy", StringComparison.Ordinal))
            {
                Interlocked.Increment(ref _auditForeignKeyFailureCount);
            }

            return base.SaveChangesFailedAsync(eventData, cancellationToken);
        }
    }

    private sealed record FruitReceipt(string Name, string? Code, string Version, string? Key, int AuditCount);

    private static IEnumerable<WriteRoute> Writes(Seed seed, Guid availableOwner)
    {
        const string staleVersion = "AAAAAAAAAAA=";
        var zones = $"/api/orchards/{seed.OrchardId}/zones";
        var rows = $"{zones}/{seed.ZoneId}/rows";
        yield return new(HttpMethod.Post, "/api/member-orchards-register", $$"""{"orchardName":"__NAME__","address":"Address","targetOwnerId":"{{availableOwner}}"}""", "orchardName", "MemberOrchard.OrchardName.InvalidUnicode");
        yield return new(HttpMethod.Put, $"/api/member-orchards/{seed.OrchardId}", $$"""{"orchardName":"__NAME__","address":"Address","rowVersion":"{{staleVersion}}"}""", "orchardName", "MemberOrchard.OrchardName.InvalidUnicode");
        yield return new(HttpMethod.Post, zones, $$"""{"zoneCode":"WIRE-ZONE","zoneName":"__NAME__","zonePolygon":{{PolygonJson}}}""", "zoneName", "Zone.ZoneName.InvalidUnicode", true);
        yield return new(HttpMethod.Post, zones, $$"""{"zoneName":"__NAME__","zonePolygon":{{PolygonJson}}}""", "zoneName", "Zone.ZoneName.InvalidUnicode", true);
        yield return new(HttpMethod.Put, $"{zones}/{seed.ZoneId}", $$"""{"zoneName":"__NAME__","zonePolygon":{{PolygonJson}},"rowVersion":"{{staleVersion}}"}""", "zoneName", "Zone.ZoneName.InvalidUnicode", true);
        yield return new(HttpMethod.Post, rows, $$"""{"rowCode":"WIRE-ROW","rowName":"__NAME__","rowLineGeometry":{{LineJson}}}""", "rowName", "PlantingRow.RowName.InvalidUnicode", true);
        yield return new(HttpMethod.Post, $"{rows}/by-name", $$"""{"rowName":"__NAME__","rowLineGeometry":{{LineJson}}}""", "rowName", "PlantingRow.RowName.InvalidUnicode", true);
        yield return new(HttpMethod.Put, $"{rows}/{seed.RowId}", $$"""{"rowName":"__NAME__","rowLineGeometry":{{LineJson}},"rowVersion":"{{staleVersion}}"}""", "rowName", "PlantingRow.RowName.InvalidUnicode", true);
        yield return new(HttpMethod.Post, "/api/fruit-types", """{"code":"WIRE-FRUIT","name":"__NAME__"}""", "name", "FruitType.Name.InvalidUnicode");
        yield return new(HttpMethod.Post, "/api/fruit-types/by-name", """{"name":"__NAME__"}""", "name", "FruitType.Name.InvalidUnicode");
        yield return new(HttpMethod.Put, $"/api/fruit-types/{seed.FruitId}", $$"""{"name":"__NAME__","rowVersion":"{{staleVersion}}"}""", "name", "FruitType.Name.InvalidUnicode");
        yield return new(HttpMethod.Post, "/api/varieties", $$"""{"fruitTypeId":"{{seed.FruitId}}","code":"WIRE-VARIETY","name":"__NAME__"}""", "name", "Variety.Name.InvalidUnicode");
        yield return new(HttpMethod.Post, "/api/varieties/by-name", $$"""{"fruitTypeId":"{{seed.FruitId}}","name":"__NAME__"}""", "name", "Variety.Name.InvalidUnicode");
        yield return new(HttpMethod.Put, $"/api/varieties/{seed.VarietyId}", $$"""{"name":"__NAME__","rowVersion":"{{staleVersion}}"}""", "name", "Variety.Name.InvalidUnicode");
    }

    private async Task<Seed> SeedAsync(Guid ownerId, CancellationToken ct, string codePrefix = "WIRE", bool compactZone = false)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var suffix = Guid.NewGuid().ToString("N");
        var polygon = GeometryFactory.CreatePolygon([new(105, 10), new(106, 10), new(106, 11), new(105, 11), new(105, 10)]);
        var orchard = MemberOrchard.Create($"Orchard {suffix}", "Address", ownerId: ownerId);
        orchard.UpdateBoundary(polygon);
        var zonePolygon = compactZone
            ? GeometryFactory.CreatePolygon([new(105, 10), new(105.3, 10), new(105.3, 10.3), new(105, 10.3), new(105, 10)])
            : polygon;
        var zone = Zone.Create(orchard.Id, $"Zone {suffix}", zonePolygon);
        var row = PlantingRow.Create(zone.Id, $"Row {suffix}", GeometryFactory.CreateLineString([new(105.1, 10.1), new(105.2, 10.2)]));
        var fruit = FruitType.Create($"Fruit {suffix}");
        var variety = Variety.Create(fruit.Id, $"Variety {suffix}");
        await db.AddRangeAsync([orchard, zone, row, fruit, variety], ct);
        db.Entry(orchard).SetLegacyCatalogCode("OrchardCode", $"{codePrefix}-ORCHARD");
        db.Entry(zone).SetLegacyCatalogCode("ZoneCode", $"{codePrefix}-ZONE");
        db.Entry(row).SetLegacyCatalogCode("RowCode", $"{codePrefix}-ROW");
        db.Entry(fruit).SetLegacyCatalogCode("Code", $"{codePrefix}-FRUIT");
        db.Entry(variety).SetLegacyCatalogCode("Code", $"{codePrefix}-VARIETY");
        await db.SaveChangesAsync(ct);
        return new(orchard.Id, zone.Id, row.Id, fruit.Id, variety.Id);
    }

    private async Task<string[]> ReadStateAsync(CancellationToken ct)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var rows = await db.Database.SqlQuery<string>($"""
            SELECT CONCAT('Orchard:', Id, ':', CONVERT(varchar(16), RowVersion, 2)) AS [Value] FROM MemberOrchards
            UNION ALL SELECT CONCAT('Zone:', Id, ':', CONVERT(varchar(16), RowVersion, 2)) FROM Zones
            UNION ALL SELECT CONCAT('Row:', Id, ':', CONVERT(varchar(16), RowVersion, 2)) FROM PlantingRows
            UNION ALL SELECT CONCAT('Fruit:', Id, ':', CONVERT(varchar(16), RowVersion, 2)) FROM FruitTypes
            UNION ALL SELECT CONCAT('Variety:', Id, ':', CONVERT(varchar(16), RowVersion, 2)) FROM Varieties
            UNION ALL SELECT CONCAT('History:', Id) FROM ChangeHistories
            """).OrderBy(value => value).ToArrayAsync(ct);
        return rows;
    }

    private static async Task AssertValidationAsync(HttpClient client, WriteRoute route, string name, string code, CancellationToken ct)
    {
        using var response = await SendAsync(client, route, name, ct);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        AssertProblem(response, body.RootElement, HttpStatusCode.BadRequest, "Common.ValidationFailed", route.Path);
        Assert.That(body.RootElement.GetProperty("validationErrors").EnumerateArray().Select(item =>
            (item.GetProperty("field").GetString(), item.GetProperty("code").GetString())),
            Is.EqualTo(new[] { (route.Field, code) }), route.Path);
    }

    private static async Task AssertAuthPrecedenceAsync(HttpClient client, WriteRoute route, CancellationToken ct)
    {
        foreach (var name in new[] { "", "A\\uFFFEZ" })
        {
            using var response = await SendAsync(client, route, name, ct);
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            AssertProblem(response, body.RootElement, HttpStatusCode.Unauthorized, "Auth.Unauthorized", route.Path);
        }
    }

    private static void AssertProblem(HttpResponseMessage response, JsonElement body, HttpStatusCode status, string code, string path)
    {
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(status), path);
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"), path);
            Assert.That(body.GetProperty("status").GetInt32(), Is.EqualTo((int)status), path);
            Assert.That(body.GetProperty("errorCode").GetString(), Is.EqualTo(code), path);
            Assert.That(body.GetProperty("traceId").GetString(), Is.Not.Empty, path);
        });
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, WriteRoute route, string name, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(route.Method, route.Path)
        {
            Content = new StringContent(route.Body.Replace(NameMarker, name, StringComparison.Ordinal), Encoding.UTF8, "application/json"),
        };
        return await client.SendAsync(request, ct);
    }

    private sealed record Seed(Guid OrchardId, Guid ZoneId, Guid RowId, Guid FruitId, Guid VarietyId);
    private sealed record WriteRoute(HttpMethod Method, string Path, string Body, string Field, string Code, bool IsSpatial = false);
}
