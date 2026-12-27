using System.Data.Common;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
#if !NAME_KEY_DROP
using HQSCare.Application.Common.Helpers;
#endif
using HQSCare.Application.Common.Time;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public sealed class InspectionsAndFindingsIntegrationTests
{
    private static readonly DateTimeOffset FixedBaseUtc = new(2026, 11, 23, 7, 0, 0, TimeSpan.Zero);
    private static readonly GeometryFactory GeometryFactory = new(new PrecisionModel(), 4326);
    private static readonly byte[] CandidateStaleTokenBytesA = [9, 9, 9, 9, 9, 9, 9, 9];
    private static readonly byte[] CandidateStaleTokenBytesB = [7, 7, 7, 7, 7, 7, 7, 7];

    private static readonly string[] ExpectedInspectionDetailFields =
    [
        "id",
        "memberOrchardId",
        "inspectionDate",
        "scope",
        "targetZoneId",
        "targetRowId",
        "targetPlantId",
        "ancestorZoneName",
        "ancestorRowName",
        "targetPlantCode",
        "plannedCareActionId",
        "result",
        "notes",
        "createdAt",
        "hasFindings",
        "recentCorrections",
        "rowVersion"
    ];

    private static readonly string[] ExpectedPaginationMetadataFields =
    [
        "pageNumber",
        "pageSize",
        "totalCount",
        "totalPages",
        "hasPreviousPage",
        "hasNextPage"
    ];

    private static readonly string[] ExpectedShortageWarningFields =
    [
        "inventoryItemId",
        "shortageQuantity"
    ];

    private static readonly string[] InvalidScopeWireValues = ["zone", "INVALID", " Zone "];
    private static readonly string[] InvalidOutcomeWireValues = ["Normal", "no_abnormality", " Result "];
    private static readonly string[] InvalidFindingScopeWireValues = ["zone", "WrongScope"];
    private static readonly string[] BlankStringJsonLiterals = ["null", "\"   \""];
    private static readonly string[] InvalidDecimalQuantities = ["0", "-5.0", "1.23456", "100000000000000.0000"];

    private static readonly string[] BadTokenWireValues =
    [
        "not-base64!",
        Convert.ToBase64String([1, 2, 3, 4, 5]),
        Convert.ToBase64String([1, 2, 3, 4, 5, 6, 7, 8, 9, 10])
    ];

    private static readonly DateOnly[] PagingFindingDates =
    [
        new(2026, 11, 1),
        new(2026, 11, 1),
        new(2026, 11, 5),
        new(2026, 11, 10),
        new(2026, 11, 15),
        new(2026, 11, 16),
        new(2026, 11, 17),
        new(2026, 11, 18),
        new(2026, 11, 20),
        new(2026, 11, 20)
    ];

    private static readonly FindingStatus[] PreCommitRollbackInitialStatuses =
    [
        FindingStatus.OpenMonitoring,
        FindingStatus.UnderTreatment
    ];

    private sealed class SettableTimeProvider(DateTimeOffset initialUtcNow) : TimeProvider
    {
        private DateTimeOffset _utcNow = initialUtcNow;

        public void SetUtcNow(DateTimeOffset utcNow) => _utcNow = utcNow;

        public override DateTimeOffset GetUtcNow() => _utcNow;
    }

    private sealed record SeededTenancyContext(
        Guid OwnerAId,
        string OwnerAToken,
        Guid OwnerBId,
        string OwnerBToken,
        string AdminToken,
        string CooperativeRepToken,
        Guid PrimaryOrchardId,
        Guid PrimaryZoneId,
        Guid PrimaryRowId,
        Guid PrimaryPlantId,
        Guid PrimaryVarietyId,
        Guid OwnedCareActionId,
        Guid ForeignOrchardId,
        Guid ForeignZoneId,
        Guid ForeignRowId,
        Guid ForeignPlantId,
        Guid ForeignCareActionId);

    private SettableTimeProvider _timeProvider = null!;
    private FindingTestInterceptor _interceptor = null!;
    private CustomWebApplicationFactory _factory = null!;
    private WebApplicationFactory<Program> _configuredFactory = null!;
    private HttpClient _client = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        _timeProvider = new SettableTimeProvider(FixedBaseUtc);
        _interceptor = new FindingTestInterceptor();
        _factory = new CustomWebApplicationFactory(timeProvider: _timeProvider);
        _configuredFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<IInterceptor>(_interceptor);
                services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
                {
                    options.TokenValidationParameters.LifetimeValidator = (notBefore, expires, _, parameters) =>
                    {
                        if (!parameters.ValidateLifetime)
                        {
                            return true;
                        }

                        if (!expires.HasValue)
                        {
                            return false;
                        }

                        var now = _timeProvider.GetUtcNow().UtcDateTime;
                        var skew = parameters.ClockSkew;

                        if (notBefore.HasValue && notBefore.Value > now + skew)
                        {
                            return false;
                        }

                        return expires.Value >= now - skew;
                    };
                });
            });
        });
    }

    [OneTimeTearDown]
    public void OneTimeTearDown()
    {
        _configuredFactory.Dispose();
        _factory.Dispose();
    }

    [SetUp]
    public void SetUp()
    {
        _timeProvider.SetUtcNow(FixedBaseUtc);
        _interceptor.Reset();
        _client = _configuredFactory.CreateClient();
    }

    [TearDown]
    public void TearDown()
    {
        _client.Dispose();
    }

    #region Inspections (IT-INS-001 to IT-INS-008)

    [Test]
    public async Task IT_INS_001_CreateInspection_ZoneTargetWithOwnedCareAction_Returns201LocationAndPersists()
    {
        var env = await SeedTenancyAsync();
        var today = VietnamTodayString();
        using var client = CreateAuthedClient(env.OwnerAToken);

        var payload = new
        {
            inspectionDate = today,
            scope = "Zone",
            targetZoneId = env.PrimaryZoneId,
            result = "NoAbnormality",
            plannedCareActionId = env.OwnedCareActionId,
            notes = "Routine inspection"
        };

        using var response = await client.PostAsJsonAsync($"/api/orchards/{env.PrimaryOrchardId}/inspections", payload);
        var body = await response.Content.ReadAsStringAsync();

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created), body);

        using var createdDoc = JsonDocument.Parse(body);
        var root = createdDoc.RootElement;
        var createdId = root.GetProperty("id").GetGuid();
        var expectedLocation = $"/api/orchards/{env.PrimaryOrchardId}/inspections/{createdId}";

        Assert.Multiple(() =>
        {
            Assert.That(createdId, Is.Not.EqualTo(Guid.Empty));
            Assert.That(response.Headers.Location?.OriginalString, Does.EndWith(expectedLocation));
            Assert.That(root.GetProperty("memberOrchardId").GetGuid(), Is.EqualTo(env.PrimaryOrchardId));
            Assert.That(root.GetProperty("inspectionDate").GetString(), Is.EqualTo(today));
            Assert.That(root.GetProperty("scope").GetString(), Is.EqualTo("Zone"));
            Assert.That(root.GetProperty("targetZoneId").GetGuid(), Is.EqualTo(env.PrimaryZoneId));
            Assert.That(root.GetProperty("plannedCareActionId").GetGuid(), Is.EqualTo(env.OwnedCareActionId));
            Assert.That(root.GetProperty("result").GetString(), Is.EqualTo("NoAbnormality"));
            Assert.That(root.GetProperty("notes").GetString(), Is.EqualTo("Routine inspection"));
        });

        using var getResponse = await client.GetAsync(response.Headers.Location);
        var getBody = await getResponse.Content.ReadAsStringAsync();
        Assert.That(getResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK), getBody);

        using var getDoc = JsonDocument.Parse(getBody);
        Assert.Multiple(() =>
        {
            Assert.That(getDoc.RootElement.GetProperty("id").GetGuid(), Is.EqualTo(createdId));
            Assert.That(getDoc.RootElement.GetProperty("plannedCareActionId").GetGuid(), Is.EqualTo(env.OwnedCareActionId));
        });

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var entity = await db.InspectionResults.AsNoTracking().SingleOrDefaultAsync(x => x.Id == createdId);
        Assert.That(entity, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(entity!.MemberOrchardId, Is.EqualTo(env.PrimaryOrchardId));
            Assert.That(entity.TargetZoneId, Is.EqualTo(env.PrimaryZoneId));
            Assert.That(entity.PlannedCareActionId, Is.EqualTo(env.OwnedCareActionId));
            Assert.That(entity.Result, Is.EqualTo(InspectionOutcome.NoAbnormality));
        });
    }

    [Test]
    public async Task IT_INS_002_CreateInspection_RejectsFutureDatePreDbAndInvalidDateWireFormats()
    {
        var env = await SeedTenancyAsync();
        var today = _timeProvider.GetVietnamToday();
        var futureDate = today.AddDays(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        using var client = CreateAuthedClient(env.OwnerAToken);
        var url = $"/api/orchards/{env.PrimaryOrchardId}/inspections";

        _interceptor.Reset();
        var futurePayload = JsonSerializer.Serialize(new
        {
            inspectionDate = futureDate,
            scope = "Zone",
            targetZoneId = env.PrimaryZoneId,
            result = "NoAbnormality"
        });
        using var futureResp = await PostRawJsonAsync(client, url, futurePayload);
        await AssertRootProblemDetailsWithoutValidationErrorsAsync(futureResp, HttpStatusCode.BadRequest, "Inspection.FutureDateNotAllowed");

        Assert.Multiple(() =>
        {
            Assert.That(_interceptor.ReadCommands, Is.Empty, "Future inspectionDate must be rejected pre-DB before any read queries.");
            Assert.That(_interceptor.WriteCommands, Is.Empty);
        });

        using (var resp = await PostRawJsonAsync(client, url, $$"""{"inspectionDate":null,"scope":"Zone","targetZoneId":"{{env.PrimaryZoneId}}","result":"NoAbnormality"}"""))
        {
            await AssertValidationErrorAsync(resp, "inspectionDate", "Inspection.Date.Required");
        }

        using (var resp = await PostRawJsonAsync(client, url, $$"""{"scope":"Zone","targetZoneId":"{{env.PrimaryZoneId}}","result":"NoAbnormality"}"""))
        {
            await AssertValidationErrorAsync(resp, "inspectionDate", "Inspection.Date.Required");
        }

        using (var resp = await PostRawJsonAsync(client, url, $$"""{"inspectionDate":"2026-02-30","scope":"Zone","targetZoneId":"{{env.PrimaryZoneId}}","result":"NoAbnormality"}"""))
        {
            await AssertValidationErrorAsync(resp, "inspectionDate", "Common.InvalidInputType");
        }

        using (var resp = await PostRawJsonAsync(client, url, $$"""{"inspectionDate":20261123,"scope":"Zone","targetZoneId":"{{env.PrimaryZoneId}}","result":"NoAbnormality"}"""))
        {
            await AssertValidationErrorAsync(resp, "inspectionDate", "Common.InvalidInputType");
        }

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var count = await db.InspectionResults.CountAsync(x => x.MemberOrchardId == env.PrimaryOrchardId);
        Assert.That(count, Is.EqualTo(0));
    }

    [Test]
    public async Task IT_INS_003_CreateInspection_EnforcesSingleTargetEnumsGuidsAndTrimmedNotesBounds()
    {
        var env = await SeedTenancyAsync();
        var today = VietnamTodayString();
        using var client = CreateAuthedClient(env.OwnerAToken);
        var url = $"/api/orchards/{env.PrimaryOrchardId}/inspections";

        var multiTarget = $$"""{"inspectionDate":"{{today}}","scope":"Zone","targetZoneId":"{{env.PrimaryZoneId}}","targetRowId":"{{env.PrimaryRowId}}","result":"NoAbnormality"}""";
        using (var resp = await PostRawJsonAsync(client, url, multiTarget))
        {
            await AssertValidationErrorAsync(resp, "scope", "Inspection.TargetScope.InvalidTarget");
        }

        var zeroTarget = $$"""{"inspectionDate":"{{today}}","scope":"Zone","targetZoneId":null,"result":"NoAbnormality"}""";
        using (var resp = await PostRawJsonAsync(client, url, zeroTarget))
        {
            await AssertValidationErrorAsync(resp, "scope", "Inspection.TargetScope.InvalidTarget");
        }

        var nullScope = $$"""{"inspectionDate":"{{today}}","scope":null,"targetZoneId":"{{env.PrimaryZoneId}}","result":"NoAbnormality"}""";
        using (var resp = await PostRawJsonAsync(client, url, nullScope))
        {
            await AssertValidationErrorAsync(resp, "scope", "Inspection.Scope.Required");
        }

        var omittedScope = $$"""{"inspectionDate":"{{today}}","targetZoneId":"{{env.PrimaryZoneId}}","result":"NoAbnormality"}""";
        using (var resp = await PostRawJsonAsync(client, url, omittedScope))
        {
            await AssertValidationErrorAsync(resp, "scope", "Inspection.Scope.Required");
        }

        foreach (var badScope in InvalidScopeWireValues)
        {
            var payload = $$"""{"inspectionDate":"{{today}}","scope":"{{badScope}}","targetZoneId":"{{env.PrimaryZoneId}}","result":"NoAbnormality"}""";
            using var resp = await PostRawJsonAsync(client, url, payload);
            await AssertValidationErrorAsync(resp, "scope", "Inspection.Scope.Invalid");
        }

        var numericScope = $$"""{"inspectionDate":"{{today}}","scope":0,"targetZoneId":"{{env.PrimaryZoneId}}","result":"NoAbnormality"}""";
        using (var resp = await PostRawJsonAsync(client, url, numericScope))
        {
            await AssertValidationErrorAsync(resp, "scope", "Common.InvalidInputType");
        }

        var nullResult = $$"""{"inspectionDate":"{{today}}","scope":"Zone","targetZoneId":"{{env.PrimaryZoneId}}","result":null}""";
        using (var resp = await PostRawJsonAsync(client, url, nullResult))
        {
            await AssertValidationErrorAsync(resp, "result", "Inspection.Result.Required");
        }

        var omittedResult = $$"""{"inspectionDate":"{{today}}","scope":"Zone","targetZoneId":"{{env.PrimaryZoneId}}"}""";
        using (var resp = await PostRawJsonAsync(client, url, omittedResult))
        {
            await AssertValidationErrorAsync(resp, "result", "Inspection.Result.Required");
        }

        foreach (var badResult in InvalidOutcomeWireValues)
        {
            var payload = $$"""{"inspectionDate":"{{today}}","scope":"Zone","targetZoneId":"{{env.PrimaryZoneId}}","result":"{{badResult}}"}""";
            using var resp = await PostRawJsonAsync(client, url, payload);
            await AssertValidationErrorAsync(resp, "result", "Inspection.Result.Invalid");
        }

        var numericResult = $$"""{"inspectionDate":"{{today}}","scope":"Zone","targetZoneId":"{{env.PrimaryZoneId}}","result":1}""";
        using (var resp = await PostRawJsonAsync(client, url, numericResult))
        {
            await AssertValidationErrorAsync(resp, "result", "Common.InvalidInputType");
        }

        var emptyTargetZone = $$"""{"inspectionDate":"{{today}}","scope":"Zone","targetZoneId":"00000000-0000-0000-0000-000000000000","result":"NoAbnormality"}""";
        using (var resp = await PostRawJsonAsync(client, url, emptyTargetZone))
        {
            await AssertValidationErrorAsync(resp, "targetZoneId", "Inspection.TargetZoneId.Invalid");
        }

        var emptyPlannedAction = $$"""{"inspectionDate":"{{today}}","scope":"Zone","targetZoneId":"{{env.PrimaryZoneId}}","plannedCareActionId":"00000000-0000-0000-0000-000000000000","result":"NoAbnormality"}""";
        using (var resp = await PostRawJsonAsync(client, url, emptyPlannedAction))
        {
            await AssertValidationErrorAsync(resp, "plannedCareActionId", "Inspection.PlannedCareActionId.Invalid");
        }

        var overLengthNotes = $$"""{"inspectionDate":"{{today}}","scope":"Zone","targetZoneId":"{{env.PrimaryZoneId}}","result":"NoAbnormality","notes":"{{new string('a', 1001)}}"}""";
        using (var resp = await PostRawJsonAsync(client, url, overLengthNotes))
        {
            await AssertValidationErrorAsync(resp, "notes", "Inspection.Notes.TooLong");
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.That(await db.InspectionResults.CountAsync(x => x.MemberOrchardId == env.PrimaryOrchardId), Is.EqualTo(0));
        }

        var exactTrimmedNotes = $$"""{"inspectionDate":"{{today}}","scope":"Zone","targetZoneId":"{{env.PrimaryZoneId}}","result":"NoAbnormality","notes":"  {{new string('a', 1000)}}  "}""";
        using var okResp = await PostRawJsonAsync(client, url, exactTrimmedNotes);
        Assert.That(okResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
    }

    [Test]
    public async Task IT_INS_004_CreateInspection_ForeignOrAbsentTargetsAndCareActions_ReturnIdentical404Masks()
    {
        var env = await SeedTenancyAsync();
        var today = _timeProvider.GetVietnamToday();
        using var client = CreateAuthedClient(env.OwnerAToken);
        var url = $"/api/orchards/{env.PrimaryOrchardId}/inspections";

        using var foreignZoneResp = await client.PostAsJsonAsync(url, new
        {
            inspectionDate = today,
            scope = "Zone",
            targetZoneId = env.ForeignZoneId,
            result = "NoAbnormality"
        });
        using var missingZoneResp = await client.PostAsJsonAsync(url, new
        {
            inspectionDate = today,
            scope = "Zone",
            targetZoneId = Guid.NewGuid(),
            result = "NoAbnormality"
        });
        await AssertIdentical404MaskAsync(foreignZoneResp, missingZoneResp, "Zone.NotFound");

        using var foreignRowResp = await client.PostAsJsonAsync(url, new
        {
            inspectionDate = today,
            scope = "Row",
            targetRowId = env.ForeignRowId,
            result = "NoAbnormality"
        });
        using var missingRowResp = await client.PostAsJsonAsync(url, new
        {
            inspectionDate = today,
            scope = "Row",
            targetRowId = Guid.NewGuid(),
            result = "NoAbnormality"
        });
        await AssertIdentical404MaskAsync(foreignRowResp, missingRowResp, "PlantingRow.NotFound");

        using var foreignPlantResp = await client.PostAsJsonAsync(url, new
        {
            inspectionDate = today,
            scope = "Plant",
            targetPlantId = env.ForeignPlantId,
            result = "NoAbnormality"
        });
        using var missingPlantResp = await client.PostAsJsonAsync(url, new
        {
            inspectionDate = today,
            scope = "Plant",
            targetPlantId = Guid.NewGuid(),
            result = "NoAbnormality"
        });
        await AssertIdentical404MaskAsync(foreignPlantResp, missingPlantResp, "Plant.NotFound");

        using var foreignCareResp = await client.PostAsJsonAsync(url, new
        {
            inspectionDate = today,
            scope = "Zone",
            targetZoneId = env.PrimaryZoneId,
            plannedCareActionId = env.ForeignCareActionId,
            result = "NoAbnormality"
        });
        using var missingCareResp = await client.PostAsJsonAsync(url, new
        {
            inspectionDate = today,
            scope = "Zone",
            targetZoneId = env.PrimaryZoneId,
            plannedCareActionId = Guid.NewGuid(),
            result = "NoAbnormality"
        });
        await AssertIdentical404MaskAsync(foreignCareResp, missingCareResp, "CareAction.NotFound");

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await db.InspectionResults.CountAsync(x => x.MemberOrchardId == env.PrimaryOrchardId), Is.EqualTo(0));
    }

    [Test]
    public async Task IT_INS_005_GetInspectionsPaged_ConjunctionFiltersSqlPagingAnd6FieldMetadata()
    {
        var env = await SeedTenancyAsync();
        await SeedInspectionsForPagingAsync(env);
        using var client = CreateAuthedClient(env.OwnerAToken);

        _interceptor.Reset();
        using var response = await client.GetAsync(
            $"/api/orchards/{env.PrimaryOrchardId}/inspections?pageNumber=2&pageSize=10&scope=Zone&result=NoAbnormality&fromDate=2026-11-01&toDate=2026-11-20");

        var body = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), body);

        using var doc = JsonDocument.Parse(body);
        var items = doc.RootElement.GetProperty("items");
        var metadata = doc.RootElement.GetProperty("metadata");
        var metadataKeys = metadata.EnumerateObject().Select(p => p.Name).ToArray();

        Assert.Multiple(() =>
        {
            Assert.That(items.GetArrayLength(), Is.EqualTo(5));
            Assert.That(metadataKeys, Is.EquivalentTo(ExpectedPaginationMetadataFields));
            Assert.That(metadata.GetProperty("pageNumber").GetInt32(), Is.EqualTo(2));
            Assert.That(metadata.GetProperty("pageSize").GetInt32(), Is.EqualTo(10));
            Assert.That(metadata.GetProperty("totalCount").GetInt32(), Is.EqualTo(15));
            Assert.That(metadata.GetProperty("totalPages").GetInt32(), Is.EqualTo(2));
            Assert.That(metadata.GetProperty("hasPreviousPage").GetBoolean(), Is.True);
            Assert.That(metadata.GetProperty("hasNextPage").GetBoolean(), Is.False);

            Assert.That(_interceptor.WriteCommands, Is.Empty);
            Assert.That(_interceptor.ReadCommands.Any(sql =>
                sql.Contains("OFFSET", StringComparison.OrdinalIgnoreCase) &&
                sql.Contains("FETCH NEXT", StringComparison.OrdinalIgnoreCase) &&
                sql.Contains("ORDER BY", StringComparison.OrdinalIgnoreCase) &&
                sql.Contains("AND", StringComparison.OrdinalIgnoreCase) &&
                !sql.Contains("SELECT *", StringComparison.OrdinalIgnoreCase)),
                Is.True,
                "Expected SQL Server parameterized OFFSET/FETCH query with conjunction filters and projection.");
        });
    }

    [Test]
    public async Task IT_INS_006_GetInspectionsPaged_EnforcesBoundsOverflowDateRangeAndNonClampedEmptyPage()
    {
        var env = await SeedTenancyAsync();
        await SeedInspectionsForPagingAsync(env);
        using var client = CreateAuthedClient(env.OwnerAToken);

        using (var resp = await client.GetAsync($"/api/orchards/{env.PrimaryOrchardId}/inspections?pageNumber=0"))
        {
            await AssertValidationErrorAsync(resp, "pageNumber", "Common.PageNumber.OutOfRange");
        }

        using (var resp = await client.GetAsync($"/api/orchards/{env.PrimaryOrchardId}/inspections?pageSize=101"))
        {
            await AssertValidationErrorAsync(resp, "pageSize", "Common.PageSize.OutOfRange");
        }

        using (var resp = await client.GetAsync($"/api/orchards/{env.PrimaryOrchardId}/inspections?pageNumber=2147483647&pageSize=2"))
        {
            await AssertValidationErrorAsync(resp, "pageNumber", "Common.PageNumber.OutOfRange");
        }

        using (var resp = await client.GetAsync($"/api/orchards/{env.PrimaryOrchardId}/inspections?fromDate=2026-11-20&toDate=2026-11-19"))
        {
            await AssertValidationErrorAsync(resp, "fromDate", "Inspection.DateRange.Invalid");
        }

        using var emptyPageResp = await client.GetAsync($"/api/orchards/{env.PrimaryOrchardId}/inspections?pageNumber=999&pageSize=10");
        var body = await emptyPageResp.Content.ReadAsStringAsync();
        Assert.That(emptyPageResp.StatusCode, Is.EqualTo(HttpStatusCode.OK), body);

        using var doc = JsonDocument.Parse(body);
        Assert.Multiple(() =>
        {
            Assert.That(doc.RootElement.GetProperty("items").GetArrayLength(), Is.EqualTo(0));
            Assert.That(doc.RootElement.GetProperty("metadata").GetProperty("pageNumber").GetInt32(), Is.EqualTo(999));
        });
    }

    [Test]
    public async Task IT_INS_007_GetInspectionById_HydratesAll17FieldsAndExecutesZeroSqlWrites()
    {
        var env = await SeedTenancyAsync();
        var inspection = await SeedInspectionAsync(
            env.PrimaryOrchardId,
            env.PrimaryZoneId,
            null,
            null,
            InspectionScope.Zone,
            InspectionOutcome.NoAbnormality,
            _timeProvider.GetVietnamToday(),
            env.OwnedCareActionId,
            "Detail inspection check");

        using var client = CreateAuthedClient(env.OwnerAToken);
        _interceptor.Reset();

        using var response = await client.GetAsync($"/api/orchards/{env.PrimaryOrchardId}/inspections/{inspection.Id}");
        var body = await response.Content.ReadAsStringAsync();

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), body);

        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;
        var propertyNames = root.EnumerateObject().Select(p => p.Name).ToArray();

        Assert.Multiple(() =>
        {
            Assert.That(propertyNames, Is.EquivalentTo(ExpectedInspectionDetailFields));
            Assert.That(root.GetProperty("id").GetGuid(), Is.EqualTo(inspection.Id));
            Assert.That(root.GetProperty("memberOrchardId").GetGuid(), Is.EqualTo(env.PrimaryOrchardId));
            Assert.That(root.GetProperty("targetZoneId").GetGuid(), Is.EqualTo(env.PrimaryZoneId));
            Assert.That(root.GetProperty("ancestorZoneName").GetString(), Is.EqualTo("Zone North"));
            Assert.That(root.GetProperty("plannedCareActionId").GetGuid(), Is.EqualTo(env.OwnedCareActionId));
            Assert.That(root.GetProperty("notes").GetString(), Is.EqualTo("Detail inspection check"));
            Assert.That(_interceptor.WriteCommands, Is.Empty);
        });
    }

    [Test]
    public async Task IT_INS_008_Inspections_EnforcesAuth401Role403AndMalformedJson400()
    {
        var env = await SeedTenancyAsync();
        var validBody = $$"""{"inspectionDate":"{{VietnamTodayString()}}","scope":"Zone","targetZoneId":"{{env.PrimaryZoneId}}","result":"NoAbnormality"}""";

        using (var anonResp = await _client.GetAsync($"/api/orchards/{env.PrimaryOrchardId}/inspections"))
        {
            await AssertProblemDetailsRootAsync(anonResp, HttpStatusCode.Unauthorized, "Auth.Unauthorized");
        }

        using (var anonPostResp = await PostRawJsonAsync(_client, $"/api/orchards/{env.PrimaryOrchardId}/inspections", validBody))
        {
            await AssertProblemDetailsRootAsync(anonPostResp, HttpStatusCode.Unauthorized, "Auth.Unauthorized");
        }

        using (var anonGetOneResp = await _client.GetAsync($"/api/orchards/{env.PrimaryOrchardId}/inspections/{Guid.NewGuid()}"))
        {
            await AssertProblemDetailsRootAsync(anonGetOneResp, HttpStatusCode.Unauthorized, "Auth.Unauthorized");
        }

        string[] wrongRoleTokens = [env.AdminToken, env.CooperativeRepToken];
        foreach (var wrongRoleToken in wrongRoleTokens)
        {
            using var roleClient = CreateAuthedClient(wrongRoleToken);
            using var r1 = await roleClient.GetAsync($"/api/orchards/{env.PrimaryOrchardId}/inspections");
            await AssertProblemDetailsRootAsync(r1, HttpStatusCode.Forbidden, "Auth.Forbidden");
            using var r2 = await PostRawJsonAsync(roleClient, $"/api/orchards/{env.PrimaryOrchardId}/inspections", validBody);
            await AssertProblemDetailsRootAsync(r2, HttpStatusCode.Forbidden, "Auth.Forbidden");
            using var r3 = await roleClient.GetAsync($"/api/orchards/{env.PrimaryOrchardId}/inspections/{Guid.NewGuid()}");
            await AssertProblemDetailsRootAsync(r3, HttpStatusCode.Forbidden, "Auth.Forbidden");
        }

        using var ownerClient = CreateAuthedClient(env.OwnerAToken);
        using var malformedResp = await PostRawJsonAsync(ownerClient, $"/api/orchards/{env.PrimaryOrchardId}/inspections", "{");
        await AssertValidationCodePresentAsync(malformedResp, "Common.InvalidJsonFormat");
    }

    #endregion

    #region Findings (IT-FND-001 to IT-FND-009)

    [Test]
    public async Task IT_FND_001_CreateFinding_ZoneWithOwnedInspection_Returns201LocationOpenMonitoringAnd8ByteToken()
    {
        var env = await SeedTenancyAsync();
        var ownedInspection = await SeedInspectionAsync(
            env.PrimaryOrchardId,
            env.PrimaryZoneId,
            null,
            null,
            InspectionScope.Zone,
            InspectionOutcome.AbnormalityFound,
            _timeProvider.GetVietnamToday(),
            null,
            null);

        using var client = CreateAuthedClient(env.OwnerAToken);
        var payload = new
        {
            recordedDate = VietnamTodayString(),
            affectedScope = "Zone",
            affectedZoneId = env.PrimaryZoneId,
            description = "Fungal spots detected",
            notes = "Under review",
            inspectionResultId = ownedInspection.Id
        };

        using var response = await client.PostAsJsonAsync($"/api/orchards/{env.PrimaryOrchardId}/findings", payload);
        var body = await response.Content.ReadAsStringAsync();

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created), body);

        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;
        var createdId = root.GetProperty("id").GetGuid();
        var tokenBase64 = root.GetProperty("rowVersion").GetString();
        var decodedToken = Convert.FromBase64String(tokenBase64!);

        Assert.Multiple(() =>
        {
            Assert.That(response.Headers.Location?.OriginalString, Does.EndWith($"/api/orchards/{env.PrimaryOrchardId}/findings/{createdId}"));
            Assert.That(root.GetProperty("status").GetString(), Is.EqualTo("OpenMonitoring"));
            Assert.That(root.GetProperty("inspectionResultId").GetGuid(), Is.EqualTo(ownedInspection.Id));
            Assert.That(decodedToken, Has.Length.EqualTo(8));
        });

        using var getResp = await client.GetAsync(response.Headers.Location);
        Assert.That(getResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var entity = await db.Findings.AsNoTracking().SingleOrDefaultAsync(x => x.Id == createdId);
        Assert.That(entity, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(entity!.Status, Is.EqualTo(FindingStatus.OpenMonitoring));
            Assert.That(entity.InspectionResultId, Is.EqualTo(ownedInspection.Id));
        });
    }

    [Test]
    public async Task IT_FND_002_CreateFinding_EnforcesWireGuardsDatesEnumsTargetsAndTextBounds()
    {
        var env = await SeedTenancyAsync();
        var today = _timeProvider.GetVietnamToday();
        var todayStr = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var futureStr = today.AddDays(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        using var client = CreateAuthedClient(env.OwnerAToken);
        var url = $"/api/orchards/{env.PrimaryOrchardId}/findings";

        using (var resp = await PostRawJsonAsync(client, url, $$"""{"recordedDate":null,"affectedScope":"Zone","affectedZoneId":"{{env.PrimaryZoneId}}","description":"Spot"}"""))
        {
            await AssertValidationErrorAsync(resp, "recordedDate", "Finding.RecordedDate.Required");
        }

        using (var resp = await PostRawJsonAsync(client, url, $$"""{"affectedScope":"Zone","affectedZoneId":"{{env.PrimaryZoneId}}","description":"Spot"}"""))
        {
            await AssertValidationErrorAsync(resp, "recordedDate", "Finding.RecordedDate.Required");
        }

        using (var resp = await PostRawJsonAsync(client, url, $$"""{"recordedDate":20261123,"affectedScope":"Zone","affectedZoneId":"{{env.PrimaryZoneId}}","description":"Spot"}"""))
        {
            await AssertValidationErrorAsync(resp, "recordedDate", "Common.InvalidInputType");
        }

        using (var resp = await PostRawJsonAsync(client, url, $$"""{"recordedDate":"invalid-date","affectedScope":"Zone","affectedZoneId":"{{env.PrimaryZoneId}}","description":"Spot"}"""))
        {
            await AssertValidationErrorAsync(resp, "recordedDate", "Common.InvalidInputType");
        }

        using (var resp = await PostRawJsonAsync(client, url, $$"""{"recordedDate":"{{futureStr}}","affectedScope":"Zone","affectedZoneId":"{{env.PrimaryZoneId}}","description":"Spot"}"""))
        {
            await AssertValidationErrorAsync(resp, "recordedDate", "Finding.RecordedDate.FutureDateNotAllowed");
        }

        using (var resp = await PostRawJsonAsync(client, url, $$"""{"recordedDate":"{{todayStr}}","affectedScope":null,"affectedZoneId":"{{env.PrimaryZoneId}}","description":"Spot"}"""))
        {
            await AssertValidationErrorAsync(resp, "affectedScope", "Finding.Scope.Required");
        }

        using (var resp = await PostRawJsonAsync(client, url, $$"""{"recordedDate":"{{todayStr}}","affectedZoneId":"{{env.PrimaryZoneId}}","description":"Spot"}"""))
        {
            await AssertValidationErrorAsync(resp, "affectedScope", "Finding.Scope.Required");
        }

        foreach (var badScope in InvalidFindingScopeWireValues)
        {
            using var resp = await PostRawJsonAsync(client, url, $$"""{"recordedDate":"{{todayStr}}","affectedScope":"{{badScope}}","affectedZoneId":"{{env.PrimaryZoneId}}","description":"Spot"}""");
            await AssertValidationErrorAsync(resp, "affectedScope", "Finding.Scope.Invalid");
        }

        using (var resp = await PostRawJsonAsync(client, url, $$"""{"recordedDate":"{{todayStr}}","affectedScope":0,"affectedZoneId":"{{env.PrimaryZoneId}}","description":"Spot"}"""))
        {
            await AssertValidationErrorAsync(resp, "affectedScope", "Common.InvalidInputType");
        }

        using (var resp = await PostRawJsonAsync(client, url, $$"""{"recordedDate":"{{todayStr}}","affectedScope":"Zone","affectedZoneId":"{{env.PrimaryZoneId}}","affectedRowId":"{{env.PrimaryRowId}}","description":"Spot"}"""))
        {
            await AssertValidationErrorAsync(resp, "affectedScope", "Finding.AffectedScope.InvalidTarget");
        }

        using (var resp = await PostRawJsonAsync(client, url, $$"""{"recordedDate":"{{todayStr}}","affectedScope":"Zone","affectedZoneId":null,"description":"Spot"}"""))
        {
            await AssertValidationErrorAsync(resp, "affectedScope", "Finding.AffectedScope.InvalidTarget");
        }

        using (var resp = await PostRawJsonAsync(client, url, $$"""{"recordedDate":"{{todayStr}}","affectedScope":"Zone","affectedZoneId":"00000000-0000-0000-0000-000000000000","description":"Spot"}"""))
        {
            await AssertValidationErrorAsync(resp, "affectedZoneId", "Finding.AffectedZoneId.Invalid");
        }

        using (var resp = await PostRawJsonAsync(client, url, $$"""{"recordedDate":"{{todayStr}}","affectedScope":"Zone","affectedZoneId":"{{env.PrimaryZoneId}}","inspectionResultId":"not-a-guid","description":"Spot"}"""))
        {
            await AssertValidationErrorAsync(resp, "inspectionResultId", "Common.InvalidInputType");
        }

        foreach (var blankDesc in BlankStringJsonLiterals)
        {
            using var resp = await PostRawJsonAsync(client, url, $$"""{"recordedDate":"{{todayStr}}","affectedScope":"Zone","affectedZoneId":"{{env.PrimaryZoneId}}","description":{{blankDesc}}}""");
            await AssertValidationErrorAsync(resp, "description", "Finding.Description.Required");
        }

        using (var resp = await PostRawJsonAsync(client, url, $$"""{"recordedDate":"{{todayStr}}","affectedScope":"Zone","affectedZoneId":"{{env.PrimaryZoneId}}"}"""))
        {
            await AssertValidationErrorAsync(resp, "description", "Finding.Description.Required");
        }

        using (var resp = await PostRawJsonAsync(client, url, $$"""{"recordedDate":"{{todayStr}}","affectedScope":"Zone","affectedZoneId":"{{env.PrimaryZoneId}}","description":"{{new string('x', 1001)}}"}"""))
        {
            await AssertValidationErrorAsync(resp, "description", "Finding.Description.TooLong");
        }

        using (var resp = await PostRawJsonAsync(client, url, $$"""{"recordedDate":"{{todayStr}}","affectedScope":"Zone","affectedZoneId":"{{env.PrimaryZoneId}}","description":"Spot","notes":"{{new string('n', 1001)}}"}"""))
        {
            await AssertValidationErrorAsync(resp, "notes", "Finding.Notes.TooLong");
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.That(await db.Findings.CountAsync(x => x.MemberOrchardId == env.PrimaryOrchardId), Is.EqualTo(0));
        }

        using var okResp = await PostRawJsonAsync(client, url, $$"""{"recordedDate":"{{todayStr}}","affectedScope":"Zone","affectedZoneId":"{{env.PrimaryZoneId}}","description":"  {{new string('x', 1000)}}  "}""");
        Assert.That(okResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
    }

    [Test]
    public async Task IT_FND_003_CreateFinding_OnActivePlant_PreservesBiologicalLifecycleInvariant()
    {
        var env = await SeedTenancyAsync();
        using var client = CreateAuthedClient(env.OwnerAToken);

        DateOnly originalEffectiveDate;
        using (var preScope = _factory.Services.CreateScope())
        {
            var preDb = preScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var plant = await preDb.Plants.AsNoTracking().SingleAsync(p => p.Id == env.PrimaryPlantId);
            Assert.That(plant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
            originalEffectiveDate = plant.StatusEffectiveDate;
        }

        using var response = await client.PostAsJsonAsync($"/api/orchards/{env.PrimaryOrchardId}/findings", new
        {
            recordedDate = VietnamTodayString(),
            affectedScope = "Plant",
            affectedPlantId = env.PrimaryPlantId,
            description = "Pest cluster on branch"
        });
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        using var postScope = _factory.Services.CreateScope();
        var postDb = postScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var reloadedPlant = await postDb.Plants.AsNoTracking().SingleAsync(p => p.Id == env.PrimaryPlantId);
        Assert.Multiple(() =>
        {
            Assert.That(reloadedPlant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
            Assert.That(reloadedPlant.StatusEffectiveDate, Is.EqualTo(originalEffectiveDate));
        });
    }

    [Test]
    public async Task IT_FND_004_CreateFinding_ForeignTargetsAndInspectionReferenceMasking()
    {
        var env = await SeedTenancyAsync();
        var foreignInspection = await SeedInspectionAsync(
            env.ForeignOrchardId,
            env.ForeignZoneId,
            null,
            null,
            InspectionScope.Zone,
            InspectionOutcome.AbnormalityFound,
            _timeProvider.GetVietnamToday(),
            null,
            null);

        using var client = CreateAuthedClient(env.OwnerAToken);
        var url = $"/api/orchards/{env.PrimaryOrchardId}/findings";

        using (var resp = await client.PostAsJsonAsync(url, new
        {
            recordedDate = VietnamTodayString(),
            affectedScope = "Zone",
            affectedZoneId = env.ForeignZoneId,
            description = "Cross zone"
        }))
        {
            await AssertProblemDetailsRootAsync(resp, HttpStatusCode.NotFound, "Zone.NotFound");
        }

        using (var resp = await client.PostAsJsonAsync(url, new
        {
            recordedDate = VietnamTodayString(),
            affectedScope = "Row",
            affectedRowId = env.ForeignRowId,
            description = "Cross row"
        }))
        {
            await AssertProblemDetailsRootAsync(resp, HttpStatusCode.NotFound, "PlantingRow.NotFound");
        }

        using (var resp = await client.PostAsJsonAsync(url, new
        {
            recordedDate = VietnamTodayString(),
            affectedScope = "Plant",
            affectedPlantId = env.ForeignPlantId,
            description = "Cross plant"
        }))
        {
            await AssertProblemDetailsRootAsync(resp, HttpStatusCode.NotFound, "Plant.NotFound");
        }

        using var foreignInspResp = await client.PostAsJsonAsync(url, new
        {
            recordedDate = VietnamTodayString(),
            affectedScope = "Zone",
            affectedZoneId = env.PrimaryZoneId,
            inspectionResultId = foreignInspection.Id,
            description = "Cross inspection"
        });
        using var missingInspResp = await client.PostAsJsonAsync(url, new
        {
            recordedDate = VietnamTodayString(),
            affectedScope = "Zone",
            affectedZoneId = env.PrimaryZoneId,
            inspectionResultId = Guid.NewGuid(),
            description = "Missing inspection"
        });
        await AssertIdentical404MaskAsync(foreignInspResp, missingInspResp, "Inspection.NotFound");

        using (var resp = await client.PostAsJsonAsync(url, new
        {
            recordedDate = VietnamTodayString(),
            affectedScope = "Zone",
            affectedZoneId = env.PrimaryZoneId,
            inspectionResultId = Guid.Empty,
            description = "Empty inspection guid"
        }))
        {
            await AssertValidationErrorAsync(resp, "inspectionResultId", "Finding.InspectionResultId.Invalid");
        }

        using var nullInspResp = await client.PostAsJsonAsync(url, new
        {
            recordedDate = VietnamTodayString(),
            affectedScope = "Zone",
            affectedZoneId = env.PrimaryZoneId,
            inspectionResultId = (Guid?)null,
            description = "Standalone finding without inspection link"
        });
        Assert.That(nullInspResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
    }

    [Test]
    public async Task IT_FND_005_GetFindingsPaged_MultiStateUnresolvedBoundariesConjunctionsAndQueryGuards()
    {
        var env = await SeedTenancyAsync();
        await SeedFindingsForPagingAsync(env);
        using var client = CreateAuthedClient(env.OwnerAToken);

        using (var unresolvedResp = await client.GetAsync($"/api/orchards/{env.PrimaryOrchardId}/findings?isUnresolved=true&pageNumber=1&pageSize=20"))
        {
            var body = await unresolvedResp.Content.ReadAsStringAsync();
            Assert.That(unresolvedResp.StatusCode, Is.EqualTo(HttpStatusCode.OK), body);
            using var doc = JsonDocument.Parse(body);
            Assert.Multiple(() =>
            {
                Assert.That(doc.RootElement.GetProperty("items").GetArrayLength(), Is.EqualTo(12));
                Assert.That(doc.RootElement.GetProperty("metadata").GetProperty("totalCount").GetInt32(), Is.EqualTo(12));
                var statuses = doc.RootElement.GetProperty("items").EnumerateArray().Select(x => x.GetProperty("status").GetString()).ToList();
                Assert.That(statuses.All(s => !string.Equals(s, "Resolved", StringComparison.Ordinal)), Is.True);
            });
        }

        using (var page1Resp = await client.GetAsync($"/api/orchards/{env.PrimaryOrchardId}/findings?status=OpenMonitoring,UnderTreatment&fromDate=2026-11-01&toDate=2026-11-20&affectedScope=Zone&pageNumber=1&pageSize=4"))
        {
            var body = await page1Resp.Content.ReadAsStringAsync();
            Assert.That(page1Resp.StatusCode, Is.EqualTo(HttpStatusCode.OK), body);
            using var doc = JsonDocument.Parse(body);
            var metadata = doc.RootElement.GetProperty("metadata");
            Assert.Multiple(() =>
            {
                Assert.That(doc.RootElement.GetProperty("items").GetArrayLength(), Is.EqualTo(4));
                Assert.That(metadata.GetProperty("pageNumber").GetInt32(), Is.EqualTo(1));
                Assert.That(metadata.GetProperty("pageSize").GetInt32(), Is.EqualTo(4));
                Assert.That(metadata.GetProperty("totalCount").GetInt32(), Is.EqualTo(10));
                Assert.That(metadata.GetProperty("totalPages").GetInt32(), Is.EqualTo(3));
                Assert.That(metadata.GetProperty("hasPreviousPage").GetBoolean(), Is.False);
                Assert.That(metadata.GetProperty("hasNextPage").GetBoolean(), Is.True);
            });
        }

        _interceptor.Reset();
        using (var page2Resp = await client.GetAsync($"/api/orchards/{env.PrimaryOrchardId}/findings?status=OpenMonitoring,UnderTreatment&fromDate=2026-11-01&toDate=2026-11-20&affectedScope=Zone&pageNumber=2&pageSize=4"))
        {
            var body = await page2Resp.Content.ReadAsStringAsync();
            Assert.That(page2Resp.StatusCode, Is.EqualTo(HttpStatusCode.OK), body);
            using var doc = JsonDocument.Parse(body);
            var metadata = doc.RootElement.GetProperty("metadata");
            Assert.Multiple(() =>
            {
                Assert.That(doc.RootElement.GetProperty("items").GetArrayLength(), Is.EqualTo(4));
                Assert.That(metadata.GetProperty("pageNumber").GetInt32(), Is.EqualTo(2));
                Assert.That(metadata.GetProperty("totalCount").GetInt32(), Is.EqualTo(10));
                Assert.That(metadata.GetProperty("hasPreviousPage").GetBoolean(), Is.True);
                Assert.That(metadata.GetProperty("hasNextPage").GetBoolean(), Is.True);
                Assert.That(_interceptor.WriteCommands, Is.Empty);
                Assert.That(_interceptor.ReadCommands.Any(sql =>
                    sql.Contains("OFFSET", StringComparison.OrdinalIgnoreCase) &&
                    sql.Contains("FETCH NEXT", StringComparison.OrdinalIgnoreCase) &&
                    sql.Contains("ORDER BY", StringComparison.OrdinalIgnoreCase) &&
                    sql.Contains("AND", StringComparison.OrdinalIgnoreCase) &&
                    !sql.Contains("SELECT *", StringComparison.OrdinalIgnoreCase)),
                    Is.True);
            });
        }

        using (var outOfRangeResp = await client.GetAsync($"/api/orchards/{env.PrimaryOrchardId}/findings?pageNumber=999&pageSize=10"))
        {
            Assert.That(outOfRangeResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            using var doc = JsonDocument.Parse(await outOfRangeResp.Content.ReadAsStringAsync());
            Assert.Multiple(() =>
            {
                Assert.That(doc.RootElement.GetProperty("items").GetArrayLength(), Is.EqualTo(0));
                Assert.That(doc.RootElement.GetProperty("metadata").GetProperty("pageNumber").GetInt32(), Is.EqualTo(999));
            });
        }

        using (var r = await client.GetAsync($"/api/orchards/{env.PrimaryOrchardId}/findings?pageNumber=0"))
        {
            await AssertValidationErrorAsync(r, "pageNumber", "Common.PageNumber.OutOfRange");
        }

        using (var r = await client.GetAsync($"/api/orchards/{env.PrimaryOrchardId}/findings?pageSize=101"))
        {
            await AssertValidationErrorAsync(r, "pageSize", "Common.PageSize.OutOfRange");
        }

        using (var r = await client.GetAsync($"/api/orchards/{env.PrimaryOrchardId}/findings?pageNumber=2147483647&pageSize=2"))
        {
            await AssertValidationErrorAsync(r, "pageNumber", "Common.PageNumber.OutOfRange");
        }

        using (var r = await client.GetAsync($"/api/orchards/{env.PrimaryOrchardId}/findings?fromDate=2026-11-20&toDate=2026-11-19"))
        {
            await AssertValidationErrorAsync(r, "fromDate", "Finding.DateRange.Invalid");
        }

        using (var r = await client.GetAsync($"/api/orchards/{env.PrimaryOrchardId}/findings?status=Resolved&isUnresolved=true"))
        {
            await AssertValidationErrorAsync(r, "status", "Finding.StatusFilter.Conflicting");
        }

        using (var r = await client.GetAsync($"/api/orchards/{env.PrimaryOrchardId}/findings?status=InvalidStatus"))
        {
            await AssertValidationErrorAsync(r, "status", "Finding.Status.Invalid");
        }
    }

    [Test]
    public async Task IT_FND_006_GetFindingById_CapsObservationsAt50TasksAt20AndRetainsFullText()
    {
        var env = await SeedTenancyAsync();
        var longDesc = new string('D', 800);
        var longNotes = new string('N', 600);
        var finding = await SeedFindingWithLargeChildrenAsync(env.PrimaryOrchardId, env.PrimaryZoneId, longDesc, longNotes, 60, 25);

        using var client = CreateAuthedClient(env.OwnerAToken);
        using var response = await client.GetAsync($"/api/orchards/{env.PrimaryOrchardId}/findings/{finding.Id}");
        var body = await response.Content.ReadAsStringAsync();

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), body);

        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;
        var observations = root.GetProperty("observations").EnumerateArray().ToList();
        var tasks = root.GetProperty("linkedCorrectiveTasks").EnumerateArray().ToList();

        Assert.Multiple(() =>
        {
            Assert.That(observations, Has.Count.EqualTo(50));
            Assert.That(root.GetProperty("totalObservationCount").GetInt32(), Is.EqualTo(60));
            Assert.That(root.GetProperty("isObservationListTruncated").GetBoolean(), Is.True);

            Assert.That(tasks, Has.Count.EqualTo(20));
            Assert.That(root.GetProperty("totalCorrectiveTaskCount").GetInt32(), Is.EqualTo(25));
            Assert.That(root.GetProperty("isCorrectiveTaskListTruncated").GetBoolean(), Is.True);

            Assert.That(root.GetProperty("description").GetString(), Is.EqualTo(longDesc));
            Assert.That(root.GetProperty("notes").GetString(), Is.EqualTo(longNotes));

            for (var i = 1; i < observations.Count; i++)
            {
                var prevDate = DateOnly.ParseExact(observations[i - 1].GetProperty("observationDate").GetString()!, "yyyy-MM-dd", CultureInfo.InvariantCulture);
                var currDate = DateOnly.ParseExact(observations[i].GetProperty("observationDate").GetString()!, "yyyy-MM-dd", CultureInfo.InvariantCulture);
                Assert.That(prevDate, Is.GreaterThanOrEqualTo(currDate));
            }

            for (var i = 1; i < tasks.Count; i++)
            {
                var prevDate = DateOnly.ParseExact(tasks[i - 1].GetProperty("executionDate").GetString()!, "yyyy-MM-dd", CultureInfo.InvariantCulture);
                var currDate = DateOnly.ParseExact(tasks[i].GetProperty("executionDate").GetString()!, "yyyy-MM-dd", CultureInfo.InvariantCulture);
                Assert.That(prevDate, Is.GreaterThanOrEqualTo(currDate));
            }
        });
    }

    [Test]
    public async Task IT_FND_007_RouteGuidEmptyReturns400AndMalformedRouteSegmentReturns404()
    {
        var env = await SeedTenancyAsync();
        using var client = CreateAuthedClient(env.OwnerAToken);

        _interceptor.Reset();
        using (var resp = await client.GetAsync("/api/orchards/00000000-0000-0000-0000-000000000000/findings"))
        {
            await AssertValidationErrorAsync(resp, "orchardId", "Common.OrchardId.Invalid");
        }

        using (var resp = await client.GetAsync($"/api/orchards/{env.PrimaryOrchardId}/findings/00000000-0000-0000-0000-000000000000"))
        {
            await AssertValidationErrorAsync(resp, "findingId", "Common.FindingId.Invalid");
        }

        using (var resp = await client.GetAsync("/api/orchards/00000000-0000-0000-0000-000000000000/inspections/00000000-0000-0000-0000-000000000000"))
        {
            await AssertValidationCodePresentAsync(resp, "Common.InspectionId.Invalid");
        }

        Assert.That(_interceptor.ReadCommands, Is.Empty, "Empty route GUID validation must short-circuit pre-DB.");

        using var badOrchardSeg = await client.GetAsync("/api/orchards/not-a-guid/findings");
        using var badFindingSeg = await client.GetAsync($"/api/orchards/{env.PrimaryOrchardId}/findings/not-a-guid");
        await AssertValidationErrorAsync(badOrchardSeg, "orchardId", "Common.InvalidInputType");
        await AssertValidationErrorAsync(badFindingSeg, "findingId", "Common.InvalidInputType");
    }

    [Test]
    public async Task IT_FND_008_GetFindings_CrossTenantReadsMaskedAs404()
    {
        var env = await SeedTenancyAsync();
        var foreignFinding = await SeedFindingAsync(env.ForeignOrchardId, env.ForeignZoneId, FindingStatus.OpenMonitoring);
        using var client = CreateAuthedClient(env.OwnerAToken);

        using var foreignOrchardList = await client.GetAsync($"/api/orchards/{env.ForeignOrchardId}/findings");
        using var missingOrchardList = await client.GetAsync($"/api/orchards/{Guid.NewGuid()}/findings");
        await AssertIdentical404MaskAsync(foreignOrchardList, missingOrchardList, "MemberOrchard.NotFound");

        using var foreignOrchardDetail = await client.GetAsync($"/api/orchards/{env.ForeignOrchardId}/findings/{foreignFinding.Id}");
        using var missingOrchardDetail = await client.GetAsync($"/api/orchards/{Guid.NewGuid()}/findings/{foreignFinding.Id}");
        await AssertIdentical404MaskAsync(foreignOrchardDetail, missingOrchardDetail, "MemberOrchard.NotFound");

        using var foreignFindingOnPrimary = await client.GetAsync($"/api/orchards/{env.PrimaryOrchardId}/findings/{foreignFinding.Id}");
        using var missingFindingOnPrimary = await client.GetAsync($"/api/orchards/{env.PrimaryOrchardId}/findings/{Guid.NewGuid()}");
        await AssertIdentical404MaskAsync(foreignFindingOnPrimary, missingFindingOnPrimary, "Finding.NotFound");
    }

    [Test]
    public async Task IT_FND_009_Findings_EnforcesAuth401Role403AndMalformedJson400()
    {
        var env = await SeedTenancyAsync();
        var fakeFindingId = Guid.NewGuid();
        var today = VietnamTodayString();
        var validCreate = $$"""{"recordedDate":"{{today}}","affectedScope":"Zone","affectedZoneId":"{{env.PrimaryZoneId}}","description":"Spots"}""";
        var validObs = $$"""{"observationDate":"{{today}}","observation":"Note","rowVersion":"AQIDBAUGBwg="}""";
        var validResolve = $$"""{"resolvedDate":"{{today}}","rowVersion":"AQIDBAUGBwg="}""";
        var validCorrective = $$"""{"executionDate":"{{today}}","chosenTreatment":"Spray","findingRowVersion":"AQIDBAUGBwg="}""";

        using (var r = await _client.GetAsync($"/api/orchards/{env.PrimaryOrchardId}/findings"))
        {
            await AssertProblemDetailsRootAsync(r, HttpStatusCode.Unauthorized, "Auth.Unauthorized");
        }

        using (var r = await PostRawJsonAsync(_client, $"/api/orchards/{env.PrimaryOrchardId}/findings", validCreate))
        {
            await AssertProblemDetailsRootAsync(r, HttpStatusCode.Unauthorized, "Auth.Unauthorized");
        }

        using (var r = await _client.GetAsync($"/api/orchards/{env.PrimaryOrchardId}/findings/{fakeFindingId}"))
        {
            await AssertProblemDetailsRootAsync(r, HttpStatusCode.Unauthorized, "Auth.Unauthorized");
        }

        using (var r = await PostRawJsonAsync(_client, $"/api/orchards/{env.PrimaryOrchardId}/findings/{fakeFindingId}/observations", validObs))
        {
            await AssertProblemDetailsRootAsync(r, HttpStatusCode.Unauthorized, "Auth.Unauthorized");
        }

        using (var r = await PostRawJsonAsync(_client, $"/api/orchards/{env.PrimaryOrchardId}/findings/{fakeFindingId}/resolve", validResolve))
        {
            await AssertProblemDetailsRootAsync(r, HttpStatusCode.Unauthorized, "Auth.Unauthorized");
        }

        using (var r = await PostRawJsonAsync(_client, $"/api/orchards/{env.PrimaryOrchardId}/findings/{fakeFindingId}/corrective-tasks", validCorrective))
        {
            await AssertProblemDetailsRootAsync(r, HttpStatusCode.Unauthorized, "Auth.Unauthorized");
        }

        string[] wrongRoleTokens = [env.AdminToken, env.CooperativeRepToken];
        foreach (var wrongRoleToken in wrongRoleTokens)
        {
            using var roleClient = CreateAuthedClient(wrongRoleToken);
            using var r1 = await roleClient.GetAsync($"/api/orchards/{env.PrimaryOrchardId}/findings");
            await AssertProblemDetailsRootAsync(r1, HttpStatusCode.Forbidden, "Auth.Forbidden");
            using var r2 = await PostRawJsonAsync(roleClient, $"/api/orchards/{env.PrimaryOrchardId}/findings", validCreate);
            await AssertProblemDetailsRootAsync(r2, HttpStatusCode.Forbidden, "Auth.Forbidden");
            using var r3 = await roleClient.GetAsync($"/api/orchards/{env.PrimaryOrchardId}/findings/{fakeFindingId}");
            await AssertProblemDetailsRootAsync(r3, HttpStatusCode.Forbidden, "Auth.Forbidden");
            using var r4 = await PostRawJsonAsync(roleClient, $"/api/orchards/{env.PrimaryOrchardId}/findings/{fakeFindingId}/observations", validObs);
            await AssertProblemDetailsRootAsync(r4, HttpStatusCode.Forbidden, "Auth.Forbidden");
            using var r5 = await PostRawJsonAsync(roleClient, $"/api/orchards/{env.PrimaryOrchardId}/findings/{fakeFindingId}/resolve", validResolve);
            await AssertProblemDetailsRootAsync(r5, HttpStatusCode.Forbidden, "Auth.Forbidden");
            using var r6 = await PostRawJsonAsync(roleClient, $"/api/orchards/{env.PrimaryOrchardId}/findings/{fakeFindingId}/corrective-tasks", validCorrective);
            await AssertProblemDetailsRootAsync(r6, HttpStatusCode.Forbidden, "Auth.Forbidden");
        }

        using var ownerClient = CreateAuthedClient(env.OwnerAToken);
        using var malformedResp = await PostRawJsonAsync(ownerClient, $"/api/orchards/{env.PrimaryOrchardId}/findings", "{invalid");
        await AssertValidationCodePresentAsync(malformedResp, "Common.InvalidJsonFormat");
    }

    #endregion

    #region Observations (IT-OBS-001 to IT-OBS-008)

    [Test]
    public async Task IT_OBS_001_AddObservation_OnOpenMonitoring_Returns201LocationAndRotatesRowVersion()
    {
        var env = await SeedTenancyAsync();
        var finding = await SeedFindingAsync(env.PrimaryOrchardId, env.PrimaryZoneId, FindingStatus.OpenMonitoring);
        var v1 = Convert.ToBase64String(finding.RowVersion);
        using var client = CreateAuthedClient(env.OwnerAToken);

        using var response = await client.PostAsJsonAsync(
            $"/api/orchards/{env.PrimaryOrchardId}/findings/{finding.Id}/observations",
            new
            {
                observationDate = VietnamTodayString(),
                observation = "Pest cluster spreading",
                rowVersion = v1
            });
        var body = await response.Content.ReadAsStringAsync();

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created), body);

        using var doc = JsonDocument.Parse(body);
        var v2 = doc.RootElement.GetProperty("updatedFindingRowVersion").GetString()!;
        Assert.Multiple(() =>
        {
            Assert.That(response.Headers.Location?.OriginalString, Does.EndWith($"/api/orchards/{env.PrimaryOrchardId}/findings/{finding.Id}"));
            Assert.That(v2, Is.Not.EqualTo(v1));
            Assert.That(Convert.FromBase64String(v2), Has.Length.EqualTo(8));
        });

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var reloaded = await db.Findings.Include(f => f.Observations).AsNoTracking().SingleAsync(f => f.Id == finding.Id);
        Assert.Multiple(() =>
        {
            Assert.That(reloaded.Status, Is.EqualTo(FindingStatus.OpenMonitoring));
            Assert.That(reloaded.Observations, Has.Count.EqualTo(1));
            Assert.That(reloaded.Observations.Single().Observation, Is.EqualTo("Pest cluster spreading"));
            Assert.That(Convert.ToBase64String(reloaded.RowVersion), Is.EqualTo(v2));
        });
    }

    [Test]
    public async Task IT_OBS_002_AddObservation_StaleToken_PrecedesTerminalAlreadyResolvedCheck()
    {
        var env = await SeedTenancyAsync();
        var openFinding = await SeedFindingAsync(env.PrimaryOrchardId, env.PrimaryZoneId, FindingStatus.OpenMonitoring);
        var resolvedFinding = await SeedFindingAsync(env.PrimaryOrchardId, env.PrimaryZoneId, FindingStatus.Resolved);
        var staleToken = GetUnmatching8ByteToken(openFinding.RowVersion, resolvedFinding.RowVersion);
        using var client = CreateAuthedClient(env.OwnerAToken);

        using var respOpen = await client.PostAsJsonAsync(
            $"/api/orchards/{env.PrimaryOrchardId}/findings/{openFinding.Id}/observations",
            new { observationDate = VietnamTodayString(), observation = "Stale open", rowVersion = staleToken });
        using var respResolved = await client.PostAsJsonAsync(
            $"/api/orchards/{env.PrimaryOrchardId}/findings/{resolvedFinding.Id}/observations",
            new { observationDate = VietnamTodayString(), observation = "Stale resolved", rowVersion = staleToken });

        await AssertProblemDetailsRootAsync(respOpen, HttpStatusCode.Conflict, "Common.ConcurrencyConflict");
        await AssertProblemDetailsRootAsync(respResolved, HttpStatusCode.Conflict, "Common.ConcurrencyConflict");

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await db.FindingObservations.CountAsync(o => o.FindingId == openFinding.Id || o.FindingId == resolvedFinding.Id), Is.EqualTo(0));
    }

    [Test]
    public async Task IT_OBS_003_AddObservation_ResolvedWithMatchingToken_Returns409AlreadyResolved()
    {
        var env = await SeedTenancyAsync();
        var resolvedFinding = await SeedFindingAsync(env.PrimaryOrchardId, env.PrimaryZoneId, FindingStatus.Resolved);
        var currentToken = Convert.ToBase64String(resolvedFinding.RowVersion);
        using var client = CreateAuthedClient(env.OwnerAToken);

        using var resp = await client.PostAsJsonAsync(
            $"/api/orchards/{env.PrimaryOrchardId}/findings/{resolvedFinding.Id}/observations",
            new { observationDate = VietnamTodayString(), observation = "After resolved", rowVersion = currentToken });

        await AssertProblemDetailsRootAsync(resp, HttpStatusCode.Conflict, "Finding.AlreadyResolved");

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await db.FindingObservations.CountAsync(o => o.FindingId == resolvedFinding.Id), Is.EqualTo(0));
    }

    [Test]
    public async Task IT_OBS_004_AddObservation_OwnCommitProof_ReturnsV2DespiteSubsequentConcurrentV3()
    {
        var env = await SeedTenancyAsync();
        var finding = await SeedFindingAsync(env.PrimaryOrchardId, env.PrimaryZoneId, FindingStatus.OpenMonitoring);
        var v1 = Convert.ToBase64String(finding.RowVersion);
        using var client = CreateAuthedClient(env.OwnerAToken);

        string? capturedV2 = null;
        string? concurrentV3 = null;

        _interceptor.ArmAfterSaveHook(finding.Id, async (eventData, ct) =>
        {
            var entry = eventData.Context!.ChangeTracker.Entries<Finding>().First(f => f.Entity.Id == finding.Id);
            capturedV2 = Convert.ToBase64String(entry.Entity.RowVersion);

            using var secondClient = CreateAuthedClient(env.OwnerAToken);
            using var secondResp = await secondClient.PostAsJsonAsync(
                $"/api/orchards/{env.PrimaryOrchardId}/findings/{finding.Id}/observations",
                new { observationDate = VietnamTodayString(), observation = "Concurrent V2->V3", rowVersion = capturedV2 },
                ct);
            Assert.That(secondResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
            using var secondDoc = JsonDocument.Parse(await secondResp.Content.ReadAsStringAsync(ct));
            concurrentV3 = secondDoc.RootElement.GetProperty("updatedFindingRowVersion").GetString();
        });

        using var firstResp = await client.PostAsJsonAsync(
            $"/api/orchards/{env.PrimaryOrchardId}/findings/{finding.Id}/observations",
            new { observationDate = VietnamTodayString(), observation = "First V1->V2", rowVersion = v1 });
        var firstBody = await firstResp.Content.ReadAsStringAsync();

        Assert.That(firstResp.StatusCode, Is.EqualTo(HttpStatusCode.Created), firstBody);

        using var doc = JsonDocument.Parse(firstBody);
        var returnedToken = doc.RootElement.GetProperty("updatedFindingRowVersion").GetString();

        Assert.Multiple(() =>
        {
            Assert.That(capturedV2, Is.Not.Null.And.Not.EqualTo(v1));
            Assert.That(concurrentV3, Is.Not.Null.And.Not.EqualTo(capturedV2));
            Assert.That(returnedToken, Is.EqualTo(capturedV2));
            Assert.That(returnedToken, Is.Not.EqualTo(concurrentV3));
        });
    }

    [Test]
    public async Task IT_OBS_005_AddObservation_EnforcesDateTokenAndTextWireGuards()
    {
        var env = await SeedTenancyAsync();
        var finding = await SeedFindingAsync(env.PrimaryOrchardId, env.PrimaryZoneId, FindingStatus.OpenMonitoring);
        var v1 = Convert.ToBase64String(finding.RowVersion);
        var today = _timeProvider.GetVietnamToday();
        var todayStr = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var futureStr = today.AddDays(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        using var client = CreateAuthedClient(env.OwnerAToken);
        var url = $"/api/orchards/{env.PrimaryOrchardId}/findings/{finding.Id}/observations";

        using (var r = await PostRawJsonAsync(client, url, $$"""{"observationDate":null,"observation":"Note","rowVersion":"{{v1}}"}"""))
        {
            await AssertValidationErrorAsync(r, "observationDate", "Finding.ObservationDate.Required");
        }

        using (var r = await PostRawJsonAsync(client, url, $$"""{"observation":"Note","rowVersion":"{{v1}}"}"""))
        {
            await AssertValidationErrorAsync(r, "observationDate", "Finding.ObservationDate.Required");
        }

        using (var r = await PostRawJsonAsync(client, url, $$"""{"observationDate":20261123,"observation":"Note","rowVersion":"{{v1}}"}"""))
        {
            await AssertValidationErrorAsync(r, "observationDate", "Common.InvalidInputType");
        }

        using (var r = await PostRawJsonAsync(client, url, $$"""{"observationDate":"invalid-date","observation":"Note","rowVersion":"{{v1}}"}"""))
        {
            await AssertValidationErrorAsync(r, "observationDate", "Common.InvalidInputType");
        }

        using (var r = await PostRawJsonAsync(client, url, $$"""{"observationDate":"{{futureStr}}","observation":"Note","rowVersion":"{{v1}}"}"""))
        {
            await AssertValidationErrorAsync(r, "observationDate", "Finding.ObservationDate.FutureDateNotAllowed");
        }

        using (var r = await PostRawJsonAsync(client, url, $$"""{"observationDate":"{{todayStr}}","observation":"Note","rowVersion":null}"""))
        {
            await AssertValidationErrorAsync(r, "rowVersion", "Finding.RowVersion.Required");
        }

        using (var r = await PostRawJsonAsync(client, url, $$"""{"observationDate":"{{todayStr}}","observation":"Note"}"""))
        {
            await AssertValidationErrorAsync(r, "rowVersion", "Finding.RowVersion.Required");
        }

        using (var r = await PostRawJsonAsync(client, url, $$"""{"observationDate":"{{todayStr}}","observation":"Note","rowVersion":12345}"""))
        {
            await AssertValidationErrorAsync(r, "rowVersion", "Common.InvalidInputType");
        }

        using (var r = await PostRawJsonAsync(client, url, $$"""{"observationDate":"{{todayStr}}","observation":"Note","rowVersion":true}"""))
        {
            await AssertValidationErrorAsync(r, "rowVersion", "Common.InvalidInputType");
        }

        foreach (var badToken in BadTokenWireValues)
        {
            using var r = await PostRawJsonAsync(client, url, $$"""{"observationDate":"{{todayStr}}","observation":"Note","rowVersion":"{{badToken}}"}""");
            await AssertValidationErrorAsync(r, "rowVersion", "Finding.RowVersion.InvalidFormat");
        }

        foreach (var blankObs in BlankStringJsonLiterals)
        {
            using var r = await PostRawJsonAsync(client, url, $$"""{"observationDate":"{{todayStr}}","observation":{{blankObs}},"rowVersion":"{{v1}}"}""");
            await AssertValidationErrorAsync(r, "observation", "Finding.Observation.Required");
        }

        using (var r = await PostRawJsonAsync(client, url, $$"""{"observationDate":"{{todayStr}}","rowVersion":"{{v1}}"}"""))
        {
            await AssertValidationErrorAsync(r, "observation", "Finding.Observation.Required");
        }

        using (var r = await PostRawJsonAsync(client, url, $$"""{"observationDate":"{{todayStr}}","observation":"{{new string('o', 1001)}}","rowVersion":"{{v1}}"}"""))
        {
            await AssertValidationErrorAsync(r, "observation", "Finding.Observation.TooLong");
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.That(await db.FindingObservations.CountAsync(o => o.FindingId == finding.Id), Is.EqualTo(0));
        }

        using var okResp = await PostRawJsonAsync(client, url, $$"""{"observationDate":"{{todayStr}}","observation":"  {{new string('o', 1000)}}  ","rowVersion":"{{v1}}"}""");
        Assert.That(okResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
    }

    [Test]
    public async Task IT_OBS_006_AddObservation_ForcedScalarTouch_ExecutesSqlUpdateAndRotatesRowVersion()
    {
        var env = await SeedTenancyAsync();
        var finding = await SeedFindingAsync(env.PrimaryOrchardId, env.PrimaryZoneId, FindingStatus.UnderTreatment);
        var v1 = Convert.ToBase64String(finding.RowVersion);
        using var client = CreateAuthedClient(env.OwnerAToken);

        _interceptor.Reset();
        using var resp = await client.PostAsJsonAsync(
            $"/api/orchards/{env.PrimaryOrchardId}/findings/{finding.Id}/observations",
            new { observationDate = VietnamTodayString(), observation = "Observation forces parent update", rowVersion = v1 });
        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        Assert.Multiple(() =>
        {
            Assert.That(_interceptor.WriteCommands.Any(sql =>
                sql.Contains("UPDATE [Findings]", StringComparison.OrdinalIgnoreCase) &&
                sql.Contains("[RowVersion]", StringComparison.OrdinalIgnoreCase)),
                Is.True);
            Assert.That(_interceptor.WriteCommands.Any(sql =>
                sql.Contains("INSERT INTO [FindingObservations]", StringComparison.OrdinalIgnoreCase)),
                Is.True);
        });

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var reloaded = await db.Findings.AsNoTracking().SingleAsync(f => f.Id == finding.Id);
        Assert.Multiple(() =>
        {
            Assert.That(reloaded.Status, Is.EqualTo(FindingStatus.UnderTreatment));
            Assert.That(Convert.ToBase64String(reloaded.RowVersion), Is.Not.EqualTo(v1));
        });
    }

    [Test]
    public async Task IT_OBS_007_AddObservation_PreCommitFault_RollsBackAtomicallyPreservingPreRequestState()
    {
        var env = await SeedTenancyAsync();
        var finding = await SeedFindingAsync(env.PrimaryOrchardId, env.PrimaryZoneId, FindingStatus.UnderTreatment);
        var v1 = finding.RowVersion.ToArray();
        using var client = CreateAuthedClient(env.OwnerAToken);

        int preHistoryCount;
        using (var preScope = _factory.Services.CreateScope())
        {
            var preDb = preScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            preHistoryCount = await preDb.ChangeHistories.CountAsync();
        }

        _interceptor.Reset();
        _interceptor.FailNextCommit = true;

        using var resp = await client.PostAsJsonAsync(
            $"/api/orchards/{env.PrimaryOrchardId}/findings/{finding.Id}/observations",
            new { observationDate = VietnamTodayString(), observation = "Should rollback", rowVersion = Convert.ToBase64String(v1) });

        await AssertProblemDetailsRootAsync(resp, HttpStatusCode.InternalServerError, "Common.UnexpectedError");

        Assert.Multiple(() =>
        {
            Assert.That(_interceptor.SaveChangesCalls, Is.EqualTo(1));
            Assert.That(_interceptor.PrecommitFaultHitCount, Is.EqualTo(1));
        });

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var reloaded = await db.Findings.Include(f => f.Observations).AsNoTracking().SingleAsync(f => f.Id == finding.Id);
        var postHistoryCount = await db.ChangeHistories.CountAsync();
        Assert.Multiple(() =>
        {
            Assert.That(reloaded.Observations, Is.Empty);
            Assert.That(reloaded.Status, Is.EqualTo(FindingStatus.UnderTreatment));
            Assert.That(reloaded.RowVersion, Is.EqualTo(v1));
            Assert.That(postHistoryCount, Is.EqualTo(preHistoryCount));
        });
    }

    [Test]
    public async Task IT_OBS_008_AddObservation_ConcurrentWritersSameToken_OneWins201OneLoses409()
    {
        var env = await SeedTenancyAsync();
        var finding = await SeedFindingAsync(env.PrimaryOrchardId, env.PrimaryZoneId, FindingStatus.OpenMonitoring);
        var v1 = Convert.ToBase64String(finding.RowVersion);

        using var clientA = CreateAuthedClient(env.OwnerAToken);
        using var clientB = CreateAuthedClient(env.OwnerAToken);

        _interceptor.Reset();
        _interceptor.EnableConcurrencyBarrier = true;
        _interceptor.Contender1Arrived = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _interceptor.Contender2Arrived = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        var url = $"/api/orchards/{env.PrimaryOrchardId}/findings/{finding.Id}/observations";
        var taskA = clientA.PostAsJsonAsync(url, new { observationDate = VietnamTodayString(), observation = "Concurrent A", rowVersion = v1 });
        var taskB = clientB.PostAsJsonAsync(url, new { observationDate = VietnamTodayString(), observation = "Concurrent B", rowVersion = v1 });

        var responses = await Task.WhenAll(taskA, taskB);
        var winner = responses.SingleOrDefault(r => r.StatusCode == HttpStatusCode.Created);
        var loser = responses.SingleOrDefault(r => r.StatusCode == HttpStatusCode.Conflict);

        Assert.Multiple(() =>
        {
            Assert.That(winner, Is.Not.Null);
            Assert.That(loser, Is.Not.Null);
        });

        await AssertProblemDetailsRootAsync(loser!, HttpStatusCode.Conflict, "Common.ConcurrencyConflict");

        using var winnerDoc = JsonDocument.Parse(await winner!.Content.ReadAsStringAsync());
        var v2 = winnerDoc.RootElement.GetProperty("updatedFindingRowVersion").GetString();

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var obsCount = await db.FindingObservations.CountAsync(o => o.FindingId == finding.Id);
        var reloaded = await db.Findings.AsNoTracking().SingleAsync(f => f.Id == finding.Id);
        Assert.Multiple(() =>
        {
            Assert.That(obsCount, Is.EqualTo(1));
            Assert.That(Convert.ToBase64String(reloaded.RowVersion), Is.EqualTo(v2));
        });

        winner.Dispose();
        loser.Dispose();
    }

    #endregion

    #region Resolution (IT-RES-001 to IT-RES-008)

    [Test]
    public async Task IT_RES_001_ResolveFinding_BaselineAndOwnCommitTokenDiscriminator()
    {
        var env = await SeedTenancyAsync();
        using var client = CreateAuthedClient(env.OwnerAToken);
        var todayStr = VietnamTodayString();

        var baselineFinding = await SeedFindingAsync(env.PrimaryOrchardId, env.PrimaryZoneId, FindingStatus.UnderTreatment);
        var baseV1 = Convert.ToBase64String(baselineFinding.RowVersion);

        using (var baseResp = await client.PostAsJsonAsync(
            $"/api/orchards/{env.PrimaryOrchardId}/findings/{baselineFinding.Id}/resolve",
            new { resolvedDate = todayStr, concludingObservation = (string?)null, rowVersion = baseV1 }))
        {
            var body = await baseResp.Content.ReadAsStringAsync();
            Assert.That(baseResp.StatusCode, Is.EqualTo(HttpStatusCode.OK), body);
            using var doc = JsonDocument.Parse(body);
            var baseV2 = doc.RootElement.GetProperty("rowVersion").GetString()!;

            Assert.Multiple(() =>
            {
                Assert.That(doc.RootElement.GetProperty("status").GetString(), Is.EqualTo("Resolved"));
                Assert.That(doc.RootElement.GetProperty("resolvedDate").GetString(), Is.EqualTo(todayStr));
                Assert.That(baseV2, Is.Not.EqualTo(baseV1));
            });

            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var reloaded = await db.Findings.AsNoTracking().SingleAsync(f => f.Id == baselineFinding.Id);
            Assert.Multiple(() =>
            {
                Assert.That(reloaded.Status, Is.EqualTo(FindingStatus.Resolved));
                Assert.That(reloaded.ResolvedDate, Is.EqualTo(_timeProvider.GetVietnamToday()));
                Assert.That(Convert.ToBase64String(reloaded.RowVersion), Is.EqualTo(baseV2));
            });
        }

        var ownCommitFinding = await SeedFindingAsync(env.PrimaryOrchardId, env.PrimaryZoneId, FindingStatus.UnderTreatment);
        var ownV1 = Convert.ToBase64String(ownCommitFinding.RowVersion);
        string? capturedV2 = null;
        string? perturbedV3 = null;

        _interceptor.ArmAfterSaveHook(ownCommitFinding.Id, async (eventData, ct) =>
        {
            var entry = eventData.Context!.ChangeTracker.Entries<Finding>().First(f => f.Entity.Id == ownCommitFinding.Id);
            capturedV2 = Convert.ToBase64String(entry.Entity.RowVersion);

            using var perturbScope = _factory.Services.CreateScope();
            var perturbDb = perturbScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await perturbDb.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE [Findings] SET [Notes] = [Notes] WHERE [Id] = {ownCommitFinding.Id}",
                ct);
            var postPerturb = await perturbDb.Findings.AsNoTracking().SingleAsync(f => f.Id == ownCommitFinding.Id, ct);
            perturbedV3 = Convert.ToBase64String(postPerturb.RowVersion);
        });

        using var ownResp = await client.PostAsJsonAsync(
            $"/api/orchards/{env.PrimaryOrchardId}/findings/{ownCommitFinding.Id}/resolve",
            new { resolvedDate = todayStr, concludingObservation = (string?)null, rowVersion = ownV1 });
        var ownBody = await ownResp.Content.ReadAsStringAsync();

        Assert.That(ownResp.StatusCode, Is.EqualTo(HttpStatusCode.OK), ownBody);
        using var ownDoc = JsonDocument.Parse(ownBody);
        var returnedToken = ownDoc.RootElement.GetProperty("rowVersion").GetString();

        Assert.Multiple(() =>
        {
            Assert.That(capturedV2, Is.Not.Null.And.Not.EqualTo(ownV1));
            Assert.That(perturbedV3, Is.Not.Null.And.Not.EqualTo(capturedV2));
            Assert.That(returnedToken, Is.EqualTo(capturedV2));
            Assert.That(returnedToken, Is.Not.EqualTo(perturbedV3));
        });

        using var postScope = _factory.Services.CreateScope();
        var postDb = postScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var finalEntity = await postDb.Findings.AsNoTracking().SingleAsync(f => f.Id == ownCommitFinding.Id);
        Assert.Multiple(() =>
        {
            Assert.That(finalEntity.Status, Is.EqualTo(FindingStatus.Resolved));
            Assert.That(Convert.ToBase64String(finalEntity.RowVersion), Is.EqualTo(perturbedV3));
        });
    }

    [Test]
    public async Task IT_RES_002_ResolveFinding_StaleToken_PrecedesTerminalAlreadyResolvedCheck()
    {
        var env = await SeedTenancyAsync();
        var activeFinding = await SeedFindingAsync(env.PrimaryOrchardId, env.PrimaryZoneId, FindingStatus.UnderTreatment);
        var resolvedFinding = await SeedFindingAsync(env.PrimaryOrchardId, env.PrimaryZoneId, FindingStatus.Resolved);
        var staleToken = GetUnmatching8ByteToken(activeFinding.RowVersion, resolvedFinding.RowVersion);
        using var client = CreateAuthedClient(env.OwnerAToken);

        using var respActive = await client.PostAsJsonAsync(
            $"/api/orchards/{env.PrimaryOrchardId}/findings/{activeFinding.Id}/resolve",
            new { resolvedDate = VietnamTodayString(), rowVersion = staleToken });
        using var respResolved = await client.PostAsJsonAsync(
            $"/api/orchards/{env.PrimaryOrchardId}/findings/{resolvedFinding.Id}/resolve",
            new { resolvedDate = VietnamTodayString(), rowVersion = staleToken });

        await AssertProblemDetailsRootAsync(respActive, HttpStatusCode.Conflict, "Common.ConcurrencyConflict");
        await AssertProblemDetailsRootAsync(respResolved, HttpStatusCode.Conflict, "Common.ConcurrencyConflict");
    }

    [Test]
    public async Task IT_RES_003_ResolveFinding_AlreadyResolvedWithMatchingToken_Returns409AlreadyResolved()
    {
        var env = await SeedTenancyAsync();
        var resolvedFinding = await SeedFindingAsync(env.PrimaryOrchardId, env.PrimaryZoneId, FindingStatus.Resolved);
        var token = Convert.ToBase64String(resolvedFinding.RowVersion);
        using var client = CreateAuthedClient(env.OwnerAToken);

        using var resp = await client.PostAsJsonAsync(
            $"/api/orchards/{env.PrimaryOrchardId}/findings/{resolvedFinding.Id}/resolve",
            new { resolvedDate = VietnamTodayString(), rowVersion = token });

        await AssertProblemDetailsRootAsync(resp, HttpStatusCode.Conflict, "Finding.AlreadyResolved");
    }

    [Test]
    public async Task IT_RES_004_ResolveFinding_ConcludingObservationWhitespaceVsNonBlankPersistence()
    {
        var env = await SeedTenancyAsync();
        var finding1 = await SeedFindingAsync(env.PrimaryOrchardId, env.PrimaryZoneId, FindingStatus.UnderTreatment);
        var finding2 = await SeedFindingAsync(env.PrimaryOrchardId, env.PrimaryZoneId, FindingStatus.UnderTreatment);
        using var client = CreateAuthedClient(env.OwnerAToken);

        using var r1 = await client.PostAsJsonAsync(
            $"/api/orchards/{env.PrimaryOrchardId}/findings/{finding1.Id}/resolve",
            new { resolvedDate = VietnamTodayString(), concludingObservation = "   ", rowVersion = Convert.ToBase64String(finding1.RowVersion) });
        Assert.That(r1.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var r2 = await client.PostAsJsonAsync(
            $"/api/orchards/{env.PrimaryOrchardId}/findings/{finding2.Id}/resolve",
            new { resolvedDate = VietnamTodayString(), concludingObservation = "Pest eradicated completely", rowVersion = Convert.ToBase64String(finding2.RowVersion) });
        Assert.That(r2.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var obs1 = await db.FindingObservations.Where(o => o.FindingId == finding1.Id).ToListAsync();
        var obs2 = await db.FindingObservations.Where(o => o.FindingId == finding2.Id).ToListAsync();

        Assert.Multiple(() =>
        {
            Assert.That(obs1, Is.Empty);
            Assert.That(obs2, Has.Count.EqualTo(1));
            Assert.That(obs2[0].Observation, Is.EqualTo("Pest eradicated completely"));
        });
    }

    [Test]
    public async Task IT_RES_005_ResolveFinding_EnforcesDateTokenAndConcludingObservationWireGuards()
    {
        var env = await SeedTenancyAsync();
        var finding = await SeedFindingAsync(env.PrimaryOrchardId, env.PrimaryZoneId, FindingStatus.UnderTreatment);
        var v1 = Convert.ToBase64String(finding.RowVersion);
        var today = _timeProvider.GetVietnamToday();
        var todayStr = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var futureStr = today.AddDays(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        using var client = CreateAuthedClient(env.OwnerAToken);
        var url = $"/api/orchards/{env.PrimaryOrchardId}/findings/{finding.Id}/resolve";

        using (var r = await PostRawJsonAsync(client, url, $$"""{"resolvedDate":null,"rowVersion":"{{v1}}"}"""))
        {
            await AssertValidationErrorAsync(r, "resolvedDate", "Finding.ResolvedDate.Required");
        }

        using (var r = await PostRawJsonAsync(client, url, $$"""{"rowVersion":"{{v1}}"}"""))
        {
            await AssertValidationErrorAsync(r, "resolvedDate", "Finding.ResolvedDate.Required");
        }

        using (var r = await PostRawJsonAsync(client, url, $$"""{"resolvedDate":20261123,"rowVersion":"{{v1}}"}"""))
        {
            await AssertValidationErrorAsync(r, "resolvedDate", "Common.InvalidInputType");
        }

        using (var r = await PostRawJsonAsync(client, url, $$"""{"resolvedDate":"invalid-date","rowVersion":"{{v1}}"}"""))
        {
            await AssertValidationErrorAsync(r, "resolvedDate", "Common.InvalidInputType");
        }

        using (var r = await PostRawJsonAsync(client, url, $$"""{"resolvedDate":"{{futureStr}}","rowVersion":"{{v1}}"}"""))
        {
            await AssertValidationErrorAsync(r, "resolvedDate", "Finding.ResolvedDate.FutureDateNotAllowed");
        }

        using (var r = await PostRawJsonAsync(client, url, $$"""{"resolvedDate":"{{todayStr}}","rowVersion":null}"""))
        {
            await AssertValidationErrorAsync(r, "rowVersion", "Finding.RowVersion.Required");
        }

        using (var r = await PostRawJsonAsync(client, url, $$"""{"resolvedDate":"{{todayStr}}"}"""))
        {
            await AssertValidationErrorAsync(r, "rowVersion", "Finding.RowVersion.Required");
        }

        using (var r = await PostRawJsonAsync(client, url, $$"""{"resolvedDate":"{{todayStr}}","rowVersion":12345}"""))
        {
            await AssertValidationErrorAsync(r, "rowVersion", "Common.InvalidInputType");
        }

        using (var r = await PostRawJsonAsync(client, url, $$"""{"resolvedDate":"{{todayStr}}","rowVersion":true}"""))
        {
            await AssertValidationErrorAsync(r, "rowVersion", "Common.InvalidInputType");
        }

        foreach (var badToken in BadTokenWireValues)
        {
            using var r = await PostRawJsonAsync(client, url, $$"""{"resolvedDate":"{{todayStr}}","rowVersion":"{{badToken}}"}""");
            await AssertValidationErrorAsync(r, "rowVersion", "Finding.RowVersion.InvalidFormat");
        }

        using (var r = await PostRawJsonAsync(client, url, $$"""{"resolvedDate":"{{todayStr}}","concludingObservation":"{{new string('r', 1001)}}","rowVersion":"{{v1}}"}"""))
        {
            await AssertValidationErrorAsync(r, "concludingObservation", "Finding.Observation.TooLong");
        }

        using var okResp = await PostRawJsonAsync(client, url, $$"""{"resolvedDate":"{{todayStr}}","concludingObservation":"  {{new string('r', 1000)}}  ","rowVersion":"{{v1}}"}""");
        Assert.That(okResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task IT_RES_006_ResolveFinding_MasksForeignAndExcludesResolvedFromUnresolvedQuery()
    {
        var env = await SeedTenancyAsync();
        var ownedFinding = await SeedFindingAsync(env.PrimaryOrchardId, env.PrimaryZoneId, FindingStatus.OpenMonitoring);
        var foreignFinding = await SeedFindingAsync(env.ForeignOrchardId, env.ForeignZoneId, FindingStatus.OpenMonitoring);
        using var client = CreateAuthedClient(env.OwnerAToken);

        using (var resp = await client.PostAsJsonAsync(
            $"/api/orchards/{env.PrimaryOrchardId}/findings/{foreignFinding.Id}/resolve",
            new { resolvedDate = VietnamTodayString(), rowVersion = Convert.ToBase64String(foreignFinding.RowVersion) }))
        {
            await AssertProblemDetailsRootAsync(resp, HttpStatusCode.NotFound, "Finding.NotFound");
        }

        using (var resp = await client.PostAsJsonAsync(
            $"/api/orchards/{env.ForeignOrchardId}/findings/{ownedFinding.Id}/resolve",
            new { resolvedDate = VietnamTodayString(), rowVersion = Convert.ToBase64String(ownedFinding.RowVersion) }))
        {
            await AssertProblemDetailsRootAsync(resp, HttpStatusCode.NotFound, "MemberOrchard.NotFound");
        }

        using var resolveOk = await client.PostAsJsonAsync(
            $"/api/orchards/{env.PrimaryOrchardId}/findings/{ownedFinding.Id}/resolve",
            new { resolvedDate = VietnamTodayString(), rowVersion = Convert.ToBase64String(ownedFinding.RowVersion) });
        Assert.That(resolveOk.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var unresolvedList = await client.GetAsync($"/api/orchards/{env.PrimaryOrchardId}/findings?isUnresolved=true");
        Assert.That(unresolvedList.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var doc = JsonDocument.Parse(await unresolvedList.Content.ReadAsStringAsync());
        var ids = doc.RootElement.GetProperty("items").EnumerateArray().Select(x => x.GetProperty("id").GetGuid()).ToList();
        Assert.That(ids, Does.Not.Contain(ownedFinding.Id));
    }

    [Test]
    public async Task IT_RES_007_ResolveFinding_PreCommitFault_RollsBackAtomicallyPreservingStatusAndToken()
    {
        var env = await SeedTenancyAsync();
        var finding = await SeedFindingAsync(env.PrimaryOrchardId, env.PrimaryZoneId, FindingStatus.UnderTreatment);
        var v1 = finding.RowVersion.ToArray();
        using var client = CreateAuthedClient(env.OwnerAToken);

        int preHistoryCount;
        using (var preScope = _factory.Services.CreateScope())
        {
            var preDb = preScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            preHistoryCount = await preDb.ChangeHistories.CountAsync();
        }

        _interceptor.Reset();
        _interceptor.FailNextCommit = true;

        using var resp = await client.PostAsJsonAsync(
            $"/api/orchards/{env.PrimaryOrchardId}/findings/{finding.Id}/resolve",
            new
            {
                resolvedDate = VietnamTodayString(),
                concludingObservation = "Concluding note must rollback",
                rowVersion = Convert.ToBase64String(v1)
            });

        await AssertProblemDetailsRootAsync(resp, HttpStatusCode.InternalServerError, "Common.UnexpectedError");
        Assert.Multiple(() =>
        {
            Assert.That(_interceptor.SaveChangesCalls, Is.EqualTo(1));
            Assert.That(_interceptor.PrecommitFaultHitCount, Is.EqualTo(1));
        });

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var reloaded = await db.Findings.Include(f => f.Observations).AsNoTracking().SingleAsync(f => f.Id == finding.Id);
        var postHistoryCount = await db.ChangeHistories.CountAsync();
        Assert.Multiple(() =>
        {
            Assert.That(reloaded.Status, Is.EqualTo(FindingStatus.UnderTreatment));
            Assert.That(reloaded.ResolvedDate, Is.Null);
            Assert.That(reloaded.RowVersion, Is.EqualTo(v1));
            Assert.That(reloaded.Observations, Is.Empty);
            Assert.That(postHistoryCount, Is.EqualTo(preHistoryCount));
        });
    }

    [Test]
    public async Task IT_RES_008_ResolveVsAddObservation_ConcurrentMixedRace_OneWinnerOne409ZeroPartialDeltas()
    {
        var env = await SeedTenancyAsync();
        var finding = await SeedFindingAsync(env.PrimaryOrchardId, env.PrimaryZoneId, FindingStatus.UnderTreatment);
        var v1 = Convert.ToBase64String(finding.RowVersion);

        using var resolveClient = CreateAuthedClient(env.OwnerAToken);
        using var obsClient = CreateAuthedClient(env.OwnerAToken);

        _interceptor.Reset();
        _interceptor.EnableConcurrencyBarrier = true;
        _interceptor.Contender1Arrived = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _interceptor.Contender2Arrived = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        var resolveTask = resolveClient.PostAsJsonAsync(
            $"/api/orchards/{env.PrimaryOrchardId}/findings/{finding.Id}/resolve",
            new { resolvedDate = VietnamTodayString(), rowVersion = v1 });
        var obsTask = obsClient.PostAsJsonAsync(
            $"/api/orchards/{env.PrimaryOrchardId}/findings/{finding.Id}/observations",
            new { observationDate = VietnamTodayString(), observation = "Concurrent obs", rowVersion = v1 });

        await Task.WhenAll(resolveTask, obsTask);
        using var resolveResp = await resolveTask;
        using var obsResp = await obsTask;

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var reloaded = await db.Findings.Include(f => f.Observations).AsNoTracking().SingleAsync(f => f.Id == finding.Id);

        if (resolveResp.StatusCode == HttpStatusCode.OK)
        {
            await AssertProblemDetailsRootAsync(obsResp, HttpStatusCode.Conflict, "Common.ConcurrencyConflict");
            Assert.Multiple(() =>
            {
                Assert.That(reloaded.Status, Is.EqualTo(FindingStatus.Resolved));
                Assert.That(reloaded.Observations, Is.Empty);
            });
        }
        else
        {
            Assert.That(obsResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
            await AssertProblemDetailsRootAsync(resolveResp, HttpStatusCode.Conflict, "Common.ConcurrencyConflict");
            Assert.Multiple(() =>
            {
                Assert.That(reloaded.Status, Is.EqualTo(FindingStatus.UnderTreatment));
                Assert.That(reloaded.ResolvedDate, Is.Null);
                Assert.That(reloaded.Observations, Has.Count.EqualTo(1));
            });
        }
    }

    #endregion

    #region Corrective Care Tasks (IT-CRV-001 to IT-CRV-010)

    [Test]
    public async Task IT_CRV_001_CreateCorrectiveTask_BaselineAndOwnCommitTokenDiscriminator()
    {
        var env = await SeedTenancyAsync();
        using var client = CreateAuthedClient(env.OwnerAToken);
        var executionDateStr = _timeProvider.GetVietnamToday().AddDays(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        var baseFinding = await SeedFindingAsync(env.PrimaryOrchardId, env.PrimaryZoneId, FindingStatus.OpenMonitoring);
        var baseV1 = Convert.ToBase64String(baseFinding.RowVersion);

        using (var baseResp = await client.PostAsJsonAsync(
            $"/api/orchards/{env.PrimaryOrchardId}/findings/{baseFinding.Id}/corrective-tasks",
            new
            {
                executionDate = executionDateStr,
                chosenTreatment = "Bio-fungicide spray",
                findingRowVersion = baseV1,
                plannedResources = (object[])[]
            }))
        {
            var body = await baseResp.Content.ReadAsStringAsync();
            Assert.That(baseResp.StatusCode, Is.EqualTo(HttpStatusCode.Created), body);

            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            var taskId = root.GetProperty("id").GetGuid();
            var baseV2 = root.GetProperty("updatedFindingRowVersion").GetString()!;

            Assert.Multiple(() =>
            {
                Assert.That(baseResp.Headers.Location?.OriginalString, Does.EndWith($"/api/care-tasks/{taskId}"));
                Assert.That(root.GetProperty("taskType").GetString(), Is.EqualTo("Corrective"));
                Assert.That(root.GetProperty("status").GetString(), Is.EqualTo("Scheduled"));
                Assert.That(baseV2, Is.Not.EqualTo(baseV1));
            });

            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var reloadedFinding = await db.Findings.AsNoTracking().SingleAsync(f => f.Id == baseFinding.Id);
            var reloadedTask = await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == taskId);
            var historyCount = await db.ChangeHistories.CountAsync(h => h.EntityId == taskId || h.EntityId == baseFinding.Id);

            Assert.Multiple(() =>
            {
                Assert.That(reloadedFinding.Status, Is.EqualTo(FindingStatus.UnderTreatment));
                Assert.That(Convert.ToBase64String(reloadedFinding.RowVersion), Is.EqualTo(baseV2));
                Assert.That(reloadedTask.TargetScope, Is.EqualTo(CareTaskTargetScope.Zone));
                Assert.That(reloadedTask.TargetZoneId, Is.EqualTo(env.PrimaryZoneId));
                Assert.That(reloadedTask.FindingId, Is.EqualTo(baseFinding.Id));
                Assert.That(historyCount, Is.GreaterThanOrEqualTo(1));
            });
        }

        var ownCommitFinding = await SeedFindingAsync(env.PrimaryOrchardId, env.PrimaryZoneId, FindingStatus.OpenMonitoring);
        var ownV1 = Convert.ToBase64String(ownCommitFinding.RowVersion);
        string? capturedV2 = null;
        string? concurrentV3 = null;

        _interceptor.ArmAfterSaveHook(ownCommitFinding.Id, async (eventData, ct) =>
        {
            var entry = eventData.Context!.ChangeTracker.Entries<Finding>().First(f => f.Entity.Id == ownCommitFinding.Id);
            capturedV2 = Convert.ToBase64String(entry.Entity.RowVersion);

            using var secondClient = CreateAuthedClient(env.OwnerAToken);
            using var obsResp = await secondClient.PostAsJsonAsync(
                $"/api/orchards/{env.PrimaryOrchardId}/findings/{ownCommitFinding.Id}/observations",
                new { observationDate = VietnamTodayString(), observation = "Concurrent writer V2->V3", rowVersion = capturedV2 },
                ct);
            Assert.That(obsResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
            using var obsDoc = JsonDocument.Parse(await obsResp.Content.ReadAsStringAsync(ct));
            concurrentV3 = obsDoc.RootElement.GetProperty("updatedFindingRowVersion").GetString();
        });

        using var ownResp = await client.PostAsJsonAsync(
            $"/api/orchards/{env.PrimaryOrchardId}/findings/{ownCommitFinding.Id}/corrective-tasks",
            new
            {
                executionDate = executionDateStr,
                chosenTreatment = "Own-commit test treatment",
                findingRowVersion = ownV1
            });
        var ownBody = await ownResp.Content.ReadAsStringAsync();

        Assert.That(ownResp.StatusCode, Is.EqualTo(HttpStatusCode.Created), ownBody);
        using var ownDoc = JsonDocument.Parse(ownBody);
        var returnedV2 = ownDoc.RootElement.GetProperty("updatedFindingRowVersion").GetString();

        Assert.Multiple(() =>
        {
            Assert.That(capturedV2, Is.Not.Null.And.Not.EqualTo(ownV1));
            Assert.That(concurrentV3, Is.Not.Null.And.Not.EqualTo(capturedV2));
            Assert.That(returnedV2, Is.EqualTo(capturedV2));
            Assert.That(returnedV2, Is.Not.EqualTo(concurrentV3));
        });

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var finalFinding = await verifyDb.Findings.Include(f => f.Observations).AsNoTracking().SingleAsync(f => f.Id == ownCommitFinding.Id);
        var finalTaskCount = await verifyDb.CareTasks.CountAsync(t => t.FindingId == ownCommitFinding.Id);
        Assert.Multiple(() =>
        {
            Assert.That(Convert.ToBase64String(finalFinding.RowVersion), Is.EqualTo(concurrentV3));
            Assert.That(finalFinding.Observations, Has.Count.EqualTo(1));
            Assert.That(finalTaskCount, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task IT_CRV_002_CreateCorrectiveTask_PlannedResourcesMatrixAndDecimal18Scale4Bounds()
    {
        var env = await SeedTenancyAsync();
        var material = await SeedInventoryMaterialAsync(env.PrimaryOrchardId, 50m, 0m);
        var finding1 = await SeedFindingAsync(env.PrimaryOrchardId, env.PrimaryZoneId, FindingStatus.OpenMonitoring);
        var v1 = Convert.ToBase64String(finding1.RowVersion);
        var execDate = _timeProvider.GetVietnamToday().AddDays(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        using var client = CreateAuthedClient(env.OwnerAToken);
        var url1 = $"/api/orchards/{env.PrimaryOrchardId}/findings/{finding1.Id}/corrective-tasks";

        using (var r = await PostRawJsonAsync(client, url1, $$"""{"executionDate":"{{execDate}}","chosenTreatment":"Spray","findingRowVersion":"{{v1}}","plannedResources":[null]}"""))
        {
            await AssertValidationErrorAsync(r, "plannedResources[0]", "CareTask.PlannedResources.ElementRequired");
        }

        using (var r = await PostRawJsonAsync(client, url1, $$"""{"executionDate":"{{execDate}}","chosenTreatment":"Spray","findingRowVersion":"{{v1}}","plannedResources":[{"inventoryItemId":"{{material.Id}}","plannedQuantity":1},{"inventoryItemId":"{{material.Id}}","plannedQuantity":2}]}"""))
        {
            await AssertValidationErrorAsync(r, "plannedResources", "CareTask.PlannedResources.DuplicateItem");
        }

        using (var r = await PostRawJsonAsync(client, url1, $$"""{"executionDate":"{{execDate}}","chosenTreatment":"Spray","findingRowVersion":"{{v1}}","plannedResources":[{"inventoryItemId":"00000000-0000-0000-0000-000000000000","plannedQuantity":1}]}"""))
        {
            await AssertValidationErrorAsync(r, "plannedResources[0].inventoryItemId", "CareTask.PlannedResources.ItemIdRequired");
        }

        using (var r = await PostRawJsonAsync(client, url1, $$"""{"executionDate":"{{execDate}}","chosenTreatment":"Spray","findingRowVersion":"{{v1}}","plannedResources":[{"inventoryItemId":"not-a-guid","plannedQuantity":1}]}"""))
        {
            await AssertValidationErrorAsync(r, "plannedResources[0].inventoryItemId", "Common.InvalidInputType");
        }

        using (var r = await PostRawJsonAsync(client, url1, $$"""{"executionDate":"{{execDate}}","chosenTreatment":"Spray","findingRowVersion":"{{v1}}","plannedResources":[{"inventoryItemId":null,"plannedQuantity":1}]}"""))
        {
            await AssertValidationErrorAsync(r, "plannedResources[0].inventoryItemId", "CareTask.PlannedResources.ItemIdRequired");
        }

        using (var r = await PostRawJsonAsync(client, url1, $$"""{"executionDate":"{{execDate}}","chosenTreatment":"Spray","findingRowVersion":"{{v1}}","plannedResources":[{"plannedQuantity":1}]}"""))
        {
            await AssertValidationErrorAsync(r, "plannedResources[0].inventoryItemId", "CareTask.PlannedResources.ItemIdRequired");
        }

        using (var r = await PostRawJsonAsync(client, url1, $$"""{"executionDate":"{{execDate}}","chosenTreatment":"Spray","findingRowVersion":"{{v1}}","plannedResources":[{"inventoryItemId":"{{material.Id}}","plannedQuantity":null}]}"""))
        {
            await AssertValidationErrorAsync(r, "plannedResources[0].plannedQuantity", "CareTask.PlannedResources.InvalidQuantity");
        }

        using (var r = await PostRawJsonAsync(client, url1, $$"""{"executionDate":"{{execDate}}","chosenTreatment":"Spray","findingRowVersion":"{{v1}}","plannedResources":[{"inventoryItemId":"{{material.Id}}"}]}"""))
        {
            await AssertValidationErrorAsync(r, "plannedResources[0].plannedQuantity", "CareTask.PlannedResources.InvalidQuantity");
        }

        foreach (var badQty in InvalidDecimalQuantities)
        {
            using var r = await PostRawJsonAsync(client, url1, $$"""{"executionDate":"{{execDate}}","chosenTreatment":"Spray","findingRowVersion":"{{v1}}","plannedResources":[{"inventoryItemId":"{{material.Id}}","plannedQuantity":{{badQty}}}]}""");
            await AssertValidationErrorAsync(r, "plannedResources[0].plannedQuantity", "CareTask.PlannedResources.InvalidQuantity");
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.That(await db.CareTasks.CountAsync(t => t.FindingId == finding1.Id), Is.EqualTo(0));
        }

        using (var okDecResp = await PostRawJsonAsync(client, url1, $$"""{"executionDate":"{{execDate}}","chosenTreatment":"Spray","findingRowVersion":"{{v1}}","plannedResources":[{"inventoryItemId":"{{material.Id}}","plannedQuantity":12.3450}]}"""))
        {
            Assert.That(okDecResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        }

        var finding2 = await SeedFindingAsync(env.PrimaryOrchardId, env.PrimaryZoneId, FindingStatus.OpenMonitoring);
        var v2 = Convert.ToBase64String(finding2.RowVersion);
        using var nullResResp = await PostRawJsonAsync(
            client,
            $"/api/orchards/{env.PrimaryOrchardId}/findings/{finding2.Id}/corrective-tasks",
            $$"""{"executionDate":"{{execDate}}","chosenTreatment":"Manual prune","findingRowVersion":"{{v2}}","plannedResources":null}""");
        Assert.That(nullResResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        using var checkScope = _factory.Services.CreateScope();
        var checkDb = checkScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var createdTask2 = await checkDb.CareTasks.Include(t => t.Resources).AsNoTracking().SingleAsync(t => t.FindingId == finding2.Id);
        Assert.That(createdTask2.Resources, Is.Empty);
    }

    [Test]
    public async Task IT_CRV_003_CreateCorrectiveTask_FractionalReusableToolPostDb_Returns400RootInvalidResourceQuantity()
    {
        var env = await SeedTenancyAsync();
        var tool = await SeedInventoryToolAsync(env.PrimaryOrchardId, 5);
        var finding = await SeedFindingAsync(env.PrimaryOrchardId, env.PrimaryZoneId, FindingStatus.OpenMonitoring);
        using var client = CreateAuthedClient(env.OwnerAToken);

        using var resp = await client.PostAsJsonAsync(
            $"/api/orchards/{env.PrimaryOrchardId}/findings/{finding.Id}/corrective-tasks",
            new
            {
                executionDate = _timeProvider.GetVietnamToday().AddDays(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                chosenTreatment = "Tool spray",
                findingRowVersion = Convert.ToBase64String(finding.RowVersion),
                plannedResources = (object[])
                [
                    new { inventoryItemId = tool.Id, plannedQuantity = 2.5m }
                ]
            });

        await AssertRootProblemDetailsWithoutValidationErrorsAsync(resp, HttpStatusCode.BadRequest, "CareTask.InvalidResourceQuantity");

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var taskCount = await db.CareTasks.CountAsync(t => t.FindingId == finding.Id);
        var resCount = await db.TaskResources.CountAsync(r => r.InventoryItemId == tool.Id);
        Assert.Multiple(() =>
        {
            Assert.That(taskCount, Is.EqualTo(0));
            Assert.That(resCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task IT_CRV_004_CreateCorrectiveTask_EnforcesDateTextAndRowVersionWireGuardsOnFreshFixtures()
    {
        var env = await SeedTenancyAsync();
        var f1 = await SeedFindingAsync(env.PrimaryOrchardId, env.PrimaryZoneId, FindingStatus.OpenMonitoring);
        var f2 = await SeedFindingAsync(env.PrimaryOrchardId, env.PrimaryZoneId, FindingStatus.OpenMonitoring);
        var f3 = await SeedFindingAsync(env.PrimaryOrchardId, env.PrimaryZoneId, FindingStatus.OpenMonitoring);
        var v1 = Convert.ToBase64String(f1.RowVersion);
        var today = _timeProvider.GetVietnamToday();
        var todayStr = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var pastStr = today.AddDays(-1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var future30Str = today.AddDays(30).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        using var client = CreateAuthedClient(env.OwnerAToken);
        var url1 = $"/api/orchards/{env.PrimaryOrchardId}/findings/{f1.Id}/corrective-tasks";

        using (var r = await PostRawJsonAsync(client, url1, $$"""{"executionDate":null,"chosenTreatment":"Spray","findingRowVersion":"{{v1}}"}"""))
        {
            await AssertValidationErrorAsync(r, "executionDate", "CareTask.ExecutionDate.Required");
        }

        using (var r = await PostRawJsonAsync(client, url1, $$"""{"chosenTreatment":"Spray","findingRowVersion":"{{v1}}"}"""))
        {
            await AssertValidationErrorAsync(r, "executionDate", "CareTask.ExecutionDate.Required");
        }

        using (var r = await PostRawJsonAsync(client, url1, $$"""{"executionDate":20261123,"chosenTreatment":"Spray","findingRowVersion":"{{v1}}"}"""))
        {
            await AssertValidationErrorAsync(r, "executionDate", "Common.InvalidInputType");
        }

        using (var r = await PostRawJsonAsync(client, url1, $$"""{"executionDate":"invalid-date","chosenTreatment":"Spray","findingRowVersion":"{{v1}}"}"""))
        {
            await AssertValidationErrorAsync(r, "executionDate", "Common.InvalidInputType");
        }

        using (var r = await PostRawJsonAsync(client, url1, $$"""{"executionDate":"{{pastStr}}","chosenTreatment":"Spray","findingRowVersion":"{{v1}}"}"""))
        {
            await AssertValidationErrorAsync(r, "executionDate", "CareTask.ExecutionDate.PastDateNotAllowed");
        }

        foreach (var blankTreat in BlankStringJsonLiterals)
        {
            using var r = await PostRawJsonAsync(client, url1, $$"""{"executionDate":"{{todayStr}}","chosenTreatment":{{blankTreat}},"findingRowVersion":"{{v1}}"}""");
            await AssertValidationErrorAsync(r, "chosenTreatment", "CareTask.Treatment.Required");
        }

        using (var r = await PostRawJsonAsync(client, url1, $$"""{"executionDate":"{{todayStr}}","findingRowVersion":"{{v1}}"}"""))
        {
            await AssertValidationErrorAsync(r, "chosenTreatment", "CareTask.Treatment.Required");
        }

        using (var r = await PostRawJsonAsync(client, url1, $$"""{"executionDate":"{{todayStr}}","chosenTreatment":"{{new string('t', 501)}}","findingRowVersion":"{{v1}}"}"""))
        {
            await AssertValidationErrorAsync(r, "chosenTreatment", "CareTask.Treatment.TooLong");
        }

        using (var r = await PostRawJsonAsync(client, url1, $$"""{"executionDate":"{{todayStr}}","chosenTreatment":"Spray","workInstructions":"{{new string('w', 2001)}}","findingRowVersion":"{{v1}}"}"""))
        {
            await AssertValidationErrorAsync(r, "workInstructions", "CareTask.WorkInstructions.TooLong");
        }

        using (var r = await PostRawJsonAsync(client, url1, $$"""{"executionDate":"{{todayStr}}","chosenTreatment":"Spray","notes":"{{new string('n', 1001)}}","findingRowVersion":"{{v1}}"}"""))
        {
            await AssertValidationErrorAsync(r, "notes", "CareTask.Notes.TooLong");
        }

        using (var r = await PostRawJsonAsync(client, url1, $$"""{"executionDate":"{{todayStr}}","chosenTreatment":"Spray","findingRowVersion":null}"""))
        {
            await AssertValidationErrorAsync(r, "findingRowVersion", "CareTask.FindingRowVersion.Required");
        }

        using (var r = await PostRawJsonAsync(client, url1, $$"""{"executionDate":"{{todayStr}}","chosenTreatment":"Spray"}"""))
        {
            await AssertValidationErrorAsync(r, "findingRowVersion", "CareTask.FindingRowVersion.Required");
        }

        using (var r = await PostRawJsonAsync(client, url1, $$"""{"executionDate":"{{todayStr}}","chosenTreatment":"Spray","findingRowVersion":12345}"""))
        {
            await AssertValidationErrorAsync(r, "findingRowVersion", "Common.InvalidInputType");
        }

        using (var r = await PostRawJsonAsync(client, url1, $$"""{"executionDate":"{{todayStr}}","chosenTreatment":"Spray","findingRowVersion":true}"""))
        {
            await AssertValidationErrorAsync(r, "findingRowVersion", "Common.InvalidInputType");
        }

        foreach (var badToken in BadTokenWireValues)
        {
            using var r = await PostRawJsonAsync(client, url1, $$"""{"executionDate":"{{todayStr}}","chosenTreatment":"Spray","findingRowVersion":"{{badToken}}"}""");
            await AssertValidationErrorAsync(r, "findingRowVersion", "CareTask.FindingRowVersion.InvalidFormat");
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.That(await db.CareTasks.CountAsync(t => t.FindingId == f1.Id), Is.EqualTo(0));
        }

        using var maxBoundResp = await PostRawJsonAsync(
            client,
            url1,
            $$"""{"executionDate":"{{todayStr}}","chosenTreatment":"  {{new string('t', 500)}}  ","workInstructions":"  {{new string('w', 2000)}}  ","notes":"  {{new string('n', 1000)}}  ","findingRowVersion":"{{v1}}"}""");
        Assert.That(maxBoundResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        using var todayResp = await client.PostAsJsonAsync(
            $"/api/orchards/{env.PrimaryOrchardId}/findings/{f2.Id}/corrective-tasks",
            new { executionDate = todayStr, chosenTreatment = "Today spray", findingRowVersion = Convert.ToBase64String(f2.RowVersion) });
        Assert.That(todayResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        using var futureResp = await client.PostAsJsonAsync(
            $"/api/orchards/{env.PrimaryOrchardId}/findings/{f3.Id}/corrective-tasks",
            new { executionDate = future30Str, chosenTreatment = "Scheduled future spray", findingRowVersion = Convert.ToBase64String(f3.RowVersion) });
        Assert.That(futureResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
    }

    [Test]
    public async Task IT_CRV_005_CreateCorrectiveTask_MaterialShortage_ReservesAndReturns2FieldWarning()
    {
        var env = await SeedTenancyAsync();
        var material = await SeedInventoryMaterialAsync(env.PrimaryOrchardId, 10m, 7m);
        var finding = await SeedFindingAsync(env.PrimaryOrchardId, env.PrimaryZoneId, FindingStatus.OpenMonitoring);
        using var client = CreateAuthedClient(env.OwnerAToken);

        using var resp = await client.PostAsJsonAsync(
            $"/api/orchards/{env.PrimaryOrchardId}/findings/{finding.Id}/corrective-tasks",
            new
            {
                executionDate = _timeProvider.GetVietnamToday().AddDays(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                chosenTreatment = "Fungicide treatment",
                findingRowVersion = Convert.ToBase64String(finding.RowVersion),
                plannedResources = (object[])
                [
                    new { inventoryItemId = material.Id, plannedQuantity = 5m }
                ]
            });
        var body = await resp.Content.ReadAsStringAsync();

        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.Created), body);

        using var doc = JsonDocument.Parse(body);
        var warnings = doc.RootElement.GetProperty("shortageWarnings");
        Assert.That(warnings.GetArrayLength(), Is.EqualTo(1));
        var warning = warnings[0];
        var warningKeys = warning.EnumerateObject().Select(p => p.Name).ToArray();

        Assert.Multiple(() =>
        {
            Assert.That(warningKeys, Is.EquivalentTo(ExpectedShortageWarningFields));
            Assert.That(warning.GetProperty("inventoryItemId").GetGuid(), Is.EqualTo(material.Id));
            Assert.That(warning.GetProperty("shortageQuantity").GetDecimal(), Is.EqualTo(2m));
        });

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var reloadedItem = await db.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == material.Id);
        Assert.That(reloadedItem.ReservedQuantity, Is.EqualTo(12m));
    }

    [Test]
    public async Task IT_CRV_006_CreateCorrectiveTask_StaleToken_PrecedesTerminalAlreadyResolvedCheck()
    {
        var env = await SeedTenancyAsync();
        var openFinding = await SeedFindingAsync(env.PrimaryOrchardId, env.PrimaryZoneId, FindingStatus.OpenMonitoring);
        var resolvedFinding = await SeedFindingAsync(env.PrimaryOrchardId, env.PrimaryZoneId, FindingStatus.Resolved);
        var staleToken = GetUnmatching8ByteToken(openFinding.RowVersion, resolvedFinding.RowVersion);
        var execDate = _timeProvider.GetVietnamToday().AddDays(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        using var client = CreateAuthedClient(env.OwnerAToken);

        using var respOpen = await client.PostAsJsonAsync(
            $"/api/orchards/{env.PrimaryOrchardId}/findings/{openFinding.Id}/corrective-tasks",
            new { executionDate = execDate, chosenTreatment = "Stale open", findingRowVersion = staleToken });
        using var respResolved = await client.PostAsJsonAsync(
            $"/api/orchards/{env.PrimaryOrchardId}/findings/{resolvedFinding.Id}/corrective-tasks",
            new { executionDate = execDate, chosenTreatment = "Stale resolved", findingRowVersion = staleToken });

        await AssertProblemDetailsRootAsync(respOpen, HttpStatusCode.Conflict, "Common.ConcurrencyConflict");
        await AssertProblemDetailsRootAsync(respResolved, HttpStatusCode.Conflict, "Common.ConcurrencyConflict");

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await db.CareTasks.CountAsync(t => t.FindingId == openFinding.Id || t.FindingId == resolvedFinding.Id), Is.EqualTo(0));
    }

    [Test]
    public async Task IT_CRV_007_CreateCorrectiveTask_AlreadyResolvedWithMatchingToken_Returns409AlreadyResolved()
    {
        var env = await SeedTenancyAsync();
        var resolvedFinding = await SeedFindingAsync(env.PrimaryOrchardId, env.PrimaryZoneId, FindingStatus.Resolved);
        var execDate = _timeProvider.GetVietnamToday().AddDays(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        using var client = CreateAuthedClient(env.OwnerAToken);

        using var resp = await client.PostAsJsonAsync(
            $"/api/orchards/{env.PrimaryOrchardId}/findings/{resolvedFinding.Id}/corrective-tasks",
            new { executionDate = execDate, chosenTreatment = "Blocked", findingRowVersion = Convert.ToBase64String(resolvedFinding.RowVersion) });

        await AssertProblemDetailsRootAsync(resp, HttpStatusCode.Conflict, "Finding.AlreadyResolved");

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await db.CareTasks.CountAsync(t => t.FindingId == resolvedFinding.Id), Is.EqualTo(0));
    }

    [Test]
    public async Task IT_CRV_008_CreateCorrectiveTask_PreCommitFault_RollsBackAllTablesAndPreservesStatus()
    {
        var env = await SeedTenancyAsync();
        var material = await SeedInventoryMaterialAsync(env.PrimaryOrchardId, 20m, 0m);
        var execDate = _timeProvider.GetVietnamToday().AddDays(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        using var client = CreateAuthedClient(env.OwnerAToken);

        foreach (var initialStatus in PreCommitRollbackInitialStatuses)
        {
            var finding = await SeedFindingAsync(env.PrimaryOrchardId, env.PrimaryZoneId, initialStatus);
            var v1 = finding.RowVersion.ToArray();

            int preHistoryCount;
            using (var preScope = _factory.Services.CreateScope())
            {
                var preDb = preScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                preHistoryCount = await preDb.ChangeHistories.CountAsync();
            }

            _interceptor.Reset();
            _interceptor.FailNextCommit = true;

            using var resp = await client.PostAsJsonAsync(
                $"/api/orchards/{env.PrimaryOrchardId}/findings/{finding.Id}/corrective-tasks",
                new
                {
                    executionDate = execDate,
                    chosenTreatment = "Rollback spray",
                    findingRowVersion = Convert.ToBase64String(v1),
                    plannedResources = (object[])[new { inventoryItemId = material.Id, plannedQuantity = 5m }]
                });

            await AssertProblemDetailsRootAsync(resp, HttpStatusCode.InternalServerError, "Common.UnexpectedError");
            Assert.Multiple(() =>
            {
                Assert.That(_interceptor.SaveChangesCalls, Is.EqualTo(1));
                Assert.That(_interceptor.PrecommitFaultHitCount, Is.EqualTo(1));
            });

            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var reloadedFinding = await db.Findings.AsNoTracking().SingleAsync(f => f.Id == finding.Id);
            var reloadedItem = await db.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == material.Id);
            var taskCount = await db.CareTasks.CountAsync(t => t.FindingId == finding.Id);
            var resCount = await db.TaskResources.CountAsync(r => r.InventoryItemId == material.Id);
            var postHistoryCount = await db.ChangeHistories.CountAsync();

            Assert.Multiple(() =>
            {
                Assert.That(reloadedFinding.Status, Is.EqualTo(initialStatus));
                Assert.That(reloadedFinding.RowVersion, Is.EqualTo(v1));
                Assert.That(reloadedItem.ReservedQuantity, Is.EqualTo(0m));
                Assert.That(taskCount, Is.EqualTo(0));
                Assert.That(resCount, Is.EqualTo(0));
                Assert.That(postHistoryCount, Is.EqualTo(preHistoryCount));
            });
        }
    }

    [Test]
    public async Task IT_CRV_009_CreateCorrectiveTask_ConcurrentWritersSameToken_OneWins201OneLoses409ZeroPartialDeltas()
    {
        var env = await SeedTenancyAsync();
        var material = await SeedInventoryMaterialAsync(env.PrimaryOrchardId, 20m, 0m);
        var finding = await SeedFindingAsync(env.PrimaryOrchardId, env.PrimaryZoneId, FindingStatus.OpenMonitoring);
        var v1 = Convert.ToBase64String(finding.RowVersion);
        var execDate = _timeProvider.GetVietnamToday().AddDays(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        using var clientA = CreateAuthedClient(env.OwnerAToken);
        using var clientB = CreateAuthedClient(env.OwnerAToken);

        _interceptor.Reset();
        _interceptor.EnableConcurrencyBarrier = true;
        _interceptor.Contender1Arrived = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _interceptor.Contender2Arrived = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        var url = $"/api/orchards/{env.PrimaryOrchardId}/findings/{finding.Id}/corrective-tasks";
        var taskA = clientA.PostAsJsonAsync(url, new
        {
            executionDate = execDate,
            chosenTreatment = "Concurrent A",
            findingRowVersion = v1,
            plannedResources = (object[])[new { inventoryItemId = material.Id, plannedQuantity = 5m }]
        });
        var taskB = clientB.PostAsJsonAsync(url, new
        {
            executionDate = execDate,
            chosenTreatment = "Concurrent B",
            findingRowVersion = v1,
            plannedResources = (object[])[new { inventoryItemId = material.Id, plannedQuantity = 5m }]
        });

        var responses = await Task.WhenAll(taskA, taskB);
        var winner = responses.SingleOrDefault(r => r.StatusCode == HttpStatusCode.Created);
        var loser = responses.SingleOrDefault(r => r.StatusCode == HttpStatusCode.Conflict);

        Assert.Multiple(() =>
        {
            Assert.That(winner, Is.Not.Null);
            Assert.That(loser, Is.Not.Null);
        });

        await AssertProblemDetailsRootAsync(loser!, HttpStatusCode.Conflict, "Common.ConcurrencyConflict");

        using var winnerDoc = JsonDocument.Parse(await winner!.Content.ReadAsStringAsync());
        var v2 = winnerDoc.RootElement.GetProperty("updatedFindingRowVersion").GetString();
        var createdTaskId = winnerDoc.RootElement.GetProperty("id").GetGuid();

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var createdTasks = await db.CareTasks.Where(t => t.FindingId == finding.Id).ToListAsync();
        var reloadedItem = await db.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == material.Id);
        var reloadedFinding = await db.Findings.AsNoTracking().SingleAsync(f => f.Id == finding.Id);
        var taskAuditCount = await db.ChangeHistories.CountAsync(h => h.EntityId == createdTaskId);

        Assert.Multiple(() =>
        {
            Assert.That(createdTasks, Has.Count.EqualTo(1));
            Assert.That(createdTasks[0].Id, Is.EqualTo(createdTaskId));
            Assert.That(reloadedItem.ReservedQuantity, Is.EqualTo(5m));
            Assert.That(Convert.ToBase64String(reloadedFinding.RowVersion), Is.EqualTo(v2));
            Assert.That(taskAuditCount, Is.EqualTo(1));
        });

        winner.Dispose();
        loser.Dispose();
    }

    [Test]
    public async Task IT_CRV_010_CreateCorrectiveTask_FollowUpOnUnderTreatment_LeavesPriorVerifiedTaskImmutable()
    {
        var env = await SeedTenancyAsync();
        var (finding, verifiedTask) = await SeedFindingWithVerifiedCorrectiveTaskAsync(env.PrimaryOrchardId, env.PrimaryZoneId);
        var v1 = Convert.ToBase64String(finding.RowVersion);
        using var client = CreateAuthedClient(env.OwnerAToken);

        using var resp = await client.PostAsJsonAsync(
            $"/api/orchards/{env.PrimaryOrchardId}/findings/{finding.Id}/corrective-tasks",
            new
            {
                executionDate = _timeProvider.GetVietnamToday().AddDays(2).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                chosenTreatment = "Follow-up spray",
                findingRowVersion = v1
            });
        var body = await resp.Content.ReadAsStringAsync();

        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.Created), body);

        using var doc = JsonDocument.Parse(body);
        var secondTaskId = doc.RootElement.GetProperty("id").GetGuid();
        var v2 = doc.RootElement.GetProperty("updatedFindingRowVersion").GetString();

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var reloadedPrior = await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == verifiedTask.Id);
        var reloadedSecond = await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == secondTaskId);
        var reloadedFinding = await db.Findings.AsNoTracking().SingleAsync(f => f.Id == finding.Id);

        Assert.Multiple(() =>
        {
            Assert.That(secondTaskId, Is.Not.EqualTo(verifiedTask.Id));
            Assert.That(reloadedSecond.Status, Is.EqualTo(CareTaskStatus.Scheduled));
            Assert.That(reloadedFinding.Status, Is.EqualTo(FindingStatus.UnderTreatment));
            Assert.That(Convert.ToBase64String(reloadedFinding.RowVersion), Is.EqualTo(v2));
            Assert.That(v2, Is.Not.EqualTo(v1));

            Assert.That(reloadedPrior.Status, Is.EqualTo(CareTaskStatus.Verified));
            Assert.That(reloadedPrior.ChosenTreatment, Is.EqualTo("First verified treatment"));
            Assert.That(reloadedPrior.Notes, Is.EqualTo("Immutable verified note"));
        });
    }

    #endregion

    #region Private Helpers and Test-Local Seeding

    private HttpClient CreateAuthedClient(string bearerToken)
    {
        var client = _configuredFactory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken);
        return client;
    }

    private string VietnamTodayString() =>
        _timeProvider.GetVietnamToday().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string GetUnmatching8ByteToken(byte[] token1, byte[] token2)
    {
        if (!token1.AsSpan().SequenceEqual(CandidateStaleTokenBytesA) &&
            !token2.AsSpan().SequenceEqual(CandidateStaleTokenBytesA))
        {
            return Convert.ToBase64String(CandidateStaleTokenBytesA);
        }

        return Convert.ToBase64String(CandidateStaleTokenBytesB);
    }

    private static Task<HttpResponseMessage> PostRawJsonAsync(HttpClient client, string url, string rawJson)
    {
        var content = new StringContent(rawJson, Encoding.UTF8, "application/json");
        return client.PostAsync(url, content);
    }

    private async Task<SeededTenancyContext> SeedTenancyAsync()
    {
        var (ownerAToken, _, _, _, ownerAId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (ownerBToken, _, _, _, ownerBId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var adminToken = await _client.GetAdminTokenAsync(_factory);
        var (coopToken, _, _, _, coopId) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);

        var today = _timeProvider.GetVietnamToday();
        var suffix = Guid.NewGuid().ToString("N")[..8];

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var fruitType = FruitType.Create($"Fruit {suffix}");
        var variety = Variety.Create(fruitType.Id, $"Variety {suffix}");

        var orchardA = MemberOrchard.Create($"Orchard A {suffix}", "Ben Tre", ownerId: ownerAId);
        orchardA.UpdateBoundary(CreatePolygon(106.0, 10.0, 106.5, 10.5));
        var zoneA = Zone.Create(orchardA.Id, "Zone North", CreatePolygon(106.1, 10.1, 106.3, 10.3));
        var rowA = PlantingRow.Create(zoneA.Id, "Row 1", GeometryFactory.CreateLineString([new Coordinate(106.12, 10.12), new Coordinate(106.28, 10.28)]));
        var posA = PlantPosition.Create(rowA.Id, 1, GeometryFactory.CreatePoint(new Coordinate(106.15, 10.15)));
        var plantA = Plant.Create(posA.Id, variety.Id, today.AddDays(-30), today).Value;

        var lifecycleA = VarietyLifecycle.Create(orchardA.Id, variety.Id, today.AddDays(-10), 1).Value;
        var lStageA = lifecycleA.AddLifecycleStage(1, "Vegetative").Value;
        var sStageA = lStageA.AddSeasonalStage(1, "Flush").Value;
        var careActionA = sStageA.AddCareAction("Canopy check", CareActionRecurrence.Recurring, 7, null).Value;

        var orchardB = MemberOrchard.Create($"Orchard B {suffix}", "Tien Giang", ownerId: ownerBId);
        orchardB.UpdateBoundary(CreatePolygon(106.6, 10.6, 106.9, 10.9));
        var zoneB = Zone.Create(orchardB.Id, "Foreign Zone", CreatePolygon(106.65, 10.65, 106.85, 10.85));
        var rowB = PlantingRow.Create(zoneB.Id, "Foreign Row", GeometryFactory.CreateLineString([new Coordinate(106.66, 10.66), new Coordinate(106.84, 10.84)]));
        var posB = PlantPosition.Create(rowB.Id, 1, GeometryFactory.CreatePoint(new Coordinate(106.7, 10.7)));
        var plantB = Plant.Create(posB.Id, variety.Id, today.AddDays(-30), today).Value;

        var approvedAt = _timeProvider.GetUtcNow();
        // Schedule the designated protocol so the same variety retains one current version.
        var lifecycleB = lifecycleA.CreateNextPublishedVersion(
            "Designated VietGAP Protocol",
            today.AddDays(1),
            today,
            coopId,
            "Cooperative Technical Board",
            "Agronomy Specialist",
            "VG-CERT-TEST",
            approvedAt,
            "Designate the next protocol for the foreign orchard.",
            scopeType: ProtocolScopeType.DesignatedOrchards).Value;
        var lStageB = lifecycleB.AddLifecycleStage(1, "Vegetative").Value;
        var sStageB = lStageB.AddSeasonalStage(1, "Flush").Value;
        var careActionB = sStageB.AddCareAction("Foreign check", CareActionRecurrence.Recurring, 7, null).Value;

        await db.AddRangeAsync(fruitType, variety, orchardA, orchardB, zoneA, zoneB, rowA, rowB);
#if !NAME_KEY_DROP
        db.Entry(fruitType).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT_{suffix}");
        db.Entry(variety).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VR_{suffix}");
        db.Entry(orchardA).Property<string>("OrchardCode").CurrentValue = $"OA_{suffix}".ToUpperInvariant();
        db.Entry(orchardB).Property<string>("OrchardCode").CurrentValue = $"OB_{suffix}".ToUpperInvariant();
        db.Entry(zoneA).Property<string>("ZoneCode").CurrentValue = "ZN-01";
        db.Entry(zoneB).Property<string>("ZoneCode").CurrentValue = "ZN-01";
        db.Entry(rowA).Property<string>("RowCode").CurrentValue = "RW-01";
        db.Entry(rowB).Property<string>("RowCode").CurrentValue = "RW-01";
#endif
        await db.PlantPositions.AddRangeAsync(posA, posB);
        await db.Plants.AddRangeAsync(plantA, plantB);
        await db.VarietyLifecycles.AddRangeAsync(lifecycleA, lifecycleB);
        db.ProtocolAdoptions.Add(ProtocolAdoption.Create(lifecycleB.Id, orchardB.Id, approvedAt));
        await db.SaveChangesAsync();

        return new SeededTenancyContext(
            ownerAId,
            ownerAToken,
            ownerBId,
            ownerBToken,
            adminToken,
            coopToken,
            orchardA.Id,
            zoneA.Id,
            rowA.Id,
            plantA.Id,
            variety.Id,
            careActionA.Id,
            orchardB.Id,
            zoneB.Id,
            rowB.Id,
            plantB.Id,
            careActionB.Id);
    }

    private async Task<InspectionResult> SeedInspectionAsync(
        Guid orchardId,
        Guid? zoneId,
        Guid? rowId,
        Guid? plantId,
        InspectionScope scopeType,
        InspectionOutcome outcome,
        DateOnly inspectionDate,
        Guid? careActionId,
        string? notes)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var today = _timeProvider.GetVietnamToday();

        var zone = zoneId.HasValue ? await db.Zones.SingleAsync(z => z.Id == zoneId.Value) : null;
        var row = rowId.HasValue ? await db.PlantingRows.Include(r => r.Zone).SingleAsync(r => r.Id == rowId.Value) : null;
        var plant = plantId.HasValue
            ? await db.Plants.Include(p => p.PlantPosition!).ThenInclude(pp => pp.PlantingRow!).ThenInclude(r => r.Zone).SingleAsync(p => p.Id == plantId.Value)
            : null;
        var action = careActionId.HasValue ? await db.CareActions.SingleAsync(a => a.Id == careActionId.Value) : null;

        var inspection = InspectionResult.Create(
            orchardId,
            inspectionDate,
            scopeType,
            outcome,
            today,
            targetZoneId: zoneId,
            targetZone: zone,
            targetRowId: rowId,
            targetRow: row,
            targetRowZone: row?.Zone,
            targetPlantId: plantId,
            targetPlant: plant,
            plannedCareActionId: careActionId,
            plannedCareAction: action,
            notes: notes).Value;

        db.InspectionResults.Add(inspection);
        await db.SaveChangesAsync();
        return inspection;
    }

    private async Task SeedInspectionsForPagingAsync(SeededTenancyContext env)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var today = _timeProvider.GetVietnamToday();
        var zone = await db.Zones.SingleAsync(z => z.Id == env.PrimaryZoneId);
        var row = await db.PlantingRows.Include(r => r.Zone).SingleAsync(r => r.Id == env.PrimaryRowId);

        for (var i = 0; i < 15; i++)
        {
            var date = new DateOnly(2026, 11, 1).AddDays(i % 20);
            db.InspectionResults.Add(InspectionResult.Create(
                env.PrimaryOrchardId,
                date,
                InspectionScope.Zone,
                InspectionOutcome.NoAbnormality,
                today,
                targetZoneId: zone.Id,
                targetZone: zone,
                notes: $"Match {i}").Value);
        }

        for (var i = 0; i < 4; i++)
        {
            db.InspectionResults.Add(InspectionResult.Create(
                env.PrimaryOrchardId,
                new DateOnly(2026, 11, 5),
                InspectionScope.Row,
                InspectionOutcome.NoAbnormality,
                today,
                targetRowId: row.Id,
                targetRow: row,
                targetRowZone: zone,
                notes: $"Wrong scope {i}").Value);
        }

        for (var i = 0; i < 3; i++)
        {
            db.InspectionResults.Add(InspectionResult.Create(
                env.PrimaryOrchardId,
                new DateOnly(2026, 11, 10),
                InspectionScope.Zone,
                InspectionOutcome.AbnormalityFound,
                today,
                targetZoneId: zone.Id,
                targetZone: zone,
                notes: $"Wrong outcome {i}").Value);
        }

        for (var i = 0; i < 3; i++)
        {
            db.InspectionResults.Add(InspectionResult.Create(
                env.PrimaryOrchardId,
                new DateOnly(2026, 10, 15),
                InspectionScope.Zone,
                InspectionOutcome.NoAbnormality,
                today,
                targetZoneId: zone.Id,
                targetZone: zone,
                notes: $"Out of date range {i}").Value);
        }

        await db.SaveChangesAsync();
    }

    private async Task<Finding> SeedFindingAsync(Guid orchardId, Guid zoneId, FindingStatus status)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var today = _timeProvider.GetVietnamToday();
        var zone = await db.Zones.SingleAsync(z => z.Id == zoneId);

        var finding = Finding.Create(
            orchardId,
            today.AddDays(-2),
            InspectionScope.Zone,
            "Seeded finding",
            affectedZoneId: zone.Id,
            affectedZone: zone).Value;

        if (status == FindingStatus.UnderTreatment)
        {
            finding.MarkUnderTreatment();
        }
        else if (status == FindingStatus.Resolved)
        {
            finding.Resolve(today.AddDays(-1));
        }

        db.Findings.Add(finding);
        await db.SaveChangesAsync();
        return finding;
    }

    private async Task SeedFindingsForPagingAsync(SeededTenancyContext env)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var zone = await db.Zones.SingleAsync(z => z.Id == env.PrimaryZoneId);

        for (var i = 0; i < PagingFindingDates.Length; i++)
        {
            var f = Finding.Create(
                env.PrimaryOrchardId,
                PagingFindingDates[i],
                InspectionScope.Zone,
                $"Matching {i}",
                affectedZoneId: zone.Id,
                affectedZone: zone).Value;
            if (i >= 5)
            {
                f.MarkUnderTreatment();
            }

            db.Findings.Add(f);
        }

        var outsideOpen = Finding.Create(env.PrimaryOrchardId, new DateOnly(2026, 10, 15), InspectionScope.Zone, "Out Open", affectedZoneId: zone.Id, affectedZone: zone).Value;
        var outsideUnder = Finding.Create(env.PrimaryOrchardId, new DateOnly(2026, 10, 15), InspectionScope.Zone, "Out Under", affectedZoneId: zone.Id, affectedZone: zone).Value;
        outsideUnder.MarkUnderTreatment();
        await db.Findings.AddRangeAsync(outsideOpen, outsideUnder);

        for (var i = 0; i < 5; i++)
        {
            var r = Finding.Create(env.PrimaryOrchardId, new DateOnly(2026, 11, 5), InspectionScope.Zone, $"Resolved in range {i}", affectedZoneId: zone.Id, affectedZone: zone).Value;
            r.Resolve(new DateOnly(2026, 11, 6));
            db.Findings.Add(r);
        }

        var outsideResolved = Finding.Create(env.PrimaryOrchardId, new DateOnly(2026, 10, 15), InspectionScope.Zone, "Out Resolved", affectedZoneId: zone.Id, affectedZone: zone).Value;
        outsideResolved.Resolve(new DateOnly(2026, 10, 16));
        db.Findings.Add(outsideResolved);

        await db.SaveChangesAsync();
    }

    private async Task<Finding> SeedFindingWithLargeChildrenAsync(
        Guid orchardId,
        Guid zoneId,
        string description,
        string notes,
        int observationCount,
        int taskCount)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var today = _timeProvider.GetVietnamToday();
        var zone = await db.Zones.SingleAsync(z => z.Id == zoneId);

        var finding = Finding.Create(
            orchardId,
            today.AddDays(-10),
            InspectionScope.Zone,
            description,
            notes,
            affectedZoneId: zone.Id,
            affectedZone: zone).Value;

        for (var i = 0; i < observationCount; i++)
        {
            finding.AddObservation(today.AddDays(-(i % 10)), $"Observation {i}");
        }

        db.Findings.Add(finding);

        for (var i = 0; i < taskCount; i++)
        {
            var task = CareTask.CreateCorrective(
                orchardId,
                finding.Id,
                $"Corrective treatment {i}",
                CareTaskTargetScope.Zone,
                today.AddDays(i),
                finding: finding,
                targetZoneId: zone.Id,
                targetZone: zone).Value;
            db.CareTasks.Add(task);
        }

        await db.SaveChangesAsync();
        return finding;
    }

    private async Task<InventoryItem> SeedInventoryMaterialAsync(Guid orchardId, decimal onHand, decimal reserved)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var suffix = Guid.NewGuid().ToString("N")[..6];
        var unit = Unit.Create($"U_{suffix}", $"Unit {suffix}");
        var item = InventoryItem.CreateConsumableMaterial(orchardId, $"Material {suffix}", unit.Id).Value;
        if (onHand > 0m)
        {
            item.RecordStockReceipt(onHand, 10_000m, _timeProvider.GetUtcNow().AddDays(-2));
        }

        if (reserved > 0m)
        {
            item.ReserveMaterial(reserved);
        }

        db.Units.Add(unit);
        db.InventoryItems.Add(item);
        await db.SaveChangesAsync();
        return item;
    }

    private async Task<InventoryItem> SeedInventoryToolAsync(Guid orchardId, int availableQuantity)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var suffix = Guid.NewGuid().ToString("N")[..6];
        var unit = Unit.Create($"T_{suffix}", $"Unit {suffix}");
        var tool = InventoryItem.CreateReusableTool(orchardId, $"Tool {suffix}", unit.Id).Value;
        if (availableQuantity > 0)
        {
            tool.RecordToolPurchase(availableQuantity, 50_000m, _timeProvider.GetUtcNow().AddDays(-2));
        }

        db.Units.Add(unit);
        db.InventoryItems.Add(tool);
        await db.SaveChangesAsync();
        return tool;
    }

    private async Task<(Finding Finding, CareTask VerifiedTask)> SeedFindingWithVerifiedCorrectiveTaskAsync(Guid orchardId, Guid zoneId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var today = _timeProvider.GetVietnamToday();
        var zone = await db.Zones.SingleAsync(z => z.Id == zoneId);

        var finding = Finding.Create(
            orchardId,
            today.AddDays(-5),
            InspectionScope.Zone,
            "Prior treated finding",
            affectedZoneId: zone.Id,
            affectedZone: zone).Value;

        var priorTask = CareTask.CreateCorrective(
            orchardId,
            finding.Id,
            "First verified treatment",
            CareTaskTargetScope.Zone,
            today.AddDays(-3),
            finding: finding,
            targetZoneId: zone.Id,
            targetZone: zone,
            notes: "Immutable verified note").Value;

        db.Findings.Add(finding);
        db.CareTasks.Add(priorTask);
        await db.SaveChangesAsync();

        db.Entry(priorTask).Property(t => t.Status).CurrentValue = CareTaskStatus.Verified;
        await db.SaveChangesAsync();

        var reloadedFinding = await db.Findings.AsNoTracking().SingleAsync(f => f.Id == finding.Id);
        var reloadedTask = await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == priorTask.Id);
        return (reloadedFinding, reloadedTask);
    }

    private static Polygon CreatePolygon(double x1, double y1, double x2, double y2) =>
        GeometryFactory.CreatePolygon([
            new Coordinate(x1, y1),
            new Coordinate(x2, y1),
            new Coordinate(x2, y2),
            new Coordinate(x1, y2),
            new Coordinate(x1, y1)
        ]);

    private static async Task AssertProblemDetailsRootAsync(
        HttpResponseMessage response,
        HttpStatusCode expectedStatus,
        string expectedErrorCode)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(expectedStatus), body);
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"), body);
        });

        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;
        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("status").GetInt32(), Is.EqualTo((int)expectedStatus));
            Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo(expectedErrorCode));
            Assert.That(root.TryGetProperty("type", out var typeProp) && !string.IsNullOrWhiteSpace(typeProp.GetString()), Is.True);
            Assert.That(root.TryGetProperty("traceId", out var traceProp) && !string.IsNullOrWhiteSpace(traceProp.GetString()), Is.True);
        });
    }

    private static async Task AssertRootProblemDetailsWithoutValidationErrorsAsync(
        HttpResponseMessage response,
        HttpStatusCode expectedStatus,
        string expectedErrorCode)
    {
        await AssertProblemDetailsRootAsync(response, expectedStatus, expectedErrorCode);
        var body = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(body);
        Assert.That(
            doc.RootElement.TryGetProperty("validationErrors", out _),
            Is.False,
            $"Business root error {expectedErrorCode} must not include child validationErrors collection. Body: {body}");
    }

    private static async Task AssertValidationErrorAsync(
        HttpResponseMessage response,
        string expectedField,
        string expectedCode)
    {
        await AssertProblemDetailsRootAsync(response, HttpStatusCode.BadRequest, "Common.ValidationFailed");
        var body = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(body);
        var items = doc.RootElement.GetProperty("validationErrors").EnumerateArray().ToList();
        var matched = items.Any(item =>
            string.Equals(item.GetProperty("field").GetString(), expectedField, StringComparison.Ordinal) &&
            string.Equals(item.GetProperty("code").GetString(), expectedCode, StringComparison.Ordinal));

        Assert.That(matched, Is.True, $"Expected ({expectedField}, {expectedCode}) in validationErrors. Body: {body}");
    }

    private static async Task AssertValidationCodePresentAsync(
        HttpResponseMessage response,
        string expectedCode)
    {
        await AssertProblemDetailsRootAsync(response, HttpStatusCode.BadRequest, "Common.ValidationFailed");
        var body = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(body);
        var items = doc.RootElement.GetProperty("validationErrors").EnumerateArray().ToList();
        var matched = items.Any(item =>
            string.Equals(item.GetProperty("code").GetString(), expectedCode, StringComparison.Ordinal));

        Assert.That(matched, Is.True, $"Expected code {expectedCode} in validationErrors. Body: {body}");
    }

    private static async Task AssertIdentical404MaskAsync(
        HttpResponseMessage foreignResponse,
        HttpResponseMessage missingResponse,
        string expectedErrorCode)
    {
        await AssertProblemDetailsRootAsync(foreignResponse, HttpStatusCode.NotFound, expectedErrorCode);
        await AssertProblemDetailsRootAsync(missingResponse, HttpStatusCode.NotFound, expectedErrorCode);

        using var foreignDoc = JsonDocument.Parse(await foreignResponse.Content.ReadAsStringAsync());
        using var missingDoc = JsonDocument.Parse(await missingResponse.Content.ReadAsStringAsync());

        var foreignKeys = foreignDoc.RootElement.EnumerateObject().Select(p => p.Name).Order().ToArray();
        var missingKeys = missingDoc.RootElement.EnumerateObject().Select(p => p.Name).Order().ToArray();

        Assert.Multiple(() =>
        {
            Assert.That(foreignKeys, Is.EqualTo(missingKeys));
            Assert.That(
                foreignDoc.RootElement.GetProperty("errorCode").GetString(),
                Is.EqualTo(missingDoc.RootElement.GetProperty("errorCode").GetString()));
            Assert.That(
                foreignDoc.RootElement.GetProperty("type").GetString(),
                Is.EqualTo(missingDoc.RootElement.GetProperty("type").GetString()));
        });
    }

    #endregion

    #region Test-Local Interceptor

    private sealed class FindingTestInterceptor : DbCommandInterceptor, ISaveChangesInterceptor, IDbTransactionInterceptor
    {
        private readonly object _sync = new();
        public List<string> ReadCommands { get; } = [];
        public List<string> WriteCommands { get; } = [];
        public int SaveChangesCalls { get; private set; }
        public bool FailNextCommit { get; set; }
        public int PrecommitFaultHitCount { get; private set; }

        public bool EnableConcurrencyBarrier { get; set; }
        public TaskCompletionSource<bool>? Contender1Arrived { get; set; }
        public TaskCompletionSource<bool>? Contender2Arrived { get; set; }
        private int _savingChangesCount;

        private Guid? _armedAfterSaveFindingId;
        private Func<SaveChangesCompletedEventData, CancellationToken, Task>? _onAfterSavedChangesAsync;

        public void ArmAfterSaveHook(
            Guid findingId,
            Func<SaveChangesCompletedEventData, CancellationToken, Task> hook)
        {
            lock (_sync)
            {
                _armedAfterSaveFindingId = findingId;
                _onAfterSavedChangesAsync = hook;
            }
        }

        public void Reset()
        {
            lock (_sync)
            {
                ReadCommands.Clear();
                WriteCommands.Clear();
                SaveChangesCalls = 0;
                FailNextCommit = false;
                PrecommitFaultHitCount = 0;
                EnableConcurrencyBarrier = false;
                Contender1Arrived = null;
                Contender2Arrived = null;
                _savingChangesCount = 0;
                _armedAfterSaveFindingId = null;
                _onAfterSavedChangesAsync = null;
            }
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            RecordSql(command.CommandText);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override InterceptionResult<DbDataReader> ReaderExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result)
        {
            RecordSql(command.CommandText);
            return base.ReaderExecuting(command, eventData, result);
        }

        public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<object> result,
            CancellationToken cancellationToken = default)
        {
            RecordSql(command.CommandText);
            return base.ScalarExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            lock (_sync)
            {
                WriteCommands.Add(command.CommandText);
            }

            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }

        public async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            TaskCompletionSource<bool>? signal1 = null;
            TaskCompletionSource<bool>? wait2 = null;

            lock (_sync)
            {
                SaveChangesCalls++;
                if (EnableConcurrencyBarrier &&
                    eventData.Context?.ChangeTracker.Entries<Finding>().Any(e => e.State == EntityState.Modified) == true)
                {
                    _savingChangesCount++;
                    if (_savingChangesCount == 1)
                    {
                        signal1 = Contender1Arrived;
                        wait2 = Contender2Arrived;
                    }
                    else if (_savingChangesCount >= 2)
                    {
                        Contender2Arrived?.TrySetResult(true);
                    }
                }
            }

            if (signal1 is not null && wait2 is not null)
            {
                signal1.TrySetResult(true);
                await wait2.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
            }

            return result;
        }

        public InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
        {
            lock (_sync)
            {
                SaveChangesCalls++;
            }

            return result;
        }

        public async ValueTask<int> SavedChangesAsync(
            SaveChangesCompletedEventData eventData,
            int result,
            CancellationToken cancellationToken = default)
        {
            Func<SaveChangesCompletedEventData, CancellationToken, Task>? hook = null;
            lock (_sync)
            {
                if (_onAfterSavedChangesAsync is not null &&
                    _armedAfterSaveFindingId.HasValue &&
                    eventData.Context?.ChangeTracker.Entries<Finding>().Any(e => e.Entity.Id == _armedAfterSaveFindingId.Value) == true)
                {
                    hook = _onAfterSavedChangesAsync;
                    _onAfterSavedChangesAsync = null;
                    _armedAfterSaveFindingId = null;
                }
            }

            if (hook is not null)
            {
                await hook(eventData, cancellationToken);
            }

            return result;
        }

        public int SavedChanges(SaveChangesCompletedEventData eventData, int result) => result;

        public ValueTask<InterceptionResult> TransactionCommittingAsync(
            DbTransaction transaction,
            TransactionEventData eventData,
            InterceptionResult result,
            CancellationToken cancellationToken = default)
        {
            ThrowIfFaultInjected();
            return new ValueTask<InterceptionResult>(result);
        }

        public InterceptionResult TransactionCommitting(
            DbTransaction transaction,
            TransactionEventData eventData,
            InterceptionResult result)
        {
            ThrowIfFaultInjected();
            return result;
        }

        private void ThrowIfFaultInjected()
        {
            lock (_sync)
            {
                if (FailNextCommit)
                {
                    FailNextCommit = false;
                    PrecommitFaultHitCount++;
                    throw new InvalidOperationException("Simulated database transaction commit failure.");
                }
            }
        }

        private void RecordSql(string sql)
        {
            lock (_sync)
            {
                if (sql.Contains("[MustChangePassword]", StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                if (IsWriteCommand(sql))
                {
                    WriteCommands.Add(sql);
                }
                else
                {
                    ReadCommands.Add(sql);
                }
            }
        }

        private static bool IsWriteCommand(string sql)
        {
            foreach (var segment in sql.Split([';', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
            {
                var trimmed = segment.TrimStart();
                if (StartsWithWriteKeyword(trimmed, "INSERT") ||
                    StartsWithWriteKeyword(trimmed, "UPDATE") ||
                    StartsWithWriteKeyword(trimmed, "DELETE") ||
                    StartsWithWriteKeyword(trimmed, "MERGE"))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool StartsWithWriteKeyword(string trimmed, string keyword) =>
            trimmed.StartsWith(keyword, StringComparison.OrdinalIgnoreCase) &&
            (trimmed.Length == keyword.Length ||
             char.IsWhiteSpace(trimmed[keyword.Length]) ||
             trimmed[keyword.Length] == '[');
    }

    #endregion
}
