using System.Collections.Concurrent;
using System.Data;
using System.Data.Common;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.Orchards.Contracts;
#if !NAME_KEY_DROP
using HQSCare.Application.Common.Helpers;
#endif
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Persistence.Services;
using HQSCare.Infrastructure.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetTopologySuite.Geometries;
using NUnit.Framework;
using HQSCare.Application.Features.Orchards.Validation;

namespace HQSCare.Api.IntegrationTests.ParityGaps;

[TestFixture]
public sealed class SliceI1SpatialBoundaryZonesRowsSearchParityGapTests
{
    private static readonly JsonSerializerOptions _jsonOptions = TestJsonOptions.CaseInsensitive;
    private static readonly GeometryFactory _geometryFactory = new(new PrecisionModel(), 4326);
    private static readonly Regex _hex32Regex = new("^[0-9a-f]{32}$", RegexOptions.Compiled);
#if !NAME_KEY_DROP
    private static readonly Regex _autoZoneCodeRegex = new("^ZN-[0-9A-F]{32}$", RegexOptions.Compiled);
#endif

    private static readonly string[] _expectedOpenApiZoneOps =
    [
        "Orchards_ConfigureBoundary",
        "Orchards_GetZones",
        "Orchards_GetAllZones",
        "Orchards_GetZone",
        "Orchards_CreateZone",
        "Orchards_UpdateZone",
        "Orchards_DeleteZone"
    ];

    private static readonly string[] _expectedOpenApiRowOps =
    [
        "PlantingRows_GetRows",
        "PlantingRows_GetRow",
        "PlantingRows_CreateRow",
        "PlantingRows_UpdateRow",
        "PlantingRows_DeleteRow"
    ];

    private static readonly string[] _expectedZoneOrder12 =
        [.. Enumerable.Range(1, 12).Select(static i => $"Zone {i:D2}")];

    private static readonly string[] _expectedRowPage1 =
        [.. Enumerable.Range(1, 10).Select(static i => $"Row {i:D2}")];

    private static readonly string[] _expectedRowPage2 = ["Row 11", "Row 12"];
    private static readonly string[] _expectedPagedZoneOrder2 = ["Zone 1", "Zone 2"];
    private static readonly string[] _expectedPagedZoneOrderPage2 = ["Zone 3"];

    private static readonly double[][] _expectedBoundaryRing =
    [
        [105.70, 10.00],
        [105.80, 10.00],
        [105.80, 10.10],
        [105.70, 10.10],
        [105.70, 10.00]
    ];

    private static readonly double[][] _expectedRow3Pt8Dec =
    [
        [105.71000001, 10.01000002],
        [105.72000003, 10.02000004],
        [105.73000005, 10.03000006]
    ];

    private static readonly (string Status, string Code)[] _expectedSearch4xxOracle =
    [
        ("400", "Common.ValidationFailed"),
        ("401", "Auth.Unauthorized"),
        ("403", "Auth.Forbidden"),
        ("404", "MemberOrchard.NotFoundForOwner")
    ];

    private static readonly double[] _seamTestDistances = [2.0, 2.00004, 2.0001, 3.12345, 3.12355];

    private CustomWebApplicationFactory _factory = null!;
    private HttpClient _client = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        _factory = new CustomWebApplicationFactory(
            redisKeyPrefix: $"w2b-i1-{Guid.NewGuid():N}"[..15],
            permitLimit: 10000);
    }

    [SetUp]
    public void SetUp()
    {
        _client = _factory.CreateClient();
    }

    [TearDown]
    public void TearDown()
    {
        _client.Dispose();
    }

    [OneTimeTearDown]
    public void OneTimeTearDown()
    {
        _factory.Dispose();
    }

    private static Polygon CreateNtsPolygon(double minX, double minY, double maxX, double maxY) =>
        _geometryFactory.CreatePolygon([
            new Coordinate(minX, minY),
            new Coordinate(maxX, minY),
            new Coordinate(maxX, maxY),
            new Coordinate(minX, maxY),
            new Coordinate(minX, minY)
        ]);

    private static Polygon CreateNtsPolygonWithHole(
        double minX,
        double minY,
        double maxX,
        double maxY,
        double holeMinX,
        double holeMinY,
        double holeMaxX,
        double holeMaxY)
    {
        var shell = _geometryFactory.CreateLinearRing([
            new Coordinate(minX, minY),
            new Coordinate(maxX, minY),
            new Coordinate(maxX, maxY),
            new Coordinate(minX, maxY),
            new Coordinate(minX, minY)
        ]);

        var hole = _geometryFactory.CreateLinearRing([
            new Coordinate(holeMinX, holeMinY),
            new Coordinate(holeMinX, holeMaxY),
            new Coordinate(holeMaxX, holeMaxY),
            new Coordinate(holeMaxX, holeMinY),
            new Coordinate(holeMinX, holeMinY)
        ]);

        return _geometryFactory.CreatePolygon(shell, [hole]);
    }

    private static Polygon CreateValidCirclePolygon(double centerLon, double centerLat, double radius, int totalSqlPoints)
    {
        var distinctVertices = totalSqlPoints - 1;
        var coordinates = new Coordinate[totalSqlPoints];
        for (var i = 0; i < distinctVertices; i++)
        {
            var angle = (2.0 * Math.PI * i) / distinctVertices;
            var lon = Math.Round(centerLon + (radius * Math.Cos(angle)), 8);
            var lat = Math.Round(centerLat + (radius * Math.Sin(angle)), 8);
            coordinates[i] = new Coordinate(lon, lat);
        }

        coordinates[distinctVertices] = coordinates[0].Copy();
        return _geometryFactory.CreatePolygon(coordinates);
    }

    private static LineString CreateNtsLineString(double x1, double y1, double x2, double y2) =>
        _geometryFactory.CreateLineString([
            new Coordinate(x1, y1),
            new Coordinate(x2, y2)
        ]);

    private static LineString CreateNtsLineString(params (double X, double Y)[] points) =>
        _geometryFactory.CreateLineString([.. points.Select(static p => new Coordinate(p.X, p.Y))]);

    private static Point CreateNtsPoint(double x, double y) =>
        _geometryFactory.CreatePoint(new Coordinate(x, y));

    private static GeoJsonPolygon CreateGeoJsonPolygon(double minX, double minY, double maxX, double maxY) =>
        new(
            "Polygon",
            [
                [
                    [minX, minY],
                    [maxX, minY],
                    [maxX, maxY],
                    [minX, maxY],
                    [minX, minY]
                ]
            ]);

    private static GeoJsonPolygon CreateGeoJsonPolygonWithHole(
        double minX,
        double minY,
        double maxX,
        double maxY,
        double holeMinX,
        double holeMinY,
        double holeMaxX,
        double holeMaxY) =>
        new(
            "Polygon",
            [
                [
                    [minX, minY],
                    [maxX, minY],
                    [maxX, maxY],
                    [minX, maxY],
                    [minX, minY]
                ],
                [
                    [holeMinX, holeMinY],
                    [holeMinX, holeMaxY],
                    [holeMaxX, holeMaxY],
                    [holeMaxX, holeMinY],
                    [holeMinX, holeMinY]
                ]
            ]);

    private static GeoJsonLineString CreateGeoJsonLineString(double x1, double y1, double x2, double y2) =>
        new("LineString", [[x1, y1], [x2, y2]]);

    private HttpClient CreateAuthorizedClient(string token) =>
        CreateAuthorizedClient(_factory, token);

    private static HttpClient CreateAuthorizedClient(WebApplicationFactory<Program> factory, string token)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private WebApplicationFactory<Program> CreateFactoryWithInterceptor(IInterceptor interceptor, bool removeRetentionWorker = true)
    {
        return _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureTestServices(services =>
            {
                if (removeRetentionWorker)
                {
                    var workerDescriptors = services
                        .Where(static d =>
                            d.ServiceType == typeof(IHostedService) &&
                            (d.ImplementationType == typeof(AuditIpRetentionWorker) ||
                             string.Equals(d.ImplementationType?.Name, nameof(AuditIpRetentionWorker), StringComparison.Ordinal)))
                        .ToList();
                    foreach (var descriptor in workerDescriptors)
                    {
                        services.Remove(descriptor);
                    }
                }

                services.AddSingleton<IInterceptor>(interceptor);
            });
        });
    }

    private async Task<(string Token, Guid OrchardId, Guid OwnerId)> SetupOwnerAndOrchardAsync(
        bool withBoundary = true,
        bool active = true,
        double longitudeOffset = 0)
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var orchard = MemberOrchard.Create(
            $"Orchard {suffix}",
            "Ben Tre",
            approximateArea: 5000m,
            contactInformation: "0901234567",
            ownerId: ownerId);

        if (withBoundary)
        {
            orchard.UpdateBoundary(CreateNtsPolygon(105.70 + longitudeOffset, 10.00, 105.80 + longitudeOffset, 10.10));
        }

        if (!active)
        {
            orchard.Deactivate("Inactive for test.");
        }

        db.MemberOrchards.Add(orchard);
#if !NAME_KEY_DROP
        db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = LegacyCatalogCode.Normalize($"VO_{suffix}");
