using System.Data.SqlTypes;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json;
using HQSCare.Api.Controllers;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.CropSeasons.Contracts;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.ParityGaps;

public sealed partial class SliceI4CropSeasonAndCareTaskParityGapTests
{
    [Test]
    public async Task IT_CSN_017_GetById_PreApplyAndPostApply_VerifiesFullStageCareProjectionAndZeroWrites()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId, seedSeason: true, applyCarePlan: false);

        var preResult = await _interceptor.CaptureSqlAsync(() => _client.GetAsync($"/api/crop-seasons/{env.CropSeasonId}"));
        Assert.That(preResult.Response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var preDto = (await preResult.Response.Content.ReadFromJsonAsync<CropSeasonDetailResponse>(_jsonOptions))!;

        var applyResp = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{env.CropSeasonId}/care-plan",
            new ApplySeasonalCarePlanRequest
            {
                RowVersion = env.CropSeasonRowVersion,
                OneTimeDates = new Dictionary<Guid, DateOnly> { [env.OneTimeActionId] = new DateOnly(2026, 11, 20) }
            });
        Assert.That(applyResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var postResult = await _interceptor.CaptureSqlAsync(() => _client.GetAsync($"/api/crop-seasons/{env.CropSeasonId}"));
        Assert.That(postResult.Response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var postJson = await postResult.Response.Content.ReadAsStringAsync();
        var postDto = JsonSerializer.Deserialize<CropSeasonDetailResponse>(postJson, _jsonOptions)!;

        using var postDoc = JsonDocument.Parse(postJson);
        var expectedCaresRaw = postDoc.RootElement.GetProperty("stages")[0].GetProperty("expectedCares").EnumerateArray().ToList();

        Assert.Multiple(() =>
        {
            Assert.That(preResult.WriteCommands, Is.Empty);
            Assert.That(postResult.WriteCommands, Is.Empty);

            Assert.That(preDto.HasCarePlan, Is.False);
            Assert.That(preDto.Stages, Is.Empty);
            Assert.That(preDto.InitialSeasonalStageId, Is.EqualTo(env.InitialSeasonalStageId));
            Assert.That(Convert.FromBase64String(preDto.RowVersion), Has.Length.EqualTo(8));

            Assert.That(postDto.HasCarePlan, Is.True);
            Assert.That(postDto.Stages, Has.Count.EqualTo(2));
            Assert.That(postDto.Stages[0].StageOrder, Is.EqualTo(1));
            Assert.That(postDto.Stages[0].StageId, Is.Not.EqualTo(env.InitialSeasonalStageId));
            Assert.That(postDto.Stages[0].ExpectedReviewDate, Is.EqualTo(new DateOnly(2027, 5, 15)));
            Assert.That(postDto.Stages[0].ExpectedCares, Has.Count.EqualTo(2));
            Assert.That(expectedCaresRaw.All(ec => !ec.TryGetProperty("status", out _)), Is.True);
            Assert.That(postDto.RowVersion, Is.Not.EqualTo(preDto.RowVersion));
            Assert.That(Convert.FromBase64String(postDto.RowVersion), Has.Length.EqualTo(8));
        });
    }

    [Test]
    public async Task IT_CSN_018_GetByIdAndGetPaged_ForeignMaskingAndEmptyGuid404VsNonGuid404()
    {
        var (tokenA, _, _, _, ownerAId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (tokenB, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var envA = await SeedEnvironmentAsync(ownerAId, seedSeason: true, applyCarePlan: false);

        // Foreign owner B
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenB);
        var respForeignDetail = await _client.GetAsync($"/api/crop-seasons/{envA.CropSeasonId}");
        var respForeignPaged = await _client.GetAsync($"/api/crop-seasons?memberOrchardId={envA.OrchardId}");

        // Owner A querying absent GUID, empty GUID, and non-GUID
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenA);
        var respAbsentDetail = await _client.GetAsync($"/api/crop-seasons/{Guid.NewGuid()}");
        var respAbsentPaged = await _client.GetAsync($"/api/crop-seasons?memberOrchardId={Guid.NewGuid()}");

        var sqlEmptyGuid = await _interceptor.CaptureSqlAsync(() => _client.GetAsync($"/api/crop-seasons/{Guid.Empty}"));
        var respNotGuid = await _client.GetAsync("/api/crop-seasons/not-a-guid");

        await AssertProblemDetailsAsync(respForeignDetail, HttpStatusCode.NotFound, "CropSeason.NotFound");
        await AssertProblemDetailsAsync(respAbsentDetail, HttpStatusCode.NotFound, "CropSeason.NotFound");
        await AssertProblemDetailsAsync(respForeignPaged, HttpStatusCode.NotFound, "MemberOrchard.NotFound");
        await AssertProblemDetailsAsync(respAbsentPaged, HttpStatusCode.NotFound, "MemberOrchard.NotFound");
        await AssertProblemDetailsAsync(sqlEmptyGuid.Response, HttpStatusCode.NotFound, "CropSeason.NotFound");
        await AssertProblemDetailsAsync(respNotGuid, HttpStatusCode.NotFound, "Common.EndpointNotFound");
        Assert.That(sqlEmptyGuid.WriteCommands, Is.Empty);
    }

    [Test]
    public async Task IT_CSN_019_GetPaged_FilteringTieBreakNestedMetadataSqlProjectionAndOwnerIsolation()
    {
        var (tokenA, _, _, _, ownerAId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (_, _, _, _, ownerBId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenA);

        var envA = await SeedEnvironmentAsync(ownerAId, seedSeason: false);
        var envB = await SeedEnvironmentAsync(ownerBId, seedSeason: true, applyCarePlan: false);

        Guid appliedTieId;
        Guid unappliedTieId;
        Guid olderId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zone1 = await db.Zones.SingleAsync(z => z.Id == envA.ZoneId);
            var zone2 = await db.Zones.SingleAsync(z => z.Id == envA.SecondaryZoneId);
            var lcMango = await db.VarietyLifecycles
                .Include(l => l.Stages).ThenInclude(ls => ls.SeasonalStages).ThenInclude(ss => ss.CareActions)
                .SingleAsync(l => l.Id == envA.LifecycleId);

            // Seed Pomelo lifecycle + active plant in Zone 2 for filter separation
            var rowZone2 = PlantingRow.Create(zone2.Id, "Row 2",
                _geometryFactory.CreateLineString([new Coordinate(106.021, 10.021), new Coordinate(106.025, 10.025)]));
            var posZone2 = PlantPosition.Create(rowZone2.Id, 1, _geometryFactory.CreatePoint(new Coordinate(106.022, 10.022)));
            var today = TimeProvider.System.GetVietnamToday();
            var pomeloPlant = Plant.Create(posZone2.Id, envA.SecondaryVarietyId, today.AddDays(-5), today).Value;
            db.PlantingRows.Add(rowZone2);
#if !NAME_KEY_DROP
            db.Entry(rowZone2).Property<string>("RowCode").CurrentValue = $"R2_{Guid.NewGuid():N}"[..9].ToUpperInvariant();
#endif
            db.PlantPositions.Add(posZone2);
            db.Plants.Add(pomeloPlant);

            var lcPomelo = VarietyLifecycle.Create(envA.OrchardId, envA.SecondaryVarietyId, new DateOnly(2026, 1, 1)).Value;
            var lsPomelo = lcPomelo.AddLifecycleStage(1, "Pomelo Stage").Value;
            var ssPomelo = lsPomelo.AddSeasonalStage(1, "Pomelo Bloom").Value;
            db.VarietyLifecycles.Add(lcPomelo);

            var s1 = CropSeason.Create(zone1.Id, envA.VarietyId, envA.LifecycleStageId, envA.LifecycleId, envA.InitialSeasonalStageId,
                "Tie Applied Mango", new DateOnly(2026, 11, 15), new DateOnly(2027, 5, 15), lcMango, zone1).Value;
            s1.ApplyCarePlan(today, new Dictionary<Guid, DateOnly> { [envA.OneTimeActionId] = new DateOnly(2026, 11, 20) });

            var s2 = CropSeason.Create(zone2.Id, envA.SecondaryVarietyId, lsPomelo.Id, lcPomelo.Id, ssPomelo.Id,
                "Tie Unapplied Pomelo", new DateOnly(2026, 11, 15), new DateOnly(2027, 5, 15), lcPomelo, zone2).Value;

            var s3 = CropSeason.Create(zone2.Id, envA.VarietyId, envA.LifecycleStageId, envA.LifecycleId, envA.InitialSeasonalStageId,
                "Older Closed Mango", new DateOnly(2026, 11, 1), new DateOnly(2027, 5, 15), lcMango, zone2).Value;
            s3.CloseSeason(new DateOnly(2026, 11, 2), allTasksFinishedOrCancelled: true);

            await db.CropSeasons.AddRangeAsync(s1, s2, s3);
            await db.SaveChangesAsync();

            appliedTieId = s1.Id;
            unappliedTieId = s2.Id;
            olderId = s3.Id;
        }

        // Default paging + SQL capture
        var defaultCapture = await _interceptor.CaptureSqlAsync(() =>
            _client.GetAsync($"/api/crop-seasons?memberOrchardId={envA.OrchardId}"));
        Assert.That(defaultCapture.Response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var defaultRaw = await defaultCapture.Response.Content.ReadAsStringAsync();
        using var defaultDoc = JsonDocument.Parse(defaultRaw);
        var defaultPaged = JsonSerializer.Deserialize<PaginatedList<CropSeasonSummaryResponse>>(defaultRaw, _jsonOptions)!;

        // pageSize=2 page 1 and page 2
        var p1Capture = await _interceptor.CaptureSqlAsync(() =>
            _client.GetAsync($"/api/crop-seasons?memberOrchardId={envA.OrchardId}&pageNumber=1&pageSize=2"));
        var p1Paged = (await p1Capture.Response.Content.ReadFromJsonAsync<PaginatedList<CropSeasonSummaryResponse>>(_jsonOptions))!;
        var p2Resp = await _client.GetAsync($"/api/crop-seasons?memberOrchardId={envA.OrchardId}&pageNumber=2&pageSize=2");
        var p2Paged = (await p2Resp.Content.ReadFromJsonAsync<PaginatedList<CropSeasonSummaryResponse>>(_jsonOptions))!;

        // Filters & overflow page
        var statusClosedResp = await _client.GetAsync($"/api/crop-seasons?memberOrchardId={envA.OrchardId}&status=Closed");
        var statusClosedPaged = (await statusClosedResp.Content.ReadFromJsonAsync<PaginatedList<CropSeasonSummaryResponse>>(_jsonOptions))!;
        var zone1Resp = await _client.GetAsync($"/api/crop-seasons?memberOrchardId={envA.OrchardId}&zoneId={envA.ZoneId}");
        var zone1Paged = (await zone1Resp.Content.ReadFromJsonAsync<PaginatedList<CropSeasonSummaryResponse>>(_jsonOptions))!;
        var pomeloResp = await _client.GetAsync($"/api/crop-seasons?memberOrchardId={envA.OrchardId}&varietyId={envA.SecondaryVarietyId}");
        var pomeloPaged = (await pomeloResp.Content.ReadFromJsonAsync<PaginatedList<CropSeasonSummaryResponse>>(_jsonOptions))!;
        var overflowResp = await _client.GetAsync($"/api/crop-seasons?memberOrchardId={envA.OrchardId}&pageNumber=999");
        var overflowPaged = (await overflowResp.Content.ReadFromJsonAsync<PaginatedList<CropSeasonSummaryResponse>>(_jsonOptions))!;

        Guid[] expectedTieOrder = [.. new[] { appliedTieId, unappliedTieId }.OrderBy(id => new SqlGuid(id))];
        Guid[] expectedOlder = [olderId];
        Guid[] expectedApplied = [appliedTieId];
        Guid[] expectedUnapplied = [unappliedTieId];

        Assert.Multiple(() =>
        {
            Assert.That(defaultDoc.RootElement.TryGetProperty("items", out _), Is.True);
            Assert.That(defaultDoc.RootElement.TryGetProperty("metadata", out _), Is.True);
            Assert.That(defaultDoc.RootElement.TryGetProperty("totalCount", out _), Is.False,
                "Pagination metadata must stay nested inside 'metadata', never top-level.");
            Assert.That(defaultPaged.Metadata.PageSize, Is.EqualTo(10));
            Assert.That(defaultPaged.Metadata.TotalCount, Is.EqualTo(3));
            Assert.That(defaultPaged.Items.Any(i => i.Id == envB.CropSeasonId), Is.False,
                "Foreign orchard season must be excluded.");
            Assert.That(defaultPaged.Items.Take(2).Select(i => i.Id).ToArray(), Is.EqualTo(expectedTieOrder));
            Assert.That(defaultPaged.Items[2].Id, Is.EqualTo(olderId));
            Assert.That(defaultPaged.Items.Single(i => i.Id == appliedTieId).ActiveStageName, Is.EqualTo("Flowering"));
            Assert.That(defaultPaged.Items.Single(i => i.Id == unappliedTieId).ActiveStageName, Is.Null);

            Assert.That(p1Paged.Items, Has.Count.EqualTo(2));
            Assert.That(p2Paged.Items, Has.Count.EqualTo(1));
            Assert.That(p1Paged.Items.Select(x => x.Id).Intersect(p2Paged.Items.Select(x => x.Id)), Is.Empty);

            Assert.That(statusClosedPaged.Items.Select(x => x.Id).ToArray(), Is.EqualTo(expectedOlder));
            Assert.That(zone1Paged.Items.Select(x => x.Id).ToArray(), Is.EqualTo(expectedApplied));
            Assert.That(pomeloPaged.Items.Select(x => x.Id).ToArray(), Is.EqualTo(expectedUnapplied));

            Assert.That(overflowPaged.Items, Is.Empty);
            Assert.That(overflowPaged.Metadata.TotalCount, Is.EqualTo(3));

            Assert.That(defaultCapture.WriteCommands, Is.Empty);
            Assert.That(p1Capture.WriteCommands, Is.Empty);
            Assert.That(p1Capture.ReadCommands.Any(sql =>
                sql.Contains("OFFSET", StringComparison.OrdinalIgnoreCase) &&
                sql.Contains("FETCH", StringComparison.OrdinalIgnoreCase)), Is.True);
            Assert.That(p1Capture.ReadCommands.Any(sql => sql.Contains("SELECT *", StringComparison.OrdinalIgnoreCase)), Is.False);
        });
    }

    [Test]
    public async Task IT_CSN_020_GetPaged_ValidationRejectsInvalidParamsAndAcceptsPageSize1And100()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var env = await SeedEnvironmentAsync(ownerId, seedSeason: false);

        await AssertValidationProblemAsync(await _client.GetAsync("/api/crop-seasons"),
            "memberOrchardId", "CropSeason.MemberOrchardId.Required");
        await AssertValidationProblemAsync(await _client.GetAsync($"/api/crop-seasons?memberOrchardId={Guid.Empty}"),
            "memberOrchardId", "CropSeason.MemberOrchardId.Required");
        await AssertValidationProblemAsync(await _client.GetAsync($"/api/crop-seasons?memberOrchardId={env.OrchardId}&zoneId={Guid.Empty}"),
            "zoneId", "CropSeason.ZoneId.Required");
        await AssertValidationProblemAsync(await _client.GetAsync($"/api/crop-seasons?memberOrchardId={env.OrchardId}&varietyId={Guid.Empty}"),
            "varietyId", "CropSeason.VarietyId.Required");

        foreach (var badStatus in _cropSeasonInvalidStatusValues)
        {
            await AssertValidationProblemAsync(
                await _client.GetAsync($"/api/crop-seasons?memberOrchardId={env.OrchardId}&status={badStatus}"),
                "status", "CropSeason.Status.InvalidValue");
        }

        foreach (var badPage in _invalidPageNumbers)
        {
            await AssertValidationProblemAsync(
                await _client.GetAsync($"/api/crop-seasons?memberOrchardId={env.OrchardId}&pageNumber={badPage}"),
                "pageNumber", "Common.PageNumber.OutOfRange");
        }

        await AssertValidationProblemAsync(
            await _client.GetAsync($"/api/crop-seasons?memberOrchardId={env.OrchardId}&pageNumber={int.MaxValue}&pageSize=10"),
            "pageNumber", "Common.PageNumber.OutOfRange");

        foreach (var badSize in _invalidPageSizes)
        {
            await AssertValidationProblemAsync(
                await _client.GetAsync($"/api/crop-seasons?memberOrchardId={env.OrchardId}&pageSize={badSize}"),
                "pageSize", "Common.PageSize.OutOfRange");
        }

        var respSize1 = await _client.GetAsync($"/api/crop-seasons?memberOrchardId={env.OrchardId}&pageSize=1");
        var respSize100 = await _client.GetAsync($"/api/crop-seasons?memberOrchardId={env.OrchardId}&pageSize=100");
        Assert.Multiple(() =>
        {
            Assert.That(respSize1.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(respSize100.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        });
    }

    [Test]
    public async Task IT_CSN_021_AllFourCropSeasonEndpoints_Reject401And403AdminAndCoopRepWithZeroWrites()
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var env = await SeedEnvironmentAsync(ownerId, seedSeason: true, applyCarePlan: false);
        var adminToken = await _client.GetAdminTokenAsync(_factory);
        var (coopToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);

        var createCmd = BuildCreateCommand(env);
        var applyReq = new ApplySeasonalCarePlanRequest { RowVersion = env.CropSeasonRowVersion };

        // Anonymous + invalid bearer
        string?[] unauthTokens = [null, "not-a-valid-jwt-token"];
        foreach (var tok in unauthTokens)
        {
            _client.DefaultRequestHeaders.Authorization = tok is null ? null : new AuthenticationHeaderValue("Bearer", tok);
            await AssertProblemDetailsAsync(await _client.PostAsJsonAsync("/api/crop-seasons", createCmd),
                HttpStatusCode.Unauthorized, "Auth.Unauthorized");
            await AssertProblemDetailsAsync(await _client.PostAsJsonAsync($"/api/crop-seasons/{env.CropSeasonId}/care-plan", applyReq),
                HttpStatusCode.Unauthorized, "Auth.Unauthorized");
            await AssertProblemDetailsAsync(await _client.GetAsync($"/api/crop-seasons/{env.CropSeasonId}"),
                HttpStatusCode.Unauthorized, "Auth.Unauthorized");
            await AssertProblemDetailsAsync(await _client.GetAsync($"/api/crop-seasons?memberOrchardId={env.OrchardId}"),
                HttpStatusCode.Unauthorized, "Auth.Unauthorized");
        }

        // Admin & CooperativeRepresentative -> 403 Auth.Forbidden
        string[] forbiddenTokens = [adminToken, coopToken];
        foreach (var tok in forbiddenTokens)
        {
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tok);
            await AssertProblemDetailsAsync(await _client.PostAsJsonAsync("/api/crop-seasons", createCmd),
                HttpStatusCode.Forbidden, "Auth.Forbidden");
            await AssertProblemDetailsAsync(await _client.PostAsJsonAsync($"/api/crop-seasons/{env.CropSeasonId}/care-plan", applyReq),
                HttpStatusCode.Forbidden, "Auth.Forbidden");
            await AssertProblemDetailsAsync(await _client.GetAsync($"/api/crop-seasons/{env.CropSeasonId}"),
                HttpStatusCode.Forbidden, "Auth.Forbidden");
            await AssertProblemDetailsAsync(await _client.GetAsync($"/api/crop-seasons?memberOrchardId={env.OrchardId}"),
                HttpStatusCode.Forbidden, "Auth.Forbidden");
        }

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await db.SeasonalCarePlans.CountAsync(p => p.CropSeasonId == env.CropSeasonId), Is.EqualTo(0));
    }

    [Test]
    public async Task IT_CSN_022_OpenApiDocument_AlignsAllFourCropSeasonOperationsAndSchemas()
    {
        var resp = await _client.GetAsync("/openapi/v1.json");
        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        var paths = root.GetProperty("paths");
        var schemas = root.GetProperty("components").GetProperty("schemas");

        var opsById = CollectOperationsById(paths);
        var createAuth = typeof(CropSeasonsController).GetMethod(nameof(CropSeasonsController.CreateAsync))!.GetCustomAttribute<AuthorizeAttribute>();
        var applyAuth = typeof(CropSeasonsController).GetMethod(nameof(CropSeasonsController.ApplyCarePlanAsync))!.GetCustomAttribute<AuthorizeAttribute>();

        Assert.Multiple(() =>
        {
            foreach (var opId in _cropSeasonOperations)
            {
                Assert.That(opsById.ContainsKey(opId), Is.True, $"Missing OpenAPI operation {opId}");
                var op = opsById[opId];
                Assert.That(op.TryGetProperty("security", out var sec), Is.True);
                Assert.That(sec.GetArrayLength(), Is.GreaterThan(0));
                AssertErrorResponsesUseProblemJson(op);
            }

            Assert.That(createAuth?.Roles, Is.EqualTo(Roles.OrchardOwner));
            Assert.That(applyAuth?.Roles, Is.EqualTo(Roles.OrchardOwner));

            var createOp = opsById["CropSeasons_Create"];
            Assert.That(createOp.GetProperty("requestBody").GetProperty("content").GetProperty("application/json")
                .GetProperty("schema").GetProperty("$ref").GetString(), Is.EqualTo("#/components/schemas/CreateCropSeasonRequest"));
            Assert.That(createOp.GetProperty("responses").TryGetProperty("201", out _), Is.True);

            var applyOp = opsById["CropSeasons_ApplyCarePlan"];
            Assert.That(applyOp.GetProperty("requestBody").GetProperty("content").GetProperty("application/json")
                .GetProperty("schema").GetProperty("$ref").GetString(), Is.EqualTo("#/components/schemas/ApplySeasonalCarePlanRequest"));
            Assert.That(applyOp.GetProperty("responses").TryGetProperty("200", out _), Is.True);

            var detailSchema = schemas.GetProperty("CropSeasonDetailResponse").GetProperty("properties");
            Assert.That(detailSchema.TryGetProperty("initialSeasonalStageId", out _), Is.True);

            var pagedSchema = schemas.GetProperty("PaginatedListOfCropSeasonSummaryResponse").GetProperty("properties");
            Assert.That(pagedSchema.TryGetProperty("items", out _), Is.True);
            Assert.That(pagedSchema.TryGetProperty("metadata", out _), Is.True);

            var expectedCareProps = schemas.GetProperty("ExpectedCareResponse").GetProperty("properties");
            Assert.That(expectedCareProps.TryGetProperty("status", out _), Is.False,
                "ExpectedCareResponse schema must omit status.");
        });
    }


    // Care-Task-Management Parity Gaps (IT-CTK-001 to IT-CTK-021)
}