#endif
        await db.SaveChangesAsync();

        return (token, orchard.Id, ownerId);
    }

    private async Task<(string Token, Guid OrchardId, Guid ZoneId, Guid OwnerId)> SetupOwnerOrchardAndZoneAsync()
    {
        var (token, orchardId, ownerId) = await SetupOwnerAndOrchardAsync(withBoundary: true);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var zone = Zone.Create(
            orchardId,
            $"Zone {suffix}",
            CreateNtsPolygon(105.71, 10.01, 105.75, 10.05));
        db.Zones.Add(zone);
#if !NAME_KEY_DROP
        db.Entry(zone).Property<string>("ZoneCode").CurrentValue = LegacyCatalogCode.Normalize($"ZN-{suffix}");
#endif
        await db.SaveChangesAsync();

        return (token, orchardId, zone.Id, ownerId);
    }

    private async Task<(string Token, Guid OrchardId, Guid ZoneId, Guid RowId, string RowVersion, Guid OwnerId)> SetupOwnerOrchardZoneAndRowAsync()
    {
        var (token, orchardId, zoneId, ownerId) = await SetupOwnerOrchardAndZoneAsync();

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var row = PlantingRow.Create(
            zoneId,
            "Seeded Planting Row",
            CreateNtsLineString(105.72, 10.02, 105.74, 10.04));
        db.PlantingRows.Add(row);
#if !NAME_KEY_DROP
        db.Entry(row).Property<string>("RowCode").CurrentValue = LegacyCatalogCode.Normalize($"ROW-{Guid.NewGuid():N}"[..12]);
#endif
        await db.SaveChangesAsync();

        return (token, orchardId, zoneId, row.Id, RowVersionHelper.ToBase64(row.RowVersion), ownerId);
    }

    private static async Task AssertProblemDetailsAsync(
        HttpResponseMessage response,
        HttpStatusCode expectedStatus,
        string expectedErrorCode)
    {
        var body = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(expectedStatus), $"Body: {body}");
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
            Assert.That(root.GetProperty("status").GetInt32(), Is.EqualTo((int)expectedStatus));
            Assert.That(root.GetProperty("type").GetString(), Is.EqualTo("https://datatracker.ietf.org/doc/html/rfc9457"));
            Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo(expectedErrorCode));
            Assert.That(root.TryGetProperty("traceId", out var traceIdProp), Is.True);
            Assert.That(_hex32Regex.IsMatch(traceIdProp.GetString() ?? string.Empty), Is.True);
        });
    }

    private static async Task AssertValidationProblemAsync(
        HttpResponseMessage response,
        string? expectedField,
        params string[] expectedCodes)
    {
        var body = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest), $"Body: {body}");
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
            Assert.That(root.GetProperty("status").GetInt32(), Is.EqualTo(400));
            Assert.That(root.GetProperty("type").GetString(), Is.EqualTo("https://datatracker.ietf.org/doc/html/rfc9457"));
            Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ValidationFailed"));
            Assert.That(root.TryGetProperty("traceId", out var traceIdProp), Is.True);
            Assert.That(_hex32Regex.IsMatch(traceIdProp.GetString() ?? string.Empty), Is.True);

            var items = root.GetProperty("validationErrors").EnumerateArray().ToList();
            foreach (var expectedCode in expectedCodes)
            {
                var found = items.Any(e =>
                    e.GetProperty("code").GetString() == expectedCode &&
                    (expectedField is null || e.GetProperty("field").GetString() == expectedField));
                Assert.That(found, Is.True, $"Missing validationError field='{expectedField}' code='{expectedCode}'. Body: {body}");
            }
        });
    }

    private static async Task ExecuteBoundaryZone7EndpointMatrixAsync(
        HttpClient client,
        Guid orchardId,
        Guid zoneId,
        string rowVersion,
        Func<string, HttpResponseMessage, Task> assertResponseAsync)
    {
        var poly = CreateGeoJsonPolygon(105.71, 10.01, 105.74, 10.04);
        var boundaryContent = JsonContent.Create(new ConfigureBoundaryRequest(poly, rowVersion));
        var createContent = JsonContent.Create(new CreateZoneRequest("Matrix Zone", poly));
        var updateContent = JsonContent.Create(new UpdateZoneRequest("Matrix Zone Updated", poly, rowVersion));

        var specs = new (string Name, HttpMethod Method, string Url, HttpContent? Content)[]
        {
            ("POST /boundary", HttpMethod.Post, $"/api/orchards/{orchardId}/boundary", boundaryContent),
            ("GET /zones", HttpMethod.Get, $"/api/orchards/{orchardId}/zones", null),
            ("GET /zones/all", HttpMethod.Get, $"/api/orchards/{orchardId}/zones/all", null),
            ("GET /zones/{zoneId}", HttpMethod.Get, $"/api/orchards/{orchardId}/zones/{zoneId}", null),
            ("POST /zones", HttpMethod.Post, $"/api/orchards/{orchardId}/zones", createContent),
            ("PUT /zones/{zoneId}", HttpMethod.Put, $"/api/orchards/{orchardId}/zones/{zoneId}", updateContent),
            ("DELETE /zones/{zoneId}", HttpMethod.Delete, $"/api/orchards/{orchardId}/zones/{zoneId}?rowVersion={Uri.EscapeDataString(rowVersion)}", null)
        };

        try
        {
            foreach (var (name, method, url, content) in specs)
            {
                using var req = new HttpRequestMessage(method, url) { Content = content };
                using var res = await client.SendAsync(req);
                await assertResponseAsync(name, res);
            }
        }
        finally
        {
            boundaryContent.Dispose();
            createContent.Dispose();
            updateContent.Dispose();
        }
    }

    private static async Task ExecutePlantingRow5EndpointMatrixAsync(
        HttpClient client,
        Guid orchardId,
        Guid zoneId,
        Guid rowId,
        string rowVersion,
        Func<string, HttpResponseMessage, Task> assertResponseAsync)
    {
        var line = CreateGeoJsonLineString(105.72, 10.02, 105.74, 10.02);
        var createContent = JsonContent.Create(new CreatePlantingRowRequest("Matrix Row", line));
        var updateContent = JsonContent.Create(new UpdatePlantingRowRequest("Matrix Row Updated", line, rowVersion));

        var specs = new (string Name, HttpMethod Method, string Url, HttpContent? Content)[]
        {
            ("GET /rows", HttpMethod.Get, $"/api/orchards/{orchardId}/zones/{zoneId}/rows", null),
            ("GET /rows/{rowId}", HttpMethod.Get, $"/api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}", null),
            ("POST /rows", HttpMethod.Post, $"/api/orchards/{orchardId}/zones/{zoneId}/rows", createContent),
            ("PUT /rows/{rowId}", HttpMethod.Put, $"/api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}", updateContent),
            ("DELETE /rows/{rowId}", HttpMethod.Delete, $"/api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}?rowVersion={Uri.EscapeDataString(rowVersion)}", null)
        };

        try
        {
            foreach (var (name, method, url, content) in specs)
            {
                using var req = new HttpRequestMessage(method, url) { Content = content };
                using var res = await client.SendAsync(req);
                await assertResponseAsync(name, res);
            }
        }
        finally
        {
            createContent.Dispose();
            updateContent.Dispose();
        }
    }

    private static string ResolveDiskOpenApiPath([CallerFilePath] string sourcePath = "")
    {
        if (OperatingSystem.IsLinux() && File.Exists("/.dockerenv") && File.Exists("/test-content/openapi.json"))
        {
            return "/test-content/openapi.json";
        }

        var current = new DirectoryInfo(Path.GetDirectoryName(sourcePath)!);
        while (current is not null)
        {
            var candidate = Path.Combine(current.FullName, "src", "Api", "openapi.json");
            if (File.Exists(candidate))
            {
                return candidate;
            }

            current = current.Parent;
        }

        throw new FileNotFoundException("Disk src/Api/openapi.json could not be located.");
    }

    private static async Task<JsonDocument> LoadDiskOpenApiDocumentAsync()
    {
        var json = await File.ReadAllTextAsync(ResolveDiskOpenApiPath());
        return JsonDocument.Parse(json);
    }

    // -------------------------------------------------------------------------
    // 1. Get Orchard Boundary & Security (IT-GOB-001..004, SEC-GOB-001..003)
    // -------------------------------------------------------------------------

    [Test]
    public async Task IT_GOB_001_GetBoundary_WhenNotConfigured_Returns200ApplicationJsonNullBoundaryAnd8ByteRowVersion()
    {
        var (token, orchardId, _) = await SetupOwnerAndOrchardAsync(withBoundary: false);
        using var ownerClient = CreateAuthorizedClient(token);

        using var response = await ownerClient.GetAsync($"/api/orchards/{orchardId}/boundary");
        var dto = await response.Content.ReadFromJsonAsync<BoundaryResponse>(_jsonOptions);

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/json"));
            Assert.That(dto, Is.Not.Null);
            Assert.That(dto!.OrchardId, Is.EqualTo(orchardId));
            Assert.That(dto.Boundary, Is.Null);
            Assert.That(dto.RowVersion, Is.Not.Null.And.Not.Empty);
            Assert.That(Convert.FromBase64String(dto.RowVersion), Has.Length.EqualTo(8));
        });
    }

    [Test]
    public async Task IT_GOB_002_GetBoundary_WhenConfigured_Returns200ApplicationJsonExactRingAnd8ByteRowVersion()
    {
        var (token, orchardId, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        using var ownerClient = CreateAuthorizedClient(token);

        using var response = await ownerClient.GetAsync($"/api/orchards/{orchardId}/boundary");
        var dto = await response.Content.ReadFromJsonAsync<BoundaryResponse>(_jsonOptions);

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/json"));
            Assert.That(dto, Is.Not.Null);
            Assert.That(dto!.OrchardId, Is.EqualTo(orchardId));
            Assert.That(dto.Boundary, Is.Not.Null);
            Assert.That(dto.Boundary!.Type, Is.EqualTo("Polygon"));
            Assert.That(dto.Boundary.Coordinates, Has.Length.EqualTo(1));

            var ring = dto.Boundary.Coordinates[0];
            Assert.That(ring, Has.Length.EqualTo(_expectedBoundaryRing.Length));
            for (var i = 0; i < _expectedBoundaryRing.Length; i++)
            {
                Assert.That(ring[i][0], Is.EqualTo(_expectedBoundaryRing[i][0]).Within(1e-9));
                Assert.That(ring[i][1], Is.EqualTo(_expectedBoundaryRing[i][1]).Within(1e-9));
            }

            Assert.That(Convert.FromBase64String(dto.RowVersion), Has.Length.EqualTo(8));
        });
    }

    [Test]
    public async Task IT_GOB_003_GetBoundary_WhenOrchardDoesNotExist_Returns404Rfc9457ProblemDetails()
    {
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        using var ownerClient = CreateAuthorizedClient(token);
        var missingOrchardId = Guid.NewGuid();

        using var response = await ownerClient.GetAsync($"/api/orchards/{missingOrchardId}/boundary");
        await AssertProblemDetailsAsync(response, HttpStatusCode.NotFound, MemberOrchardErrors.NotFoundCode);
    }

    [Test]
    public async Task IT_GOB_004_GetBoundary_WhenOrchardIdEmptyGuid_Returns400AndNonGuidReturns404()
    {
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        using var ownerClient = CreateAuthorizedClient(token);

        using var emptyGuidResponse = await ownerClient.GetAsync($"/api/orchards/{Guid.Empty}/boundary");
        await AssertValidationProblemAsync(emptyGuidResponse, "orchardId", MemberOrchardValidationCodes.OrchardIdRequired);

        using var nonGuidResponse = await ownerClient.GetAsync("/api/orchards/not-a-guid/boundary");
        await AssertProblemDetailsAsync(nonGuidResponse, HttpStatusCode.NotFound, "Common.EndpointNotFound");
    }

    [Test]
    public async Task SEC_GOB_001_GetBoundary_WhenAnonymous_Returns401Rfc9457ProblemDetails()
    {
        var (_, orchardId, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);

        using var response = await _client.GetAsync($"/api/orchards/{orchardId}/boundary");
        await AssertProblemDetailsAsync(response, HttpStatusCode.Unauthorized, "Auth.Unauthorized");
    }

    [Test]
    public async Task SEC_GOB_002_GetBoundary_WhenCooperativeRepresentative_Returns403Rfc9457ProblemDetails()
    {
        var (_, orchardId, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        var (coopToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        using var coopClient = CreateAuthorizedClient(coopToken);

        using var response = await coopClient.GetAsync($"/api/orchards/{orchardId}/boundary");
        await AssertProblemDetailsAsync(response, HttpStatusCode.Forbidden, "Auth.Forbidden");
    }

    [Test]
    public async Task SEC_GOB_003_GetBoundary_WhenForeignOrchard_Returns404Rfc9457ProblemDetails()
    {
        var (_, orchardBId, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        var (ownerAToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        using var ownerAClient = CreateAuthorizedClient(ownerAToken);

        using var response = await ownerAClient.GetAsync($"/api/orchards/{orchardBId}/boundary");
        await AssertProblemDetailsAsync(response, HttpStatusCode.NotFound, MemberOrchardErrors.NotFoundCode);
    }

    // -------------------------------------------------------------------------
    // 2. Orchard Boundary & Zones (IT-OBZ-001..035)
    // -------------------------------------------------------------------------

    [Test]
    public async Task IT_OBZ_001_AnonymousRequests_ToAll7BoundaryAndZoneEndpoints_Return401Rfc9457()
    {
        var (_, orchardId, zoneId, _) = await SetupOwnerOrchardAndZoneAsync();
        var dummyRv = Convert.ToBase64String(new byte[8]);

        await ExecuteBoundaryZone7EndpointMatrixAsync(_client, orchardId, zoneId, dummyRv, static (_, res) =>
            AssertProblemDetailsAsync(res, HttpStatusCode.Unauthorized, "Auth.Unauthorized"));
    }

    [Test]
    public async Task IT_OBZ_002_NonOwnerRoles_AdminAndCoopRep_ToAll7Endpoints_Return403Rfc9457()
    {
        var (_, orchardId, zoneId, _) = await SetupOwnerOrchardAndZoneAsync();
        var dummyRv = Convert.ToBase64String(new byte[8]);

        var adminToken = await _client.GetAdminTokenAsync(_factory);
        var (explicitAdminToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, "Admin");
        var (coopRepToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);

        foreach (var roleToken in (string[])[adminToken, explicitAdminToken, coopRepToken])
        {
            using var nonOwnerClient = CreateAuthorizedClient(roleToken);
            await ExecuteBoundaryZone7EndpointMatrixAsync(nonOwnerClient, orchardId, zoneId, dummyRv, static (_, res) =>
                AssertProblemDetailsAsync(res, HttpStatusCode.Forbidden, "Auth.Forbidden"));
        }
    }

    [Test]
    public async Task IT_OBZ_003_ForeignAndAbsentOrchards_OnAll7Endpoints_Return404WithoutMutation()
    {
        var (ownerAToken, _, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        var (_, foreignOrchardId, foreignZoneId, _) = await SetupOwnerOrchardAndZoneAsync();
        using var ownerAClient = CreateAuthorizedClient(ownerAToken);

        byte[] initialOrchardRv;
        Polygon initialForeignBoundary;
        string initialZoneName;
        byte[] initialZoneRv;

        using (var beforeScope = _factory.Services.CreateScope())
        {
            var beforeDb = beforeScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var fo = await beforeDb.MemberOrchards.AsNoTracking().FirstAsync(o => o.Id == foreignOrchardId);
            var fz = await beforeDb.Zones.AsNoTracking().FirstAsync(z => z.Id == foreignZoneId);
            initialOrchardRv = fo.RowVersion;
            initialForeignBoundary = fo.Boundary!;
            initialZoneName = fz.ZoneName;
            initialZoneRv = fz.RowVersion;
        }

        var rvString = Convert.ToBase64String(initialZoneRv);
        await ExecuteBoundaryZone7EndpointMatrixAsync(ownerAClient, foreignOrchardId, foreignZoneId, rvString, static (_, res) =>
            AssertProblemDetailsAsync(res, HttpStatusCode.NotFound, MemberOrchardErrors.NotFoundCode));

        await ExecuteBoundaryZone7EndpointMatrixAsync(ownerAClient, Guid.NewGuid(), Guid.NewGuid(), rvString, static (_, res) =>
            AssertProblemDetailsAsync(res, HttpStatusCode.NotFound, MemberOrchardErrors.NotFoundCode));

        using var afterScope = _factory.Services.CreateScope();
        var afterDb = afterScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var foAfter = await afterDb.MemberOrchards.AsNoTracking().FirstAsync(o => o.Id == foreignOrchardId);
        var fzAfter = await afterDb.Zones.AsNoTracking().FirstAsync(z => z.Id == foreignZoneId);
        var foreignAudits = await afterDb.ChangeHistories.AsNoTracking()
            .Where(h => h.EntityId == foreignOrchardId || h.EntityId == foreignZoneId)
            .ToListAsync();

        Assert.Multiple(() =>
        {
            Assert.That(foAfter.RowVersion, Is.EqualTo(initialOrchardRv));
            Assert.That(foAfter.Boundary!.EqualsExact(initialForeignBoundary), Is.True);
            Assert.That(fzAfter.ZoneName, Is.EqualTo(initialZoneName));
            Assert.That(fzAfter.RowVersion, Is.EqualTo(initialZoneRv));
            Assert.That(foreignAudits, Is.Empty);
        });
    }

    [Test]
    public async Task IT_OBZ_004_ForeignZoneUnderPrimaryOrchard_Returns404ZoneNotFoundWithoutMutation()
    {
        var (ownerAToken, primaryOrchardId, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        var (_, _, foreignZoneId, _) = await SetupOwnerOrchardAndZoneAsync();
        using var ownerAClient = CreateAuthorizedClient(ownerAToken);

        string initialForeignZoneName;
        byte[] initialForeignZoneRv;
        using (var beforeScope = _factory.Services.CreateScope())
        {
            var beforeDb = beforeScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var fz = await beforeDb.Zones.AsNoTracking().FirstAsync(z => z.Id == foreignZoneId);
            initialForeignZoneName = fz.ZoneName;
            initialForeignZoneRv = fz.RowVersion;
        }

        var rvBase64 = Convert.ToBase64String(initialForeignZoneRv);
        using var getRes = await ownerAClient.GetAsync($"/api/orchards/{primaryOrchardId}/zones/{foreignZoneId}");
        await AssertProblemDetailsAsync(getRes, HttpStatusCode.NotFound, ZoneErrors.NotFoundCode);

        using var putRes = await ownerAClient.PutAsJsonAsync(
            $"/api/orchards/{primaryOrchardId}/zones/{foreignZoneId}",
            new UpdateZoneRequest("Foreign Mutated", CreateGeoJsonPolygon(105.71, 10.01, 105.74, 10.04), rvBase64));
        await AssertProblemDetailsAsync(putRes, HttpStatusCode.NotFound, ZoneErrors.NotFoundCode);

        using var delRes = await ownerAClient.DeleteAsync(
            $"/api/orchards/{primaryOrchardId}/zones/{foreignZoneId}?rowVersion={Uri.EscapeDataString(rvBase64)}");
        await AssertProblemDetailsAsync(delRes, HttpStatusCode.NotFound, ZoneErrors.NotFoundCode);

        using var afterScope = _factory.Services.CreateScope();
        var afterDb = afterScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var fzAfter = await afterDb.Zones.AsNoTracking().FirstOrDefaultAsync(z => z.Id == foreignZoneId);
        var audits = await afterDb.ChangeHistories.AsNoTracking().Where(h => h.EntityId == foreignZoneId).ToListAsync();

        Assert.Multiple(() =>
        {
            Assert.That(fzAfter, Is.Not.Null);
            Assert.That(fzAfter!.ZoneName, Is.EqualTo(initialForeignZoneName));
            Assert.That(fzAfter.RowVersion, Is.EqualTo(initialForeignZoneRv));
            Assert.That(audits, Is.Empty);
        });
    }

    [Test]
    public async Task IT_OBZ_005_BoundaryAndZoneEndpoints_InvalidRoutesBindingAnd415_ReturnExactProblemDetails()
    {
        var (token, orchardId, zoneId, _) = await SetupOwnerOrchardAndZoneAsync();
        using var ownerClient = CreateAuthorizedClient(token);
        var validPoly = CreateGeoJsonPolygon(105.71, 10.01, 105.74, 10.04);
        var dummyRv = Convert.ToBase64String(new byte[8]);

        // 1. Guid.Empty routes
        using var postBoundaryEmpty = await ownerClient.PostAsJsonAsync(
            $"/api/orchards/{Guid.Empty}/boundary",
            new ConfigureBoundaryRequest(validPoly, dummyRv));
        await AssertValidationProblemAsync(postBoundaryEmpty, "orchardId", MemberOrchardValidationCodes.OrchardIdRequired);

        using var getZonesEmpty = await ownerClient.GetAsync($"/api/orchards/{Guid.Empty}/zones");
        await AssertValidationProblemAsync(getZonesEmpty, "orchardId", ZoneValidationCodes.OrchardIdRequired);

        using var getZoneEmptyOrchard = await ownerClient.GetAsync($"/api/orchards/{Guid.Empty}/zones/{zoneId}");
        await AssertValidationProblemAsync(getZoneEmptyOrchard, "orchardId", ZoneValidationCodes.OrchardIdRequired);

        using var getZoneEmptyZone = await ownerClient.GetAsync($"/api/orchards/{orchardId}/zones/{Guid.Empty}");
        await AssertValidationProblemAsync(getZoneEmptyZone, "zoneId", ZoneValidationCodes.ZoneIdRequired);

        using var createZoneEmpty = await ownerClient.PostAsJsonAsync(
            $"/api/orchards/{Guid.Empty}/zones",
            new CreateZoneRequest("Empty Orchard", validPoly));
        await AssertValidationProblemAsync(createZoneEmpty, "orchardId", ZoneValidationCodes.OrchardIdRequired);

        using var updateZoneEmptyOrchard = await ownerClient.PutAsJsonAsync(
            $"/api/orchards/{Guid.Empty}/zones/{zoneId}",
            new UpdateZoneRequest("Updated", validPoly, dummyRv));
        await AssertValidationProblemAsync(updateZoneEmptyOrchard, "orchardId", ZoneValidationCodes.OrchardIdRequired);

        using var updateZoneEmptyZone = await ownerClient.PutAsJsonAsync(
            $"/api/orchards/{orchardId}/zones/{Guid.Empty}",
            new UpdateZoneRequest("Updated", validPoly, dummyRv));
        await AssertValidationProblemAsync(updateZoneEmptyZone, "zoneId", ZoneValidationCodes.ZoneIdRequired);

        using var delZoneEmptyOrchard = await ownerClient.DeleteAsync(
            $"/api/orchards/{Guid.Empty}/zones/{zoneId}?rowVersion={Uri.EscapeDataString(dummyRv)}");
        await AssertValidationProblemAsync(delZoneEmptyOrchard, "orchardId", ZoneValidationCodes.OrchardIdRequired);

        using var delZoneEmptyZone = await ownerClient.DeleteAsync(
            $"/api/orchards/{orchardId}/zones/{Guid.Empty}?rowVersion={Uri.EscapeDataString(dummyRv)}");
        await AssertValidationProblemAsync(delZoneEmptyZone, "zoneId", ZoneValidationCodes.ZoneIdRequired);

        // 2. Omitted ?rowVersion on DELETE
        using var delOmittedRv = await ownerClient.DeleteAsync($"/api/orchards/{orchardId}/zones/{zoneId}");
        await AssertValidationProblemAsync(delOmittedRv, "rowVersion", ZoneValidationCodes.RowVersionRequired);

        // 3. Empty body / "null" JSON -> Common.InvalidInput
        (HttpMethod Method, string Url)[] bodyPaths =
        [
            (HttpMethod.Post, $"/api/orchards/{orchardId}/boundary"),
            (HttpMethod.Post, $"/api/orchards/{orchardId}/zones"),
            (HttpMethod.Put, $"/api/orchards/{orchardId}/zones/{zoneId}")
        ];
        foreach (var path in bodyPaths)
        {
            using var emptyReq = new HttpRequestMessage(path.Method, path.Url)
            {
                Content = new StringContent(string.Empty, Encoding.UTF8, "application/json")
            };
            using var emptyRes = await ownerClient.SendAsync(emptyReq);
            await AssertValidationProblemAsync(emptyRes, string.Empty, "Common.InvalidInput");

            using var nullReq = new HttpRequestMessage(path.Method, path.Url)
            {
                Content = new StringContent("null", Encoding.UTF8, "application/json")
            };
            using var nullRes = await ownerClient.SendAsync(nullReq);
            await AssertValidationProblemAsync(nullRes, string.Empty, "Common.InvalidInput");

            using var textReq = new HttpRequestMessage(path.Method, path.Url)
            {
                Content = new StringContent("plain text", Encoding.UTF8, "text/plain")
            };
            using var textRes = await ownerClient.SendAsync(textReq);
            await AssertProblemDetailsAsync(textRes, HttpStatusCode.UnsupportedMediaType, "Common.UnsupportedMediaType");
        }

        // 4. Empty numeric queries -> Common.InvalidInput
        using var emptyPageNumberRes = await ownerClient.GetAsync($"/api/orchards/{orchardId}/zones?pageNumber=");
        await AssertValidationProblemAsync(emptyPageNumberRes, "pageNumber", "Common.InvalidInput");

        using var emptyPageSizeRes = await ownerClient.GetAsync($"/api/orchards/{orchardId}/zones?pageSize=");
        await AssertValidationProblemAsync(emptyPageSizeRes, "pageSize", "Common.InvalidInput");

        // 5. Malformed JSON & wrong types -> InvalidJsonFormat / InvalidInputType
        using var badJsonContent = new StringContent("{bad", Encoding.UTF8, "application/json");
        using var badJsonRes = await ownerClient.PostAsync($"/api/orchards/{orchardId}/zones", badJsonContent);
        await AssertValidationProblemAsync(badJsonRes, null, "Common.InvalidJsonFormat");

        using var wrongTypeContent = new StringContent(
            """{"zoneName":[],"zonePolygon":{"type":"Polygon","coordinates":[[[105.71,10.01],[105.73,10.01],[105.73,10.03],[105.71,10.03],[105.71,10.01]]]}}""",
            Encoding.UTF8,
            "application/json");
        using var wrongTypeRes = await ownerClient.PostAsync($"/api/orchards/{orchardId}/zones", wrongTypeContent);
        await AssertValidationProblemAsync(wrongTypeRes, "zoneName", "Common.InvalidInputType");

        using var wrongQueryRes = await ownerClient.GetAsync($"/api/orchards/{orchardId}/zones?pageNumber=abc");
        await AssertValidationProblemAsync(wrongQueryRes, "pageNumber", "Common.InvalidInputType");

        // 6. Non-GUID route -> 404 EndpointNotFound
        using var nonGuidRes = await ownerClient.GetAsync("/api/orchards/not-a-guid/zones/all");
        await AssertProblemDetailsAsync(nonGuidRes, HttpStatusCode.NotFound, "Common.EndpointNotFound");
    }

    [Test]
    public async Task IT_OBZ_006_ConfigureBoundary_FirstTimeWithHole_PersistsSrid4326HoleAndAudit()
    {
        var (token, orchardId, ownerId) = await SetupOwnerAndOrchardAsync(withBoundary: false);
        using var ownerClient = CreateAuthorizedClient(token);

        using var getRes = await ownerClient.GetAsync($"/api/orchards/{orchardId}/boundary");
        var initialDto = await getRes.Content.ReadFromJsonAsync<BoundaryResponse>(_jsonOptions);

        var boundaryWithHole = CreateGeoJsonPolygonWithHole(-59.30, 10.00, -59.20, 10.10, -59.28, 10.02, -59.26, 10.04);
        var req = new ConfigureBoundaryRequest(boundaryWithHole, initialDto!.RowVersion);

        using var postRes = await ownerClient.PostAsJsonAsync($"/api/orchards/{orchardId}/boundary", req);
        var updatedDto = await postRes.Content.ReadFromJsonAsync<BoundaryResponse>(_jsonOptions);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var orchardInDb = await db.MemberOrchards.AsNoTracking().FirstAsync(o => o.Id == orchardId);
        var audit = await db.ChangeHistories.AsNoTracking()
            .SingleAsync(h => h.EntityType == "MemberOrchard" && h.EntityId == orchardId && h.Action == "Update");

        var sqlConn = db.Database.GetDbConnection();
        if (sqlConn.State != ConnectionState.Open)
        {
            await sqlConn.OpenAsync();
        }

        await using var cmd = sqlConn.CreateCommand();
        cmd.CommandText = "SELECT [Boundary].STSrid, [Boundary].STNumInteriorRing() FROM [MemberOrchards] WHERE [Id] = @id";
        var idParam = cmd.CreateParameter();
        idParam.ParameterName = "@id";
        idParam.Value = orchardId;
        cmd.Parameters.Add(idParam);
        await using var reader = await cmd.ExecuteReaderAsync();
        Assert.That(await reader.ReadAsync(), Is.True);
        var sqlSrid = reader.GetInt32(0);
        var sqlInteriorRings = reader.GetInt32(1);

        var expectedNewValues = JsonSerializer.Serialize(boundaryWithHole);

        Assert.Multiple(() =>
        {
            Assert.That(postRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(updatedDto, Is.Not.Null);
            Assert.That(updatedDto!.OrchardId, Is.EqualTo(orchardId));
            Assert.That(updatedDto.Boundary, Is.Not.Null);
            Assert.That(updatedDto.Boundary!.Coordinates, Has.Length.EqualTo(2));
            Assert.That(updatedDto.RowVersion, Is.Not.EqualTo(initialDto.RowVersion));
            Assert.That(Convert.FromBase64String(updatedDto.RowVersion), Has.Length.EqualTo(8));
            Assert.That(sqlSrid, Is.EqualTo(4326));
            Assert.That(sqlInteriorRings, Is.EqualTo(1));
            Assert.That(orchardInDb.Boundary!.NumInteriorRings, Is.EqualTo(1));
            Assert.That(audit.ChangedFields, Is.EqualTo("Boundary"));
            Assert.That(audit.OldValues, Is.Null);
            Assert.That(audit.NewValues, Is.EqualTo(expectedNewValues));
            Assert.That(audit.ChangedBy, Is.EqualTo(ownerId));
            Assert.That(audit.Reason, Is.Null);
        });
    }

    [Test]
    public async Task IT_OBZ_007_ConfigureBoundary_CorrectionWithEdgeTouchingZone_UpdatesAndRecordsAudit()
    {
        var (token, orchardId, ownerId) = await SetupOwnerAndOrchardAsync(withBoundary: true, longitudeOffset: -167);
        using var ownerClient = CreateAuthorizedClient(token);

        using (var seedScope = _factory.Services.CreateScope())
        {
            var seedDb = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            seedDb.Zones.Add(Zone.Create(
                orchardId,
                "Edge Touching Zone",
                CreateNtsPolygon(-61.23, 10.00, -61.21, 10.02))).SetLegacyCatalogCode("ZoneCode", "ZN-EDGE");
            await seedDb.SaveChangesAsync();
        }

        using var getRes = await ownerClient.GetAsync($"/api/orchards/{orchardId}/boundary");
        var initialDto = await getRes.Content.ReadFromJsonAsync<BoundaryResponse>(_jsonOptions);

        // Expand west/south/north and move the east boundary onto the zone's east edge.
        var correctedPoly = CreateGeoJsonPolygon(-61.31, 9.99, -61.21, 10.12);
        using var postRes = await ownerClient.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/boundary",
            new ConfigureBoundaryRequest(correctedPoly, initialDto!.RowVersion));
        var updatedDto = await postRes.Content.ReadFromJsonAsync<BoundaryResponse>(_jsonOptions);

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var orchardAfter = await verifyDb.MemberOrchards.AsNoTracking().FirstAsync(o => o.Id == orchardId);
        var audit = await verifyDb.ChangeHistories.AsNoTracking()
            .SingleAsync(h => h.EntityType == "MemberOrchard" && h.EntityId == orchardId && h.Action == "Update");

        var expectedOldJson = JsonSerializer.Serialize(initialDto.Boundary);
        var expectedNewJson = JsonSerializer.Serialize(correctedPoly);

        Assert.Multiple(() =>
        {
            Assert.That(postRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(updatedDto, Is.Not.Null);
            Assert.That(updatedDto!.RowVersion, Is.Not.EqualTo(initialDto.RowVersion));
            Assert.That(orchardAfter.Boundary!.EnvelopeInternal.MinX, Is.EqualTo(-61.31).Within(1e-9));
            Assert.That(orchardAfter.Boundary.EnvelopeInternal.MaxX, Is.EqualTo(-61.21).Within(1e-9));
            Assert.That(audit.ChangedFields, Is.EqualTo("Boundary"));
            Assert.That(audit.OldValues, Is.EqualTo(expectedOldJson));
            Assert.That(audit.NewValues, Is.EqualTo(expectedNewJson));
            Assert.That(audit.ChangedBy, Is.EqualTo(ownerId));
        });
    }

    [Test]
    public async Task IT_OBZ_008_ConfigureBoundary_WhenOrchardInactive_Returns409WithoutDbOrAuditMutation()
    {
        var (token, orchardId, _) = await SetupOwnerAndOrchardAsync(withBoundary: false, active: false);
        using var ownerClient = CreateAuthorizedClient(token);

        using var getRes = await ownerClient.GetAsync($"/api/orchards/{orchardId}/boundary");
        var initialDto = await getRes.Content.ReadFromJsonAsync<BoundaryResponse>(_jsonOptions);

        using var postRes = await ownerClient.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/boundary",
            new ConfigureBoundaryRequest(CreateGeoJsonPolygon(105.70, 10.00, 105.80, 10.10), initialDto!.RowVersion));
        await AssertProblemDetailsAsync(postRes, HttpStatusCode.Conflict, MemberOrchardErrors.BoundaryRequiresActiveOrchard.Code);

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var orchardAfter = await verifyDb.MemberOrchards.AsNoTracking().FirstAsync(o => o.Id == orchardId);
        var audits = await verifyDb.ChangeHistories.AsNoTracking().Where(h => h.EntityId == orchardId).ToListAsync();

        Assert.Multiple(() =>
        {
            Assert.That(orchardAfter.Boundary, Is.Null);
            Assert.That(RowVersionHelper.ToBase64(orchardAfter.RowVersion), Is.EqualTo(initialDto.RowVersion));
            Assert.That(audits, Is.Empty);
        });
    }

    [Test]
    public async Task IT_OBZ_009_ConfigureBoundary_ExclusionAndInvalidGeoJson_Return400WithoutMutation()
    {
        var (token, orchardId, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        using var ownerClient = CreateAuthorizedClient(token);

        using (var seedScope = _factory.Services.CreateScope())
        {
            var seedDb = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            seedDb.Zones.Add(Zone.Create(
                orchardId,
                "Zone Alpha",
                CreateNtsPolygon(105.75, 10.02, 105.79, 10.05))).SetLegacyCatalogCode("ZoneCode", "ZN-ALPHA");
            await seedDb.SaveChangesAsync();
        }

        using var getRes = await ownerClient.GetAsync($"/api/orchards/{orchardId}/boundary");
        var initialDto = await getRes.Content.ReadFromJsonAsync<BoundaryResponse>(_jsonOptions);
        var rv = initialDto!.RowVersion;

        using var excludeRes = await ownerClient.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/boundary",
            new ConfigureBoundaryRequest(CreateGeoJsonPolygon(105.70, 10.00, 105.74, 10.10), rv));
        await AssertProblemDetailsAsync(excludeRes, HttpStatusCode.BadRequest, MemberOrchardErrors.ZonesOutsideCorrectedBoundary.Code);

        using var nullBoundaryRes = await ownerClient.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/boundary",
            new { Boundary = (GeoJsonPolygon?)null, RowVersion = rv });
        await AssertValidationProblemAsync(nullBoundaryRes, "boundary", MemberOrchardValidationCodes.BoundaryRequired);

        GeoJsonPolygon[] invalidPolygons =
        [
            new GeoJsonPolygon("polygon", [[[105.70, 10.00], [105.80, 10.00], [105.80, 10.10], [105.70, 10.10], [105.70, 10.00]]]),
            new GeoJsonPolygon("Polygon", [[[105.70, 10.00], [105.80, 10.00], [105.80, 10.10], [105.70, 10.10]]]),
            new GeoJsonPolygon("Polygon", [[[105.70, 10.00], [105.80, 10.10], [105.80, 10.00], [105.70, 10.10], [105.70, 10.00]]]),
            new GeoJsonPolygon("Polygon", [[[185.00, 10.00], [186.00, 10.00], [186.00, 10.10], [185.00, 10.10], [185.00, 10.00]]])
        ];

        foreach (var invalidPoly in invalidPolygons)
        {
            using var invalidRes = await ownerClient.PostAsJsonAsync(
                $"/api/orchards/{orchardId}/boundary",
                new ConfigureBoundaryRequest(invalidPoly, rv));
            await AssertValidationProblemAsync(invalidRes, "boundary", MemberOrchardValidationCodes.BoundaryInvalidFormat);
        }

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var orchardAfter = await verifyDb.MemberOrchards.AsNoTracking().FirstAsync(o => o.Id == orchardId);
        var audits = await verifyDb.ChangeHistories.AsNoTracking().Where(h => h.EntityId == orchardId).ToListAsync();

        Assert.Multiple(() =>
        {
            Assert.That(RowVersionHelper.ToBase64(orchardAfter.RowVersion), Is.EqualTo(rv));
            Assert.That(audits, Is.Empty);
        });
    }

    [Test]
    public async Task IT_OBZ_010_ConfigureBoundary_StaleAndInvalidRowVersions_Return409And400WithoutMutation()
    {
        var (token, orchardId, _) = await SetupOwnerAndOrchardAsync(withBoundary: true, longitudeOffset: -169);
        using var ownerClient = CreateAuthorizedClient(token);

        using var getRes = await ownerClient.GetAsync($"/api/orchards/{orchardId}/boundary");
        var initialDto = await getRes.Content.ReadFromJsonAsync<BoundaryResponse>(_jsonOptions);
        var staleRv = initialDto!.RowVersion;

        var validPoly = CreateGeoJsonPolygon(-63.31, 9.99, -63.19, 10.11);
        using var rotateRes = await ownerClient.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/boundary",
            new ConfigureBoundaryRequest(validPoly, staleRv));
        Assert.That(rotateRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var currentDto = await rotateRes.Content.ReadFromJsonAsync<BoundaryResponse>(_jsonOptions);

        using var staleRes = await ownerClient.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/boundary",
            new ConfigureBoundaryRequest(CreateGeoJsonPolygon(-63.32, 9.98, -63.18, 10.12), staleRv));
        await AssertProblemDetailsAsync(staleRes, HttpStatusCode.Conflict, CommonErrors.ConcurrencyConflict.Code);

        using var emptyRes = await ownerClient.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/boundary",
            new ConfigureBoundaryRequest(validPoly, string.Empty));
        await AssertValidationProblemAsync(emptyRes, "rowVersion", MemberOrchardValidationCodes.RowVersionRequired);

        using var whitespaceRes = await ownerClient.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/boundary",
            new ConfigureBoundaryRequest(validPoly, "   "));
        await AssertValidationProblemAsync(
            whitespaceRes,
            "rowVersion",
            MemberOrchardValidationCodes.RowVersionRequired,
            MemberOrchardValidationCodes.RowVersionInvalidFormat);

        using var malformedRes = await ownerClient.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/boundary",
            new ConfigureBoundaryRequest(validPoly, "invalid-token"));
        await AssertValidationProblemAsync(malformedRes, "rowVersion", MemberOrchardValidationCodes.RowVersionInvalidFormat);

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var orchardAfter = await verifyDb.MemberOrchards.AsNoTracking().FirstAsync(o => o.Id == orchardId);
        var auditCount = await verifyDb.ChangeHistories.AsNoTracking().CountAsync(h => h.EntityId == orchardId);

        Assert.Multiple(() =>
        {
            Assert.That(RowVersionHelper.ToBase64(orchardAfter.RowVersion), Is.EqualTo(currentDto!.RowVersion));
            Assert.That(auditCount, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task IT_OBZ_011_CreateZone_ValidExplicit_PersistsSrid4326And8ByteRowVersionAndAudit()
    {
        var (token, orchardId, ownerId) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        using var ownerClient = CreateAuthorizedClient(token);

        var zonePoly = CreateGeoJsonPolygon(105.71, 10.01, 105.73, 10.03);
        var req = new CreateZoneRequest("North Mango Zone", zonePoly);

        using var response = await ownerClient.PostAsJsonAsync($"/api/orchards/{orchardId}/zones", req);
        var dto = await response.Content.ReadFromJsonAsync<ZoneResponse>(_jsonOptions);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var saved = await db.Zones.FirstAsync(z => z.Id == dto!.Id);
#if !NAME_KEY_DROP
        var code = await db.Zones.Where(z => z.Id == saved.Id).Select(z => EF.Property<string>(z, "ZoneCode")).SingleAsync();
#endif
        var audit = await db.ChangeHistories.AsNoTracking()
            .SingleAsync(h => h.EntityType == "Zone" && h.EntityId == dto!.Id && h.Action == "Create");

        var sqlConn = db.Database.GetDbConnection();
        if (sqlConn.State != ConnectionState.Open)
        {
            await sqlConn.OpenAsync();
        }

        await using var cmd = sqlConn.CreateCommand();
        cmd.CommandText = "SELECT [ZonePolygon].STSrid FROM [Zones] WHERE [Id] = @id";
        var idParam = cmd.CreateParameter();
        idParam.ParameterName = "@id";
        idParam.Value = dto!.Id;
        cmd.Parameters.Add(idParam);
        var sqlSrid = Convert.ToInt32(await cmd.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
            Assert.That(response.Headers.Location?.ToString(), Is.EqualTo($"/api/orchards/{orchardId}/zones/{dto!.Id}"));
#if NAME_KEY_DROP
            db.Entry(saved).AssertV1NameKey("North Mango Zone");
#else
            Assert.That(code, Does.Match("^ZN-[0-9A-F]{32}$"));
#endif
            Assert.That(dto.ZoneName, Is.EqualTo("North Mango Zone"));
            Assert.That(Convert.FromBase64String(dto.RowVersion), Has.Length.EqualTo(8));
            Assert.That(saved.ZonePolygon.SRID, Is.EqualTo(4326));
            Assert.That(sqlSrid, Is.EqualTo(4326));
            Assert.That(audit.OldValues, Is.Null);
#if NAME_KEY_DROP
            Assert.That(audit.ChangedFields, Is.EqualTo("ZoneName,ZonePolygon"));
            using var snapshot = JsonDocument.Parse(audit.NewValues!);
            Assert.That(snapshot.RootElement.GetProperty("ZoneName").GetString(), Is.EqualTo(saved.ZoneName));
            Assert.That(snapshot.RootElement.TryGetProperty("ZoneCode", out _), Is.False);
#else
            Assert.That(audit.ChangedFields, Is.EqualTo("ZoneCode,ZoneName,ZonePolygon"));
            Assert.That(audit.NewValues, Is.Not.Null.And.Contains(code));
#endif
            Assert.That(audit.ChangedBy, Is.EqualTo(ownerId));
        });
    }

    [Test]
    public async Task IT_OBZ_012_CreateZone_EdgeTouchingAndPaddedMaxLength50And100_TrimsUppercasesAndPersists()
    {
        var (token, orchardId, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        using var ownerClient = CreateAuthorizedClient(token);

        using (var seedScope = _factory.Services.CreateScope())
        {
            var seedDb = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            seedDb.Zones.Add(Zone.Create(orchardId, "Alpha", CreateNtsPolygon(105.71, 10.01, 105.73, 10.03))).SetLegacyCatalogCode("ZoneCode", "ZN-ALPHA");
            await seedDb.SaveChangesAsync();
        }

        var paddedName100 = "   " + new string('Z', 100) + "   ";
        var expectedName100 = new string('Z', 100);

        using var response = await ownerClient.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/zones",
            new CreateZoneRequest(paddedName100, CreateGeoJsonPolygon(105.73, 10.01, 105.75, 10.03)));
        var dto = await response.Content.ReadFromJsonAsync<ZoneResponse>(_jsonOptions);

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
#if NAME_KEY_DROP
        var saved = await verifyDb.Zones.SingleAsync(z => z.Id == dto!.Id);
#else
        var saved = await verifyDb.Zones.AsNoTracking().Where(z => z.Id == dto!.Id)
            .Select(z => new { z.ZoneName, ZoneCode = EF.Property<string>(z, "ZoneCode") }).FirstAsync();
#endif

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
#if NAME_KEY_DROP
            verifyDb.Entry(saved).AssertV1NameKey(expectedName100);
#else
            Assert.That(saved.ZoneCode, Does.Match("^ZN-[0-9A-F]{32}$"));
#endif
            Assert.That(saved.ZoneName, Is.EqualTo(expectedName100));
            Assert.That(saved.ZoneName, Has.Length.EqualTo(100));
        });
    }

    [Test]
    public async Task IT_OBZ_013_CreateZone_OmittedOrNullCode_GeneratesHexCodeCreateAuditAndMatchesOpenApi()
    {
        using var diskDoc = await LoadDiskOpenApiDocumentAsync();
        var diskRoot = diskDoc.RootElement;
        var diskOperationIds = diskRoot.GetProperty("paths").EnumerateObject()
            .SelectMany(static p => p.Value.EnumerateObject())
            .Where(static m => m.Value.TryGetProperty("operationId", out _))
            .Select(static m => m.Value.GetProperty("operationId").GetString()!)
            .ToHashSet(StringComparer.Ordinal);
        var createZoneSchema = diskRoot.GetProperty("components").GetProperty("schemas").GetProperty("CreateZoneRequest");
        var hasCode = createZoneSchema.GetProperty("properties").TryGetProperty("zoneCode", out _);
        var hasRequired = createZoneSchema.TryGetProperty("required", out var reqArr);
        var requiredFields = hasRequired
            ? reqArr.EnumerateArray().Select(static r => r.GetString()!).ToList()
            : [];

        Assert.Multiple(() =>
        {
            foreach (var expectedOp in _expectedOpenApiZoneOps)
            {
                Assert.That(diskOperationIds, Does.Contain(expectedOp));
            }

            Assert.That(hasCode, Is.False);
            Assert.That(requiredFields, Does.Not.Contain("zoneCode"));
        });

        var (token, orchardId, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        using var ownerClient = CreateAuthorizedClient(token);

        using var omittedContent = new StringContent(
            """{"zoneName":"Auto Code Omitted","zonePolygon":{"type":"Polygon","coordinates":[[[105.71,10.01],[105.73,10.01],[105.73,10.03],[105.71,10.03],[105.71,10.01]]]}}""",
            Encoding.UTF8,
            "application/json");
        using var omittedRes = await ownerClient.PostAsync($"/api/orchards/{orchardId}/zones", omittedContent);
        var dto1 = await omittedRes.Content.ReadFromJsonAsync<ZoneResponse>(_jsonOptions);

        using var nullContent = new StringContent(
            """{"zoneCode":null,"zoneName":"Auto Code Null","zonePolygon":{"type":"Polygon","coordinates":[[[105.74,10.01],[105.76,10.01],[105.76,10.03],[105.74,10.03],[105.74,10.01]]]}}""",
            Encoding.UTF8,
            "application/json");
        using var nullRes = await ownerClient.PostAsync($"/api/orchards/{orchardId}/zones", nullContent);
        var dto2 = await nullRes.Content.ReadFromJsonAsync<ZoneResponse>(_jsonOptions);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
#if NAME_KEY_DROP
        var first = await db.Zones.SingleAsync(z => z.Id == dto1!.Id);
        var second = await db.Zones.SingleAsync(z => z.Id == dto2!.Id);
#else
        var code1 = await db.Zones.Where(z => z.Id == dto1!.Id).Select(z => EF.Property<string>(z, "ZoneCode")).SingleAsync();
        var code2 = await db.Zones.Where(z => z.Id == dto2!.Id).Select(z => EF.Property<string>(z, "ZoneCode")).SingleAsync();
#endif
        var audit1 = await db.ChangeHistories.AsNoTracking()
            .SingleAsync(h => h.EntityType == "Zone" && h.EntityId == dto1!.Id);
        var audit2 = await db.ChangeHistories.AsNoTracking()
            .SingleAsync(h => h.EntityType == "Zone" && h.EntityId == dto2!.Id);

        Assert.Multiple(() =>
        {
            Assert.That(omittedRes.StatusCode, Is.EqualTo(HttpStatusCode.Created));
            Assert.That(nullRes.StatusCode, Is.EqualTo(HttpStatusCode.Created));
            Assert.That(audit1.Action, Is.EqualTo("Create"));
            Assert.That(audit2.Action, Is.EqualTo("Create"));
#if NAME_KEY_DROP
            Assert.That(first.Id, Is.Not.EqualTo(second.Id));
            db.Entry(first).AssertV1NameKey(dto1!.ZoneName);
            db.Entry(second).AssertV1NameKey(dto2!.ZoneName);
            using var firstSnapshot = JsonDocument.Parse(audit1.NewValues!);
            using var secondSnapshot = JsonDocument.Parse(audit2.NewValues!);
            Assert.That(firstSnapshot.RootElement.TryGetProperty("ZoneCode", out _), Is.False);
            Assert.That(secondSnapshot.RootElement.TryGetProperty("ZoneCode", out _), Is.False);
#else
            Assert.That(_autoZoneCodeRegex.IsMatch(code1), Is.True);
            Assert.That(_autoZoneCodeRegex.IsMatch(code2), Is.True);
            Assert.That(code1, Is.Not.EqualTo(code2));
            Assert.That(audit1.NewValues, Does.Contain(code1));
            Assert.That(audit2.NewValues, Does.Contain(code2));
#endif
        });
    }

    [Test]
    public async Task IT_OBZ_015_CreateZone_ValidationMatrix_Returns400AndPersistsZeroZones()
    {
        var (token, orchardId, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        using var ownerClient = CreateAuthorizedClient(token);
        var validPoly = CreateGeoJsonPolygon(105.71, 10.01, 105.73, 10.03);

        using var emptyNameRes = await ownerClient.PostAsJsonAsync($"/api/orchards/{orchardId}/zones", new CreateZoneRequest(string.Empty, validPoly));
        await AssertValidationProblemAsync(emptyNameRes, "zoneName", ZoneValidationCodes.ZoneNameRequired);

        using var wsNameRes = await ownerClient.PostAsJsonAsync($"/api/orchards/{orchardId}/zones", new CreateZoneRequest("   ", validPoly));
        await AssertValidationProblemAsync(wsNameRes, "zoneName", ZoneValidationCodes.ZoneNameRequired);

        using var longNameRes = await ownerClient.PostAsJsonAsync($"/api/orchards/{orchardId}/zones", new CreateZoneRequest(new string('N', 101), validPoly));
        await AssertValidationProblemAsync(longNameRes, "zoneName", ZoneValidationCodes.ZoneNameTooLong);

        using var nullPolyRes = await ownerClient.PostAsJsonAsync($"/api/orchards/{orchardId}/zones", new { ZoneCode = "ZN-01", ZoneName = "Valid", ZonePolygon = (GeoJsonPolygon?)null });
        await AssertValidationProblemAsync(nullPolyRes, "zonePolygon", ZoneValidationCodes.ZonePolygonRequired);

        var bowtiePoly = new GeoJsonPolygon("Polygon", [[[105.71, 10.01], [105.73, 10.03], [105.73, 10.01], [105.71, 10.03], [105.71, 10.01]]]);
        using var bowtieRes = await ownerClient.PostAsJsonAsync($"/api/orchards/{orchardId}/zones", new CreateZoneRequest("Bowtie", bowtiePoly));
        await AssertValidationProblemAsync(bowtieRes, "zonePolygon", ZoneValidationCodes.ZonePolygonInvalidFormat);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var zoneCount = await db.Zones.AsNoTracking().CountAsync(z => z.MemberOrchardId == orchardId);
        var auditCount = await db.ChangeHistories.AsNoTracking().CountAsync(h => h.EntityType == "Zone" && h.Action == "Create" && h.NewValues != null && h.NewValues.Contains("Bowtie"));

        Assert.Multiple(() =>
        {
            Assert.That(zoneCount, Is.EqualTo(0));
            Assert.That(auditCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task IT_OBZ_016_CreateZone_MissingBoundaryOutsideAndOverlap_Return409Or400WithoutPersistence()
    {
        var (tokenUnconf, unconfOrchardId, _) = await SetupOwnerAndOrchardAsync(withBoundary: false);
        using var unconfClient = CreateAuthorizedClient(tokenUnconf);

        using var noBoundaryRes = await unconfClient.PostAsJsonAsync(
            $"/api/orchards/{unconfOrchardId}/zones",
            new CreateZoneRequest("No Boundary", CreateGeoJsonPolygon(105.71, 10.01, 105.73, 10.03)));
        await AssertProblemDetailsAsync(noBoundaryRes, HttpStatusCode.Conflict, ZoneErrors.OrchardBoundaryRequired.Code);

        var (token, orchardId, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        using var ownerClient = CreateAuthorizedClient(token);

        using (var seedScope = _factory.Services.CreateScope())
        {
            var seedDb = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            seedDb.Zones.Add(Zone.Create(orchardId, "Alpha", CreateNtsPolygon(105.71, 10.01, 105.74, 10.04))).SetLegacyCatalogCode("ZoneCode", "ZN-ALPHA");
            await seedDb.SaveChangesAsync();
        }

        using var outsideRes = await ownerClient.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/zones",
            new CreateZoneRequest("Outside", CreateGeoJsonPolygon(105.81, 10.01, 105.84, 10.04)));
        await AssertProblemDetailsAsync(outsideRes, HttpStatusCode.BadRequest, ZoneErrors.NotWithinOrchardBoundary.Code);

        using var overlapRes = await ownerClient.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/zones",
            new CreateZoneRequest("Overlap", CreateGeoJsonPolygon(105.73, 10.03, 105.76, 10.06)));
        await AssertProblemDetailsAsync(overlapRes, HttpStatusCode.Conflict, ZoneErrors.OverlapsWithExistingZone.Code);

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var unconfZones = await verifyDb.Zones.AsNoTracking().CountAsync(z => z.MemberOrchardId == unconfOrchardId);
        var orchardZones = await verifyDb.Zones.AsNoTracking().CountAsync(z => z.MemberOrchardId == orchardId);
        var leakedAudits = await verifyDb.ChangeHistories.AsNoTracking()
            .CountAsync(h => h.EntityType == "Zone" && h.NewValues != null &&
                (h.NewValues.Contains("ZN-NOBND") || h.NewValues.Contains("ZN-OUT") || h.NewValues.Contains("ZN-OVL")));

        Assert.Multiple(() =>
        {
            Assert.That(unconfZones, Is.EqualTo(0));
            Assert.That(orchardZones, Is.EqualTo(1));
            Assert.That(leakedAudits, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task IT_OBZ_017_CreateZone_ObsoleteCodeDoesNotControlAllocationInEitherOrchard()
    {
        var (tokenA, orchardAId, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        var (tokenC, orchardCId, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);

        using (var seedScope = _factory.Services.CreateScope())
        {
            var seedDb = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            seedDb.Zones.Add(Zone.Create(orchardAId, "Existing", CreateNtsPolygon(105.71, 10.01, 105.73, 10.03))).SetLegacyCatalogCode("ZoneCode", "ZN-DUP-01");
            await seedDb.SaveChangesAsync();
        }

        using var clientA = CreateAuthorizedClient(tokenA);
        using var clientC = CreateAuthorizedClient(tokenC);
        const string obsoleteCode = "  zn-dup-01  ";
        using var first = await clientA.PostAsJsonAsync($"/api/orchards/{orchardAId}/zones",
            new { ZoneCode = obsoleteCode, ZoneName = "Zone In Orchard A", ZonePolygon = CreateGeoJsonPolygon(105.74, 10.01, 105.76, 10.03) });
        using var second = await clientC.PostAsJsonAsync($"/api/orchards/{orchardCId}/zones",
            new { ZoneCode = obsoleteCode, ZoneName = "Zone In Orchard C", ZonePolygon = CreateGeoJsonPolygon(105.71, 10.01, 105.73, 10.03) });

        using var verifyScope = _factory.Services.CreateScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        foreach (var (response, orchardId) in new[] { (first, orchardAId), (second, orchardCId) })
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var id = json.RootElement.GetProperty("id").GetGuid();
            Assert.That(json.RootElement.TryGetProperty("zoneCode", out _), Is.False);
#if NAME_KEY_DROP
            var saved = await db.Zones.SingleAsync(zone => zone.Id == id && zone.MemberOrchardId == orchardId);
            db.Entry(saved).AssertV1NameKey(json.RootElement.GetProperty("zoneName").GetString()!);
#else
            var code = await db.Zones.Where(zone => zone.Id == id && zone.MemberOrchardId == orchardId)
                .Select(zone => EF.Property<string>(zone, "ZoneCode")).SingleAsync();
            Assert.That(code, Does.Match(_autoZoneCodeRegex).And.Not.EqualTo("ZN-DUP-01"));
#endif
        }
    }

    [Test]
#if NAME_KEY_DROP
    public async Task IT_OBZ_018_CreateZone_NameIndexRaceAndObsoleteCode_ReturnNameConflictAndRetainOnlyWinner()
    {
        const string name = "Competing Race Attempt";
        const string equivalentName = "COMPETING  RACE ATTEMPT";
        var (token, orchardId, ownerId) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        var interceptor = new CompetingZoneInsertBeforeSaveInterceptor(
            _factory.Services, orchardId, equivalentName, CreateNtsPolygon(105.76, 10.06, 105.78, 10.08));
        await using var factory = CreateFactoryWithInterceptor(interceptor, removeRetentionWorker: false);
        using var client = CreateAuthorizedClient(factory, token);
        using var conflict = await client.PostAsJsonAsync($"/api/orchards/{orchardId}/zones", new
        {
            ZoneName = name,
            ZoneCode = "OBSOLETE-CODE",
            ZonePolygon = CreateGeoJsonPolygon(105.71, 10.01, 105.73, 10.03),
        });
        await AssertProblemDetailsAsync(conflict, HttpStatusCode.Conflict, ZoneErrors.NameAlreadyExists.Code);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var winner = await db.Zones.SingleAsync(zone => zone.MemberOrchardId == orchardId);
        Assert.That(interceptor.Triggered, Is.True);
        Assert.That(winner.ZoneName, Is.EqualTo(equivalentName));
        db.Entry(winner).AssertV1NameKey(name);
        Assert.That(await db.ChangeHistories.AnyAsync(history =>
            history.EntityType == nameof(Zone) && history.ChangedBy == ownerId && history.Action == "Create"), Is.False);

        using var created = await client.PostAsJsonAsync($"/api/orchards/{orchardId}/zones", new
        {
            ZoneName = "Distinct created zone",
            ZoneCode = "OBSOLETE-CODE",
            ZonePolygon = CreateGeoJsonPolygon(105.71, 10.01, 105.73, 10.03),
        });
        Assert.That(created.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var body = await created.Content.ReadFromJsonAsync<ZoneResponse>(_jsonOptions);
        var distinct = await db.Zones.SingleAsync(zone => zone.Id == body!.Id);
        var audit = await db.ChangeHistories.SingleAsync(history =>
            history.EntityType == nameof(Zone) && history.ChangedBy == ownerId && history.Action == "Create");
        using var snapshot = JsonDocument.Parse(audit.NewValues!);
        Assert.Multiple(() =>
        {
            Assert.That(distinct.MemberOrchardId, Is.EqualTo(orchardId));
            db.Entry(distinct).AssertV1NameKey("Distinct created zone");
            Assert.That(audit.EntityId, Is.EqualTo(distinct.Id));
            Assert.That(snapshot.RootElement.TryGetProperty("ZoneCode", out _), Is.False);
        });
    }
#else
    public async Task IT_OBZ_018_CreateZone_UniqueIndexRaceAnd5AutoCodeCollisions_Return409WithoutLeaks()
    {
        // Part A: SQL unique index race via interceptor
        var (tokenRace, raceOrchardId, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        var candidate = Guid.NewGuid();
        var competingCode = $"ZN-{candidate:N}".ToUpperInvariant();

        var raceInterceptor = new CompetingZoneInsertBeforeSaveInterceptor(
            _factory.Services,
            raceOrchardId,
            competingCode,
            CreateNtsPolygon(105.76, 10.06, 105.78, 10.08));

        await using var intercepted = CreateFactoryWithInterceptor(raceInterceptor, removeRetentionWorker: false);
        await using (var raceFactory = intercepted.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.AddSingleton<Func<Guid>>(() => candidate))))
        using (var raceClient = CreateAuthorizedClient(raceFactory, tokenRace))
        {
            using var raceRes = await raceClient.PostAsJsonAsync(
                $"/api/orchards/{raceOrchardId}/zones",
                new CreateZoneRequest("Competing Race Attempt", CreateGeoJsonPolygon(105.71, 10.01, 105.73, 10.03)));
            await AssertProblemDetailsAsync(raceRes, HttpStatusCode.Conflict, ZoneErrors.ZoneCodeAlreadyExists.Code);
        }

        // Part B: 5 consecutive auto-code collisions at SQL/DI layer
        var (tokenAlloc, allocOrchardId, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        var collidingGuids = Enumerable.Range(0, 5).Select(static _ => Guid.NewGuid()).ToArray();
        var collidingQueue = new ConcurrentQueue<Guid>(collidingGuids);

        using (var seedScope = _factory.Services.CreateScope())
        {
            var seedDb = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            for (var i = 0; i < collidingGuids.Length; i++)
            {
                var code = $"ZN-{collidingGuids[i]:N}".ToUpperInvariant();
                var x1 = 105.71 + (i * 0.015);
                seedDb.Zones.Add(Zone.Create(allocOrchardId, $"Colliding {i + 1}", CreateNtsPolygon(x1, 10.01, x1 + 0.01, 10.02))).SetLegacyCatalogCode("ZoneCode", (code).Trim().ToUpperInvariant());
            }

            await seedDb.SaveChangesAsync();
        }

        await using var allocFactory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<Func<Guid>>();
                services.AddSingleton<Func<Guid>>(() => collidingQueue.TryDequeue(out var next) ? next : Guid.NewGuid());
            }));
        using var allocClient = CreateAuthorizedClient(allocFactory, tokenAlloc);

        using var nullCodeContent = new StringContent(
            """{"zoneCode":null,"zoneName":"5 Collisions Allocation","zonePolygon":{"type":"Polygon","coordinates":[[[105.71,10.04],[105.73,10.04],[105.73,10.06],[105.71,10.06],[105.71,10.04]]]}}""",
            Encoding.UTF8,
            "application/json");
        using var allocRes = await allocClient.PostAsync($"/api/orchards/{allocOrchardId}/zones", nullCodeContent);
        await AssertProblemDetailsAsync(allocRes, HttpStatusCode.Conflict, ZoneErrors.ZoneCodeAllocationFailed.Code);

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var raceZones = await verifyDb.Zones.AsNoTracking().CountAsync(z => z.MemberOrchardId == raceOrchardId && EF.Property<string>(z, "ZoneCode") == competingCode);
        var allocZones = await verifyDb.Zones.AsNoTracking().CountAsync(z => z.MemberOrchardId == allocOrchardId);
        var leakedAudits = await verifyDb.ChangeHistories.AsNoTracking()
            .CountAsync(h => h.EntityType == "Zone" && h.NewValues != null &&
                (h.NewValues.Contains("Competing Race Attempt") || h.NewValues.Contains("5 Collisions Allocation")));

        Assert.Multiple(() =>
        {
            Assert.That(raceInterceptor.Triggered, Is.True);
            Assert.That(raceZones, Is.EqualTo(1));
            Assert.That(collidingQueue, Is.Empty);
            Assert.That(allocZones, Is.EqualTo(5));
            Assert.That(leakedAudits, Is.EqualTo(0));
        });
    }
#endif

    [Test]
    public async Task IT_OBZ_020_GetZones_PagedOrderingBeyondLastPageAndReadOnlyZeroWrites()
    {
        var (token, orchardId, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);

        using (var seedScope = _factory.Services.CreateScope())
        {
            var seedDb = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            seedDb.Zones.Add(Zone.Create(orchardId, "Zone 3", CreateNtsPolygon(105.75, 10.01, 105.76, 10.02)))
                .SetLegacyCatalogCode("ZoneCode", "ZN-03");
            seedDb.Zones.Add(Zone.Create(orchardId, "Zone 1", CreateNtsPolygon(105.71, 10.01, 105.72, 10.02)))
                .SetLegacyCatalogCode("ZoneCode", "ZN-01");
            seedDb.Zones.Add(Zone.Create(orchardId, "Zone 2", CreateNtsPolygon(105.73, 10.01, 105.74, 10.02)))
                .SetLegacyCatalogCode("ZoneCode", "ZN-02");
            await seedDb.SaveChangesAsync();
        }

        var observer = new ReadOnlySqlWriteObserver();
        await using var observedFactory = CreateFactoryWithInterceptor(observer);
        using var observedClient = CreateAuthorizedClient(observedFactory, token);
        observer.Reset();

        using var p1Res = await observedClient.GetAsync($"/api/orchards/{orchardId}/zones?pageNumber=1&pageSize=2");
        using var p2Res = await observedClient.GetAsync($"/api/orchards/{orchardId}/zones?pageNumber=2&pageSize=2");
        using var p99Res = await observedClient.GetAsync($"/api/orchards/{orchardId}/zones?pageNumber=99&pageSize=10");

        var p1 = await p1Res.Content.ReadFromJsonAsync<PaginatedList<ZoneResponse>>(_jsonOptions);
        var p2 = await p2Res.Content.ReadFromJsonAsync<PaginatedList<ZoneResponse>>(_jsonOptions);
        var p99 = await p99Res.Content.ReadFromJsonAsync<PaginatedList<ZoneResponse>>(_jsonOptions);

        using var afterScope = _factory.Services.CreateScope();
        var afterDb = afterScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var zoneCountAfter = await afterDb.Zones.AsNoTracking().CountAsync(z => z.MemberOrchardId == orchardId);
        var auditCountAfter = await afterDb.ChangeHistories.AsNoTracking().CountAsync(h => h.EntityId == orchardId);

        Assert.Multiple(() =>
        {
            Assert.That(p1Res.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(p2Res.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(p99Res.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(p1!.Items.Select(static z => z.ZoneName), Is.EqualTo(_expectedPagedZoneOrder2));
            Assert.That(p2!.Items.Select(static z => z.ZoneName), Is.EqualTo(_expectedPagedZoneOrderPage2));
            Assert.That(p99!.Items, Is.Empty);
            Assert.That(p99.Metadata.PageNumber, Is.EqualTo(99));
            Assert.That(p99.Metadata.TotalCount, Is.EqualTo(3));
            Assert.That(p99.Metadata.TotalPages, Is.EqualTo(1));
            Assert.That(p99.Metadata.HasPreviousPage, Is.True);
            Assert.That(p99.Metadata.HasNextPage, Is.False);
            Assert.That(observer.SqlOrderByClauses.Any(static c => c.Contains("ZoneName", StringComparison.Ordinal) && c.Contains("Id", StringComparison.Ordinal)), Is.True);
            Assert.That(observer.WriteCommands, Is.Empty);
            Assert.That(zoneCountAfter, Is.EqualTo(3));
            Assert.That(auditCountAfter, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task IT_OBZ_021_GetZones_PagingBoundsAndOverflowValidation_AndReadOnlyZeroWrites()
    {
        var (token, orchardId, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        var observer = new ReadOnlySqlWriteObserver();
        await using var observedFactory = CreateFactoryWithInterceptor(observer);
        using var observedClient = CreateAuthorizedClient(observedFactory, token);
        observer.Reset();

        using var minValidRes = await observedClient.GetAsync($"/api/orchards/{orchardId}/zones?pageNumber=1&pageSize=1");
        using var maxValidRes = await observedClient.GetAsync($"/api/orchards/{orchardId}/zones?pageNumber=1&pageSize=100");
        Assert.That(minValidRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(maxValidRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var zeroPageRes = await observedClient.GetAsync($"/api/orchards/{orchardId}/zones?pageNumber=0&pageSize=10");
        await AssertValidationProblemAsync(zeroPageRes, "pageNumber", CommonValidationCodes.PageNumberOutOfRange);

        using var overflowRes = await observedClient.GetAsync($"/api/orchards/{orchardId}/zones?pageNumber=2147483647&pageSize=2");
        await AssertValidationProblemAsync(overflowRes, "pageNumber", CommonValidationCodes.PageNumberOutOfRange);

        using var zeroSizeRes = await observedClient.GetAsync($"/api/orchards/{orchardId}/zones?pageNumber=1&pageSize=0");
        await AssertValidationProblemAsync(zeroSizeRes, "pageSize", CommonValidationCodes.PageSizeOutOfRange);

        using var tooLargeSizeRes = await observedClient.GetAsync($"/api/orchards/{orchardId}/zones?pageNumber=1&pageSize=101");
        await AssertValidationProblemAsync(tooLargeSizeRes, "pageSize", CommonValidationCodes.PageSizeOutOfRange);

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var audits = await verifyDb.ChangeHistories.AsNoTracking().Where(h => h.EntityId == orchardId).ToListAsync();

        Assert.Multiple(() =>
        {
            Assert.That(observer.WriteCommands, Is.Empty);
            Assert.That(audits, Is.Empty);
        });
    }

    [Test]
    public async Task IT_OBZ_022_GetZoneById_ReturnsExactDtoAndRowVersion_404WhenMissing_AndZeroWrites()
    {
        var (token, orchardId, zoneId, _) = await SetupOwnerOrchardAndZoneAsync();
        string persistedRv;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var z = await db.Zones.AsNoTracking().FirstAsync(x => x.Id == zoneId);
            persistedRv = RowVersionHelper.ToBase64(z.RowVersion);
        }

        var observer = new ReadOnlySqlWriteObserver();
        await using var observedFactory = CreateFactoryWithInterceptor(observer);
        using var observedClient = CreateAuthorizedClient(observedFactory, token);
        observer.Reset();

        using var foundRes = await observedClient.GetAsync($"/api/orchards/{orchardId}/zones/{zoneId}");
        var dto = await foundRes.Content.ReadFromJsonAsync<ZoneResponse>(_jsonOptions);

        using var missingRes = await observedClient.GetAsync($"/api/orchards/{orchardId}/zones/{Guid.NewGuid()}");
        await AssertProblemDetailsAsync(missingRes, HttpStatusCode.NotFound, ZoneErrors.NotFoundCode);

        using var afterScope = _factory.Services.CreateScope();
        var afterDb = afterScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var audits = await afterDb.ChangeHistories.AsNoTracking().Where(h => h.EntityId == zoneId || h.EntityId == orchardId).ToListAsync();

        Assert.Multiple(() =>
        {
            Assert.That(foundRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(dto, Is.Not.Null);
            Assert.That(dto!.Id, Is.EqualTo(zoneId));
            Assert.That(dto.OrchardId, Is.EqualTo(orchardId));
            Assert.That(dto.ZonePolygon.Type, Is.EqualTo("Polygon"));
            Assert.That(dto.RowVersion, Is.EqualTo(persistedRv));
            Assert.That(Convert.FromBase64String(dto.RowVersion), Has.Length.EqualTo(8));
            Assert.That(observer.WriteCommands, Is.Empty);
            Assert.That(audits, Is.Empty);
        });
    }

    [Test]
    public async Task IT_OBZ_023_GetAllZones_EmptyAndSorted12Zones_PerformZeroDbWrites()
    {
        var (tokenNoBnd, noBndOrchardId, _) = await SetupOwnerAndOrchardAsync(withBoundary: false);
        var (token12, orchard12Id, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);

        var observer = new ReadOnlySqlWriteObserver();
        await using var observedFactory = CreateFactoryWithInterceptor(observer);
        using var noBndClient = CreateAuthorizedClient(observedFactory, tokenNoBnd);
        using var client12 = CreateAuthorizedClient(observedFactory, token12);

        using var emptyNoBndRes = await noBndClient.GetAsync($"/api/orchards/{noBndOrchardId}/zones/all");
        var emptyNoBnd = await emptyNoBndRes.Content.ReadFromJsonAsync<ZoneMapListResponse>(_jsonOptions);

        using var emptyWithBndRes = await client12.GetAsync($"/api/orchards/{orchard12Id}/zones/all");
        var emptyWithBnd = await emptyWithBndRes.Content.ReadFromJsonAsync<ZoneMapListResponse>(_jsonOptions);

        using (var seedScope = _factory.Services.CreateScope())
        {
            var seedDb = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            for (var i = 12; i >= 1; i--)
            {
                var x1 = 105.702 + ((i - 1) * 0.007);
                seedDb.Zones.Add(Zone.Create(orchard12Id, $"Zone {i:D2}", CreateNtsPolygon(x1, 10.01, x1 + 0.005, 10.03))).SetLegacyCatalogCode("ZoneCode", ($"ZN-{i:D2}").Trim().ToUpperInvariant());
            }

            await seedDb.SaveChangesAsync();
        }

        observer.Reset();
        using var all12Res = await client12.GetAsync($"/api/orchards/{orchard12Id}/zones/all");
        var all12Dto = await all12Res.Content.ReadFromJsonAsync<ZoneMapListResponse>(_jsonOptions);

        using var afterScope = _factory.Services.CreateScope();
        var afterDb = afterScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var audits = await afterDb.ChangeHistories.AsNoTracking().Where(h => h.EntityId == orchard12Id || h.EntityId == noBndOrchardId).ToListAsync();

        Assert.Multiple(() =>
        {
            Assert.That(emptyNoBndRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(emptyNoBnd!.Items, Is.Empty);
            Assert.That(emptyWithBndRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(emptyWithBnd!.Items, Is.Empty);
            Assert.That(all12Res.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(all12Dto!.Items, Has.Count.EqualTo(12));
            Assert.That(all12Dto.Items.Select(static z => z.ZoneName), Is.EqualTo(_expectedZoneOrder12));
            Assert.That(observer.WriteCommands, Is.Empty);
            Assert.That(audits, Is.Empty);
        });
    }

    [Test]
    public async Task IT_OBZ_024_GetAllZones_InteriorHolePrecisionAndRowVersion_PerformZeroDbWrites()
    {
        var (token, orchardId, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        string persistedRv;

        using (var seedScope = _factory.Services.CreateScope())
        {
            var seedDb = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var holePoly = CreateNtsPolygonWithHole(
                105.71000001, 10.01000001, 105.75000001, 10.05000001,
                105.72000002, 10.02000002, 105.73000003, 10.03000003);
            var zoneLegacyCode = "ZN-HOLE";
            var zone = Zone.Create(orchardId, "Zone With Hole", holePoly);
            seedDb.Zones.Add(zone);
            seedDb.Entry(zone).SetLegacyCatalogCode("ZoneCode", zoneLegacyCode);
            await seedDb.SaveChangesAsync();
            persistedRv = RowVersionHelper.ToBase64(zone.RowVersion);
        }

        var observer = new ReadOnlySqlWriteObserver();
        await using var observedFactory = CreateFactoryWithInterceptor(observer);
        using var observedClient = CreateAuthorizedClient(observedFactory, token);
        observer.Reset();

        using var response = await observedClient.GetAsync($"/api/orchards/{orchardId}/zones/all");
        var dto = await response.Content.ReadFromJsonAsync<ZoneMapListResponse>(_jsonOptions);

        using var afterScope = _factory.Services.CreateScope();
        var afterDb = afterScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var audits = await afterDb.ChangeHistories.AsNoTracking().Where(h => h.EntityId == orchardId).ToListAsync();

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(dto!.Items, Has.Count.EqualTo(1));
            var item = dto.Items[0];
            Assert.That(item.ZonePolygon.Type, Is.EqualTo("Polygon"));
            Assert.That(item.ZonePolygon.Coordinates, Has.Length.EqualTo(2));
            Assert.That(item.ZonePolygon.Coordinates[0][^1][0], Is.EqualTo(item.ZonePolygon.Coordinates[0][0][0]).Within(1e-9));
            Assert.That(item.ZonePolygon.Coordinates[0][^1][1], Is.EqualTo(item.ZonePolygon.Coordinates[0][0][1]).Within(1e-9));
            Assert.That(item.ZonePolygon.Coordinates[1][^1][0], Is.EqualTo(item.ZonePolygon.Coordinates[1][0][0]).Within(1e-9));
            Assert.That(item.ZonePolygon.Coordinates[1][^1][1], Is.EqualTo(item.ZonePolygon.Coordinates[1][0][1]).Within(1e-9));
            Assert.That(item.ZonePolygon.Coordinates[0][0][0], Is.EqualTo(105.71000001).Within(1e-9));
            Assert.That(item.RowVersion, Is.EqualTo(persistedRv));
            Assert.That(observer.WriteCommands, Is.Empty);
            Assert.That(audits, Is.Empty);
        });
    }

    [Test]
    public async Task IT_OBZ_025_GetAllZones_At250Zones20000PointsWithChunkedSeeding_Returns200Ok()
    {
        var (token, orchardId, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.Database.SetCommandTimeout(180);
            for (var i = 0; i < ZoneMapReadPolicy.MaxZonesPerOrchardMapRead; i++)
            {
                var col = i % 25;
                var row = i / 25;
                var centerLon = 105.705 + (col * 0.0035);
                var centerLat = 10.005 + (row * 0.0085);
                var polygon = CreateValidCirclePolygon(centerLon, centerLat, radius: 0.001, totalSqlPoints: 80);
                db.Zones.Add(Zone.Create(orchardId, $"Khu {i + 1:D3}", polygon)).SetLegacyCatalogCode("ZoneCode", ($"ZN-{i + 1:D3}").Trim().ToUpperInvariant());
                if ((i + 1) % 50 == 0 || i == ZoneMapReadPolicy.MaxZonesPerOrchardMapRead - 1)
                {
                    await db.SaveChangesAsync();
                    db.ChangeTracker.Clear();
                }
            }
        }

        using var ownerClient = CreateAuthorizedClient(token);
        using var response = await ownerClient.GetAsync($"/api/orchards/{orchardId}/zones/all");
        var dto = await response.Content.ReadFromJsonAsync<ZoneMapListResponse>(_jsonOptions);

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(dto, Is.Not.Null);
            Assert.That(dto!.Items, Has.Count.EqualTo(ZoneMapReadPolicy.MaxZonesPerOrchardMapRead));
            Assert.That(
                dto.Items.Sum(static z => z.ZonePolygon.Coordinates[0].Length),
                Is.EqualTo(ZoneMapReadPolicy.MaxTotalPolygonPointsPerOrchardMapRead));
        });
    }

    [Test]
    public async Task IT_OBZ_026_GetAllZones_At251ZonesAnd20001Points_Returns409WithoutRawProjection()
    {
        // Dataset A: 251 zones
        var (token251, orchard251Id, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.Database.SetCommandTimeout(180);
            const int total251 = ZoneMapReadPolicy.MaxZonesPerOrchardMapRead + 1;
            for (var i = 0; i < total251; i++)
            {
                var col = i % 26;
                var row = i / 26;
                var minLon = 105.702 + (col * 0.0035);
                var minLat = 10.002 + (row * 0.0085);
                var polygon = CreateNtsPolygon(minLon, minLat, minLon + 0.002, minLat + 0.002);
                db.Zones.Add(Zone.Create(orchard251Id, $"Khu {i + 1:D3}", polygon)).SetLegacyCatalogCode("ZoneCode", ($"ZN-{i + 1:D3}").Trim().ToUpperInvariant());
                if ((i + 1) % 50 == 0 || i == total251 - 1)
                {
                    await db.SaveChangesAsync();
                    db.ChangeTracker.Clear();
                }
            }
        }

        var interceptor251 = new RawPolygonProjectionMonitoringInterceptor();
        await using (var monitoredFactory251 = CreateFactoryWithInterceptor(interceptor251, removeRetentionWorker: false))
        using (var client251 = CreateAuthorizedClient(monitoredFactory251, token251))
        {
            using var res251 = await client251.GetAsync($"/api/orchards/{orchard251Id}/zones/all");
            await AssertProblemDetailsAsync(res251, HttpStatusCode.Conflict, ZoneErrors.MapReadLimitExceeded.Code);
        }

        // Dataset B: 20 zones = 20,001 points (19 x 1,000 + 1 x 1,001)
        var (token20k, orchard20kId, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.Database.SetCommandTimeout(180);
            for (var i = 0; i < 20; i++)
            {
                var col = i % 5;
                var row = i / 5;
                var centerLon = 105.71 + (col * 0.018);
                var centerLat = 10.01 + (row * 0.02);
                var pointCount = i == 19 ? 1001 : 1000;
                var polygon = CreateValidCirclePolygon(centerLon, centerLat, radius: 0.004, totalSqlPoints: pointCount);
                db.Zones.Add(Zone.Create(orchard20kId, $"Khu Pt {i + 1:D2}", polygon)).SetLegacyCatalogCode("ZoneCode", ($"ZN-PT-{i + 1:D2}").Trim().ToUpperInvariant());
            }

            await db.SaveChangesAsync();
        }

        var interceptor20k = new RawPolygonProjectionMonitoringInterceptor();
        await using (var monitoredFactory20k = CreateFactoryWithInterceptor(interceptor20k, removeRetentionWorker: false))
        using (var client20k = CreateAuthorizedClient(monitoredFactory20k, token20k))
        {
            using var res20k = await client20k.GetAsync($"/api/orchards/{orchard20kId}/zones/all");
            await AssertProblemDetailsAsync(res20k, HttpStatusCode.Conflict, ZoneErrors.MapReadLimitExceeded.Code);
        }

        Assert.Multiple(() =>
        {
            Assert.That(interceptor251.ScalarCheckExecuted, Is.True);
            Assert.That(interceptor251.RawPolygonProjectionExecuted, Is.False);
            Assert.That(interceptor20k.ScalarCheckExecuted, Is.True);
            Assert.That(interceptor20k.RawPolygonProjectionExecuted, Is.False);
        });
    }

    [Test]
    public async Task IT_OBZ_029_UpdateZone_SelfOverlapKeepingRow_PreservesZoneCodeAndRecordsAudit()
    {
        var (token, orchardId, ownerId) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        Guid zoneId;
        string initialRv;
        GeoJsonPolygon oldPolyDto;

        using (var seedScope = _factory.Services.CreateScope())
        {
            var seedDb = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zoneLegacyCode = "ZN-SELF";
            var zone = Zone.Create(orchardId, "Initial Name", CreateNtsPolygon(105.71, 10.01, 105.75, 10.05));
            var rowLegacyCode = "ROW-KEPT";
            var row = PlantingRow.Create(zone.Id, "Kept Row", CreateNtsLineString(105.72, 10.02, 105.74, 10.04));
            seedDb.Zones.Add(zone);
            seedDb.Entry(zone).SetLegacyCatalogCode("ZoneCode", zoneLegacyCode);
            seedDb.PlantingRows.Add(row);
            seedDb.Entry(row).SetLegacyCatalogCode("RowCode", rowLegacyCode);
            await seedDb.SaveChangesAsync();
            zoneId = zone.Id;
            initialRv = RowVersionHelper.ToBase64(zone.RowVersion);
            oldPolyDto = GeoJsonPolygonParser.FromPolygon(zone.ZonePolygon)!;
        }

        using var ownerClient = CreateAuthorizedClient(token);
        var shiftedPoly = CreateGeoJsonPolygon(105.715, 10.015, 105.76, 10.06);
        using var putRes = await ownerClient.PutAsJsonAsync(
            $"/api/orchards/{orchardId}/zones/{zoneId}",
            new UpdateZoneRequest("Shifted Self Overlap", shiftedPoly, initialRv));
        var updatedDto = await putRes.Content.ReadFromJsonAsync<ZoneResponse>(_jsonOptions);

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var audit = await verifyDb.ChangeHistories.AsNoTracking()
            .SingleAsync(h => h.EntityType == "Zone" && h.EntityId == zoneId && h.Action == "Update");

        var expectedOldValues = JsonSerializer.Serialize(new { ZoneName = "Initial Name", ZonePolygon = oldPolyDto });
        var expectedNewValues = JsonSerializer.Serialize(new { ZoneName = "Shifted Self Overlap", ZonePolygon = shiftedPoly });

        Assert.Multiple(() =>
        {
            Assert.That(putRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(updatedDto, Is.Not.Null);
            Assert.That(updatedDto!.ZoneName, Is.EqualTo("Shifted Self Overlap"));
            Assert.That(updatedDto.RowVersion, Is.Not.EqualTo(initialRv));
            Assert.That(audit.ChangedFields, Is.EqualTo("ZoneName,ZonePolygon"));
            Assert.That(audit.OldValues, Is.EqualTo(expectedOldValues));
            Assert.That(audit.NewValues, Is.EqualTo(expectedNewValues));
            Assert.That(audit.ChangedBy, Is.EqualTo(ownerId));
        });
    }

    [Test]
    public async Task IT_OBZ_030_UpdateZone_OutsideOverlapAndExcludingRow_RejectWithoutMutation()
    {
        var (token, orchardId, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        Guid zoneAlphaId;
        string initialRv;

        using (var seedScope = _factory.Services.CreateScope())
        {
            var seedDb = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zoneAlphaLegacyCode = "ZN-ALPHA";
            var zoneAlpha = Zone.Create(orchardId, "Alpha", CreateNtsPolygon(105.71, 10.01, 105.75, 10.05));
            var zoneBetaLegacyCode = "ZN-BETA";
            var zoneBeta = Zone.Create(orchardId, "Beta", CreateNtsPolygon(105.76, 10.01, 105.79, 10.05));
            var rowEastLegacyCode = "ROW-EAST";
            var rowEast = PlantingRow.Create(zoneAlpha.Id, "East Edge Row", CreateNtsLineString(105.74, 10.02, 105.745, 10.04));
            await seedDb.Zones.AddRangeAsync(zoneAlpha, zoneBeta);
            seedDb.Entry(zoneAlpha).SetLegacyCatalogCode("ZoneCode", zoneAlphaLegacyCode);
            seedDb.Entry(zoneBeta).SetLegacyCatalogCode("ZoneCode", zoneBetaLegacyCode);
            seedDb.PlantingRows.Add(rowEast);
            seedDb.Entry(rowEast).SetLegacyCatalogCode("RowCode", rowEastLegacyCode);
            await seedDb.SaveChangesAsync();
            zoneAlphaId = zoneAlpha.Id;
            initialRv = RowVersionHelper.ToBase64(zoneAlpha.RowVersion);
        }

        using var ownerClient = CreateAuthorizedClient(token);

        using var outsideRes = await ownerClient.PutAsJsonAsync(
            $"/api/orchards/{orchardId}/zones/{zoneAlphaId}",
            new UpdateZoneRequest("Outside Boundary", CreateGeoJsonPolygon(105.71, 10.01, 105.85, 10.05), initialRv));
        await AssertProblemDetailsAsync(outsideRes, HttpStatusCode.BadRequest, ZoneErrors.NotWithinOrchardBoundary.Code);

        using var overlapRes = await ownerClient.PutAsJsonAsync(
            $"/api/orchards/{orchardId}/zones/{zoneAlphaId}",
            new UpdateZoneRequest("Overlap Beta", CreateGeoJsonPolygon(105.73, 10.01, 105.77, 10.05), initialRv));
        await AssertProblemDetailsAsync(overlapRes, HttpStatusCode.Conflict, ZoneErrors.OverlapsWithExistingZone.Code);

        using var shrinkRes = await ownerClient.PutAsJsonAsync(
            $"/api/orchards/{orchardId}/zones/{zoneAlphaId}",
            new UpdateZoneRequest("Exclude Row", CreateGeoJsonPolygon(105.71, 10.01, 105.73, 10.05), initialRv));
        await AssertProblemDetailsAsync(shrinkRes, HttpStatusCode.BadRequest, ZoneErrors.DoesNotContainAllPlantingRows.Code);

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var alphaAfter = await verifyDb.Zones.AsNoTracking().FirstAsync(z => z.Id == zoneAlphaId);
        var audits = await verifyDb.ChangeHistories.AsNoTracking().Where(h => h.EntityId == zoneAlphaId).ToListAsync();

        Assert.Multiple(() =>
        {
            Assert.That(alphaAfter.ZoneName, Is.EqualTo("Alpha"));
            Assert.That(RowVersionHelper.ToBase64(alphaAfter.RowVersion), Is.EqualTo(initialRv));
            Assert.That(audits, Is.Empty);
        });
    }

    [Test]
    public async Task IT_OBZ_031_UpdateZone_StaleRowVersionAndValidationMatrix_Return409And400WithoutMutation()
    {
        var (token, orchardId, zoneId, _) = await SetupOwnerOrchardAndZoneAsync();
        using var ownerClient = CreateAuthorizedClient(token);

        using var getRes = await ownerClient.GetAsync($"/api/orchards/{orchardId}/zones/{zoneId}");
        var initialDto = await getRes.Content.ReadFromJsonAsync<ZoneResponse>(_jsonOptions);
        var staleRv = initialDto!.RowVersion;
        var validPoly = CreateGeoJsonPolygon(105.71, 10.01, 105.74, 10.04);

        using var rotateRes = await ownerClient.PutAsJsonAsync(
            $"/api/orchards/{orchardId}/zones/{zoneId}",
            new UpdateZoneRequest("Rotated Name", validPoly, staleRv));
        Assert.That(rotateRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var currentDto = await rotateRes.Content.ReadFromJsonAsync<ZoneResponse>(_jsonOptions);
        var currentRv = currentDto!.RowVersion;

        using var staleRes = await ownerClient.PutAsJsonAsync(
            $"/api/orchards/{orchardId}/zones/{zoneId}",
            new UpdateZoneRequest("Stale Attempt", validPoly, staleRv));
        await AssertProblemDetailsAsync(staleRes, HttpStatusCode.Conflict, CommonErrors.ConcurrencyConflict.Code);

        using var emptyRvRes = await ownerClient.PutAsJsonAsync(
            $"/api/orchards/{orchardId}/zones/{zoneId}",
            new UpdateZoneRequest("Valid", validPoly, string.Empty));
        await AssertValidationProblemAsync(emptyRvRes, "rowVersion", ZoneValidationCodes.RowVersionRequired);

        using var wsRvRes = await ownerClient.PutAsJsonAsync(
            $"/api/orchards/{orchardId}/zones/{zoneId}",
            new UpdateZoneRequest("Valid", validPoly, "   "));
        await AssertValidationProblemAsync(wsRvRes, "rowVersion", ZoneValidationCodes.RowVersionRequired, ZoneValidationCodes.RowVersionInvalidFormat);

        using var badRvRes = await ownerClient.PutAsJsonAsync(
            $"/api/orchards/{orchardId}/zones/{zoneId}",
            new UpdateZoneRequest("Valid", validPoly, "invalid"));
        await AssertValidationProblemAsync(badRvRes, "rowVersion", ZoneValidationCodes.RowVersionInvalidFormat);

        using var emptyNameRes = await ownerClient.PutAsJsonAsync(
            $"/api/orchards/{orchardId}/zones/{zoneId}",
            new UpdateZoneRequest(string.Empty, validPoly, currentRv));
        await AssertValidationProblemAsync(emptyNameRes, "zoneName", ZoneValidationCodes.ZoneNameRequired);

        using var longNameRes = await ownerClient.PutAsJsonAsync(
            $"/api/orchards/{orchardId}/zones/{zoneId}",
            new UpdateZoneRequest(new string('N', 101), validPoly, currentRv));
        await AssertValidationProblemAsync(longNameRes, "zoneName", ZoneValidationCodes.ZoneNameTooLong);

        var bowtiePoly = new GeoJsonPolygon("Polygon", [[[105.71, 10.01], [105.74, 10.04], [105.74, 10.01], [105.71, 10.04], [105.71, 10.01]]]);
        using var bowtieRes = await ownerClient.PutAsJsonAsync(
            $"/api/orchards/{orchardId}/zones/{zoneId}",
            new UpdateZoneRequest("Valid", bowtiePoly, currentRv));
        await AssertValidationProblemAsync(bowtieRes, "zonePolygon", ZoneValidationCodes.ZonePolygonInvalidFormat);

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var zoneAfter = await verifyDb.Zones.AsNoTracking().FirstAsync(z => z.Id == zoneId);
        var auditCount = await verifyDb.ChangeHistories.AsNoTracking().CountAsync(h => h.EntityId == zoneId);

        Assert.Multiple(() =>
        {
            Assert.That(zoneAfter.ZoneName, Is.EqualTo("Rotated Name"));
            Assert.That(RowVersionHelper.ToBase64(zoneAfter.RowVersion), Is.EqualTo(currentRv));
            Assert.That(auditCount, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task IT_OBZ_032_DeleteZone_CleanZone_RemovesRowAndWritesNullFieldsDeleteAudit()
    {
        var (token, orchardId, zoneId, ownerId) = await SetupOwnerOrchardAndZoneAsync();
        using var ownerClient = CreateAuthorizedClient(token);

        using var getRes = await ownerClient.GetAsync($"/api/orchards/{orchardId}/zones/{zoneId}");
        var dto = await getRes.Content.ReadFromJsonAsync<ZoneResponse>(_jsonOptions);

        using var delRes = await ownerClient.DeleteAsync(
            $"/api/orchards/{orchardId}/zones/{zoneId}?rowVersion={Uri.EscapeDataString(dto!.RowVersion)}");

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var exists = await verifyDb.Zones.AsNoTracking().AnyAsync(z => z.Id == zoneId);
        var deleteAudit = await verifyDb.ChangeHistories.AsNoTracking()
            .SingleAsync(h => h.EntityType == "Zone" && h.EntityId == zoneId && h.Action == "Delete");

        Assert.Multiple(() =>
        {
            Assert.That(delRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(exists, Is.False);
            Assert.That(deleteAudit.EntityType, Is.EqualTo("Zone"));
            Assert.That(deleteAudit.EntityId, Is.EqualTo(zoneId));
            Assert.That(deleteAudit.Action, Is.EqualTo("Delete"));
            Assert.That(deleteAudit.ChangedFields, Is.Null);
            Assert.That(deleteAudit.OldValues, Is.Null);
            Assert.That(deleteAudit.NewValues, Is.Null);
            Assert.That(deleteAudit.Reason, Is.Null);
            Assert.That(deleteAudit.ChangedBy, Is.EqualTo(ownerId));
        });
    }

    [Test]
    public async Task IT_OBZ_035_ConcurrentSpatialMutations_VerifyExactProblemDetailsErrorCodesAndContainment()
    {
        // Subcase 1: Concurrent overlapping POST /zones
        var (token1, orchard1Id, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        using (var c1 = CreateAuthorizedClient(token1))
        using (var c2 = CreateAuthorizedClient(token1))
        {
            var r1 = c1.PostAsJsonAsync($"/api/orchards/{orchard1Id}/zones", new CreateZoneRequest("C1", CreateGeoJsonPolygon(105.71, 10.01, 105.75, 10.05)));
            var r2 = c2.PostAsJsonAsync($"/api/orchards/{orchard1Id}/zones", new CreateZoneRequest("C2", CreateGeoJsonPolygon(105.73, 10.03, 105.77, 10.07)));
            var responses = await Task.WhenAll(r1, r2);
            try
            {
                var createdRes = responses.Single(static r => r.StatusCode == HttpStatusCode.Created);
                var conflictRes = responses.Single(static r => r.StatusCode == HttpStatusCode.Conflict);
                Assert.That(createdRes.StatusCode, Is.EqualTo(HttpStatusCode.Created));
                await AssertProblemDetailsAsync(conflictRes, HttpStatusCode.Conflict, ZoneErrors.OverlapsWithExistingZone.Code);
            }
            finally
            {
                foreach (var r in responses)
                {
                    r.Dispose();
                }
            }
        }

        // Subcase 2: Concurrent PUT /zones/{id} with same initial RowVersion
        var (token2, orchard2Id, zone2Id, _) = await SetupOwnerOrchardAndZoneAsync();
        using (var c1 = CreateAuthorizedClient(token2))
        using (var c2 = CreateAuthorizedClient(token2))
        {
            using var getRes = await c1.GetAsync($"/api/orchards/{orchard2Id}/zones/{zone2Id}");
            var rv = (await getRes.Content.ReadFromJsonAsync<ZoneResponse>(_jsonOptions))!.RowVersion;
            var poly = CreateGeoJsonPolygon(105.71, 10.01, 105.74, 10.04);

            var u1 = c1.PutAsJsonAsync($"/api/orchards/{orchard2Id}/zones/{zone2Id}", new UpdateZoneRequest("Stream 1", poly, rv));
            var u2 = c2.PutAsJsonAsync($"/api/orchards/{orchard2Id}/zones/{zone2Id}", new UpdateZoneRequest("Stream 2", poly, rv));
            var responses = await Task.WhenAll(u1, u2);
            try
            {
                var okRes = responses.Single(static r => r.StatusCode == HttpStatusCode.OK);
                var conflictRes = responses.Single(static r => r.StatusCode == HttpStatusCode.Conflict);
                Assert.That(okRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
                await AssertProblemDetailsAsync(conflictRes, HttpStatusCode.Conflict, CommonErrors.ConcurrencyConflict.Code);
            }
            finally
            {
                foreach (var r in responses)
                {
                    r.Dispose();
                }
            }
        }

        // Subcase 3: Concurrent boundary shrink + create east zone
        var (token3, orchard3Id, _) = await SetupOwnerAndOrchardAsync(withBoundary: true, longitudeOffset: -173);
        using (var c1 = CreateAuthorizedClient(token3))
        using (var c2 = CreateAuthorizedClient(token3))
        {
            using var getBnd = await c1.GetAsync($"/api/orchards/{orchard3Id}/boundary");
            var bndRv = (await getBnd.Content.ReadFromJsonAsync<BoundaryResponse>(_jsonOptions))!.RowVersion;

            var shrinkTask = c1.PostAsJsonAsync(
                $"/api/orchards/{orchard3Id}/boundary",
                new ConfigureBoundaryRequest(CreateGeoJsonPolygon(-67.30, 10.00, -67.25, 10.10), bndRv));
            var createEastTask = c2.PostAsJsonAsync(
                $"/api/orchards/{orchard3Id}/zones",
                new CreateZoneRequest("East Zone", CreateGeoJsonPolygon(-67.24, 10.01, -67.21, 10.04)));

            using var shrinkRes = await shrinkTask;
            using var createEastRes = await createEastTask;

            if (shrinkRes.StatusCode == HttpStatusCode.OK)
            {
                await AssertProblemDetailsAsync(createEastRes, HttpStatusCode.BadRequest, ZoneErrors.NotWithinOrchardBoundary.Code);
            }
            else
            {
                await AssertProblemDetailsAsync(shrinkRes, HttpStatusCode.BadRequest, MemberOrchardErrors.ZonesOutsideCorrectedBoundary.Code);
                Assert.That(createEastRes.StatusCode, Is.EqualTo(HttpStatusCode.Created));
            }

            using var verifyScope = _factory.Services.CreateScope();
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var finalOrchard = await verifyDb.MemberOrchards.AsNoTracking().FirstAsync(o => o.Id == orchard3Id);
            var finalZones = await verifyDb.Zones.AsNoTracking().Where(z => z.MemberOrchardId == orchard3Id).ToListAsync();
            foreach (var z in finalZones)
            {
                Assert.That(finalOrchard.Boundary!.Covers(z.ZonePolygon), Is.True);
            }
        }
    }

    // -------------------------------------------------------------------------
    // 3. Planting Row Management (IT-PLR-001..028)
    // -------------------------------------------------------------------------

    [Test]
    public async Task IT_PLR_001_AnonymousRequests_ToAll5PlantingRowEndpoints_Return401Rfc9457()
    {
        var (_, orchardId, zoneId, rowId, rowVersion, _) = await SetupOwnerOrchardZoneAndRowAsync();

        await ExecutePlantingRow5EndpointMatrixAsync(_client, orchardId, zoneId, rowId, rowVersion, static (_, res) =>
            AssertProblemDetailsAsync(res, HttpStatusCode.Unauthorized, "Auth.Unauthorized"));
    }

    [Test]
    public async Task IT_PLR_002_NonOwnerRoles_CoopRepAndTemporaryWorker_Return403Rfc9457OnAll5Endpoints()
    {
        var (_, orchardId, zoneId, rowId, rowVersion, _) = await SetupOwnerOrchardZoneAndRowAsync();
        var (coopToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var (workerToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, "TemporaryWorker");

        foreach (var roleToken in (string[])[coopToken, workerToken])
        {
            using var nonOwnerClient = CreateAuthorizedClient(roleToken);
            await ExecutePlantingRow5EndpointMatrixAsync(nonOwnerClient, orchardId, zoneId, rowId, rowVersion, static (_, res) =>
                AssertProblemDetailsAsync(res, HttpStatusCode.Forbidden, "Auth.Forbidden"));
        }
    }

    [Test]
    public async Task IT_PLR_003_ForeignAndAbsentOrchards_OnAll5RowEndpoints_Return404WithoutMutation()
    {
        var (ownerAToken, _, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        var (_, foreignOrchardId, foreignZoneId, foreignRowId, foreignRv, _) = await SetupOwnerOrchardZoneAndRowAsync();
        using var ownerAClient = CreateAuthorizedClient(ownerAToken);

        string initialRowName;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            initialRowName = (await db.PlantingRows.AsNoTracking().FirstAsync(r => r.Id == foreignRowId)).RowName;
        }

        await ExecutePlantingRow5EndpointMatrixAsync(ownerAClient, foreignOrchardId, foreignZoneId, foreignRowId, foreignRv, static (_, res) =>
            AssertProblemDetailsAsync(res, HttpStatusCode.NotFound, MemberOrchardErrors.NotFoundCode));

        await ExecutePlantingRow5EndpointMatrixAsync(ownerAClient, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), foreignRv, static (_, res) =>
            AssertProblemDetailsAsync(res, HttpStatusCode.NotFound, MemberOrchardErrors.NotFoundCode));

        using var afterScope = _factory.Services.CreateScope();
        var afterDb = afterScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var rowAfter = await afterDb.PlantingRows.AsNoTracking().FirstOrDefaultAsync(r => r.Id == foreignRowId);
        var audits = await afterDb.ChangeHistories.AsNoTracking().Where(h => h.EntityId == foreignRowId).ToListAsync();

        Assert.Multiple(() =>
        {
            Assert.That(rowAfter, Is.Not.Null);
            Assert.That(rowAfter!.RowName, Is.EqualTo(initialRowName));
            Assert.That(RowVersionHelper.ToBase64(rowAfter.RowVersion), Is.EqualTo(foreignRv));
            Assert.That(audits, Is.Empty);
        });
    }

    [Test]
    public async Task IT_PLR_004_ForeignAndAbsentZonesUnderPrimaryOrchard_OnAll5RowEndpoints_Return404ZoneNotFound()
    {
        var (ownerAToken, primaryOrchardId, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        var (_, _, foreignZoneId, foreignRowId, foreignRv, _) = await SetupOwnerOrchardZoneAndRowAsync();
        using var ownerAClient = CreateAuthorizedClient(ownerAToken);

        await ExecutePlantingRow5EndpointMatrixAsync(ownerAClient, primaryOrchardId, foreignZoneId, foreignRowId, foreignRv, static (_, res) =>
            AssertProblemDetailsAsync(res, HttpStatusCode.NotFound, ZoneErrors.NotFoundCode));

        await ExecutePlantingRow5EndpointMatrixAsync(ownerAClient, primaryOrchardId, Guid.NewGuid(), Guid.NewGuid(), foreignRv, static (_, res) =>
            AssertProblemDetailsAsync(res, HttpStatusCode.NotFound, ZoneErrors.NotFoundCode));

        using var afterScope = _factory.Services.CreateScope();
        var afterDb = afterScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var foreignRowStillExists = await afterDb.PlantingRows.AsNoTracking().AnyAsync(r => r.Id == foreignRowId);
        Assert.That(foreignRowStillExists, Is.True);
    }

    [Test]
    public async Task IT_PLR_005_CrossZoneAndAbsentRow_OnGetPutDelete_Return404PlantingRowNotFound()
    {
        var (token, orchardId, zoneAlphaId, _) = await SetupOwnerOrchardAndZoneAsync();
        Guid zoneBetaId;
        Guid rowBId;
        string rowBRv;

        using (var seedScope = _factory.Services.CreateScope())
        {
            var seedDb = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zoneBetaLegacyCode = "ZN-BETA";
            var zoneBeta = Zone.Create(orchardId, "Zone Beta", CreateNtsPolygon(105.76, 10.01, 105.79, 10.05));
            var rowBLegacyCode = "ROW-B";
            var rowB = PlantingRow.Create(zoneBeta.Id, "Row In Beta", CreateNtsLineString(105.77, 10.02, 105.78, 10.04));
            seedDb.Zones.Add(zoneBeta);
            seedDb.Entry(zoneBeta).SetLegacyCatalogCode("ZoneCode", zoneBetaLegacyCode);
            seedDb.PlantingRows.Add(rowB);
            seedDb.Entry(rowB).SetLegacyCatalogCode("RowCode", rowBLegacyCode);
            await seedDb.SaveChangesAsync();
            zoneBetaId = zoneBeta.Id;
            rowBId = rowB.Id;
            rowBRv = RowVersionHelper.ToBase64(rowB.RowVersion);
        }

        using var ownerClient = CreateAuthorizedClient(token);
        var validLine = CreateGeoJsonLineString(105.72, 10.02, 105.74, 10.02);

        foreach (var targetRowId in (Guid[])[rowBId, Guid.NewGuid()])
        {
            using var getRes = await ownerClient.GetAsync($"/api/orchards/{orchardId}/zones/{zoneAlphaId}/rows/{targetRowId}");
            await AssertProblemDetailsAsync(getRes, HttpStatusCode.NotFound, PlantingRowErrors.NotFoundCode);

            using var putRes = await ownerClient.PutAsJsonAsync(
                $"/api/orchards/{orchardId}/zones/{zoneAlphaId}/rows/{targetRowId}",
                new UpdatePlantingRowRequest("Attempt", validLine, rowBRv));
            await AssertProblemDetailsAsync(putRes, HttpStatusCode.NotFound, PlantingRowErrors.NotFoundCode);

            using var delRes = await ownerClient.DeleteAsync(
                $"/api/orchards/{orchardId}/zones/{zoneAlphaId}/rows/{targetRowId}?rowVersion={Uri.EscapeDataString(rowBRv)}");
            await AssertProblemDetailsAsync(delRes, HttpStatusCode.NotFound, PlantingRowErrors.NotFoundCode);
        }

        using var afterScope = _factory.Services.CreateScope();
        var afterDb = afterScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var rowBAfter = await afterDb.PlantingRows.AsNoTracking().FirstOrDefaultAsync(r => r.Id == rowBId && r.ZoneId == zoneBetaId);
        Assert.That(rowBAfter, Is.Not.Null);
    }

    [Test]
    public async Task IT_PLR_006_RowEndpoints_InvalidRoutesBindingAnd415_ReturnExactProblemDetails()
    {
        var (token, orchardId, zoneId, rowId, rowVersion, _) = await SetupOwnerOrchardZoneAndRowAsync();
        using var ownerClient = CreateAuthorizedClient(token);
        var validLine = CreateGeoJsonLineString(105.72, 10.02, 105.74, 10.02);

        using var emptyOrchardRes = await ownerClient.GetAsync($"/api/orchards/{Guid.Empty}/zones/{zoneId}/rows");
        await AssertValidationProblemAsync(emptyOrchardRes, "orchardId", PlantingRowValidationCodes.OrchardIdRequired);

        using var emptyZoneRes = await ownerClient.GetAsync($"/api/orchards/{orchardId}/zones/{Guid.Empty}/rows");
        await AssertValidationProblemAsync(emptyZoneRes, "zoneId", PlantingRowValidationCodes.ZoneIdRequired);

        using var getEmptyRowRes = await ownerClient.GetAsync($"/api/orchards/{orchardId}/zones/{zoneId}/rows/{Guid.Empty}");
        await AssertValidationProblemAsync(getEmptyRowRes, "rowId", PlantingRowValidationCodes.RowIdRequired);

        using var putEmptyRowRes = await ownerClient.PutAsJsonAsync(
            $"/api/orchards/{orchardId}/zones/{zoneId}/rows/{Guid.Empty}",
            new UpdatePlantingRowRequest("Row", validLine, rowVersion));
        await AssertValidationProblemAsync(putEmptyRowRes, "rowId", PlantingRowValidationCodes.RowIdRequired);

        using var delEmptyRowRes = await ownerClient.DeleteAsync(
            $"/api/orchards/{orchardId}/zones/{zoneId}/rows/{Guid.Empty}?rowVersion={Uri.EscapeDataString(rowVersion)}");
        await AssertValidationProblemAsync(delEmptyRowRes, "rowId", PlantingRowValidationCodes.RowIdRequired);

        using var nonGuidRes = await ownerClient.GetAsync($"/api/orchards/not-a-guid/zones/{zoneId}/rows");
        await AssertProblemDetailsAsync(nonGuidRes, HttpStatusCode.NotFound, "Common.EndpointNotFound");

        (HttpMethod Method, string Url)[] rowBodyPaths =
        [
            (HttpMethod.Post, $"/api/orchards/{orchardId}/zones/{zoneId}/rows"),
            (HttpMethod.Put, $"/api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}")
        ];
        foreach (var path in rowBodyPaths)
        {
            using var emptyReq = new HttpRequestMessage(path.Method, path.Url)
            {
                Content = new StringContent(string.Empty, Encoding.UTF8, "application/json")
            };
            using var emptyRes = await ownerClient.SendAsync(emptyReq);
            await AssertValidationProblemAsync(emptyRes, string.Empty, "Common.InvalidInput");

            using var nullReq = new HttpRequestMessage(path.Method, path.Url)
            {
                Content = new StringContent("null", Encoding.UTF8, "application/json")
            };
            using var nullRes = await ownerClient.SendAsync(nullReq);
            await AssertValidationProblemAsync(nullRes, string.Empty, "Common.InvalidInput");

            using var textReq = new HttpRequestMessage(path.Method, path.Url)
            {
                Content = new StringContent("plain text", Encoding.UTF8, "text/plain")
            };
            using var textRes = await ownerClient.SendAsync(textReq);
            await AssertProblemDetailsAsync(textRes, HttpStatusCode.UnsupportedMediaType, "Common.UnsupportedMediaType");
        }

        using var badJsonContent = new StringContent("{bad", Encoding.UTF8, "application/json");
        using var badJsonRes = await ownerClient.PostAsync($"/api/orchards/{orchardId}/zones/{zoneId}/rows", badJsonContent);
        await AssertValidationProblemAsync(badJsonRes, null, "Common.InvalidJsonFormat");

        using var wrongTypeContent = new StringContent(
            """{"rowCode":"ROW-T","rowName":[],"rowLineGeometry":{"type":"LineString","coordinates":[[105.72,10.02],[105.74,10.02]]}}""",
            Encoding.UTF8,
            "application/json");
        using var wrongTypeRes = await ownerClient.PostAsync($"/api/orchards/{orchardId}/zones/{zoneId}/rows", wrongTypeContent);
        await AssertValidationProblemAsync(wrongTypeRes, "rowName", "Common.InvalidInputType");

        using var badQueryRes = await ownerClient.GetAsync($"/api/orchards/{orchardId}/zones/{zoneId}/rows?pageNumber=abc");
        await AssertValidationProblemAsync(badQueryRes, "pageNumber", "Common.InvalidInputType");

        using var emptyPageNumberRes = await ownerClient.GetAsync($"/api/orchards/{orchardId}/zones/{zoneId}/rows?pageNumber=");
        await AssertValidationProblemAsync(emptyPageNumberRes, "pageNumber", "Common.InvalidInput");

        using var emptyPageSizeRes = await ownerClient.GetAsync($"/api/orchards/{orchardId}/zones/{zoneId}/rows?pageSize=");
        await AssertValidationProblemAsync(emptyPageSizeRes, "pageSize", "Common.InvalidInput");
    }

    [Test]
    public async Task IT_PLR_007_GetRows_DefaultPageSize10EmptyZoneBeyondLastPageAndReadOnlyZeroWrites()
    {
        var (token, orchardId, zoneAlphaId, _) = await SetupOwnerOrchardAndZoneAsync();
        Guid zoneBetaId;

        using (var seedScope = _factory.Services.CreateScope())
        {
            var seedDb = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zoneBetaLegacyCode = "ZN-BETA-EMPTY";
            var zoneBeta = Zone.Create(orchardId, "Zone Beta Empty", CreateNtsPolygon(105.76, 10.01, 105.79, 10.05));
            seedDb.Zones.Add(zoneBeta);
            seedDb.Entry(zoneBeta).SetLegacyCatalogCode("ZoneCode", zoneBetaLegacyCode);

            for (var i = 12; i >= 1; i--)
            {
                var y = 10.012 + (i * 0.0025);
                seedDb.PlantingRows.Add(PlantingRow.Create(zoneAlphaId, $"Row {i:D2}", CreateNtsLineString(105.72, y, 105.74, y))).SetLegacyCatalogCode("RowCode", ($"ROW-{i:D2}").Trim().ToUpperInvariant());
            }

            await seedDb.SaveChangesAsync();
            zoneBetaId = zoneBeta.Id;
        }

        var observer = new ReadOnlySqlWriteObserver();
        await using var observedFactory = CreateFactoryWithInterceptor(observer);
        using var observedClient = CreateAuthorizedClient(observedFactory, token);

        int baselineAuditCount;
        using (var baselineScope = _factory.Services.CreateScope())
        {
            var baselineDb = baselineScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            baselineAuditCount = await baselineDb.ChangeHistories.AsNoTracking().CountAsync(h => h.EntityType == "PlantingRow");
        }

        observer.Reset();

        using var defaultRes = await observedClient.GetAsync($"/api/orchards/{orchardId}/zones/{zoneAlphaId}/rows");
        using var page2Res = await observedClient.GetAsync($"/api/orchards/{orchardId}/zones/{zoneAlphaId}/rows?pageNumber=2&pageSize=10");
        using var page99Res = await observedClient.GetAsync($"/api/orchards/{orchardId}/zones/{zoneAlphaId}/rows?pageNumber=99&pageSize=10");
        using var emptyZoneRes = await observedClient.GetAsync($"/api/orchards/{orchardId}/zones/{zoneBetaId}/rows");

        var pDefault = await defaultRes.Content.ReadFromJsonAsync<PaginatedList<PlantingRowResponse>>(_jsonOptions);
        var p2 = await page2Res.Content.ReadFromJsonAsync<PaginatedList<PlantingRowResponse>>(_jsonOptions);
        var p99 = await page99Res.Content.ReadFromJsonAsync<PaginatedList<PlantingRowResponse>>(_jsonOptions);
        var pEmpty = await emptyZoneRes.Content.ReadFromJsonAsync<PaginatedList<PlantingRowResponse>>(_jsonOptions);

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var auditCount = await verifyDb.ChangeHistories.AsNoTracking().CountAsync(h => h.EntityType == "PlantingRow");

        Assert.Multiple(() =>
        {
            Assert.That(defaultRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(pDefault!.Items.Select(static r => r.RowName), Is.EqualTo(_expectedRowPage1));
            Assert.That(pDefault.Metadata.PageSize, Is.EqualTo(10));
            Assert.That(pDefault.Metadata.TotalCount, Is.EqualTo(12));
            Assert.That(pDefault.Metadata.TotalPages, Is.EqualTo(2));

            Assert.That(page2Res.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(p2!.Items.Select(static r => r.RowName), Is.EqualTo(_expectedRowPage2));

            Assert.That(page99Res.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(p99!.Items, Is.Empty);
            Assert.That(p99.Metadata.PageNumber, Is.EqualTo(99));

            Assert.That(emptyZoneRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(pEmpty!.Items, Is.Empty);
            Assert.That(pEmpty.Metadata.TotalCount, Is.EqualTo(0));

            Assert.That(observer.WriteCommands, Is.Empty);
            Assert.That(auditCount, Is.EqualTo(baselineAuditCount));
        });
    }

    [Test]
    public async Task IT_PLR_008_GetRows_PagingBoundsAndOverflowValidation_AndReadOnlyZeroWrites()
    {
        var (token, orchardId, zoneId, _) = await SetupOwnerOrchardAndZoneAsync();
        var observer = new ReadOnlySqlWriteObserver();
        await using var observedFactory = CreateFactoryWithInterceptor(observer);
        using var observedClient = CreateAuthorizedClient(observedFactory, token);
        observer.Reset();

        foreach (var validQuery in (string[])["pageNumber=1&pageSize=1", "pageNumber=1&pageSize=100", "pageNumber=21474837&pageSize=100"])
        {
            using var validRes = await observedClient.GetAsync($"/api/orchards/{orchardId}/zones/{zoneId}/rows?{validQuery}");
            Assert.That(validRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }

        using var zeroPageRes = await observedClient.GetAsync($"/api/orchards/{orchardId}/zones/{zoneId}/rows?pageNumber=0&pageSize=10");
        await AssertValidationProblemAsync(zeroPageRes, "pageNumber", CommonValidationCodes.PageNumberOutOfRange);

        using var overflowRes = await observedClient.GetAsync($"/api/orchards/{orchardId}/zones/{zoneId}/rows?pageNumber=2147483647&pageSize=2");
        await AssertValidationProblemAsync(overflowRes, "pageNumber", CommonValidationCodes.PageNumberOutOfRange);

        using var zeroSizeRes = await observedClient.GetAsync($"/api/orchards/{orchardId}/zones/{zoneId}/rows?pageNumber=1&pageSize=0");
        await AssertValidationProblemAsync(zeroSizeRes, "pageSize", CommonValidationCodes.PageSizeOutOfRange);

        using var tooLargeSizeRes = await observedClient.GetAsync($"/api/orchards/{orchardId}/zones/{zoneId}/rows?pageNumber=1&pageSize=101");
        await AssertValidationProblemAsync(tooLargeSizeRes, "pageSize", CommonValidationCodes.PageSizeOutOfRange);

        Assert.That(observer.WriteCommands, Is.Empty);
    }

    [Test]
    public async Task IT_PLR_009_GetRowById_3Point8DecimalGeometryExactRowVersionAndZeroWrites()
    {
        var (token, orchardId, zoneId, _) = await SetupOwnerOrchardAndZoneAsync();
        Guid rowId;
        string persistedRv;

        using (var seedScope = _factory.Services.CreateScope())
        {
            var seedDb = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var multiLine = CreateNtsLineString(
                (105.71000001, 10.01000002),
                (105.72000003, 10.02000004),
                (105.73000005, 10.03000006));
            var rowLegacyCode = "ROW-DETAIL";
            var row = PlantingRow.Create(zoneId, "3-Point Row", multiLine);
            seedDb.PlantingRows.Add(row);
            seedDb.Entry(row).SetLegacyCatalogCode("RowCode", rowLegacyCode);
            await seedDb.SaveChangesAsync();
            rowId = row.Id;
            persistedRv = RowVersionHelper.ToBase64(row.RowVersion);
        }

        var observer = new ReadOnlySqlWriteObserver();
        await using var observedFactory = CreateFactoryWithInterceptor(observer);
        using var observedClient = CreateAuthorizedClient(observedFactory, token);
        observer.Reset();

        using var response = await observedClient.GetAsync($"/api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}");
        var dto = await response.Content.ReadFromJsonAsync<PlantingRowResponse>(_jsonOptions);

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(dto, Is.Not.Null);
            Assert.That(dto!.Id, Is.EqualTo(rowId));
            Assert.That(dto.ZoneId, Is.EqualTo(zoneId));
            Assert.That(dto.RowName, Is.EqualTo("3-Point Row"));
            Assert.That(dto.RowLineGeometry.Type, Is.EqualTo("LineString"));
            Assert.That(dto.RowLineGeometry.Coordinates, Has.Length.EqualTo(3));

            for (var i = 0; i < 3; i++)
            {
                Assert.That(dto.RowLineGeometry.Coordinates[i][0], Is.EqualTo(_expectedRow3Pt8Dec[i][0]).Within(1e-9));
                Assert.That(dto.RowLineGeometry.Coordinates[i][1], Is.EqualTo(_expectedRow3Pt8Dec[i][1]).Within(1e-9));
            }

            Assert.That(dto.RowVersion, Is.EqualTo(persistedRv));
            Assert.That(Convert.FromBase64String(dto.RowVersion), Has.Length.EqualTo(8));
            Assert.That(observer.WriteCommands, Is.Empty);
        });
    }

    [Test]
    public async Task IT_PLR_010_CreateRow_NormalizesCodeNamePersistsSrid4326AuditAndMatchesOpenApi()
    {
        using var diskDoc = await LoadDiskOpenApiDocumentAsync();
        var diskOperationIds = diskDoc.RootElement.GetProperty("paths").EnumerateObject()
            .SelectMany(static p => p.Value.EnumerateObject())
            .Where(static m => m.Value.TryGetProperty("operationId", out _))
            .Select(static m => m.Value.GetProperty("operationId").GetString()!)
            .ToHashSet(StringComparer.Ordinal);
        foreach (var expectedOp in _expectedOpenApiRowOps)
        {
            Assert.That(diskOperationIds, Does.Contain(expectedOp));
        }

        var (token, orchardId, zoneId, ownerId) = await SetupOwnerOrchardAndZoneAsync();
        using var ownerClient = CreateAuthorizedClient(token);

        var lineDto = CreateGeoJsonLineString(105.72, 10.02, 105.74, 10.04);
        var req = new CreatePlantingRowRequest("  South Mango Row  ", lineDto);

        using var response = await ownerClient.PostAsJsonAsync($"/api/orchards/{orchardId}/zones/{zoneId}/rows", req);
        var dto = await response.Content.ReadFromJsonAsync<PlantingRowResponse>(_jsonOptions);

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var saved = await verifyDb.PlantingRows.FirstAsync(r => r.Id == dto!.Id);
        var audit = await verifyDb.ChangeHistories.AsNoTracking()
            .SingleAsync(h => h.EntityType == "PlantingRow" && h.EntityId == dto!.Id && h.Action == "Create");

        var sqlConn = verifyDb.Database.GetDbConnection();
        if (sqlConn.State != ConnectionState.Open)
        {
            await sqlConn.OpenAsync();
        }

        await using var cmd = sqlConn.CreateCommand();
        cmd.CommandText = "SELECT [RowLineGeometry].STSrid FROM [PlantingRows] WHERE [Id] = @id";
        var p = cmd.CreateParameter();
        p.ParameterName = "@id";
        p.Value = dto!.Id;
        cmd.Parameters.Add(p);
        var sqlSrid = Convert.ToInt32(await cmd.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);

#if !NAME_KEY_DROP
        var code = await verifyDb.PlantingRows.Where(r => r.Id == saved.Id).Select(r => EF.Property<string>(r, "RowCode")).SingleAsync();
#endif
        var expectedAuditNewValues = JsonSerializer.Serialize(new
        {
#if !NAME_KEY_DROP
            RowCode = code,
#endif
            RowName = "South Mango Row",
            RowLineGeometry = lineDto
        });

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
            Assert.That(response.Headers.Location?.ToString(), Is.EqualTo($"/api/orchards/{orchardId}/zones/{zoneId}/rows/{dto!.Id}"));
#if NAME_KEY_DROP
            verifyDb.Entry(saved).AssertV1NameKey("South Mango Row");
#else
            Assert.That(code, Does.Match("^ROW_[0-9A-F]{32}$"));
#endif
            Assert.That(dto.RowName, Is.EqualTo("South Mango Row"));
            Assert.That(Convert.FromBase64String(dto.RowVersion), Has.Length.EqualTo(8));
            Assert.That(saved.RowLineGeometry.SRID, Is.EqualTo(4326));
            Assert.That(sqlSrid, Is.EqualTo(4326));
#if NAME_KEY_DROP
            Assert.That(audit.ChangedFields, Is.EqualTo("RowName,RowLineGeometry"));
#else
            Assert.That(audit.ChangedFields, Is.EqualTo("RowCode,RowName,RowLineGeometry"));
#endif
            Assert.That(audit.OldValues, Is.Null);
            Assert.That(audit.NewValues, Is.EqualTo(expectedAuditNewValues));
            Assert.That(audit.Reason, Is.Null);
            Assert.That(audit.ChangedBy, Is.EqualTo(ownerId));
        });
    }

    [Test]
    public async Task IT_PLR_011_CreateRow_EdgeTouching2PointAndPaddedMaxLength50And100_Succeeds()
    {
        var (token, orchardId, zoneId, _) = await SetupOwnerOrchardAndZoneAsync();
        using var ownerClient = CreateAuthorizedClient(token);

        var paddedName100 = "  " + new string('R', 100) + "  ";
        var expectedName100 = new string('R', 100);

        using var response = await ownerClient.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/zones/{zoneId}/rows",
            new CreatePlantingRowRequest(paddedName100, CreateGeoJsonLineString(105.71, 10.03, 105.75, 10.03)));
        var dto = await response.Content.ReadFromJsonAsync<PlantingRowResponse>(_jsonOptions);

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
#if NAME_KEY_DROP
        var saved = await verifyDb.PlantingRows.SingleAsync(r => r.Id == dto!.Id);
#else
        var saved = await verifyDb.PlantingRows.AsNoTracking().Where(r => r.Id == dto!.Id)
            .Select(r => new { r.RowName, RowCode = EF.Property<string>(r, "RowCode") }).FirstAsync();
#endif

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
#if NAME_KEY_DROP
            verifyDb.Entry(saved).AssertV1NameKey(expectedName100);
#else
            Assert.That(saved.RowCode, Does.Match("^ROW_[0-9A-F]{32}$"));
#endif
            Assert.That(saved.RowName, Is.EqualTo(expectedName100));
            Assert.That(saved.RowName, Has.Length.EqualTo(100));
        });
    }

    [Test]
    public async Task IT_PLR_012_CreateRow_FluentValidationMatrix_Returns400WithZeroWrites()
    {
        var (token, orchardId, zoneId, _) = await SetupOwnerOrchardAndZoneAsync();
        using var ownerClient = CreateAuthorizedClient(token);
        var validLine = CreateGeoJsonLineString(105.72, 10.02, 105.74, 10.02);

        using var emptyNameRes = await ownerClient.PostAsJsonAsync($"/api/orchards/{orchardId}/zones/{zoneId}/rows", new CreatePlantingRowRequest(string.Empty, validLine));
        await AssertValidationProblemAsync(emptyNameRes, "rowName", PlantingRowValidationCodes.RowNameRequired);

        using var wsNameRes = await ownerClient.PostAsJsonAsync($"/api/orchards/{orchardId}/zones/{zoneId}/rows", new CreatePlantingRowRequest("   ", validLine));
        await AssertValidationProblemAsync(wsNameRes, "rowName", PlantingRowValidationCodes.RowNameRequired);

        using var longNameRes = await ownerClient.PostAsJsonAsync($"/api/orchards/{orchardId}/zones/{zoneId}/rows", new CreatePlantingRowRequest(new string('N', 101), validLine));
        await AssertValidationProblemAsync(longNameRes, "rowName", PlantingRowValidationCodes.RowNameTooLong);

        using var nullLineRes = await ownerClient.PostAsJsonAsync($"/api/orchards/{orchardId}/zones/{zoneId}/rows", new { RowCode = "ROW-1", RowName = "Row", RowLineGeometry = (GeoJsonLineString?)null });
        await AssertValidationProblemAsync(nullLineRes, "rowLineGeometry", PlantingRowValidationCodes.RowLineGeometryRequired);

        GeoJsonLineString[] invalidLines =
        [
            new GeoJsonLineString("Point", [[105.72, 10.02], [105.74, 10.02]]),
            new GeoJsonLineString("LineString", [[105.72, 10.02]]),
            new GeoJsonLineString("LineString", [[185.0, 10.02], [105.74, 10.02]])
        ];

        foreach (var invalidLine in invalidLines)
        {
            using var invalidLineRes = await ownerClient.PostAsJsonAsync(
                $"/api/orchards/{orchardId}/zones/{zoneId}/rows",
                new CreatePlantingRowRequest("Invalid Line", invalidLine));
            await AssertValidationProblemAsync(invalidLineRes, "rowLineGeometry", PlantingRowValidationCodes.RowLineGeometryInvalidFormat);
        }

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var rowCount = await verifyDb.PlantingRows.AsNoTracking().CountAsync(r => r.ZoneId == zoneId);
        Assert.That(rowCount, Is.EqualTo(0));
    }

    [Test]
    public async Task IT_PLR_013_CreateRow_OutsideZoneAndInteriorHoleCrossing_Return400WithoutWrites()
    {
        var (token, orchardId, zoneAlphaId, _) = await SetupOwnerOrchardAndZoneAsync();
        Guid zoneHoleId;

        using (var seedScope = _factory.Services.CreateScope())
        {
            var seedDb = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var holePoly = CreateNtsPolygonWithHole(105.755, 10.01, 105.795, 10.09, 105.765, 10.03, 105.785, 10.07);
            var zoneHoleLegacyCode = "ZN-HOLE-ROW";
            var zoneHole = Zone.Create(orchardId, "Zone With Hole", holePoly);
            seedDb.Zones.Add(zoneHole);
            seedDb.Entry(zoneHole).SetLegacyCatalogCode("ZoneCode", zoneHoleLegacyCode);
            await seedDb.SaveChangesAsync();
            zoneHoleId = zoneHole.Id;
        }

        using var ownerClient = CreateAuthorizedClient(token);

        using var outsideRes = await ownerClient.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/zones/{zoneAlphaId}/rows",
            new CreatePlantingRowRequest("Outside", CreateGeoJsonLineString(105.76, 10.02, 105.78, 10.02)));
        await AssertProblemDetailsAsync(outsideRes, HttpStatusCode.BadRequest, PlantingRowErrors.NotWithinZonePolygon.Code);

        using var holeCrossRes = await ownerClient.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/zones/{zoneHoleId}/rows",
            new CreatePlantingRowRequest("Hole Crossing", CreateGeoJsonLineString(105.76, 10.05, 105.79, 10.05)));
        await AssertProblemDetailsAsync(holeCrossRes, HttpStatusCode.BadRequest, PlantingRowErrors.NotWithinZonePolygon.Code);

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var rowsCount = await verifyDb.PlantingRows.AsNoTracking().CountAsync(r => r.ZoneId == zoneAlphaId || r.ZoneId == zoneHoleId);
        Assert.That(rowsCount, Is.EqualTo(0));
    }

    [Test]
    public async Task IT_PLR_014_CreateRow_ObsoleteCodeMatchingStoredValue_DoesNotControlAllocation()
    {
        var (token, orchardId, zoneId, _) = await SetupOwnerOrchardAndZoneAsync();

        using (var seedScope = _factory.Services.CreateScope())
        {
            var seedDb = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            seedDb.PlantingRows.Add(PlantingRow.Create(zoneId, "Existing", CreateNtsLineString(105.72, 10.02, 105.74, 10.02))).SetLegacyCatalogCode("RowCode", "ROW-DUP-01");
            await seedDb.SaveChangesAsync();
        }

        using var ownerClient = CreateAuthorizedClient(token);
        using var response = await ownerClient.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/zones/{zoneId}/rows",
            new { RowCode = "  row-dup-01  ", RowName = "Another Row", RowLineGeometry = CreateGeoJsonLineString(105.72, 10.03, 105.74, 10.03) });
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var id = json.RootElement.GetProperty("id").GetGuid();
        Assert.That(json.RootElement.TryGetProperty("rowCode", out _), Is.False);

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
#if NAME_KEY_DROP
        var saved = await verifyDb.PlantingRows.SingleAsync(row => row.Id == id && row.ZoneId == zoneId);
        verifyDb.Entry(saved).AssertV1NameKey(json.RootElement.GetProperty("rowName").GetString()!);
#else
        var code = await verifyDb.PlantingRows.Where(row => row.Id == id && row.ZoneId == zoneId)
            .Select(row => EF.Property<string>(row, "RowCode")).SingleAsync();
        Assert.That(code, Does.Match("^ROW_[0-9A-F]{32}$").And.Not.EqualTo("ROW-DUP-01"));
#endif
        Assert.That(await verifyDb.PlantingRows.CountAsync(row => row.ZoneId == zoneId), Is.EqualTo(2));
    }

    [Test]
    public async Task IT_PLR_016_UpdateRow_KeepsRowCodeImmutableRotatesRowVersionAndWritesExactAudit()
    {
        var (token, orchardId, zoneId, _) = await SetupOwnerOrchardAndZoneAsync();
        Guid rowId;
        string rv1;
        GeoJsonLineString initialLineDto;

        using (var seedScope = _factory.Services.CreateScope())
        {
            var seedDb = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var rowLegacyCode = "ROW-IMMUTABLE";
            var row = PlantingRow.Create(zoneId, "Initial Row", CreateNtsLineString(105.72, 10.02, 105.74, 10.02));
            seedDb.PlantingRows.Add(row);
            seedDb.Entry(row).SetLegacyCatalogCode("RowCode", rowLegacyCode);
            await seedDb.SaveChangesAsync();
            rowId = row.Id;
            rv1 = RowVersionHelper.ToBase64(row.RowVersion);
            initialLineDto = GeoJsonLineStringParser.FromLineString(row.RowLineGeometry)!;
        }

        using var ownerClient = CreateAuthorizedClient(token);
        var line2 = CreateGeoJsonLineString(105.72, 10.03, 105.74, 10.03);
        var rawJson1 = JsonSerializer.Serialize(new
        {
            rowCode = "MUTATED-CODE",
            rowName = "  Updated Row One  ",
            rowLineGeometry = line2,
            rowVersion = rv1
        });
        using var content1 = new StringContent(rawJson1, Encoding.UTF8, "application/json");
        using var putRes1 = await ownerClient.PutAsync($"/api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}", content1);
        var dto1 = await putRes1.Content.ReadFromJsonAsync<UpdatePlantingRowResponse>(_jsonOptions);

        using var putRes2 = await ownerClient.PutAsJsonAsync(
            $"/api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}",
            new UpdatePlantingRowRequest("Updated Row Two", CreateGeoJsonLineString(105.72, 10.04, 105.74, 10.04), dto1!.RowVersion));
        var dto2 = await putRes2.Content.ReadFromJsonAsync<UpdatePlantingRowResponse>(_jsonOptions);

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var firstAudit = await verifyDb.ChangeHistories.AsNoTracking()
            .Where(h => h.EntityType == "PlantingRow" && h.EntityId == rowId && h.Action == "Update")
            .OrderBy(h => h.ChangedAt)
            .FirstAsync();

        var expectedOldValues = JsonSerializer.Serialize(new { RowName = "Initial Row", RowLineGeometry = initialLineDto });
        var expectedNewValues = JsonSerializer.Serialize(new { RowName = "Updated Row One", RowLineGeometry = line2 });

        Assert.Multiple(() =>
        {
            Assert.That(putRes1.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(dto1.Id, Is.EqualTo(rowId));
            Assert.That(dto1.HasFarPositions, Is.False);
            Assert.That(dto1.FarPositions, Is.Empty);
            Assert.That(dto1.RowVersion, Is.Not.EqualTo(rv1));
            Assert.That(firstAudit.ChangedFields, Is.EqualTo("RowName,RowLineGeometry"));
            Assert.That(firstAudit.OldValues, Is.EqualTo(expectedOldValues));
            Assert.That(firstAudit.NewValues, Is.EqualTo(expectedNewValues));
            Assert.That(firstAudit.Reason, Is.Null);
            Assert.That(putRes2.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(dto2!.RowVersion, Is.Not.EqualTo(dto1.RowVersion));
        });
    }

    [Test]
    public async Task IT_PLR_017_UpdateRow_Strict2MetersAndToEvenRoundingAndPositionInvariance()
    {
        var (token, orchardId, zoneId, _) = await SetupOwnerOrchardAndZoneAsync();
        Guid rowRealId;
        string rowRealRv;
        Guid farPosId;
        Guid rowSeamId;
        string rowSeamRv;

        using (var seedScope = _factory.Services.CreateScope())
        {
            var seedDb = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var rowRealLegacyCode = "ROW-REAL-DIST";
            var rowReal = PlantingRow.Create(zoneId, "Real Dist Row", CreateNtsLineString(105.720000, 10.020000, 105.730000, 10.020000));
            var nearPos = PlantPosition.Create(rowReal.Id, 1, CreateNtsPoint(105.725000, 10.020010));
            var farPos = PlantPosition.Create(rowReal.Id, 2, CreateNtsPoint(105.725000, 10.020060));
            rowReal.AddPosition(nearPos);
            rowReal.AddPosition(farPos);

            var rowSeamLegacyCode = "ROW-SEAM-DIST";
            var rowSeam = PlantingRow.Create(zoneId, "Seam Dist Row", CreateNtsLineString(105.720000, 10.030000, 105.730000, 10.030000));
            for (var i = 0; i < 5; i++)
            {
                var sp = PlantPosition.Create(rowSeam.Id, i + 1, CreateNtsPoint(105.721 + (i * 0.001), 10.03001));
                rowSeam.AddPosition(sp);
            }

            await seedDb.PlantingRows.AddRangeAsync(rowReal, rowSeam);
            seedDb.Entry(rowReal).SetLegacyCatalogCode("RowCode", rowRealLegacyCode);
            seedDb.Entry(rowSeam).SetLegacyCatalogCode("RowCode", rowSeamLegacyCode);
            await seedDb.SaveChangesAsync();

            rowRealId = rowReal.Id;
            rowRealRv = RowVersionHelper.ToBase64(rowReal.RowVersion);
            farPosId = farPos.Id;
            rowSeamId = rowSeam.Id;
            rowSeamRv = RowVersionHelper.ToBase64(rowSeam.RowVersion);
        }

        using var ownerClient = CreateAuthorizedClient(token);

        // Part A: Real calculator
        using var realRes = await ownerClient.PutAsJsonAsync(
            $"/api/orchards/{orchardId}/zones/{zoneId}/rows/{rowRealId}",
            new UpdatePlantingRowRequest("Real Updated", CreateGeoJsonLineString(105.720000, 10.020000, 105.730000, 10.020000), rowRealRv));
        var realDto = await realRes.Content.ReadFromJsonAsync<UpdatePlantingRowResponse>(_jsonOptions);

        // Part B: Seam thresholds (2.0 excluded; 2.00004, 2.0001, 3.12345 -> 3.1234, 3.12355 -> 3.1236)
        UpdatePlantingRowResponse? seamDto;
        try
        {
            GeodeticDistanceCalculator.ComputeRunnerSeam = (_, positions, _, _, _) =>
            {
                var ordered = positions.OrderBy(static p => p.PositionCode).ToList();
                var list = new PlantPositionDistanceResult[ordered.Count];
                for (var i = 0; i < ordered.Count; i++)
                {
                    list[i] = GeodeticDistanceCalculator.CreatePositionResult(
                        ordered[i].PositionId,
                        ordered[i].PositionCode,
                        ordered[i].Coordinates,
                        _seamTestDistances[i]);
                }

                return Result.Success<IReadOnlyList<PlantPositionDistanceResult>>(list);
            };

            using var seamRes = await ownerClient.PutAsJsonAsync(
                $"/api/orchards/{orchardId}/zones/{zoneId}/rows/{rowSeamId}",
                new UpdatePlantingRowRequest("Seam Updated", CreateGeoJsonLineString(105.720000, 10.030000, 105.730000, 10.030000), rowSeamRv));
            Assert.That(seamRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            seamDto = await seamRes.Content.ReadFromJsonAsync<UpdatePlantingRowResponse>(_jsonOptions);
        }
        finally
        {
            GeodeticDistanceCalculator.ComputeRunnerSeam = null;
        }

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var positionsAfter = await verifyDb.PlantPositions.AsNoTracking().Where(p => p.PlantingRowId == rowRealId).ToListAsync();

        Assert.Multiple(() =>
        {
            Assert.That(realRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(realDto!.HasFarPositions, Is.True);
            Assert.That(realDto.FarPositions, Has.Count.EqualTo(1));
            Assert.That(realDto.FarPositions[0].PositionId, Is.EqualTo(farPosId));
            Assert.That(realDto.FarPositions[0].PositionCode, Is.EqualTo(2));
            Assert.That(realDto.FarPositions[0].DistanceMeters, Is.GreaterThan(2.0));
            Assert.That(positionsAfter, Has.Count.EqualTo(2));
            Assert.That(positionsAfter.Single(static p => p.PositionCode == 2).Coordinates.Y, Is.EqualTo(10.020060));

            Assert.That(seamDto!.HasFarPositions, Is.True);
            Assert.That(seamDto.FarPositions, Has.Count.EqualTo(4));
            Assert.That(seamDto.FarPositions.Any(static p => p.PositionCode == 1), Is.False);
            Assert.That(seamDto.FarPositions.Single(static p => p.PositionCode == 2).DistanceMeters, Is.EqualTo(2.0));
            Assert.That(seamDto.FarPositions.Single(static p => p.PositionCode == 3).DistanceMeters, Is.EqualTo(2.0001));
            Assert.That(seamDto.FarPositions.Single(static p => p.PositionCode == 4).DistanceMeters, Is.EqualTo(3.1234));
            Assert.That(seamDto.FarPositions.Single(static p => p.PositionCode == 5).DistanceMeters, Is.EqualTo(3.1236));
        });
    }

    [Test]
    public async Task IT_PLR_018_UpdateRow_FluentValidationAndOutsideZone_Return400WithoutMutation()
    {
        var (token, orchardId, zoneId, rowId, rv, _) = await SetupOwnerOrchardZoneAndRowAsync();
        using var ownerClient = CreateAuthorizedClient(token);
        var validLine = CreateGeoJsonLineString(105.72, 10.02, 105.74, 10.02);

        using var emptyNameRes = await ownerClient.PutAsJsonAsync($"/api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}", new UpdatePlantingRowRequest(string.Empty, validLine, rv));
        await AssertValidationProblemAsync(emptyNameRes, "rowName", PlantingRowValidationCodes.RowNameRequired);

        using var longNameRes = await ownerClient.PutAsJsonAsync($"/api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}", new UpdatePlantingRowRequest(new string('N', 101), validLine, rv));
        await AssertValidationProblemAsync(longNameRes, "rowName", PlantingRowValidationCodes.RowNameTooLong);

        using var nullLineRes = await ownerClient.PutAsJsonAsync($"/api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}", new { RowName = "Valid", RowLineGeometry = (GeoJsonLineString?)null, RowVersion = rv });
        await AssertValidationProblemAsync(nullLineRes, "rowLineGeometry", PlantingRowValidationCodes.RowLineGeometryRequired);

        using var invalidLineRes = await ownerClient.PutAsJsonAsync($"/api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}", new UpdatePlantingRowRequest("Valid", new GeoJsonLineString("Point", [[105.72, 10.02], [105.74, 10.02]]), rv));
        await AssertValidationProblemAsync(invalidLineRes, "rowLineGeometry", PlantingRowValidationCodes.RowLineGeometryInvalidFormat);

        using var emptyRvRes = await ownerClient.PutAsJsonAsync($"/api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}", new UpdatePlantingRowRequest("Valid", validLine, string.Empty));
        await AssertValidationProblemAsync(emptyRvRes, "rowVersion", PlantingRowValidationCodes.RowVersionRequired);

        using var wsRvRes = await ownerClient.PutAsJsonAsync($"/api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}", new UpdatePlantingRowRequest("Valid", validLine, "   "));
        await AssertValidationProblemAsync(wsRvRes, "rowVersion", PlantingRowValidationCodes.RowVersionRequired, PlantingRowValidationCodes.RowVersionInvalidFormat);

        using var badRvRes = await ownerClient.PutAsJsonAsync($"/api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}", new UpdatePlantingRowRequest("Valid", validLine, "invalid"));
        await AssertValidationProblemAsync(badRvRes, "rowVersion", PlantingRowValidationCodes.RowVersionInvalidFormat);

        using var shortRvRes = await ownerClient.PutAsJsonAsync($"/api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}", new UpdatePlantingRowRequest("Valid", validLine, "AAAAAA=="));
        await AssertValidationProblemAsync(shortRvRes, "rowVersion", PlantingRowValidationCodes.RowVersionInvalidFormat);

        using var outsideRes = await ownerClient.PutAsJsonAsync($"/api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}", new UpdatePlantingRowRequest("Outside", CreateGeoJsonLineString(105.76, 10.02, 105.78, 10.02), rv));
        await AssertProblemDetailsAsync(outsideRes, HttpStatusCode.BadRequest, PlantingRowErrors.NotWithinZonePolygon.Code);

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var rowAfter = await verifyDb.PlantingRows.AsNoTracking().FirstAsync(r => r.Id == rowId);
        var audits = await verifyDb.ChangeHistories.AsNoTracking().Where(h => h.EntityId == rowId).ToListAsync();

        Assert.Multiple(() =>
        {
            Assert.That(rowAfter.RowName, Is.EqualTo("Seeded Planting Row"));
            Assert.That(RowVersionHelper.ToBase64(rowAfter.RowVersion), Is.EqualTo(rv));
            Assert.That(audits, Is.Empty);
        });
    }

    [Test]
    public async Task IT_PLR_020_UpdateRow_DistanceCalculationFailure_Returns500ErrorCodeAndRollsBack()
    {
        var (token, orchardId, zoneId, _) = await SetupOwnerOrchardAndZoneAsync();
        Guid rowId;
        string rv;

        using (var seedScope = _factory.Services.CreateScope())
        {
            var seedDb = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var rowLegacyCode = "ROW-CALC-I1";
            var row = PlantingRow.Create(zoneId, "Original Name", CreateNtsLineString(105.72, 10.02, 105.74, 10.02));
            row.AddPosition(PlantPosition.Create(row.Id, 1, CreateNtsPoint(105.73, 10.02)));
            seedDb.PlantingRows.Add(row);
            seedDb.Entry(row).SetLegacyCatalogCode("RowCode", rowLegacyCode);
            await seedDb.SaveChangesAsync();
            rowId = row.Id;
            rv = RowVersionHelper.ToBase64(row.RowVersion);
        }

        using var ownerClient = CreateAuthorizedClient(token);
        try
        {
            GeodeticDistanceCalculator.ComputeRunnerSeam = (_, _, _, _, _) =>
                Result.Failure<IReadOnlyList<PlantPositionDistanceResult>>(PlantingRowErrors.DistanceCalculationFailed);

            using var response = await ownerClient.PutAsJsonAsync(
                $"/api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}",
                new UpdatePlantingRowRequest("Attempt Update", CreateGeoJsonLineString(105.72, 10.03, 105.74, 10.03), rv));
            await AssertProblemDetailsAsync(response, HttpStatusCode.InternalServerError, PlantingRowErrors.DistanceCalculationFailed.Code);
        }
        finally
        {
            GeodeticDistanceCalculator.ComputeRunnerSeam = null;
        }

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var rowAfter = await verifyDb.PlantingRows.AsNoTracking().FirstAsync(r => r.Id == rowId);
        var audits = await verifyDb.ChangeHistories.AsNoTracking().Where(h => h.EntityId == rowId && h.Action == "Update").ToListAsync();

        Assert.Multiple(() =>
        {
            Assert.That(rowAfter.RowName, Is.EqualTo("Original Name"));
            Assert.That(RowVersionHelper.ToBase64(rowAfter.RowVersion), Is.EqualTo(rv));
            Assert.That(audits, Is.Empty);
        });
    }

    [Test]
    public async Task IT_PLR_022_DeleteRow_CleanAndPostPutHistoryFlows_RemoveRowAndRecordDeleteAudit()
    {
        var (token, orchardId, zoneId, _) = await SetupOwnerOrchardAndZoneAsync();
        using var ownerClient = CreateAuthorizedClient(token);

        // Case A: Direct DB-seeded empty row (0 prior audits)
        Guid rowAId;
        string rvA;
        using (var seedScope = _factory.Services.CreateScope())
        {
            var seedDb = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var rowALegacyCode = "ROW-DEL-A";
            var rowA = PlantingRow.Create(zoneId, "Clean Row", CreateNtsLineString(105.72, 10.02, 105.74, 10.02));
            seedDb.PlantingRows.Add(rowA);
            seedDb.Entry(rowA).SetLegacyCatalogCode("RowCode", rowALegacyCode);
            await seedDb.SaveChangesAsync();
            rowAId = rowA.Id;
            rvA = RowVersionHelper.ToBase64(rowA.RowVersion);
        }

        using var delARes = await ownerClient.DeleteAsync(
            $"/api/orchards/{orchardId}/zones/{zoneId}/rows/{rowAId}?rowVersion={Uri.EscapeDataString(rvA)}");
        var delABody = await delARes.Content.ReadAsStringAsync();

        // Case B: Full POST -> PUT -> DELETE
        using var createBRes = await ownerClient.PostAsJsonAsync(
            $"/api/orchards/{orchardId}/zones/{zoneId}/rows",
            new CreatePlantingRowRequest("Initial B", CreateGeoJsonLineString(105.72, 10.03, 105.74, 10.03)));
        var createdB = await createBRes.Content.ReadFromJsonAsync<PlantingRowResponse>(_jsonOptions);

        using var updateBRes = await ownerClient.PutAsJsonAsync(
            $"/api/orchards/{orchardId}/zones/{zoneId}/rows/{createdB!.Id}",
            new UpdatePlantingRowRequest("Updated B", CreateGeoJsonLineString(105.72, 10.04, 105.74, 10.04), createdB.RowVersion));
        var updatedB = await updateBRes.Content.ReadFromJsonAsync<UpdatePlantingRowResponse>(_jsonOptions);

        using var delBRes = await ownerClient.DeleteAsync(
            $"/api/orchards/{orchardId}/zones/{zoneId}/rows/{createdB.Id}?rowVersion={Uri.EscapeDataString(updatedB!.RowVersion)}");
        var delBBody = await delBRes.Content.ReadAsStringAsync();

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var existsA = await verifyDb.PlantingRows.AsNoTracking().AnyAsync(r => r.Id == rowAId);
        var existsB = await verifyDb.PlantingRows.AsNoTracking().AnyAsync(r => r.Id == createdB.Id);
        var auditA = await verifyDb.ChangeHistories.AsNoTracking().SingleAsync(h => h.EntityType == "PlantingRow" && h.EntityId == rowAId && h.Action == "Delete");
        var auditsB = await verifyDb.ChangeHistories.AsNoTracking().Where(h => h.EntityType == "PlantingRow" && h.EntityId == createdB.Id).ToListAsync();
        var deleteAuditB = auditsB.Single(static h => h.Action == "Delete");

        Assert.Multiple(() =>
        {
            Assert.That(delARes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(string.IsNullOrWhiteSpace(delABody), Is.True);
            Assert.That(existsA, Is.False);
#if NAME_KEY_DROP
            Assert.That(auditA.ChangedFields, Is.EqualTo("RowName,RowLineGeometry"));
            using var oldA = JsonDocument.Parse(auditA.OldValues!);
            Assert.That(oldA.RootElement.GetProperty("RowName").GetString(), Is.EqualTo("Clean Row"));
            Assert.That(oldA.RootElement.TryGetProperty("RowCode", out _), Is.False);
#else
            Assert.That(auditA.ChangedFields, Is.EqualTo("RowCode,RowName,RowLineGeometry"));
            Assert.That(auditA.OldValues, Does.Contain("ROW-DEL-A"));
#endif
            Assert.That(auditA.NewValues, Is.Null);
            Assert.That(auditA.Reason, Is.Null);

            Assert.That(delBRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(string.IsNullOrWhiteSpace(delBBody), Is.True);
            Assert.That(existsB, Is.False);
            Assert.That(auditsB.Select(static h => h.Action), Is.EquivalentTo((string[])["Create", "Update", "Delete"]));
#if NAME_KEY_DROP
            Assert.That(deleteAuditB.ChangedFields, Is.EqualTo("RowName,RowLineGeometry"));
            using var oldB = JsonDocument.Parse(deleteAuditB.OldValues!);
            Assert.That(oldB.RootElement.TryGetProperty("RowCode", out _), Is.False);
#else
            Assert.That(deleteAuditB.ChangedFields, Is.EqualTo("RowCode,RowName,RowLineGeometry"));
#endif
            Assert.That(deleteAuditB.OldValues, Does.Contain("Updated B"));
            Assert.That(deleteAuditB.NewValues, Is.Null);
            Assert.That(deleteAuditB.Reason, Is.Null);
        });
    }

    [Test]
    public async Task IT_PLR_023_DeleteRow_MissingWhitespaceAndInvalidRowVersion_ReturnExactValidationCodes()
    {
        var (token, orchardId, zoneId, rowId, _, _) = await SetupOwnerOrchardZoneAndRowAsync();
        using var ownerClient = CreateAuthorizedClient(token);

        using var noQueryRes = await ownerClient.DeleteAsync($"/api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}");
        await AssertValidationProblemAsync(noQueryRes, "rowVersion", PlantingRowValidationCodes.RowVersionRequired);

        using var emptyQueryRes = await ownerClient.DeleteAsync($"/api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}?rowVersion=");
        await AssertValidationProblemAsync(emptyQueryRes, "rowVersion", PlantingRowValidationCodes.RowVersionRequired);

        using var wsQueryRes = await ownerClient.DeleteAsync($"/api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}?rowVersion={Uri.EscapeDataString("   ")}");
        await AssertValidationProblemAsync(wsQueryRes, "rowVersion", PlantingRowValidationCodes.RowVersionRequired);

        using var badBase64Res = await ownerClient.DeleteAsync($"/api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}?rowVersion=not-base64");
        await AssertValidationProblemAsync(badBase64Res, "rowVersion", PlantingRowValidationCodes.RowVersionInvalidFormat);

        using var shortBase64Res = await ownerClient.DeleteAsync($"/api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}?rowVersion=AAAAAA%3D%3D");
        await AssertValidationProblemAsync(shortBase64Res, "rowVersion", PlantingRowValidationCodes.RowVersionInvalidFormat);

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await verifyDb.PlantingRows.AsNoTracking().AnyAsync(r => r.Id == rowId), Is.True);
    }

    [Test]
    public async Task IT_PLR_026_DeleteRow_LinkedToInspectionTaskOrFinding_SoftDeletesAndPreservesHistory()
    {
        var (token, orchardId, zoneId, _) = await SetupOwnerOrchardAndZoneAsync();
        Guid rowInspectionId;
        string rvInspection;
        Guid rowCareTaskId;
        string rvCareTask;
        Guid rowFindingId;
        string rvFinding;

        using (var seedScope = _factory.Services.CreateScope())
        {
            var seedDb = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zone = await seedDb.Zones.FirstAsync(z => z.Id == zoneId);
            var today = PlantSpatialSeeder.VietnamToday();

            var rInsp = PlantingRow.Create(zoneId, "Inspection Linked", CreateNtsLineString(105.72, 10.02, 105.74, 10.02));
            var rTask = PlantingRow.Create(zoneId, "Task Linked", CreateNtsLineString(105.72, 10.03, 105.74, 10.03));
            var rFind = PlantingRow.Create(zoneId, "Finding Linked", CreateNtsLineString(105.72, 10.04, 105.74, 10.04));
            await seedDb.PlantingRows.AddRangeAsync(rInsp, rTask, rFind);
#if !NAME_KEY_DROP
            seedDb.Entry(rFind).Property<string>("RowCode").CurrentValue = "ROW-HIST-FIND";
            seedDb.Entry(rInsp).Property<string>("RowCode").CurrentValue = "ROW-HIST-INSP";
            seedDb.Entry(rTask).Property<string>("RowCode").CurrentValue = "ROW-HIST-TASK";
#endif

            var insp = InspectionResult.Create(orchardId, today, InspectionScope.Row, InspectionOutcome.NoAbnormality, today,
                targetRowId: rInsp.Id, targetRow: rInsp, targetRowZone: zone);
            Assert.That(insp.IsSuccess, Is.True);
            seedDb.InspectionResults.Add(insp.Value);

            var fruit = FruitType.Create($"Fruit {Guid.NewGuid():N}");
            var variety = Variety.Create(fruit.Id, "Cam Sanh");
            var lifecycle = VarietyLifecycle.Create(orchardId, variety.Id, today, 1).Value;
            var lifecycleStage = lifecycle.AddLifecycleStage(10, "Productive").Value;
            var seasonalStage = lifecycleStage.AddSeasonalStage(10, "Flowering").Value;
            var season = CropSeason.Create(zone.Id, variety.Id, lifecycleStage.Id, lifecycle.Id, seasonalStage.Id, "Season 2026", today, baselineLifecycle: lifecycle, zone: zone).Value;
            var stage = season.AddStage(seasonalStage.Id, 10, "Stage 1", today.AddDays(30)).Value;
            var careTask = CareTask.CreateRoutine(orchardId, season.Id, stage.Id, CareTaskTargetScope.Row, today,
                cropSeason: season, cropSeasonStage: stage, targetRowId: rTask.Id, targetRow: rTask, targetRowZone: zone);
            Assert.That(careTask.IsSuccess, Is.True);
            seedDb.FruitTypes.Add(fruit);
            seedDb.Varieties.Add(variety);
#if !NAME_KEY_DROP
            var suffix = Guid.NewGuid().ToString("N")[..8];
            seedDb.Entry(fruit).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT{suffix}");
            seedDb.Entry(variety).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VR{suffix}");
#endif
            seedDb.VarietyLifecycles.Add(lifecycle);
            seedDb.CropSeasons.Add(season);
            seedDb.CareTasks.Add(careTask.Value);

            var finding = Finding.Create(orchardId, today, InspectionScope.Row, "Aphids on row.",
                affectedRowId: rFind.Id, affectedRow: rFind, affectedRowZone: zone);
            Assert.That(finding.IsSuccess, Is.True);
            seedDb.Findings.Add(finding.Value);

            await seedDb.SaveChangesAsync();

            rowInspectionId = rInsp.Id;
            rvInspection = RowVersionHelper.ToBase64(rInsp.RowVersion);
            rowCareTaskId = rTask.Id;
            rvCareTask = RowVersionHelper.ToBase64(rTask.RowVersion);
            rowFindingId = rFind.Id;
            rvFinding = RowVersionHelper.ToBase64(rFind.RowVersion);
        }

        using var ownerClient = CreateAuthorizedClient(token);

        foreach (var (targetId, targetRv) in ((Guid, string)[])[(rowInspectionId, rvInspection), (rowCareTaskId, rvCareTask), (rowFindingId, rvFinding)])
        {
            using var delRes = await ownerClient.DeleteAsync(
                $"/api/orchards/{orchardId}/zones/{zoneId}/rows/{targetId}?rowVersion={Uri.EscapeDataString(targetRv)}");
            Assert.That(delRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var activeCount = await verifyDb.PlantingRows.AsNoTracking()
            .CountAsync(r => r.Id == rowInspectionId || r.Id == rowCareTaskId || r.Id == rowFindingId);
        var softDeletedCount = await verifyDb.PlantingRows.IgnoreQueryFilters().AsNoTracking()
            .CountAsync(r => r.IsDeleted && (r.Id == rowInspectionId || r.Id == rowCareTaskId || r.Id == rowFindingId));
        var deleteAudits = await verifyDb.ChangeHistories.AsNoTracking()
            .CountAsync(h => h.Action == "Delete" && (h.EntityId == rowInspectionId || h.EntityId == rowCareTaskId || h.EntityId == rowFindingId));

        Assert.Multiple(() =>
        {
            Assert.That(activeCount, Is.EqualTo(0));
            Assert.That(softDeletedCount, Is.EqualTo(3));
            Assert.That(deleteAudits, Is.EqualTo(3));
        });
    }

    [Test]
    public async Task IT_PLR_027_ConcurrentRowOperations_SerializeViaAppLockAndEmitExactConflictCodes()
    {
        // Part A: Zone shrink vs CreateRow serialization
        var (token1, orchard1Id, zone1Id, _) = await SetupOwnerOrchardAndZoneAsync();
        string zone1Rv;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            zone1Rv = RowVersionHelper.ToBase64((await db.Zones.AsNoTracking().FirstAsync(z => z.Id == zone1Id)).RowVersion);
        }

        using var op1AcquiredSem = new SemaphoreSlim(0, 1);
        using var op2EnteringSem = new SemaphoreSlim(0, 1);
        using var releaseOp1Sem = new SemaphoreSlim(0, 1);
        var opCounter = 0;
        var op1Holding = true;
        var op2AcquiredWhileOp1Holding = false;

        await using (var lockFactory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<ISpatialTransactionManager>();
                services.AddScoped<ISpatialTransactionManager>(sp =>
                {
                    var inner = new SpatialTransactionManager(sp.GetRequiredService<ApplicationDbContext>());
                    return new SerializingProbeSpatialTransactionManager(
                        inner,
                        onBeforeBegin: () =>
                        {
                            if (Interlocked.Increment(ref opCounter) == 2)
                            {
                                op2EnteringSem.Release();
                            }
                        },
                        onAfterLock: async () =>
                        {
                            if (opCounter == 1)
                            {
                                op1AcquiredSem.Release();
                                await releaseOp1Sem.WaitAsync(TimeSpan.FromSeconds(10));
                            }
                            else if (op1Holding)
                            {
                                op2AcquiredWhileOp1Holding = true;
                            }
                        });
                });
            })))
        using (var lockClient = CreateAuthorizedClient(lockFactory, token1))
        {
            Task<HttpResponseMessage>? shrinkTask = null;
            Task<HttpResponseMessage>? rowTask = null;
            try
            {
                shrinkTask = lockClient.PutAsJsonAsync(
                    $"/api/orchards/{orchard1Id}/zones/{zone1Id}",
                    new UpdateZoneRequest("Shrunk West", CreateGeoJsonPolygon(105.71, 10.01, 105.73, 10.05), zone1Rv));

                Assert.That(await op1AcquiredSem.WaitAsync(TimeSpan.FromSeconds(10)), Is.True);

                rowTask = lockClient.PostAsJsonAsync(
                    $"/api/orchards/{orchard1Id}/zones/{zone1Id}/rows",
                    new CreatePlantingRowRequest("Phantom", CreateGeoJsonLineString(105.735, 10.02, 105.745, 10.02)));

                Assert.That(await op2EnteringSem.WaitAsync(TimeSpan.FromSeconds(10)), Is.True);
                op1Holding = false;
                releaseOp1Sem.Release();

                using var shrinkRes = await shrinkTask;
                using var rowRes = await rowTask;
                Assert.That(shrinkRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
                await AssertProblemDetailsAsync(rowRes, HttpStatusCode.BadRequest, PlantingRowErrors.NotWithinZonePolygon.Code);
                Assert.That(op2AcquiredWhileOp1Holding, Is.False);
            }
            finally
            {
                op1Holding = false;
                try { releaseOp1Sem.Release(); } catch (SemaphoreFullException) { }
                if (shrinkTask is not null) { try { (await shrinkTask).Dispose(); } catch { } }
                if (rowTask is not null) { try { (await rowTask).Dispose(); } catch { } }
            }
        }

        // Part B: The retired input cannot make two independently allocated codes collide.
        var (token2, orchard2Id, zone2Id, _) = await SetupOwnerOrchardAndZoneAsync();
        using (var c1 = CreateAuthorizedClient(token2))
        using (var c2 = CreateAuthorizedClient(token2))
        {
            const string obsoleteCode = "ROW-RACE";
            var rowsRoute = $"/api/orchards/{orchard2Id}/zones/{zone2Id}/rows";
            var p1 = c1.PostAsJsonAsync(rowsRoute, new { RowCode = obsoleteCode, RowName = "Race 1", RowLineGeometry = CreateGeoJsonLineString(105.72, 10.02, 105.74, 10.02) });
            var p2 = c2.PostAsJsonAsync(rowsRoute, new { RowCode = obsoleteCode, RowName = "Race 2", RowLineGeometry = CreateGeoJsonLineString(105.72, 10.03, 105.74, 10.03) });
            var responses = await Task.WhenAll(p1, p2);
            try
            {
                var createdIds = new List<Guid>();
                foreach (var response in responses)
                {
                    Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
                    using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                    Assert.That(json.RootElement.TryGetProperty("rowCode", out _), Is.False);
                    createdIds.Add(json.RootElement.GetProperty("id").GetGuid());
                }

                using var scope = _factory.Services.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
#if NAME_KEY_DROP
                var savedRows = await db.PlantingRows.Where(row => row.ZoneId == zone2Id && createdIds.Contains(row.Id)).ToListAsync();
                Assert.That(savedRows.Select(row => row.Id), Is.EquivalentTo(createdIds));
                foreach (var row in savedRows)
                {
                    db.Entry(row).AssertV1NameKey(row.RowName);
                }
#else
                var codes = await db.PlantingRows.Where(row => row.ZoneId == zone2Id && createdIds.Contains(row.Id))
                    .Select(row => EF.Property<string>(row, "RowCode")).ToListAsync();
                Assert.That(codes, Has.Count.EqualTo(2));
                Assert.That(codes, Is.Unique.And.None.EqualTo(obsoleteCode));
#endif
                var audits = await db.ChangeHistories.Where(history => history.EntityType == "PlantingRow" &&
                    history.Action == "Create" && createdIds.Contains(history.EntityId)).Select(history => history.EntityId).ToListAsync();
                Assert.That(audits, Is.EquivalentTo(createdIds));
            }
            finally
            {
                foreach (var r in responses)
                {
                    r.Dispose();
                }
            }
        }

        // Part C: Concurrent same RowVersion PUT /rows/{id} -> 200 + 409 Common.ConcurrencyConflict
        var (token3, orchard3Id, zone3Id, row3Id, row3Rv, _) = await SetupOwnerOrchardZoneAndRowAsync();
        using (var c1 = CreateAuthorizedClient(token3))
        using (var c2 = CreateAuthorizedClient(token3))
        {
            var line = CreateGeoJsonLineString(105.72, 10.02, 105.74, 10.02);
            var u1 = c1.PutAsJsonAsync($"/api/orchards/{orchard3Id}/zones/{zone3Id}/rows/{row3Id}", new UpdatePlantingRowRequest("R1", line, row3Rv));
            var u2 = c2.PutAsJsonAsync($"/api/orchards/{orchard3Id}/zones/{zone3Id}/rows/{row3Id}", new UpdatePlantingRowRequest("R2", line, row3Rv));
            var responses = await Task.WhenAll(u1, u2);
            try
            {
                var ok = responses.Single(static r => r.StatusCode == HttpStatusCode.OK);
                var conflict = responses.Single(static r => r.StatusCode == HttpStatusCode.Conflict);
                Assert.That(ok.StatusCode, Is.EqualTo(HttpStatusCode.OK));
                await AssertProblemDetailsAsync(conflict, HttpStatusCode.Conflict, CommonErrors.ConcurrencyConflict.Code);
            }
            finally
            {
                foreach (var r in responses)
                {
                    r.Dispose();
                }
            }
        }
    }

    [Test]
    public async Task IT_PLR_028_RowSpatialLockTimeoutAndCommitFault_Return409And500WithCleanRollback()
    {
        // Part A: External lock hold triggers sp_getapplock timeout -> 409 Common.ConcurrencyConflict on POST / PUT / DELETE
        var (token1, orchard1Id, zone1Id, row1Id, row1Rv, _) = await SetupOwnerOrchardZoneAndRowAsync();
        using var client1 = CreateAuthorizedClient(token1);

        using (var holdScope = _factory.Services.CreateScope())
        {
            var txManager = holdScope.ServiceProvider.GetRequiredService<ISpatialTransactionManager>();
            await using var heldLock = await txManager.BeginSpatialTransactionAsync(orchard1Id);
            Assert.That(heldLock.IsAcquired, Is.True);

            using var postTimeoutRes = await client1.PostAsJsonAsync(
                $"/api/orchards/{orchard1Id}/zones/{zone1Id}/rows",
                new CreatePlantingRowRequest("Timeout Row", CreateGeoJsonLineString(105.72, 10.02, 105.74, 10.02)));
            await AssertProblemDetailsAsync(postTimeoutRes, HttpStatusCode.Conflict, CommonErrors.ConcurrencyConflict.Code);

            using var putTimeoutRes = await client1.PutAsJsonAsync(
                $"/api/orchards/{orchard1Id}/zones/{zone1Id}/rows/{row1Id}",
                new UpdatePlantingRowRequest("Timeout Put", CreateGeoJsonLineString(105.72, 10.03, 105.74, 10.03), row1Rv));
            await AssertProblemDetailsAsync(putTimeoutRes, HttpStatusCode.Conflict, CommonErrors.ConcurrencyConflict.Code);

            using var delTimeoutRes = await client1.DeleteAsync(
                $"/api/orchards/{orchard1Id}/zones/{zone1Id}/rows/{row1Id}?rowVersion={Uri.EscapeDataString(row1Rv)}");
            await AssertProblemDetailsAsync(delTimeoutRes, HttpStatusCode.Conflict, CommonErrors.ConcurrencyConflict.Code);

            await heldLock.CommitAsync();
        }

        // Part B: Commit fault hook -> 500 Common.UnexpectedError, full rollback, and released advisory lock
        var (token2, orchard2Id, zone2Id, _) = await SetupOwnerOrchardAndZoneAsync();
        await using (var faultFactory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<ISpatialTransactionManager>();
                services.AddScoped<ISpatialTransactionManager>(static sp =>
                    new CommitFaultSpatialTransactionManager(
                        new SpatialTransactionManager(sp.GetRequiredService<ApplicationDbContext>())));
            })))
        using (var faultClient = CreateAuthorizedClient(faultFactory, token2))
        {
            using var faultRes = await faultClient.PostAsJsonAsync(
                $"/api/orchards/{orchard2Id}/zones/{zone2Id}/rows",
                new CreatePlantingRowRequest("Commit Fault Row", CreateGeoJsonLineString(105.72, 10.02, 105.74, 10.02)));
            await AssertProblemDetailsAsync(faultRes, HttpStatusCode.InternalServerError, "Common.UnexpectedError");
        }

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
#if NAME_KEY_DROP
        var rowExists = await verifyDb.PlantingRows.AsNoTracking().AnyAsync(r => r.ZoneId == zone2Id && r.RowName == "Commit Fault Row");
        var auditExists = await verifyDb.ChangeHistories.AsNoTracking()
            .AnyAsync(h => h.EntityType == "PlantingRow" && h.NewValues != null && h.NewValues.Contains("Commit Fault Row"));
#else
        var rowExists = await verifyDb.PlantingRows.AsNoTracking().AnyAsync(r => r.ZoneId == zone2Id && EF.Property<string>(r, "RowCode") == "ROW-COMMIT-FAULT");
        var auditExists = await verifyDb.ChangeHistories.AsNoTracking()
            .AnyAsync(h => h.EntityType == "PlantingRow" && h.NewValues != null && h.NewValues.Contains("ROW-COMMIT-FAULT"));
#endif
        var verifyTxManager = verifyScope.ServiceProvider.GetRequiredService<ISpatialTransactionManager>();
        await using var lockProbe = await verifyTxManager.BeginSpatialTransactionAsync(orchard2Id);

        Assert.Multiple(() =>
        {
            Assert.That(rowExists, Is.False);
            Assert.That(auditExists, Is.False);
            Assert.That(lockProbe.IsAcquired, Is.True);
        });
    }

    // -------------------------------------------------------------------------
    // 4. Orchard Search (IT-SRC-001, 005, 012, 016, 022)
    // -------------------------------------------------------------------------

    [Test]
    public async Task IT_SRC_001_Search_BySearchTermZoneAndRow_ReturnsMatchingObjectsAndEmptyTruncatedTypes()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, ownerId);

        using var ownerClient = CreateAuthorizedClient(token);
        using var response = await ownerClient.GetAsync("/api/orchardmap/search?searchTerm=1&objectTypes=Zone&objectTypes=Row");
        var body = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/json"));

            var zones = root.GetProperty("zones").EnumerateArray().ToList();
            Assert.That(zones, Has.Count.EqualTo(1));
            Assert.That(zones[0].GetProperty("id").GetGuid(), Is.EqualTo(seeded.ZoneId));
            Assert.That(zones[0].GetProperty("zoneName").GetString(), Is.EqualTo("Zone 1"));
            Assert.That(zones[0].TryGetProperty("zoneCode", out _), Is.False);
            Assert.That(zones[0].GetProperty("polygon").GetProperty("type").GetString(), Is.EqualTo("Polygon"));

            var rows = root.GetProperty("rows").EnumerateArray().ToList();
            Assert.That(rows, Has.Count.EqualTo(1));
            Assert.That(rows[0].GetProperty("id").GetGuid(), Is.EqualTo(seeded.RowId));
            Assert.That(rows[0].GetProperty("rowName").GetString(), Is.EqualTo("Row 1"));
            Assert.That(rows[0].GetProperty("zoneId").GetGuid(), Is.EqualTo(seeded.ZoneId));
            Assert.That(rows[0].GetProperty("zoneName").GetString(), Is.EqualTo("Zone 1"));
            Assert.That(rows[0].TryGetProperty("rowCode", out _), Is.False);
            Assert.That(rows[0].TryGetProperty("zoneCode", out _), Is.False);
            Assert.That(rows[0].GetProperty("line").GetProperty("type").GetString(), Is.EqualTo("LineString"));

            Assert.That(root.GetProperty("positions").GetArrayLength(), Is.EqualTo(0));
            Assert.That(root.GetProperty("plants").GetArrayLength(), Is.EqualTo(0));
            Assert.That(root.GetProperty("truncatedTypes").GetArrayLength(), Is.EqualTo(0));
        });
    }

    [Test]
    public async Task IT_SRC_005_Search_LifecycleStatusAndMultiPositionActiveOnlyCurrentPlantProjection()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        Guid zoneId;
        Guid activePlantId;

        using (var seedScope = _factory.Services.CreateScope())
        {
            var seedDb = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var today = PlantSpatialSeeder.VietnamToday();
            var suffix = Guid.NewGuid().ToString("N")[..8];

            var orchard = MemberOrchard.Create($"Orchard {suffix}", "Ben Tre", ownerId: ownerId);
            orchard.UpdateBoundary(CreateNtsPolygon(106.0, 10.0, 106.5, 10.5));
            var fruitType = FruitType.Create($"Fruit {Guid.NewGuid():N}");
            var variety = Variety.Create(fruitType.Id, "Cam Sanh");
            var zone = Zone.Create(orchard.Id, "Zone 1", CreateNtsPolygon(106.1, 10.1, 106.3, 10.3));
            var row = PlantingRow.Create(zone.Id, "Row 1", CreateNtsLineString(106.12, 10.12, 106.28, 10.28));

            var pos1 = PlantPosition.Create(row.Id, 1, CreateNtsPoint(106.15, 10.15));
            var pos2 = PlantPosition.Create(row.Id, 2, CreateNtsPoint(106.18, 10.18));
            var pos3 = PlantPosition.Create(row.Id, 3, CreateNtsPoint(106.21, 10.21));

            var plant1Res = Plant.Create(pos1.Id, variety.Id, today.AddDays(-30), today);
            var plant2Res = Plant.Create(pos2.Id, variety.Id, today.AddDays(-30), today);
            var plant3Res = Plant.Create(pos3.Id, variety.Id, today.AddDays(-30), today);
            Assert.Multiple(() =>
            {
                Assert.That(plant1Res.IsSuccess, Is.True);
                Assert.That(plant2Res.IsSuccess, Is.True);
                Assert.That(plant3Res.IsSuccess, Is.True);
            });

            var plant1 = plant1Res.Value;
            var plant2 = plant2Res.Value;
            var end2Res = plant2.EndPlant(PlantLifecycleStatus.Removed, today.AddDays(-5), "Ended 2.", today);
            var plant3 = plant3Res.Value;
            var end3Res = plant3.EndPlant(PlantLifecycleStatus.Dead, today.AddDays(-3), "Ended 3.", today);
            Assert.Multiple(() =>
            {
                Assert.That(end2Res.IsSuccess, Is.True);
                Assert.That(end3Res.IsSuccess, Is.True);
            });

            seedDb.MemberOrchards.Add(orchard);
            seedDb.FruitTypes.Add(fruitType);
            seedDb.Varieties.Add(variety);
            seedDb.Zones.Add(zone);
            seedDb.PlantingRows.Add(row);
#if !NAME_KEY_DROP
            seedDb.Entry(orchard).Property<string>("OrchardCode").CurrentValue = LegacyCatalogCode.Normalize($"ORC_{suffix}");
            seedDb.Entry(fruitType).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT{suffix}");
            seedDb.Entry(variety).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VR{suffix}");
            seedDb.Entry(zone).Property<string>("ZoneCode").CurrentValue = "ZN-01";
            seedDb.Entry(row).Property<string>("RowCode").CurrentValue = "ROW-01";
#endif
            await seedDb.PlantPositions.AddRangeAsync(pos1, pos2, pos3);
            await seedDb.Plants.AddRangeAsync(plant1, plant2, plant3);
            await seedDb.SaveChangesAsync();

            zoneId = zone.Id;
            activePlantId = plant1.Id;
        }

        using var ownerClient = CreateAuthorizedClient(token);

        using var activeOnlyRes = await ownerClient.GetAsync("/api/orchardmap/search?lifecycleStatuses=Active");
        using var activeDoc = JsonDocument.Parse(await activeOnlyRes.Content.ReadAsStringAsync());

        using var activeAndRemovedRes = await ownerClient.GetAsync("/api/orchardmap/search?lifecycleStatuses=Active&lifecycleStatuses=Removed");
        using var activeRemovedDoc = JsonDocument.Parse(await activeAndRemovedRes.Content.ReadAsStringAsync());

        using var positionsRes = await ownerClient.GetAsync($"/api/orchardmap/search?zoneId={zoneId}&objectTypes=Position");
        using var positionsDoc = JsonDocument.Parse(await positionsRes.Content.ReadAsStringAsync());

        Assert.Multiple(() =>
        {
            Assert.That(activeOnlyRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            var activePlants = activeDoc.RootElement.GetProperty("plants").EnumerateArray().ToList();
            Assert.That(activePlants, Has.Count.EqualTo(1));
            Assert.That(activePlants[0].GetProperty("id").GetGuid(), Is.EqualTo(activePlantId));
            Assert.That(activeDoc.RootElement.GetProperty("positions").GetArrayLength(), Is.EqualTo(0));

            Assert.That(activeAndRemovedRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            var mixedPlants = activeRemovedDoc.RootElement.GetProperty("plants").EnumerateArray().ToList();
            Assert.That(mixedPlants, Has.Count.EqualTo(2));
            Assert.That(mixedPlants.Count(static p => p.GetProperty("lifecycleStatus").GetString() == "Removed"), Is.EqualTo(1));
            Assert.That(activeRemovedDoc.RootElement.GetProperty("positions").GetArrayLength(), Is.EqualTo(0));

            Assert.That(positionsRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            var positions = positionsDoc.RootElement.GetProperty("positions").EnumerateArray().ToList();
            Assert.That(positions, Has.Count.EqualTo(3));

            var pos1Dto = positions.Single(static p => p.GetProperty("positionCode").GetInt32() == 1);
            var pos2Dto = positions.Single(static p => p.GetProperty("positionCode").GetInt32() == 2);
            var pos3Dto = positions.Single(static p => p.GetProperty("positionCode").GetInt32() == 3);

            Assert.That(pos1Dto.GetProperty("currentPlant").ValueKind, Is.EqualTo(JsonValueKind.Object));
            Assert.That(pos1Dto.GetProperty("currentPlant").GetProperty("id").GetGuid(), Is.EqualTo(activePlantId));
            Assert.That(pos2Dto.GetProperty("currentPlant").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(pos3Dto.GetProperty("currentPlant").ValueKind, Is.EqualTo(JsonValueKind.Null));
        });
    }

    [Test]
    public async Task IT_SRC_012_Search_VariedValidQueries_AreIdempotentAndReadOnlyAcross8Tables()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, ownerId);
        await PlantSpatialSeeder.SeedOpenCorrectiveTaskAsync(_factory.Services, seeded);

        Guid zoneId;
        Guid rowId;
        using (var seedScope = _factory.Services.CreateScope())
        {
            var seedDb = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var row = await seedDb.PlantingRows.AsNoTracking().FirstAsync(r => r.Positions.Any(p => p.Id == seeded.PositionId));
            rowId = row.Id;
            zoneId = row.ZoneId;

            seedDb.ChangeHistories.Add(ChangeHistory.Create(
                "MemberOrchard",
                seeded.OrchardId,
                "Update",
                "Boundary",
                null,
                "{}",
                null,
                ownerId,
                ActorType.User,
                DateTimeOffset.UtcNow));
            await seedDb.SaveChangesAsync();
        }

        var preSnapshot = await Capture8TableSnapshotAsync(seeded.OrchardId);

        var observer = new ReadOnlySqlWriteObserver();
        await using var observedFactory = CreateFactoryWithInterceptor(observer);
        using var observedClient = CreateAuthorizedClient(observedFactory, token);
        observer.Reset();

        using var resA = await observedClient.GetAsync("/api/orchardmap/search?searchTerm=ROW");
        var bodyA = await resA.Content.ReadAsStringAsync();

        using var resB = await observedClient.GetAsync("/api/orchardmap/search?searchTerm=ROW");
        var bodyB = await resB.Content.ReadAsStringAsync();

        string[] queries =
        [
            $"/api/orchardmap/search?zoneId={zoneId}",
            $"/api/orchardmap/search?rowId={rowId}&objectTypes=Position",
            $"/api/orchardmap/search?varietyId={seeded.VarietyId}&lifecycleStatuses=Active",
            "/api/orchardmap/search?searchTerm=XYZ123",
            "/api/orchardmap/search?searchTerm=01&objectTypes=Zone&objectTypes=Row"
        ];

        foreach (var q in queries)
        {
            using var qRes = await observedClient.GetAsync(q);
            Assert.That(qRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }

        var postSnapshot = await Capture8TableSnapshotAsync(seeded.OrchardId);

        Assert.Multiple(() =>
        {
            Assert.That(resA.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(resB.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(bodyB, Is.EqualTo(bodyA));
            Assert.That(observer.WriteCommands, Is.Empty);
            Assert.That(postSnapshot, Is.EqualTo(preSnapshot));
        });
    }

    [Test]
    public async Task IT_SRC_016_Search_AnonymousAdminCoopRepAndSyntheticNonOwner_Return401And403()
    {
        // (a) Anonymous -> 401
        using var anonRes = await _client.GetAsync("/api/orchardmap/search?searchTerm=ROW");
        await AssertProblemDetailsAsync(anonRes, HttpStatusCode.Unauthorized, "Auth.Unauthorized");

        // (b) Admin token -> 403
        var adminToken = await _client.GetAdminTokenAsync(_factory);
        using (var adminClient = CreateAuthorizedClient(adminToken))
        {
            using var adminRes = await adminClient.GetAsync("/api/orchardmap/search?searchTerm=ROW");
            await AssertProblemDetailsAsync(adminRes, HttpStatusCode.Forbidden, "Auth.Forbidden");
        }

        // (c) Real CooperativeRepresentative user -> 403
        var (coopToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        using (var coopClient = CreateAuthorizedClient(coopToken))
        {
            using var coopRes = await coopClient.GetAsync("/api/orchardmap/search?searchTerm=ROW");
            await AssertProblemDetailsAsync(coopRes, HttpStatusCode.Forbidden, "Auth.Forbidden");
        }

        // (d) Synthetic non-owner principal via in-process AuthenticationHandler -> 403
        await using var syntheticFactory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
            {
                services.AddAuthentication(options =>
                {
                    options.DefaultAuthenticateScheme = SyntheticNonOwnerAuthHandler.SchemeName;
                    options.DefaultChallengeScheme = SyntheticNonOwnerAuthHandler.SchemeName;
                    options.DefaultForbidScheme = SyntheticNonOwnerAuthHandler.SchemeName;
                }).AddScheme<AuthenticationSchemeOptions, SyntheticNonOwnerAuthHandler>(
                    SyntheticNonOwnerAuthHandler.SchemeName,
                    _ => { });
            }));
        using var syntheticClient = syntheticFactory.CreateClient();
        using var syntheticRes = await syntheticClient.GetAsync("/api/orchardmap/search?searchTerm=ROW");
        await AssertProblemDetailsAsync(syntheticRes, HttpStatusCode.Forbidden, "Auth.Forbidden");
    }

    [Test]
    public async Task IT_SRC_022_Search_OpenApiSpec_DeclaresOperationId200SchemaRefAndErrorMappings()
    {
        using var diskDoc = await LoadDiskOpenApiDocumentAsync();
        using var inMemRes = await _client.GetAsync("/openapi/v1.json");
        Assert.That(inMemRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var inMemDoc = JsonDocument.Parse(await inMemRes.Content.ReadAsStringAsync());

        foreach (var root in (JsonElement[])[diskDoc.RootElement, inMemDoc.RootElement])
        {
            var getOp = root.GetProperty("paths").GetProperty("/api/orchardmap/search").GetProperty("get");
            var responses = getOp.GetProperty("responses");
            var okSchemaRef = responses.GetProperty("200")
                .GetProperty("content")
                .GetProperty("application/json")
                .GetProperty("schema")
                .GetProperty("$ref")
                .GetString();

            Assert.Multiple(() =>
            {
                Assert.That(getOp.GetProperty("operationId").GetString(), Is.EqualTo("OrchardMap_Search"));
                Assert.That(okSchemaRef, Is.EqualTo("#/components/schemas/MapSearchResultResponse"));

                foreach (var (status, expectedCode) in _expectedSearch4xxOracle)
                {
                    var errResp = responses.GetProperty(status);
                    var pdRef = errResp.GetProperty("content").GetProperty("application/problem+json").GetProperty("schema").GetProperty("$ref").GetString();
                    var errorCodes = errResp.GetProperty("x-error-codes").EnumerateArray().Select(static e => e.GetProperty("code").GetString()).ToList();

                    Assert.That(pdRef, Is.EqualTo("#/components/schemas/ProblemDetails"));
                    Assert.That(errorCodes, Does.Contain(expectedCode));
                }
            });
        }
    }

    // -------------------------------------------------------------------------
    // Helpers, Snapshot & Interceptors
    // -------------------------------------------------------------------------

    private sealed record EightTableSnapshot(
        string OrchardToken,
        string ZonesSignature,
        string RowsSignature,
        string PositionsSignature,
        string PlantsSignature,
        string CareTasksSignature,
        string FindingsSignature,
        string HistoriesSignature,
        int GlobalOrchards,
        int GlobalZones,
        int GlobalRows,
        int GlobalPositions,
        int GlobalPlants,
        int GlobalCareTasks,
        int GlobalFindings,
        int GlobalHistories);

    private async Task<EightTableSnapshot> Capture8TableSnapshotAsync(Guid orchardId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var orchard = await db.MemberOrchards.AsNoTracking().SingleAsync(o => o.Id == orchardId);
        var zones = await db.Zones.AsNoTracking().Where(z => z.MemberOrchardId == orchardId).OrderBy(z => z.Id).Select(z => new { z.Id, Rv = RowVersionHelper.ToBase64(z.RowVersion) }).ToListAsync();
        var rows = await db.PlantingRows.AsNoTracking().Where(r => r.Zone!.MemberOrchardId == orchardId).OrderBy(r => r.Id).Select(r => new { r.Id, Rv = RowVersionHelper.ToBase64(r.RowVersion) }).ToListAsync();
        var positions = await db.PlantPositions.AsNoTracking().Where(p => p.PlantingRow!.Zone!.MemberOrchardId == orchardId).OrderBy(p => p.Id).Select(p => new { p.Id, Rv = RowVersionHelper.ToBase64(p.RowVersion) }).ToListAsync();
        var plants = await db.Plants.AsNoTracking().Where(p => p.PlantPosition!.PlantingRow!.Zone!.MemberOrchardId == orchardId).OrderBy(p => p.Id).Select(p => new { p.Id, Rv = RowVersionHelper.ToBase64(p.RowVersion) }).ToListAsync();
        var careTasks = await db.CareTasks.AsNoTracking().Where(t => t.MemberOrchardId == orchardId).OrderBy(t => t.Id).Select(t => new { t.Id, Rv = RowVersionHelper.ToBase64(t.RowVersion) }).ToListAsync();
        var findings = await db.Findings.AsNoTracking().Where(f => f.MemberOrchardId == orchardId).OrderBy(f => f.Id).Select(f => new { f.Id, Rv = RowVersionHelper.ToBase64(f.RowVersion) }).ToListAsync();
        var histories = await db.ChangeHistories.AsNoTracking().Where(h => h.EntityId == orchardId).OrderBy(h => h.Id).Select(h => new { h.Id, h.Action }).ToListAsync();

        return new EightTableSnapshot(
            $"{orchard.Id}:{RowVersionHelper.ToBase64(orchard.RowVersion)}",
            string.Join(";", zones.Select(static x => $"{x.Id}:{x.Rv}")),
            string.Join(";", rows.Select(static x => $"{x.Id}:{x.Rv}")),
            string.Join(";", positions.Select(static x => $"{x.Id}:{x.Rv}")),
            string.Join(";", plants.Select(static x => $"{x.Id}:{x.Rv}")),
            string.Join(";", careTasks.Select(static x => $"{x.Id}:{x.Rv}")),
            string.Join(";", findings.Select(static x => $"{x.Id}:{x.Rv}")),
            string.Join(";", histories.Select(static x => $"{x.Id}:{x.Action}")),
            await db.MemberOrchards.AsNoTracking().CountAsync(),
            await db.Zones.AsNoTracking().CountAsync(),
            await db.PlantingRows.AsNoTracking().CountAsync(),
            await db.PlantPositions.AsNoTracking().CountAsync(),
            await db.Plants.AsNoTracking().CountAsync(),
            await db.CareTasks.AsNoTracking().CountAsync(),
            await db.Findings.AsNoTracking().CountAsync(),
            await db.ChangeHistories.AsNoTracking().CountAsync());
    }

    private sealed class ReadOnlySqlWriteObserver : DbCommandInterceptor
    {
        public ConcurrentBag<string> WriteCommands { get; } = [];
        public ConcurrentBag<string> SqlOrderByClauses { get; } = [];

        public void Reset()
        {
            WriteCommands.Clear();
            SqlOrderByClauses.Clear();
        }

        private void Observe(string commandText)
        {
            if (commandText.Contains("__EFMigrationsHistory", StringComparison.OrdinalIgnoreCase) ||
                commandText.Contains("sp_getapplock", StringComparison.OrdinalIgnoreCase) ||
                commandText.Contains("PasswordResetDeliveries", StringComparison.OrdinalIgnoreCase) ||
                commandText.Contains("SecurityOperations", StringComparison.OrdinalIgnoreCase) ||
                (commandText.Contains("[ChangeHistories]", StringComparison.OrdinalIgnoreCase) &&
                 commandText.Contains("[ClientIp] = NULL", StringComparison.OrdinalIgnoreCase)))
            {
                return;
            }

            if (commandText.Contains("INSERT INTO", StringComparison.OrdinalIgnoreCase) ||
                commandText.Contains("UPDATE ", StringComparison.OrdinalIgnoreCase) ||
                commandText.Contains("DELETE FROM", StringComparison.OrdinalIgnoreCase) ||
                commandText.Contains("MERGE ", StringComparison.OrdinalIgnoreCase))
            {
                WriteCommands.Add(commandText);
            }

            if (commandText.Contains("ORDER BY", StringComparison.OrdinalIgnoreCase))
            {
                SqlOrderByClauses.Add(commandText);
            }
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            Observe(command.CommandText);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            Observe(command.CommandText);
            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<object> result,
            CancellationToken cancellationToken = default)
        {
            Observe(command.CommandText);
            return base.ScalarExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    private sealed class RawPolygonProjectionMonitoringInterceptor : DbCommandInterceptor
    {
        public bool ScalarCheckExecuted { get; private set; }
        public bool RawPolygonProjectionExecuted { get; private set; }

        public override ValueTask<DbDataReader> ReaderExecutedAsync(
            DbCommand command,
            CommandExecutedEventData eventData,
            DbDataReader result,
            CancellationToken cancellationToken = default)
        {
            var text = command.CommandText;
            if (text.Contains("STNumPoints", StringComparison.OrdinalIgnoreCase))
            {
                ScalarCheckExecuted = true;
            }
            else if (text.Contains("[ZonePolygon]", StringComparison.OrdinalIgnoreCase))
            {
                RawPolygonProjectionExecuted = true;
            }

            return base.ReaderExecutedAsync(command, eventData, result, cancellationToken);
        }
    }

    private sealed class CompetingZoneInsertBeforeSaveInterceptor(
        IServiceProvider rootServices,
        Guid orchardId,
        string competitor,
        Polygon competingPolygon) : SaveChangesInterceptor
    {
        private int _triggered;

        public bool Triggered => _triggered == 1;

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (eventData.Context is ApplicationDbContext db
                && db.ChangeTracker.Entries<Zone>().Any(e => e.State == EntityState.Added && e.Entity.MemberOrchardId == orchardId
#if NAME_KEY_DROP
                    && NormalizedNameKey.Encode(e.Entity.ZoneName).SequenceEqual(NormalizedNameKey.Encode(competitor)))
#else
                    && e.Property<string>("ZoneCode").CurrentValue == competitor)
#endif
                && Interlocked.Exchange(ref _triggered, 1) == 0)
            {
                using var competingScope = rootServices.CreateScope();
                var competingDb = competingScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
#if NAME_KEY_DROP
                competingDb.Zones.Add(Zone.Create(orchardId, competitor, competingPolygon));
#else
                competingDb.Zones.Add(Zone.Create(orchardId, "Competing Winner Zone", competingPolygon)).SetLegacyCatalogCode("ZoneCode", competitor.Trim().ToUpperInvariant());
#endif
                await competingDb.SaveChangesAsync(cancellationToken);
            }

            return await base.SavingChangesAsync(eventData, result, cancellationToken);
        }
    }

    private sealed class SerializingProbeSpatialTransactionManager(
        ISpatialTransactionManager inner,
        Action onBeforeBegin,
        Func<Task> onAfterLock) : ISpatialTransactionManager
    {
        public async Task<ISpatialTransactionScope> BeginSpatialTransactionAsync(Guid orchardId, CancellationToken ct = default)
        {
            onBeforeBegin();
            var scope = await inner.BeginSpatialTransactionAsync(orchardId, ct);
            if (scope.IsAcquired)
            {
                await onAfterLock();
            }

            return scope;
        }
    }

    private sealed class CommitFaultSpatialTransactionManager(ISpatialTransactionManager inner) : ISpatialTransactionManager
    {
        public async Task<ISpatialTransactionScope> BeginSpatialTransactionAsync(Guid orchardId, CancellationToken ct = default)
        {
            var scope = await inner.BeginSpatialTransactionAsync(orchardId, ct);
            return new CommitFaultScope(scope);
        }

        private sealed class CommitFaultScope(ISpatialTransactionScope innerScope) : ISpatialTransactionScope
        {
            public bool IsAcquired => innerScope.IsAcquired;

            public Task CommitAsync(CancellationToken ct = default) =>
                throw new InvalidOperationException("Simulated commit failure before SQL commit.");

            public Task RollbackAsync(CancellationToken ct = default) => innerScope.RollbackAsync(ct);

            public ValueTask DisposeAsync() => innerScope.DisposeAsync();
        }
    }

    private sealed class SyntheticNonOwnerAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        public const string SchemeName = "SyntheticNonOwner";

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            Claim[] claims =
            [
                new(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
                new(ClaimTypes.Role, "TemporaryWorker")
            ];
            var identity = new ClaimsIdentity(claims, SchemeName);
            var principal = new ClaimsPrincipal(identity);
            var ticket = new AuthenticationTicket(principal, SchemeName);
            return Task.FromResult(AuthenticateResult.Success(ticket));
        }
    }
}
