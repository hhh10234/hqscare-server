using System.Data.Common;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using HQSCare.Api.Errors;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Interfaces;
#if !NAME_KEY_DROP
using HQSCare.Application.Common.Helpers;
#endif
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.CareTasks.Contracts;
using HQSCare.Application.Features.CropSeasons.Contracts;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NetTopologySuite.Geometries;
using NUnit.Framework;
using HQSCare.Application.Features.InputCoordination.Common;
using HQSCare.Application.Features.CropSeasons.Validation;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public sealed class CropSeasonStageReviewIntegrationTests
{
    private static readonly GeometryFactory GeometryFactory = new(new PrecisionModel(), 4326);
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    private CustomWebApplicationFactory _factory = null!;
    private HttpClient _client = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        _factory = new CustomWebApplicationFactory();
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
    public async Task OneTimeTearDownAsync()
    {
        await _factory.DisposeAsync();
    }

    private static DateOnly VietnamToday() => TimeProvider.System.GetVietnamToday();

    private static string ReviewUrl(Guid seasonId, Guid stageId) =>
        $"/api/crop-seasons/{seasonId}/stages/{stageId}/reviews";

    private static ReviewStageRequest CreateKeepRequest(
        string rowVersion,
        DateOnly? reviewDate = null,
        DateOnly? nextReviewDate = null,
        string? observations = "Cây phát triển đồng đều, cần thêm thời gian theo dõi.",
        string? reason = "Chưa đạt ngưỡng chuyển giai đoạn.",
        IReadOnlyDictionary<Guid, DateOnly>? nextStageOneTimeDates = null)
    {
        var effectiveReviewDate = reviewDate ?? VietnamToday();
        return new ReviewStageRequest
        {
            ReviewDate = effectiveReviewDate,
            FieldObservations = observations,
            Decision = "Keep",
            Reason = reason,
            NextReviewDate = nextReviewDate ?? effectiveReviewDate.AddDays(10),
            NextStageOneTimeDates = nextStageOneTimeDates,
            RowVersion = rowVersion
        };
    }

    private static ReviewStageRequest CreateTransitionRequest(
        SeededReviewEnvironment env,
        string rowVersion,
        DateOnly? reviewDate = null,
        string? reason = "Đủ điều kiện chuyển giai đoạn tiếp theo.",
        DateOnly? nextReviewDate = null,
        IReadOnlyDictionary<Guid, DateOnly>? nextStageOneTimeDates = null)
    {
        var effectiveReviewDate = reviewDate ?? VietnamToday();
        return new ReviewStageRequest
        {
            ReviewDate = effectiveReviewDate,
            FieldObservations = "Cây đạt tiêu chuẩn chuyển giai đoạn.",
            Decision = "Transition",
            Reason = reason,
            NextReviewDate = nextReviewDate,
            NextStageOneTimeDates = nextStageOneTimeDates ?? new Dictionary<Guid, DateOnly>
            {
                [env.Stage2OneTimePruneId] = effectiveReviewDate.AddDays(2),
                [env.Stage2OneTimeSprayId] = effectiveReviewDate.AddDays(5)
            },
            RowVersion = rowVersion
        };
    }

    // IT-CSR-001: AuthN & RBAC

    [Test]
    public async Task Review_IT001_AuthAndRbac_RejectsAnonymousAndOwnerAndAllowsCooperative()
    {
        var url = ReviewUrl(Guid.NewGuid(), Guid.NewGuid());
        var payload = CreateKeepRequest(Convert.ToBase64String(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }));

        // 1. Unauthenticated -> 401
        var unauthResponse = await _client.PostAsJsonAsync(url, payload, JsonOptions);
        Assert.That(unauthResponse.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

        // Only the cooperative reaches technical validation.
        var (coopToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        using var coopClient = _factory.CreateClient();
        coopClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", coopToken);


        // 3. Worker role -> 403 Auth.Forbidden
        var (workerToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, "Worker");
        using var workerClient = _factory.CreateClient();
        workerClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        var workerResponse = await workerClient.PostAsJsonAsync(url, payload, JsonOptions);
        await AssertBusinessProblemDetailsAsync(workerResponse, HttpStatusCode.Forbidden, "Auth.Forbidden");

        // Orchard owners cannot review even their own stages.
        var (ownerToken, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var env = await SeedSeasonEnvironmentAsync(_factory.Services, ownerId);
        using var ownerClient = _factory.CreateClient();
        ownerClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);

        using var denied = await ownerClient.PostAsJsonAsync(ReviewUrl(env.SeasonId, env.Stage1Id),
            CreateKeepRequest(env.RowVersion), JsonOptions);
        await AssertBusinessProblemDetailsAsync(denied, HttpStatusCode.Forbidden, "Auth.Forbidden");
        var missingResponse = await coopClient.PostAsJsonAsync(url, payload, JsonOptions);
        await AssertBusinessProblemDetailsAsync(missingResponse, HttpStatusCode.NotFound, CropSeasonErrors.NotFoundCode);

        var validResponse = await coopClient.PostAsJsonAsync(
            ReviewUrl(env.SeasonId, env.Stage1Id),
            CreateKeepRequest(env.RowVersion),
            JsonOptions);
        Assert.That(validResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    // IT-CSR-002: IDOR Ownership & Stage Membership

    [Test]
    public async Task Review_IT002_OwnershipAndStageMembership_BlocksOwnerMasksMissingSeasonAndRejectsForeignStage()
    {
        var (ownerAToken, _, _, _, ownerAId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (_, _, _, _, ownerBId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);

        var seasonA = await SeedSeasonEnvironmentAsync(_factory.Services, ownerAId);
        var seasonA2 = await SeedSeasonEnvironmentAsync(_factory.Services, ownerAId);
        var seasonB = await SeedSeasonEnvironmentAsync(_factory.Services, ownerBId);
        var staleToken = Convert.ToBase64String(new byte[] { 9, 9, 9, 9, 9, 9, 9, 9 });

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerAToken);

        using var forbidden = await _client.PostAsJsonAsync(ReviewUrl(seasonB.SeasonId, seasonB.Stage1Id),
            CreateKeepRequest(staleToken), JsonOptions);
        await AssertBusinessProblemDetailsAsync(forbidden, HttpStatusCode.Forbidden, "Auth.Forbidden");
        var (technicalToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", technicalToken);
        var missingSeasonResp = await _client.PostAsJsonAsync(
            ReviewUrl(Guid.NewGuid(), Guid.NewGuid()),
            CreateKeepRequest(staleToken),
            JsonOptions);
        await AssertBusinessProblemDetailsAsync(missingSeasonResp, HttpStatusCode.NotFound, CropSeasonErrors.NotFoundCode);

        // 3. Owned season A with stage belonging to owned season A2 -> 404 CropSeason.StageNotFound
        var crossSeasonStageResp = await _client.PostAsJsonAsync(
            ReviewUrl(seasonA.SeasonId, seasonA2.Stage1Id),
            CreateKeepRequest(seasonA.RowVersion),
            JsonOptions);
        await AssertBusinessProblemDetailsAsync(crossSeasonStageResp, HttpStatusCode.NotFound, CropSeasonErrors.StageNotFound.Code);

        // 4. Owned season A with nonexistent stage -> 404 CropSeason.StageNotFound
        var missingStageResp = await _client.PostAsJsonAsync(
            ReviewUrl(seasonA.SeasonId, Guid.NewGuid()),
            CreateKeepRequest(seasonA.RowVersion),
            JsonOptions);
        await AssertBusinessProblemDetailsAsync(missingStageResp, HttpStatusCode.NotFound, CropSeasonErrors.StageNotFound.Code);
    }

    // IT-CSR-003: Season & Stage Lifecycle States

    [Test]
    public async Task Review_IT003_ClosedSeasonAndNonActiveStages_ReturnExpected400WithoutMutation()
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var closedEnv = await SeedSeasonEnvironmentAsync(_factory.Services, ownerId, closeSeason: true);
        var closedSeasonResp = await _client.PostAsJsonAsync(
            ReviewUrl(closedEnv.SeasonId, closedEnv.Stage1Id),
            CreateKeepRequest(closedEnv.RowVersion),
            JsonOptions);
        await AssertBusinessProblemDetailsAsync(closedSeasonResp, HttpStatusCode.BadRequest, CropSeasonErrors.SeasonNotActive.Code);

        var activeEnv = await SeedSeasonEnvironmentAsync(_factory.Services, ownerId);

        // NotStarted stage2 -> 400 CropSeason.InvalidStageTransition
        var notStartedResp = await _client.PostAsJsonAsync(
            ReviewUrl(activeEnv.SeasonId, activeEnv.Stage2Id),
            CreateKeepRequest(activeEnv.RowVersion),
            JsonOptions);
        await AssertBusinessProblemDetailsAsync(notStartedResp, HttpStatusCode.BadRequest, CropSeasonErrors.InvalidStageTransition.Code);

        // Transition stage1 -> stage2, then retry stage1 (now Closed) with fresh token -> 400 InvalidStageTransition
        var transitionResp = await _client.PostAsJsonAsync(
            ReviewUrl(activeEnv.SeasonId, activeEnv.Stage1Id),
            CreateTransitionRequest(activeEnv, activeEnv.RowVersion),
            JsonOptions);
        Assert.That(transitionResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var transitioned = (await transitionResp.Content.ReadFromJsonAsync<ReviewStageResponse>(JsonOptions))!;

        var closedStageResp = await _client.PostAsJsonAsync(
            ReviewUrl(activeEnv.SeasonId, activeEnv.Stage1Id),
            CreateKeepRequest(transitioned.RowVersion),
            JsonOptions);
        await AssertBusinessProblemDetailsAsync(closedStageResp, HttpStatusCode.BadRequest, CropSeasonErrors.InvalidStageTransition.Code);

        using var verifyScope = _factory.Services.CreateScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var stage1Reviews = await db.StageReviews.Where(r => r.CropSeasonStageId == activeEnv.Stage1Id).ToListAsync();
        Assert.That(stage1Reviews, Has.Count.EqualTo(1));
    }

    // IT-CSR-004: ReviewDate Resource Bounds

    [Test]
    public async Task Review_IT004_ReviewDateBounds_RejectsOutOfBoundsAndMinDate_AcceptsExactBoundsAndNullEndDate()
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedSeasonEnvironmentAsync(_factory.Services, ownerId);

        // 1. Before stage.StartDate -> 400 CropSeason.InvalidDates
        var beforeStartResp = await _client.PostAsJsonAsync(
            ReviewUrl(env.SeasonId, env.Stage1Id),
            CreateKeepRequest(env.RowVersion, reviewDate: env.Stage1StartDate.AddDays(-1)),
            JsonOptions);
        await AssertBusinessProblemDetailsAsync(beforeStartResp, HttpStatusCode.BadRequest, CropSeasonErrors.InvalidDates.Code);

        // 2. Explicit DateOnly.MinValue ("0001-01-01") passes validator -> 400 CropSeason.InvalidDates
        var minDateResp = await _client.PostAsJsonAsync(
            ReviewUrl(env.SeasonId, env.Stage1Id),
            CreateKeepRequest(env.RowVersion, reviewDate: DateOnly.MinValue, nextReviewDate: env.Stage1StartDate.AddDays(5)),
            JsonOptions);
        await AssertBusinessProblemDetailsAsync(minDateResp, HttpStatusCode.BadRequest, CropSeasonErrors.InvalidDates.Code);

        // 3. After season.EndDate -> 400 CropSeason.InvalidDates
        var afterEndResp = await _client.PostAsJsonAsync(
            ReviewUrl(env.SeasonId, env.Stage1Id),
            CreateKeepRequest(env.RowVersion, reviewDate: env.SeasonEndDate!.Value.AddDays(1), nextReviewDate: env.SeasonEndDate.Value.AddDays(5)),
            JsonOptions);
        await AssertBusinessProblemDetailsAsync(afterEndResp, HttpStatusCode.BadRequest, CropSeasonErrors.InvalidDates.Code);

        // 4. Exact lower bound == stage1.StartDate (Keep) -> 200 OK
        var exactLowerResp = await _client.PostAsJsonAsync(
            ReviewUrl(env.SeasonId, env.Stage1Id),
            CreateKeepRequest(env.RowVersion, reviewDate: env.Stage1StartDate, nextReviewDate: env.Stage1StartDate.AddDays(5)),
            JsonOptions);
        Assert.That(exactLowerResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // 5. Exact upper bound == season.EndDate (Transition on fresh fixture) -> 200 OK
        var upperEnv = await SeedSeasonEnvironmentAsync(_factory.Services, ownerId);
        var endDate = upperEnv.SeasonEndDate!.Value;
        var exactUpperResp = await _client.PostAsJsonAsync(
            ReviewUrl(upperEnv.SeasonId, upperEnv.Stage1Id),
            CreateTransitionRequest(
                upperEnv,
                upperEnv.RowVersion,
                reviewDate: endDate,
                nextStageOneTimeDates: new Dictionary<Guid, DateOnly>
                {
                    [upperEnv.Stage2OneTimePruneId] = endDate,
                    [upperEnv.Stage2OneTimeSprayId] = endDate
                }),
            JsonOptions);
        Assert.That(exactUpperResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // 6. Open-ended season (EndDate == null) allows far-future reviewDate -> 200 OK
        var openEndedEnv = await SeedSeasonEnvironmentAsync(_factory.Services, ownerId, openEnded: true);
        var farFuture = VietnamToday().AddYears(1);
        var openEndedResp = await _client.PostAsJsonAsync(
            ReviewUrl(openEndedEnv.SeasonId, openEndedEnv.Stage1Id),
            CreateKeepRequest(openEndedEnv.RowVersion, reviewDate: farFuture, nextReviewDate: farFuture.AddDays(30)),
            JsonOptions);
        Assert.That(openEndedResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    // IT-CSR-005: Terminal Stage Guard

    [Test]
    public async Task Review_IT005_TerminalActiveStageTransition_ReturnsInvalidStageTransitionWithoutClosingSeason()
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedSeasonEnvironmentAsync(_factory.Services, ownerId);
        var today = VietnamToday();

        // Advance Stage 1 -> Stage 2 -> Stage 3 via API
        var r1 = await _client.PostAsJsonAsync(
            ReviewUrl(env.SeasonId, env.Stage1Id),
            CreateTransitionRequest(env, env.RowVersion, reviewDate: today),
            JsonOptions);
        Assert.That(r1.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var dto1 = (await r1.Content.ReadFromJsonAsync<ReviewStageResponse>(JsonOptions))!;

        var r2 = await _client.PostAsJsonAsync(
            ReviewUrl(env.SeasonId, env.Stage2Id),
            CreateTransitionRequest(env, dto1.RowVersion, reviewDate: today, nextStageOneTimeDates: new Dictionary<Guid, DateOnly>()),
            JsonOptions);
        Assert.That(r2.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var dto2 = (await r2.Content.ReadFromJsonAsync<ReviewStageResponse>(JsonOptions))!;

        // Attempt Transition on terminal active Stage 3 -> 400 InvalidStageTransition, season remains Active
        var r3 = await _client.PostAsJsonAsync(
            ReviewUrl(env.SeasonId, env.Stage3Id),
            CreateTransitionRequest(env, dto2.RowVersion, reviewDate: today, nextStageOneTimeDates: null),
            JsonOptions);
        await AssertBusinessProblemDetailsAsync(r3, HttpStatusCode.BadRequest, CropSeasonErrors.InvalidStageTransition.Code);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var season = await db.CropSeasons.AsNoTracking().Include(s => s.Stages).SingleAsync(s => s.Id == env.SeasonId);
        var stage3 = season.Stages.Single(s => s.Id == env.Stage3Id);
        Assert.Multiple(() =>
        {
            Assert.That(season.Status, Is.EqualTo(CropSeasonStatus.Active));
            Assert.That(stage3.Status, Is.EqualTo(CropSeasonStageStatus.Active));
        });
    }

    // IT-CSR-006: Pinned Baseline Stability

    [Test]
    public async Task Review_IT006_NewerLifecycleVersionPublished_TransitionsAgainstPinnedBaselineV1()
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedSeasonEnvironmentAsync(_factory.Services, ownerId);

        // Publish a newer v2 VarietyLifecycle for the same orchard and variety with different action IDs.
        using (var seedScope = _factory.Services.CreateScope())
        {
            var db = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var v1 = await db.VarietyLifecycles
                .Include(l => l.Stages)
                    .ThenInclude(s => s.SeasonalStages)
                .SingleAsync(l => l.VarietyId == env.VarietyId && l.IsCurrent);
            var today = VietnamToday();
            var v2 = v1.CreateNextPublishedVersion(
                v1.ProtocolName,
                today,
                today,
                ownerId,
                "Cooperative Representative",
                "Agronomist",
                "CERT-V2",
                DateTimeOffset.UtcNow,
                "V2 update").Value;
            var lsV2 = v2.AddLifecycleStage(1, "Kinh doanh v2").Value;
            var ssV2 = lsV2.AddSeasonalStage(2, "Ra hoa v2").Value;
            ssV2.AddCareAction("Hành động mới ở v2", CareActionRecurrence.OneTime, null, "Milestone v2");
            db.VarietyLifecycles.Add(v2);
            await db.SaveChangesAsync();
        }

        var response = await _client.PostAsJsonAsync(
            ReviewUrl(env.SeasonId, env.Stage1Id),
            CreateTransitionRequest(env, env.RowVersion),
            JsonOptions);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var expectedCares = await verifyDb.ExpectedCares
            .AsNoTracking()
            .Where(ec => ec.CropSeasonStageId == env.Stage2Id)
            .ToListAsync();

        Assert.That(
            expectedCares.Select(ec => ec.CareActionId),
            Is.EquivalentTo([env.Stage2RecurringActionId, env.Stage2OneTimePruneId, env.Stage2OneTimeSprayId]));
    }

    // IT-CSR-007: Wire Binding, Malformed Payloads & RFC 9457 ProblemDetails

    [Test]
    public async Task Review_IT007_WireBindingAndFieldValidation_ReturnRfc9457ProblemDetailsWithExpectedCodes()
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedSeasonEnvironmentAsync(_factory.Services, ownerId);
        var url = ReviewUrl(env.SeasonId, env.Stage1Id);

        // 1. Non-GUID route params -> 400 Common.InvalidInputType (not generic 404 from inline route constraints)
        var badIdResp = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/not-a-guid/stages/{env.Stage1Id}/reviews",
            CreateKeepRequest(env.RowVersion),
            JsonOptions);
        await AssertValidationProblemDetailsAsync(badIdResp, "id", ApiErrorCodes.InvalidInputType);

        var badStageIdResp = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{env.SeasonId}/stages/not-a-guid/reviews",
            CreateKeepRequest(env.RowVersion),
            JsonOptions);
        await AssertValidationProblemDetailsAsync(badStageIdResp, "stageId", ApiErrorCodes.InvalidInputType);

        // 2. Empty object `{}` -> missing required fields
        var emptyObjResp = await PostRawJsonAsync(_client, url, "{}");
        await AssertValidationProblemDetailsAsync(emptyObjResp, "reviewDate", CropSeasonValidationCodes.ReviewDateRequired, root =>
        {
            AssertHasValidationError(root, "fieldObservations", CropSeasonValidationCodes.ObservationsRequired);
            AssertHasValidationError(root, "decision", CropSeasonValidationCodes.DecisionRequired);
            AssertHasValidationError(root, "rowVersion", CropSeasonValidationCodes.RowVersionRequired);
        });

        // 3. Explicit null required fields -> same codes
        var nullFieldsJson = """{"reviewDate":null,"fieldObservations":null,"decision":null,"rowVersion":null}""";
        var nullFieldsResp = await PostRawJsonAsync(_client, url, nullFieldsJson);
        await AssertValidationProblemDetailsAsync(nullFieldsResp, "reviewDate", CropSeasonValidationCodes.ReviewDateRequired, root =>
        {
            AssertHasValidationError(root, "fieldObservations", CropSeasonValidationCodes.ObservationsRequired);
            AssertHasValidationError(root, "decision", CropSeasonValidationCodes.DecisionRequired);
            AssertHasValidationError(root, "rowVersion", CropSeasonValidationCodes.RowVersionRequired);
        });

        // 4. Malformed reviewDate -> Common.InvalidInputType
        var badDateJson = $$"""{"reviewDate":"2026-13-45","fieldObservations":"Obs","decision":"Transition","rowVersion":"{{env.RowVersion}}"}""";
        var badDateResp = await PostRawJsonAsync(_client, url, badDateJson);
        await AssertValidationProblemDetailsAsync(badDateResp, "reviewDate", ApiErrorCodes.InvalidInputType);

        // 5. Malformed ignored nextReviewDate on Transition -> still rejected at wire binding!
        var badNextDateOnTransitionJson = $$"""{"reviewDate":"{{VietnamToday():yyyy-MM-dd}}","fieldObservations":"Obs","decision":"Transition","nextReviewDate":"not-a-date","rowVersion":"{{env.RowVersion}}"}""";
        var badNextDateResp = await PostRawJsonAsync(_client, url, badNextDateOnTransitionJson);
        await AssertValidationProblemDetailsAsync(badNextDateResp, "nextReviewDate", ApiErrorCodes.InvalidInputType);

        // 6. Malformed JSON syntax -> Common.InvalidJsonFormat
        var malformedJsonResp = await PostRawJsonAsync(_client, url, "{ invalid_json ");
        await AssertValidationProblemDetailsAsync(malformedJsonResp, string.Empty, ApiErrorCodes.InvalidJsonFormat);

        // 7. Malformed nextStageOneTimeDates even on Keep -> Common.InvalidInputType
        var badMapKeyKeepJson = $$"""{"reviewDate":"{{VietnamToday():yyyy-MM-dd}}","fieldObservations":"Obs","decision":"Keep","reason":"Wait","nextReviewDate":"{{VietnamToday().AddDays(5):yyyy-MM-dd}}","nextStageOneTimeDates":{"bad-guid":"2026-12-01"},"rowVersion":"{{env.RowVersion}}"}""";
        var badMapKeyResp = await PostRawJsonAsync(_client, url, badMapKeyKeepJson);
        await AssertValidationProblemDetailsFieldPrefixAsync(badMapKeyResp, "nextStageOneTimeDates", ApiErrorCodes.InvalidInputType);

        var badMapNullValKeepJson = $$"""{"reviewDate":"{{VietnamToday():yyyy-MM-dd}}","fieldObservations":"Obs","decision":"Keep","reason":"Wait","nextReviewDate":"{{VietnamToday().AddDays(5):yyyy-MM-dd}}","nextStageOneTimeDates":{"{{Guid.NewGuid()}}":null},"rowVersion":"{{env.RowVersion}}"}""";
        var badMapNullResp = await PostRawJsonAsync(_client, url, badMapNullValKeepJson);
        await AssertValidationProblemDetailsFieldPrefixAsync(badMapNullResp, "nextStageOneTimeDates", ApiErrorCodes.InvalidInputType);

        // 8. Decision numeric 0 -> Common.InvalidInputType; "" -> Required; "keep"/"0"/"   " -> Invalid
        var numDecisionJson = $$"""{"reviewDate":"{{VietnamToday():yyyy-MM-dd}}","fieldObservations":"Obs","decision":0,"rowVersion":"{{env.RowVersion}}"}""";
        var numDecisionResp = await PostRawJsonAsync(_client, url, numDecisionJson);
        await AssertValidationProblemDetailsAsync(numDecisionResp, "decision", ApiErrorCodes.InvalidInputType);

        var emptyDecisionResp = await _client.PostAsJsonAsync(url, CreateKeepRequest(env.RowVersion) with { Decision = string.Empty }, JsonOptions);
        await AssertValidationProblemDetailsAsync(emptyDecisionResp, "decision", CropSeasonValidationCodes.DecisionRequired);

        var lowerDecisionResp = await _client.PostAsJsonAsync(url, CreateKeepRequest(env.RowVersion) with { Decision = "keep" }, JsonOptions);
        await AssertValidationProblemDetailsAsync(lowerDecisionResp, "decision", CropSeasonValidationCodes.DecisionInvalid);

        // 9. FieldObservations > 1000 & Reason > 500 & Keep conditional fields & RowVersion format
        var tooLongObsResp = await _client.PostAsJsonAsync(
            url,
            CreateKeepRequest(env.RowVersion, observations: new string('a', 1001)),
            JsonOptions);
        await AssertValidationProblemDetailsAsync(tooLongObsResp, "fieldObservations", CropSeasonValidationCodes.ObservationsTooLong);

        var keepNoReasonResp = await _client.PostAsJsonAsync(
            url,
            CreateKeepRequest(env.RowVersion, reason: "   "),
            JsonOptions);
        await AssertValidationProblemDetailsAsync(keepNoReasonResp, "reason", CropSeasonValidationCodes.ReasonRequired);

        var tooLongReasonResp = await _client.PostAsJsonAsync(
            url,
            CreateTransitionRequest(env, env.RowVersion, reason: new string('r', 501)),
            JsonOptions);
        await AssertValidationProblemDetailsAsync(tooLongReasonResp, "reason", CropSeasonValidationCodes.ReasonTooLong);

        var keepPastNextDateResp = await _client.PostAsJsonAsync(
            url,
            CreateKeepRequest(env.RowVersion, reviewDate: VietnamToday(), nextReviewDate: VietnamToday()),
            JsonOptions);
        await AssertValidationProblemDetailsAsync(keepPastNextDateResp, "nextReviewDate", CropSeasonValidationCodes.NextReviewDateInvalid);

        var invalidRvResp = await _client.PostAsJsonAsync(
            url,
            CreateKeepRequest("AAAA"),
            JsonOptions);
        await AssertValidationProblemDetailsAsync(invalidRvResp, "rowVersion", CropSeasonValidationCodes.RowVersionInvalidFormat);
    }

    // IT-CSR-008: 9-Tier Error Precedence Across Competing Faults

    [Test]
    public async Task Review_IT008_ErrorPrecedence_CompetingMultiFaultPayloadsResolveStrictlyByTier()
    {
        var urlPlaceholder = ReviewUrl(Guid.NewGuid(), Guid.NewGuid());
        var invalidBody = "{}";

        // Tier 1 (401) beats Tier 3 invalid body
        var tier1Resp = await PostRawJsonAsync(_client, urlPlaceholder, invalidBody);
        Assert.That(tier1Resp.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

        // Tier 2 (403) beats Tier 3 invalid body
        var (blockedToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        using var blockedClient = _factory.CreateClient();
        blockedClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", blockedToken);
        var tier2Resp = await PostRawJsonAsync(blockedClient, urlPlaceholder, invalidBody);
        await AssertBusinessProblemDetailsAsync(tier2Resp, HttpStatusCode.Forbidden, "Auth.Forbidden");

        // Setup owners and fixtures
        var (technicalToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (_, _, _, _, foreignOwnerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var activeEnv = await SeedSeasonEnvironmentAsync(_factory.Services, ownerId);
        var closedEnv = await SeedSeasonEnvironmentAsync(_factory.Services, ownerId, closeSeason: true);
        var foreignEnv = await SeedSeasonEnvironmentAsync(_factory.Services, foreignOwnerId);
        var staleToken = Convert.ToBase64String(new byte[] { 7, 7, 7, 7, 7, 7, 7, 7 });

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", technicalToken);

        // Tier 3 (400 Common.ValidationFailed) beats Tier 4 (404 foreign season)
        var tier3Resp = await PostRawJsonAsync(_client, ReviewUrl(foreignEnv.SeasonId, foreignEnv.Stage1Id), invalidBody);
        Assert.That(tier3Resp.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using (var t3Doc = JsonDocument.Parse(await tier3Resp.Content.ReadAsStringAsync()))
        {
            Assert.That(t3Doc.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ValidationFailed"));
        }

        // Tier 4 (404 CropSeason.NotFound missing season) beats Tier 5 (409 stale token) & Tier 6 (missing stage)
        var tier4Resp = await _client.PostAsJsonAsync(
            ReviewUrl(Guid.NewGuid(), Guid.NewGuid()),
            CreateKeepRequest(staleToken),
            JsonOptions);
        await AssertBusinessProblemDetailsAsync(tier4Resp, HttpStatusCode.NotFound, CropSeasonErrors.NotFoundCode);

        // Tier 5 (409 Common.ConcurrencyConflict) beats Tier 6 (missing stage) & Tier 7 (closed season)
        var tier5Resp = await _client.PostAsJsonAsync(
            ReviewUrl(closedEnv.SeasonId, Guid.NewGuid()),
            CreateKeepRequest(staleToken),
            JsonOptions);
        await AssertBusinessProblemDetailsAsync(tier5Resp, HttpStatusCode.Conflict, CommonErrors.ConcurrencyConflict.Code);

        // Tier 6 (404 CropSeason.StageNotFound) beats Tier 7 (closed season)
        var tier6Resp = await _client.PostAsJsonAsync(
            ReviewUrl(closedEnv.SeasonId, Guid.NewGuid()),
            CreateKeepRequest(closedEnv.RowVersion),
            JsonOptions);
        await AssertBusinessProblemDetailsAsync(tier6Resp, HttpStatusCode.NotFound, CropSeasonErrors.StageNotFound.Code);

        // Tier 7a (400 CropSeason.SeasonNotActive) beats Tier 7b (NotStarted stage) & Tier 8 (out-of-bounds date)
        var tier7aResp = await _client.PostAsJsonAsync(
            ReviewUrl(closedEnv.SeasonId, closedEnv.Stage2Id),
            CreateKeepRequest(closedEnv.RowVersion, reviewDate: DateOnly.MinValue, nextReviewDate: VietnamToday()),
            JsonOptions);
        await AssertBusinessProblemDetailsAsync(tier7aResp, HttpStatusCode.BadRequest, CropSeasonErrors.SeasonNotActive.Code);

        // Tier 7b (400 CropSeason.InvalidStageTransition) beats Tier 8 (out-of-bounds date)
        var tier7bResp = await _client.PostAsJsonAsync(
            ReviewUrl(activeEnv.SeasonId, activeEnv.Stage2Id),
            CreateKeepRequest(activeEnv.RowVersion, reviewDate: DateOnly.MinValue, nextReviewDate: VietnamToday()),
            JsonOptions);
        await AssertBusinessProblemDetailsAsync(tier7bResp, HttpStatusCode.BadRequest, CropSeasonErrors.InvalidStageTransition.Code);

        // Tier 8 reviewDate InvalidDates beats Transition task gate + invalid OneTime map
        await SeedStageRoutineTaskAsync(_factory.Services, activeEnv, activeEnv.Stage1Id, CareTaskStatus.Scheduled);
        var tier8DateVsGateResp = await _client.PostAsJsonAsync(
            ReviewUrl(activeEnv.SeasonId, activeEnv.Stage1Id),
            CreateTransitionRequest(
                activeEnv,
                activeEnv.RowVersion,
                reviewDate: activeEnv.Stage1StartDate.AddDays(-1),
                nextStageOneTimeDates: new Dictionary<Guid, DateOnly> { [Guid.NewGuid()] = VietnamToday() }),
            JsonOptions);
        await AssertBusinessProblemDetailsAsync(tier8DateVsGateResp, HttpStatusCode.BadRequest, CropSeasonErrors.InvalidDates.Code);

        // Transition internal order: Task gate (UnfinishedTasksRemain) beats invalid OneTime map
        var gateVsMapResp = await _client.PostAsJsonAsync(
            ReviewUrl(activeEnv.SeasonId, activeEnv.Stage1Id),
            CreateTransitionRequest(
                activeEnv,
                activeEnv.RowVersion,
                nextStageOneTimeDates: new Dictionary<Guid, DateOnly> { [Guid.NewGuid()] = VietnamToday() }),
            JsonOptions);
        await AssertBusinessProblemDetailsAsync(gateVsMapResp, HttpStatusCode.BadRequest, CropSeasonErrors.UnfinishedTasksRemain.Code);
    }

    // IT-CSR-009: E2E Keep Happy Path & Pre-SaveChanges EF Tracker Verification

    [Test]
    public async Task Review_IT009_KeepHappyPath_PersistsSingleReviewIgnoresUnfinishedTasksAndMatchesPreSaveTracker()
    {
        var trackerInterceptor = new ReviewTrackerInspectorInterceptor();
        using var spyFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<IInterceptor>(trackerInterceptor);
            });
        });

        using var client = spyFactory.CreateClient();
        var (_, _, _, _, ownerId) = await client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (token, _, _, _, _) = await client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedSeasonEnvironmentAsync(spyFactory.Services, ownerId);
        await SeedStageRoutineTaskAsync(spyFactory.Services, env, env.Stage1Id, CareTaskStatus.Scheduled);
        await SeedStageRoutineTaskAsync(spyFactory.Services, env, env.Stage1Id, CareTaskStatus.InProgress);

        var reviewDate = VietnamToday();
        var nextReviewDate = reviewDate.AddDays(12);
        trackerInterceptor.TargetStageId = env.Stage1Id;

        var response = await client.PostAsJsonAsync(
            ReviewUrl(env.SeasonId, env.Stage1Id),
            CreateKeepRequest(
                env.RowVersion,
                reviewDate: reviewDate,
                nextReviewDate: nextReviewDate,
                observations: "  Lá non xanh tốt, giữ giai đoạn theo dõi thêm.  ",
                reason: "  Đang phân hóa mầm hoa  "),
            JsonOptions);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var dto = (await response.Content.ReadFromJsonAsync<ReviewStageResponse>(JsonOptions))!;

        Assert.Multiple(() =>
        {
            Assert.That(trackerInterceptor.Captured, Is.True);
            Assert.That(trackerInterceptor.SeasonNameIsModified, Is.True);
            Assert.That(trackerInterceptor.SeasonRowVersionOriginalValue, Is.EqualTo(RowVersionHelper.FromBase64(env.RowVersion)));
            Assert.That(trackerInterceptor.ModifiedStageCount, Is.EqualTo(0));
            Assert.That(trackerInterceptor.AddedStageReviewCount, Is.EqualTo(1));
            Assert.That(trackerInterceptor.AddedExpectedCareCount, Is.EqualTo(0));
            Assert.That(trackerInterceptor.AddedCareTaskCount, Is.EqualTo(0));

            Assert.That(dto.CropSeasonId, Is.EqualTo(env.SeasonId));
            Assert.That(dto.CropSeasonStageId, Is.EqualTo(env.Stage1Id));
            Assert.That(dto.Decision, Is.EqualTo("Keep"));
            Assert.That(dto.FieldObservations, Is.EqualTo("Lá non xanh tốt, giữ giai đoạn theo dõi thêm."));
            Assert.That(dto.Reason, Is.EqualTo("Đang phân hóa mầm hoa"));
            Assert.That(dto.NextReviewDate, Is.EqualTo(nextReviewDate));
            Assert.That(dto.CurrentStageStatus, Is.EqualTo("Active"));
            Assert.That(dto.NextActivatedStage, Is.Null);
            Assert.That(dto.RowVersion, Is.Not.EqualTo(env.RowVersion));
        });

        using var verifyScope = spyFactory.Services.CreateScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var season = await db.CropSeasons
            .AsNoTracking()
            .Include(s => s.Stages).ThenInclude(st => st.Reviews)
            .Include(s => s.Stages).ThenInclude(st => st.ExpectedCares)
            .SingleAsync(s => s.Id == env.SeasonId);

        var stage1 = season.Stages.Single(s => s.Id == env.Stage1Id);
        var stage2 = season.Stages.Single(s => s.Id == env.Stage2Id);
        Assert.Multiple(() =>
        {
            Assert.That(Convert.ToBase64String(season.RowVersion), Is.EqualTo(dto.RowVersion));
            Assert.That(stage1.Status, Is.EqualTo(CropSeasonStageStatus.Active));
            Assert.That(stage1.EndDate, Is.Null);
            Assert.That(stage1.ExpectedReviewDate, Is.EqualTo(env.Stage1ExpectedReviewDate));
            Assert.That(stage1.Reviews, Has.Count.EqualTo(1));
            Assert.That(stage2.Status, Is.EqualTo(CropSeasonStageStatus.NotStarted));
            Assert.That(stage2.ExpectedCares, Is.Empty);
        });
    }

    // IT-CSR-010: Keep NextReviewDate Upper Bound

    [Test]
    public async Task Review_IT010_KeepNextReviewDateBounds_GreaterThanSeasonEndDateReturnsRootInvalidDates_EqualSucceeds()
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedSeasonEnvironmentAsync(_factory.Services, ownerId);
        var endDate = env.SeasonEndDate!.Value;

        var overEndResp = await _client.PostAsJsonAsync(
            ReviewUrl(env.SeasonId, env.Stage1Id),
            CreateKeepRequest(env.RowVersion, reviewDate: VietnamToday(), nextReviewDate: endDate.AddDays(1)),
            JsonOptions);
        await AssertBusinessProblemDetailsAsync(overEndResp, HttpStatusCode.BadRequest, CropSeasonErrors.InvalidDates.Code);

        var exactEndResp = await _client.PostAsJsonAsync(
            ReviewUrl(env.SeasonId, env.Stage1Id),
            CreateKeepRequest(env.RowVersion, reviewDate: VietnamToday(), nextReviewDate: endDate),
            JsonOptions);
        Assert.That(exactEndResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    // IT-CSR-011: Integration SQL Task Gate Across 8 Valid SQL States

    [Test]
    public async Task Review_IT011_TaskGateSql_BlocksUnfinishedStatesAndAllowsFinishedEmptyAndOtherStage()
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // 1-4: Blocking states (Scheduled, InProgress, Completed, Routine ad-hoc Scheduled with ExpectedCareId == null)
        var blockingCases = new (CareTaskStatus Status, bool AdHoc)[]
        {
            (CareTaskStatus.Scheduled, false),
            (CareTaskStatus.InProgress, false),
            (CareTaskStatus.Completed, false),
            (CareTaskStatus.Scheduled, true)
        };

        foreach (var (status, adHoc) in blockingCases)
        {
            var env = await SeedSeasonEnvironmentAsync(_factory.Services, ownerId);
            await SeedStageRoutineTaskAsync(_factory.Services, env, env.Stage1Id, status, linkExpectedCare: !adHoc);

            var resp = await _client.PostAsJsonAsync(
                ReviewUrl(env.SeasonId, env.Stage1Id),
                CreateTransitionRequest(env, env.RowVersion),
                JsonOptions);
            await AssertBusinessProblemDetailsAsync(resp, HttpStatusCode.BadRequest, CropSeasonErrors.UnfinishedTasksRemain.Code);
        }

        // 5. Cancelled with valid reason -> 200 OK
        var cancelledEnv = await SeedSeasonEnvironmentAsync(_factory.Services, ownerId);
        await SeedStageRoutineTaskAsync(_factory.Services, cancelledEnv, cancelledEnv.Stage1Id, CareTaskStatus.Cancelled, cancelReason: "Hoãn do thời tiết");
        var cancelledResp = await _client.PostAsJsonAsync(
            ReviewUrl(cancelledEnv.SeasonId, cancelledEnv.Stage1Id),
            CreateTransitionRequest(cancelledEnv, cancelledEnv.RowVersion),
            JsonOptions);
        Assert.That(cancelledResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // 6. Verified -> 200 OK
        var verifiedEnv = await SeedSeasonEnvironmentAsync(_factory.Services, ownerId);
        await SeedStageRoutineTaskAsync(_factory.Services, verifiedEnv, verifiedEnv.Stage1Id, CareTaskStatus.Verified, ownerId: ownerId);
        var verifiedResp = await _client.PostAsJsonAsync(
            ReviewUrl(verifiedEnv.SeasonId, verifiedEnv.Stage1Id),
            CreateTransitionRequest(verifiedEnv, verifiedEnv.RowVersion),
            JsonOptions);
        Assert.That(verifiedResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // 7. Zero tasks -> 200 OK
        var emptyEnv = await SeedSeasonEnvironmentAsync(_factory.Services, ownerId);
        var emptyResp = await _client.PostAsJsonAsync(
            ReviewUrl(emptyEnv.SeasonId, emptyEnv.Stage1Id),
            CreateTransitionRequest(emptyEnv, emptyEnv.RowVersion),
            JsonOptions);
        Assert.That(emptyResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // 8. Stage1 Verified + Stage2 has Scheduled task -> 200 OK
        var crossStageEnv = await SeedSeasonEnvironmentAsync(_factory.Services, ownerId);
        await SeedStageRoutineTaskAsync(_factory.Services, crossStageEnv, crossStageEnv.Stage1Id, CareTaskStatus.Verified, ownerId: ownerId);
        await SeedStageRoutineTaskAsync(_factory.Services, crossStageEnv, crossStageEnv.Stage2Id, CareTaskStatus.Scheduled, linkExpectedCare: false);
        var crossStageResp = await _client.PostAsJsonAsync(
            ReviewUrl(crossStageEnv.SeasonId, crossStageEnv.Stage1Id),
            CreateTransitionRequest(crossStageEnv, crossStageEnv.RowVersion),
            JsonOptions);
        Assert.That(crossStageResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    // IT-CSR-012: E2E Transition Happy Path & Pre-SaveChanges EF Tracker Verification

    [Test]
    public async Task Review_IT012_TransitionHappyPath_ClosesStageActivatesNextGeneratesExpectedCaresAndMatchesTracker()
    {
        var trackerInterceptor = new ReviewTrackerInspectorInterceptor();
        using var spyFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<IInterceptor>(trackerInterceptor);
            });
        });

        using var client = spyFactory.CreateClient();
        var (_, _, _, _, ownerId) = await client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (token, _, _, _, _) = await client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedSeasonEnvironmentAsync(spyFactory.Services, ownerId);
        await SeedStageRoutineTaskAsync(spyFactory.Services, env, env.Stage1Id, CareTaskStatus.Verified, ownerId: ownerId);
        trackerInterceptor.TargetStageId = env.Stage1Id;

        var reviewDate = VietnamToday();
        var pruneDate = reviewDate.AddDays(4);
        var sprayDate = reviewDate.AddDays(11);
        var request = CreateTransitionRequest(
            env,
            env.RowVersion,
            reviewDate: reviewDate,
            reason: "   Chuyển giai đoạn đúng tiến độ   ",
            nextReviewDate: reviewDate.AddDays(-3), // client noise must normalize to null
            nextStageOneTimeDates: new Dictionary<Guid, DateOnly>
            {
                [env.Stage2OneTimePruneId] = pruneDate,
                [env.Stage2OneTimeSprayId] = sprayDate
            });

        var response = await client.PostAsJsonAsync(ReviewUrl(env.SeasonId, env.Stage1Id), request, JsonOptions);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var dto = (await response.Content.ReadFromJsonAsync<ReviewStageResponse>(JsonOptions))!;

        Assert.Multiple(() =>
        {
            Assert.That(trackerInterceptor.Captured, Is.True);
            Assert.That(trackerInterceptor.SeasonNameIsModified, Is.True);
            Assert.That(trackerInterceptor.SeasonRowVersionOriginalValue, Is.EqualTo(RowVersionHelper.FromBase64(env.RowVersion)));
            Assert.That(trackerInterceptor.ModifiedStageCount, Is.EqualTo(2));
            Assert.That(trackerInterceptor.AddedStageReviewCount, Is.EqualTo(1));
            Assert.That(trackerInterceptor.AddedExpectedCareCount, Is.EqualTo(3));
            Assert.That(trackerInterceptor.AddedCareTaskCount, Is.EqualTo(0));

            Assert.That(dto.Decision, Is.EqualTo("Transition"));
            Assert.That(dto.Reason, Is.EqualTo("Chuyển giai đoạn đúng tiến độ"));
            Assert.That(dto.NextReviewDate, Is.Null);
            Assert.That(dto.CurrentStageStatus, Is.EqualTo("Closed"));
            Assert.That(dto.NextActivatedStage, Is.Not.Null);
            Assert.That(dto.NextActivatedStage!.StageId, Is.EqualTo(env.Stage2Id));
            Assert.That(dto.NextActivatedStage.Status, Is.EqualTo("Active"));
            Assert.That(dto.NextActivatedStage.StartDate, Is.EqualTo(reviewDate));
            Assert.That(dto.NextActivatedStage.ExpectedReviewDate, Is.EqualTo(env.Stage2ExpectedReviewDate));
            Assert.That(dto.NextActivatedStage.ExpectedCaresCount, Is.EqualTo(3));
            Assert.That(dto.RowVersion, Is.Not.EqualTo(env.RowVersion));
        });

        using var verifyScope = spyFactory.Services.CreateScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var season = await db.CropSeasons
            .AsNoTracking()
            .Include(s => s.Stages).ThenInclude(st => st.Reviews)
            .Include(s => s.Stages).ThenInclude(st => st.ExpectedCares)
            .SingleAsync(s => s.Id == env.SeasonId);

        var stage1 = season.Stages.Single(s => s.Id == env.Stage1Id);
        var stage2 = season.Stages.Single(s => s.Id == env.Stage2Id);
        var tasksCount = await db.CareTasks.CountAsync(t => t.CropSeasonId == env.SeasonId);

        Assert.Multiple(() =>
        {
            Assert.That(Convert.ToBase64String(season.RowVersion), Is.EqualTo(dto.RowVersion));
            Assert.That(stage1.Status, Is.EqualTo(CropSeasonStageStatus.Closed));
            Assert.That(stage1.EndDate, Is.EqualTo(reviewDate));
            Assert.That(stage1.Reviews.Single().NextReviewDate, Is.Null);
            Assert.That(stage2.Status, Is.EqualTo(CropSeasonStageStatus.Active));
            Assert.That(stage2.StartDate, Is.EqualTo(reviewDate));
            Assert.That(stage2.ExpectedCares, Has.Count.EqualTo(3));
            Assert.That(stage2.ExpectedCares.Single(ec => ec.CareActionId == env.Stage2RecurringActionId).ExpectedDate, Is.EqualTo(reviewDate));
            Assert.That(stage2.ExpectedCares.Single(ec => ec.CareActionId == env.Stage2OneTimePruneId).ExpectedDate, Is.EqualTo(pruneDate));
            Assert.That(stage2.ExpectedCares.Single(ec => ec.CareActionId == env.Stage2OneTimeSprayId).ExpectedDate, Is.EqualTo(sprayDate));
            Assert.That(tasksCount, Is.EqualTo(1)); // Only the previously seeded Verified task; Transition generated 0 CareTasks
        });
    }

    // IT-CSR-013: NextStageOneTimeDates Precedence, Boundary & Keep Isolation

    [Test]
    public async Task Review_IT013_OneTimeMapPrecedenceAndKeepIsolation_EnforcesMembershipCoverageDates()
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedSeasonEnvironmentAsync(_factory.Services, ownerId);
        var today = VietnamToday();
        var endDate = env.SeasonEndDate!.Value;

        // 1. Extra/wrong-stage/Recurring key -> 400 InvalidCareActionInOneTimeDates
        var extraKeyResp = await _client.PostAsJsonAsync(
            ReviewUrl(env.SeasonId, env.Stage1Id),
            CreateTransitionRequest(env, env.RowVersion, nextStageOneTimeDates: new Dictionary<Guid, DateOnly>
            {
                [env.Stage2OneTimePruneId] = today,
                [env.Stage2OneTimeSprayId] = today,
                [env.Stage2RecurringActionId] = today
            }),
            JsonOptions);
        await AssertBusinessProblemDetailsAsync(extraKeyResp, HttpStatusCode.BadRequest, CropSeasonErrors.InvalidCareActionInOneTimeDates.Code);

        // 2. Missing OneTime key even with invalid date on other key -> 400 OneTimeExpectedDateRequired
        var missingKeyResp = await _client.PostAsJsonAsync(
            ReviewUrl(env.SeasonId, env.Stage1Id),
            CreateTransitionRequest(env, env.RowVersion, nextStageOneTimeDates: new Dictionary<Guid, DateOnly>
            {
                [env.Stage2OneTimePruneId] = today.AddDays(-5)
            }),
            JsonOptions);
        await AssertBusinessProblemDetailsAsync(missingKeyResp, HttpStatusCode.BadRequest, CropSeasonErrors.OneTimeExpectedDateRequired.Code);

        // 3. Invalid OneTime date (< reviewDate or > season.EndDate) -> 400 InvalidDates
        var outOfRangeResp = await _client.PostAsJsonAsync(
            ReviewUrl(env.SeasonId, env.Stage1Id),
            CreateTransitionRequest(env, env.RowVersion, reviewDate: today, nextStageOneTimeDates: new Dictionary<Guid, DateOnly>
            {
                [env.Stage2OneTimePruneId] = today.AddDays(-1),
                [env.Stage2OneTimeSprayId] = endDate.AddDays(1)
            }),
            JsonOptions);
        await AssertBusinessProblemDetailsAsync(outOfRangeResp, HttpStatusCode.BadRequest, CropSeasonErrors.InvalidDates.Code);

        // 4. Keep ignores valid nextStageOneTimeDates completely -> 200 OK & 0 ExpectedCares created
        var keepWithMapResp = await _client.PostAsJsonAsync(
            ReviewUrl(env.SeasonId, env.Stage1Id),
            CreateKeepRequest(env.RowVersion, nextStageOneTimeDates: new Dictionary<Guid, DateOnly>
            {
                [env.Stage2OneTimePruneId] = today.AddDays(1)
            }),
            JsonOptions);
        Assert.That(keepWithMapResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var keepDto = (await keepWithMapResp.Content.ReadFromJsonAsync<ReviewStageResponse>(JsonOptions))!;

        // 5. Boundary equality (== reviewDate and == season.EndDate) succeeds on Transition; Stage 3 (no OneTime) succeeds with null map
        var exactBoundResp = await _client.PostAsJsonAsync(
            ReviewUrl(env.SeasonId, env.Stage1Id),
            CreateTransitionRequest(env, keepDto.RowVersion, reviewDate: today, nextStageOneTimeDates: new Dictionary<Guid, DateOnly>
            {
                [env.Stage2OneTimePruneId] = today,
                [env.Stage2OneTimeSprayId] = endDate
            }),
            JsonOptions);
        Assert.That(exactBoundResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var transDto = (await exactBoundResp.Content.ReadFromJsonAsync<ReviewStageResponse>(JsonOptions))!;

        var noOneTimeStageResp = await _client.PostAsJsonAsync(
            ReviewUrl(env.SeasonId, env.Stage2Id),
            CreateTransitionRequest(env, transDto.RowVersion, reviewDate: today, nextStageOneTimeDates: new Dictionary<Guid, DateOnly>()),
            JsonOptions);
        Assert.That(noOneTimeStageResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    // IT-CSR-014: Stale Token, Keep/Transition Same-Token Races & Own-Commit Token Verification

    [Test]
    public async Task Review_IT014_ConcurrencyOcc_RacesAndOwnCommitTokenIsolationBehaveDeterministically()
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // 1. Stale token -> 409 Common.ConcurrencyConflict
        var staleEnv = await SeedSeasonEnvironmentAsync(_factory.Services, ownerId);
        var staleResp = await _client.PostAsJsonAsync(
            ReviewUrl(staleEnv.SeasonId, staleEnv.Stage1Id),
            CreateKeepRequest(Convert.ToBase64String(new byte[] { 1, 1, 1, 1, 1, 1, 1, 1 })),
            JsonOptions);
        await AssertBusinessProblemDetailsAsync(staleResp, HttpStatusCode.Conflict, CommonErrors.ConcurrencyConflict.Code);

        // 2. Same-token Keep vs Keep race -> 1x 200, 1x 409
        await AssertSameTokenRaceAsync(ownerId, token, isTransition: false);

        // 3. Same-token Transition vs Transition race -> 1x 200, 1x 409 Common.ConcurrencyConflict (NOT 400 InvalidStageTransition)
        await AssertSameTokenRaceAsync(ownerId, token, isTransition: true);

        // 4. Own-commit token verification: Keep A commits TokenA -> before A finishes HTTP response, Keep B commits TokenB -> A still returns TokenA
        await AssertOwnCommitTokenAsync(ownerId, token);
    }

    // IT-CSR-015: UPDLOCK, HOLDLOCK Coordination With CreateRoutineCareTask (2 Winner Schedules)

    [Test]
    public async Task Review_IT015_StageLockContention_ReviewAndCreateRoutineCareTaskSerializeWithFreshRecheck()
    {
        var (ownerToken, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);

        // Schedule 1: Review holds SQL lock -> CreateRoutineCareTask blocks -> Review transitions -> Task sees Stage Closed (400 CareTask.CrossOrchardTarget)
        await AssertStageLockWinnerScheduleAsync(ownerId, token, ownerToken, reviewHoldsLockFirst: true);

        // Schedule 2: CreateRoutineCareTask holds SQL lock -> Review blocks -> Task creates Scheduled task -> Review sees task (400 UnfinishedTasksRemain)
        await AssertStageLockWinnerScheduleAsync(ownerId, token, ownerToken, reviewHoldsLockFirst: false);
    }

    // IT-CSR-016: Audit Atomicity, 500 Fault Rollback & Pre-Persist Cancellation Isolation

    [Test]
    public async Task Review_IT016_AuditAtomicityRollbackOnFaultAndCancellationIsolation_ZeroPartialMutation()
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (token, _, _, _, technicalId) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // 1. Audit atomicity on Keep & Transition
        var auditEnv = await SeedSeasonEnvironmentAsync(_factory.Services, ownerId);
        var keepResp = await _client.PostAsJsonAsync(
            ReviewUrl(auditEnv.SeasonId, auditEnv.Stage1Id),
            CreateKeepRequest(auditEnv.RowVersion),
            JsonOptions);
        Assert.That(keepResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var keepDto = (await keepResp.Content.ReadFromJsonAsync<ReviewStageResponse>(JsonOptions))!;

        var transResp = await _client.PostAsJsonAsync(
            ReviewUrl(auditEnv.SeasonId, auditEnv.Stage1Id),
            CreateTransitionRequest(auditEnv, keepDto.RowVersion),
            JsonOptions);
        Assert.That(transResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var transDto = (await transResp.Content.ReadFromJsonAsync<ReviewStageResponse>(JsonOptions))!;

        using (var auditScope = _factory.Services.CreateScope())
        {
            var db = auditScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var histories = await db.ChangeHistories
                .AsNoTracking()
                .Where(h => h.EntityType == "CropSeason" && h.EntityId == auditEnv.SeasonId && h.Action == "Update")
                .OrderBy(h => h.ChangedAt)
                .ToListAsync();

            var reviewHistories = histories.Where(h =>
                h.NewValues is not null &&
                (h.NewValues.Contains(keepDto.StageReviewId.ToString(), StringComparison.OrdinalIgnoreCase) ||
                 h.NewValues.Contains(transDto.StageReviewId.ToString(), StringComparison.OrdinalIgnoreCase)))
                .ToList();

            Assert.That(reviewHistories, Has.Count.EqualTo(2));
            foreach (var h in reviewHistories)
            {
                Assert.Multiple(() =>
                {
                    Assert.That(h.ChangedBy, Is.EqualTo(technicalId));
                    Assert.That(h.ActorType, Is.EqualTo(ActorType.User));
                });
            }
        }

        // 2. Simulated DB fault at TransactionCommittingAsync -> 500 Common.UnexpectedError & full rollback
        var faultEnv = await SeedSeasonEnvironmentAsync(_factory.Services, ownerId);
        var txFaultInterceptor = new StageReviewCommitFaultInterceptor(faultEnv.Stage1Id);
        using var faultFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<IInterceptor>(txFaultInterceptor);
            });
        });

        using var faultClient = faultFactory.CreateClient();
        faultClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var faultResp = await faultClient.PostAsJsonAsync(
            ReviewUrl(faultEnv.SeasonId, faultEnv.Stage1Id),
            CreateTransitionRequest(faultEnv, faultEnv.RowVersion),
            JsonOptions);

        await AssertBusinessProblemDetailsAsync(faultResp, HttpStatusCode.InternalServerError, ApiErrorCodes.UnexpectedError);
        Assert.That(txFaultInterceptor.FaultThrown, Is.True);
        await AssertZeroStageReviewMutationAsync(faultFactory.Services, faultEnv);

        // 3. Cancellation in SavingChangesAsync before persistence -> zero DB mutation
        var cancelEnv = await SeedSeasonEnvironmentAsync(_factory.Services, ownerId);
        using var cancelCts = new CancellationTokenSource();
        var prePersistCancelInterceptor = new PrePersistCancelInterceptor(cancelEnv.Stage1Id, cancelCts);
        using var cancelFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<IInterceptor>(prePersistCancelInterceptor);
            });
        });

        using var cancelClient = cancelFactory.CreateClient();
        cancelClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        try
        {
            var cancelResp = await cancelClient.PostAsJsonAsync(
                ReviewUrl(cancelEnv.SeasonId, cancelEnv.Stage1Id),
                CreateTransitionRequest(cancelEnv, cancelEnv.RowVersion),
                JsonOptions,
                cancelCts.Token);
            Assert.That(cancelResp.IsSuccessStatusCode, Is.False);
        }
        catch (OperationCanceledException)
        {
            // Expected when client cancellation fires before commit.
        }

        Assert.That(prePersistCancelInterceptor.CancelTriggered, Is.True);
        await AssertZeroStageReviewMutationAsync(cancelFactory.Services, cancelEnv);
    }

    private async Task AssertSameTokenRaceAsync(Guid ownerId, string token, bool isTransition)
    {
        var env = await SeedSeasonEnvironmentAsync(_factory.Services, ownerId);
        var entered = 0;
        var bothReady = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var raceFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                DecorateStageLockManager(services, async (stageId, _, _) =>
                {
                    if (stageId == env.Stage1Id)
                    {
                        if (Interlocked.Increment(ref entered) >= 2)
                        {
                            bothReady.TrySetResult();
                        }

                        await bothReady.Task.WaitAsync(TimeSpan.FromSeconds(30));
                    }

                    return false;
                });
            });
        });

        using var c1 = raceFactory.CreateClient();
        using var c2 = raceFactory.CreateClient();
        c1.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        c2.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var body1 = isTransition ? CreateTransitionRequest(env, env.RowVersion) : CreateKeepRequest(env.RowVersion);
        var body2 = isTransition ? CreateTransitionRequest(env, env.RowVersion) : CreateKeepRequest(env.RowVersion);

        var t1 = c1.PostAsJsonAsync(ReviewUrl(env.SeasonId, env.Stage1Id), body1, JsonOptions);
        var t2 = c2.PostAsJsonAsync(ReviewUrl(env.SeasonId, env.Stage1Id), body2, JsonOptions);
        var responses = await Task.WhenAll(t1, t2);

        var okCount = responses.Count(r => r.StatusCode == HttpStatusCode.OK);
        var conflictCount = responses.Count(r => r.StatusCode == HttpStatusCode.Conflict);
        Assert.Multiple(() =>
        {
            Assert.That(okCount, Is.EqualTo(1));
            Assert.That(conflictCount, Is.EqualTo(1));
        });

        var conflictResp = responses.Single(r => r.StatusCode == HttpStatusCode.Conflict);
        await AssertBusinessProblemDetailsAsync(conflictResp, HttpStatusCode.Conflict, CommonErrors.ConcurrencyConflict.Code);

        using var verifyScope = raceFactory.Services.CreateScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var reviews = await db.StageReviews.Where(r => r.CropSeasonStageId == env.Stage1Id).ToListAsync();
        Assert.That(reviews, Has.Count.EqualTo(1));
    }

    private async Task AssertOwnCommitTokenAsync(Guid ownerId, string token)
    {
        var env = await SeedSeasonEnvironmentAsync(_factory.Services, ownerId);
        var aCommittedSignal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var bFinishedSignal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var hookedFirstCommit = 0;

        using var customFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                DecorateUnitOfWork(services, async (inner, dbContext, ct) =>
                {
                    var isReviewA = dbContext.ChangeTracker.Entries<StageReview>()
                        .Any(e => e.State == EntityState.Added && e.Entity.CropSeasonStageId == env.Stage1Id)
                        && Interlocked.CompareExchange(ref hookedFirstCommit, 1, 0) == 0;

                    var result = await inner.SaveChangesAsync(ct);
                    if (isReviewA && result.IsSuccess)
                    {
                        aCommittedSignal.TrySetResult();
                        await bFinishedSignal.Task.WaitAsync(TimeSpan.FromSeconds(30), ct);
                    }

                    return result;
                });
            });
        });

        using var clientA = customFactory.CreateClient();
        using var clientB = customFactory.CreateClient();
        clientA.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        clientB.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var taskA = clientA.PostAsJsonAsync(
            ReviewUrl(env.SeasonId, env.Stage1Id),
            CreateKeepRequest(env.RowVersion, reason: "Keep A"),
            JsonOptions);

        await aCommittedSignal.Task.WaitAsync(TimeSpan.FromSeconds(30));

        HttpResponseMessage respB;
        string committedTokenA;
        try
        {
            // Read TokenA committed to SQL before Keep B runs.
            using (var midScope = customFactory.Services.CreateScope())
            {
                var midDb = midScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var midSeason = await midDb.CropSeasons.AsNoTracking().SingleAsync(s => s.Id == env.SeasonId);
                committedTokenA = Convert.ToBase64String(midSeason.RowVersion);
            }

            // Send Keep B using TokenA while A is suspended post-commit, before A serializes its HTTP response.
            respB = await clientB.PostAsJsonAsync(
                ReviewUrl(env.SeasonId, env.Stage1Id),
                CreateKeepRequest(committedTokenA, reason: "Keep B"),
                JsonOptions);
        }
        finally
        {
            bFinishedSignal.TrySetResult();
        }

        var respA = await taskA;
        Assert.Multiple(() =>
        {
            Assert.That(respA.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(respB.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        });

        var dtoA = (await respA.Content.ReadFromJsonAsync<ReviewStageResponse>(JsonOptions))!;
        var dtoB = (await respB.Content.ReadFromJsonAsync<ReviewStageResponse>(JsonOptions))!;

        using var endScope = customFactory.Services.CreateScope();
        var endDb = endScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var finalSeason = await endDb.CropSeasons.AsNoTracking().SingleAsync(s => s.Id == env.SeasonId);
        var finalDbToken = Convert.ToBase64String(finalSeason.RowVersion);
        var reviews = await endDb.ChangeHistories.AsNoTracking()
            .Where(h => h.EntityId == env.SeasonId && h.ChangedFields == "StageReviews")
            .ToDictionaryAsync(h => h.Reason!, h => h.OldValues!);
        Assert.That(reviews, Has.Count.EqualTo(2));
        using var auditA = JsonDocument.Parse(reviews["Keep A"]);
        using var auditB = JsonDocument.Parse(reviews["Keep B"]);

        Assert.Multiple(() =>
        {
            Assert.That(dtoA.RowVersion, Is.EqualTo(committedTokenA));
            Assert.That(dtoB.RowVersion, Is.EqualTo(finalDbToken));
            Assert.That(dtoB.RowVersion, Is.Not.EqualTo(dtoA.RowVersion));
            Assert.That(auditA.RootElement.GetProperty("reviewsCount").GetInt32(), Is.Zero);
            Assert.That(auditB.RootElement.GetProperty("reviewsCount").GetInt32(), Is.EqualTo(1));
        });
    }

    private async Task AssertStageLockWinnerScheduleAsync(Guid ownerId, string token, string ownerToken, bool reviewHoldsLockFirst)
    {
        var env = await SeedSeasonEnvironmentAsync(_factory.Services, ownerId);
        var executionDate = VietnamToday().AddDays(1);
        using (var scope = _factory.Services.CreateScope())
        {
            var seedDb = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var expected = await seedDb.ExpectedCares.SingleAsync(care => care.Id == env.Stage1ExpectedCareId);
            expected.UpdateDate(executionDate);
            await seedDb.SaveChangesAsync();
        }

        var updLockSpy = new UpdLockSqlCommandInterceptor();
        var winnerLockAcquired = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var contenderEnteredLock = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var allowWinnerCommit = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var lockOrder = 0;

        using var lockFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<IInterceptor>(updLockSpy);

                DecorateStageLockManager(services, (stageId, _, _) =>
                {
                    if (stageId != env.Stage1Id)
                    {
                        return Task.FromResult(false);
                    }

                    if (Interlocked.Increment(ref lockOrder) == 2)
                    {
                        contenderEnteredLock.TrySetResult();
                    }

                    return Task.FromResult(false);
                });

                DecorateUnitOfWork(services, async (inner, dbContext, ct) =>
                {
                    var isWinnerWrite = reviewHoldsLockFirst
                        ? dbContext.ChangeTracker.Entries<StageReview>().Any(e => e.State == EntityState.Added && e.Entity.CropSeasonStageId == env.Stage1Id)
                        : dbContext.ChangeTracker.Entries<CareTask>().Any(e => e.State == EntityState.Added && e.Entity.CropSeasonStageId == env.Stage1Id);

                    if (isWinnerWrite)
                    {
                        winnerLockAcquired.TrySetResult();
                        await allowWinnerCommit.Task.WaitAsync(TimeSpan.FromSeconds(30), ct);
                    }

                    return await inner.SaveChangesAsync(ct);
                });
            });
        });

        using var winnerClient = lockFactory.CreateClient();
        using var contenderClient = lockFactory.CreateClient();
        winnerClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", reviewHoldsLockFirst ? token : ownerToken);
        contenderClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", reviewHoldsLockFirst ? ownerToken : token);

        var createTaskReq = new CreateRoutineCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = env.ZoneId,
            ExecutionDate = executionDate,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            CropSeasonId = env.SeasonId,
            CropSeasonStageId = env.Stage1Id,
            ExpectedCareId = env.Stage1ExpectedCareId,
            WorkInstructions = "Tưới nước theo lịch"
        };

        await _factory.Services.OpenDueWindowAsync(env.Stage1ExpectedCareId, createTaskReq.ExecutionDate, createTaskReq.ExecutionDate);
        var reviewReq = CreateTransitionRequest(env, env.RowVersion);

        Task<HttpResponseMessage> winnerTask = reviewHoldsLockFirst
            ? winnerClient.PostAsJsonAsync(ReviewUrl(env.SeasonId, env.Stage1Id), reviewReq, JsonOptions)
            : winnerClient.PostAsJsonAsync("/api/care-tasks", createTaskReq, JsonOptions);
        Task<HttpResponseMessage>? contenderTask = null;
        HttpResponseMessage winnerResp;
        HttpResponseMessage contenderResp;
        try
        {
            await winnerLockAcquired.Task.WaitAsync(TimeSpan.FromSeconds(30));

            contenderTask = reviewHoldsLockFirst
                ? contenderClient.PostAsJsonAsync("/api/care-tasks", createTaskReq, JsonOptions)
                : contenderClient.PostAsJsonAsync(ReviewUrl(env.SeasonId, env.Stage1Id), reviewReq, JsonOptions);

            await contenderEnteredLock.Task.WaitAsync(TimeSpan.FromSeconds(30));
            await Task.Delay(150);
            Assert.That(contenderTask.IsCompleted, Is.False, "Contender must block on SQL UPDLOCK, HOLDLOCK until winner commits.");
        }
        finally
        {
            allowWinnerCommit.TrySetResult();
            try
            {
                await winnerTask;
            }
            finally
            {
                if (contenderTask is not null)
                {
                    await contenderTask;
                }
            }
        }

        winnerResp = await winnerTask;
        contenderResp = await contenderTask!;

        if (reviewHoldsLockFirst)
        {
            Assert.That(winnerResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            await AssertBusinessProblemDetailsAsync(contenderResp, HttpStatusCode.BadRequest, CareTaskErrors.CrossOrchardTarget.Code);
        }
        else
        {
            Assert.That(winnerResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
            await AssertBusinessProblemDetailsAsync(contenderResp, HttpStatusCode.BadRequest, CropSeasonErrors.UnfinishedTasksRemain.Code);
        }

        using var verifyScope = lockFactory.Services.CreateScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var tasks = await db.CareTasks.AsNoTracking().Where(t => t.CropSeasonId == env.SeasonId).ToListAsync();
        var stage1 = await db.CropSeasonStages.AsNoTracking().SingleAsync(s => s.Id == env.Stage1Id);

        Assert.Multiple(() =>
        {
            Assert.That(updLockSpy.UpdLockCommandCount, Is.GreaterThanOrEqualTo(2));
            if (reviewHoldsLockFirst)
            {
                Assert.That(stage1.Status, Is.EqualTo(CropSeasonStageStatus.Closed));
                Assert.That(tasks, Is.Empty);
            }
            else
            {
                Assert.That(stage1.Status, Is.EqualTo(CropSeasonStageStatus.Active));
                Assert.That(tasks, Has.Count.EqualTo(1));
                Assert.That(tasks[0].Status, Is.EqualTo(CareTaskStatus.Scheduled));
            }
        });
    }

    private static async Task AssertBusinessProblemDetailsAsync(
        HttpResponseMessage response,
        HttpStatusCode expectedStatus,
        string expectedErrorCode)
    {
        var rawBody = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(expectedStatus), rawBody);
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo(ProblemDetailsDefaults.ProblemJsonMediaType));

        using var doc = JsonDocument.Parse(rawBody);
        var root = doc.RootElement;
        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("type").GetString(), Is.EqualTo(ProblemDetailsDefaults.Rfc9457Type));
            Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo(expectedErrorCode));
            Assert.That(root.GetProperty("traceId").GetString(), Is.Not.Null.And.Not.Empty);
        });
    }

    private static async Task AssertValidationProblemDetailsAsync(
        HttpResponseMessage response,
        string expectedField,
        string expectedChildCode,
        Action<JsonElement>? extraAssertions = null)
    {
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo(ProblemDetailsDefaults.ProblemJsonMediaType));

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("type").GetString(), Is.EqualTo(ProblemDetailsDefaults.Rfc9457Type));
            Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ValidationFailed"));
            Assert.That(root.GetProperty("traceId").GetString(), Is.Not.Null.And.Not.Empty);
            Assert.That(root.TryGetProperty("errors", out _), Is.True);
        });
        AssertHasValidationError(root, expectedField, expectedChildCode);
        extraAssertions?.Invoke(root);
    }

    private static void AssertHasValidationError(JsonElement root, string expectedField, string expectedChildCode)
    {
        var items = root.GetProperty("validationErrors").EnumerateArray().ToList();
        var match = items.FirstOrDefault(e =>
            string.Equals(e.GetProperty("field").GetString(), expectedField, StringComparison.Ordinal) &&
            string.Equals(e.GetProperty("code").GetString(), expectedChildCode, StringComparison.Ordinal));

        Assert.That(
            match.ValueKind,
            Is.Not.EqualTo(JsonValueKind.Undefined),
            $"Expected validationErrors entry for field '{expectedField}' with code '{expectedChildCode}'.");
    }

    private static async Task AssertValidationProblemDetailsFieldPrefixAsync(
        HttpResponseMessage response,
        string expectedFieldPrefix,
        string expectedChildCode)
    {
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo(ProblemDetailsDefaults.ProblemJsonMediaType));

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("type").GetString(), Is.EqualTo(ProblemDetailsDefaults.Rfc9457Type));
            Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ValidationFailed"));
            Assert.That(root.GetProperty("traceId").GetString(), Is.Not.Null.And.Not.Empty);
            Assert.That(root.TryGetProperty("errors", out _), Is.True);
        });

        var items = root.GetProperty("validationErrors").EnumerateArray().ToList();
        var match = items.FirstOrDefault(e =>
            (e.GetProperty("field").GetString()?.StartsWith(expectedFieldPrefix, StringComparison.Ordinal) ?? false) &&
            string.Equals(e.GetProperty("code").GetString(), expectedChildCode, StringComparison.Ordinal));

        Assert.That(
            match.ValueKind,
            Is.Not.EqualTo(JsonValueKind.Undefined),
            $"Expected validationErrors entry with field prefix '{expectedFieldPrefix}' and code '{expectedChildCode}'.");
    }

    private static async Task<HttpResponseMessage> PostRawJsonAsync(HttpClient client, string url, string rawJson)
    {
        using var content = new StringContent(rawJson, Encoding.UTF8, "application/json");
        return await client.PostAsync(url, content);
    }

    private static async Task AssertZeroStageReviewMutationAsync(IServiceProvider services, SeededReviewEnvironment env)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var season = await db.CropSeasons
            .AsNoTracking()
            .Include(s => s.Stages).ThenInclude(st => st.Reviews)
            .Include(s => s.Stages).ThenInclude(st => st.ExpectedCares)
            .SingleAsync(s => s.Id == env.SeasonId);

        var stage1 = season.Stages.Single(s => s.Id == env.Stage1Id);
        var stage2 = season.Stages.Single(s => s.Id == env.Stage2Id);
        var reviewHistoryCount = await db.ChangeHistories
            .AsNoTracking()
            .CountAsync(h => h.EntityType == "CropSeason" && h.EntityId == env.SeasonId && h.Action == "Update");

        Assert.Multiple(() =>
        {
            Assert.That(Convert.ToBase64String(season.RowVersion), Is.EqualTo(env.RowVersion));
            Assert.That(stage1.Status, Is.EqualTo(CropSeasonStageStatus.Active));
            Assert.That(stage2.Status, Is.EqualTo(CropSeasonStageStatus.NotStarted));
            Assert.That(stage1.Reviews, Is.Empty);
            Assert.That(stage2.ExpectedCares, Is.Empty);
            Assert.That(reviewHistoryCount, Is.EqualTo(0));
        });
    }

    private static async Task<SeededReviewEnvironment> SeedSeasonEnvironmentAsync(
        IServiceProvider services,
        Guid ownerId,
        bool closeSeason = false,
        bool openEnded = false)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var today = VietnamToday();
        var seasonStart = today.AddDays(-15);
        DateOnly? seasonEnd = openEnded ? null : today.AddDays(60);

        var orchard = await db.MemberOrchards.FirstOrDefaultAsync(o => o.OwnerId == ownerId);
        var createdNewOrchard = orchard is null;
        if (orchard is null)
        {
            orchard = MemberOrchard.Create($"Orchard {suffix}", $"Loc {suffix}", ownerId: ownerId);
        }

        var zone = Zone.Create(orchard.Id, $"Zone {suffix}", CreatePolygon(106.1, 10.1, 106.3, 10.3));
        var fruitType = FruitType.Create($"Fruit {suffix}");
        var variety = Variety.Create(fruitType.Id, $"Cam Sanh {suffix}");
        var row = PlantingRow.Create(zone.Id, $"Row {suffix}",
            GeometryFactory.CreateLineString([new Coordinate(106.12, 10.12), new Coordinate(106.28, 10.28)]));
        var pos = PlantPosition.Create(row.Id, 1, GeometryFactory.CreatePoint(new Coordinate(106.15, 10.15)));
        var plant = Plant.Create(pos.Id, variety.Id, seasonStart.AddDays(-30), today).Value;

        var lifecycle = VarietyLifecycle.Create(orchard.Id, variety.Id, seasonStart.AddDays(-10), 1).Value;
        var lStage = lifecycle.AddLifecycleStage(1, "Kinh doanh").Value;
        var ss1 = lStage.AddSeasonalStage(1, "Ra đọt").Value;
        ss1.AddCareAction("Tưới nước", CareActionRecurrence.Recurring, 7, null);

        var ss2 = lStage.AddSeasonalStage(2, "Ra hoa").Value;
        var ss2Rec = ss2.AddCareAction("Bón phân", CareActionRecurrence.Recurring, 14, null).Value;
        var ss2Prune = ss2.AddCareAction("Tỉa cành", CareActionRecurrence.OneTime, null, "Đầu ra hoa").Value;
        var ss2Spray = ss2.AddCareAction("Phun nấm", CareActionRecurrence.OneTime, null, "Giữa ra hoa").Value;

        var ss3 = lStage.AddSeasonalStage(3, "Đậu trái").Value;
        var ss3Rec = ss3.AddCareAction("Kiểm tra trái", CareActionRecurrence.Recurring, 5, null).Value;

        var season = CropSeason.Create(
            zone.Id,
            variety.Id,
            lStage.Id,
            lifecycle.Id,
            ss1.Id,
            $"Season {suffix}",
            seasonStart,
            seasonEnd,
            lifecycle,
            zone).Value;

        var expectedReviewDates = new Dictionary<Guid, DateOnly>
        {
            [ss1.Id] = today,
            [ss2.Id] = today.AddDays(20),
            [ss3.Id] = today.AddDays(40)
        };
        var applyResult = season.ApplyCarePlan(lifecycle, seasonStart, null, expectedReviewDates);
        Assert.That(applyResult.IsSuccess, Is.True);

        if (closeSeason)
        {
            Assert.That(season.CloseSeason(today, true).IsSuccess, Is.True);
        }

        if (createdNewOrchard)
        {
            db.MemberOrchards.Add(orchard);
#if !NAME_KEY_DROP
            db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = $"ORC{suffix}".ToUpperInvariant();
#endif
        }

        await db.AddRangeAsync(zone, fruitType, variety, row);
#if !NAME_KEY_DROP
        db.Entry(zone).Property<string>("ZoneCode").CurrentValue = $"ZN{suffix}".ToUpperInvariant();
        db.Entry(fruitType).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT{suffix}");
        db.Entry(variety).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VR{suffix}");
        db.Entry(row).Property<string>("RowCode").CurrentValue = $"RW{suffix}".ToUpperInvariant();
#endif
        db.PlantPositions.Add(pos);
        db.Plants.Add(plant);
        db.VarietyLifecycles.Add(lifecycle);
        db.CropSeasons.Add(season);
        await db.SaveChangesAsync();

        var fresh = await db.CropSeasons
            .AsNoTracking()
            .Include(s => s.Stages).ThenInclude(st => st.ExpectedCares)
            .SingleAsync(s => s.Id == season.Id);

        var ordered = fresh.Stages.OrderBy(s => s.StageOrder).ToList();
        return new SeededReviewEnvironment(
            OrchardId: orchard.Id,
            ZoneId: zone.Id,
            VarietyId: variety.Id,
            SeasonId: fresh.Id,
            Stage1Id: ordered[0].Id,
            Stage2Id: ordered[1].Id,
            Stage3Id: ordered[2].Id,
            Stage1ExpectedCareId: ordered[0].ExpectedCares.Single().Id,
            Stage2RecurringActionId: ss2Rec.Id,
            Stage2OneTimePruneId: ss2Prune.Id,
            Stage2OneTimeSprayId: ss2Spray.Id,
            Stage3RecurringActionId: ss3Rec.Id,
            Stage1StartDate: ordered[0].StartDate ?? seasonStart,
            Stage1ExpectedReviewDate: ordered[0].ExpectedReviewDate,
            Stage2ExpectedReviewDate: ordered[1].ExpectedReviewDate,
            SeasonEndDate: fresh.EndDate,
            RowVersion: Convert.ToBase64String(fresh.RowVersion));
    }

    private static async Task SeedStageRoutineTaskAsync(
        IServiceProvider services,
        SeededReviewEnvironment env,
        Guid stageId,
        CareTaskStatus targetStatus,
        bool linkExpectedCare = true,
        string? cancelReason = null,
        Guid? ownerId = null)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var now = DateTimeOffset.UtcNow;

        var season = await db.CropSeasons
            .Include(s => s.Zone)
            .Include(s => s.Stages)
                .ThenInclude(st => st.ExpectedCares)
            .SingleAsync(s => s.Id == env.SeasonId);

        var stage = season.Stages.Single(s => s.Id == stageId);
        var expectedCare = linkExpectedCare && stageId == env.Stage1Id
            ? stage.ExpectedCares.Single(ec => ec.Id == env.Stage1ExpectedCareId)
            : null;

        var task = expectedCare.WithDueWindowOn(VietnamToday().AddDays(1), () => CareTask.CreateRoutine(
            env.OrchardId,
            env.SeasonId,
            stageId,
            CareTaskTargetScope.Zone,
            expectedCare?.DueWindowStart ?? VietnamToday().AddDays(1),
            CareTaskExecutionMethod.Personal,
            cropSeason: season,
            cropSeasonStage: stage,
            expectedCareId: expectedCare?.Id,
            expectedCare: expectedCare,
            targetZoneId: env.ZoneId,
            targetZone: season.Zone,
            workInstructions: "Follow-up care")).Value;

        if (targetStatus is CareTaskStatus.InProgress or CareTaskStatus.Completed or CareTaskStatus.Verified)
        {
            Assert.That(task.Start(now).IsSuccess, Is.True);
        }

        if (targetStatus is CareTaskStatus.Completed or CareTaskStatus.Verified)
        {
            Assert.That(task.ReportCompletion(now.AddMinutes(10), [Guid.NewGuid()], "Hoàn thành").IsSuccess, Is.True);
        }

        if (targetStatus == CareTaskStatus.Verified)
        {
            var actor = ownerId ?? throw new InvalidOperationException("OwnerId required for Verified state.");
            Assert.That(task.Verify(actor, actor, now.AddMinutes(20)).IsSuccess, Is.True);
        }

        if (targetStatus == CareTaskStatus.Cancelled)
        {
            Assert.That(task.Cancel(cancelReason ?? "Hủy công việc", now).IsSuccess, Is.True);
        }

        db.CareTasks.Add(task);
        await db.SaveChangesAsync();
    }

    private static void DecorateStageLockManager(
        IServiceCollection services,
        Func<Guid, IStageLockTransactionManager, IServiceProvider, Task<bool>> beforeInnerLockAsync)
    {
        var descriptor = services.FirstOrDefault(d => d.ServiceType == typeof(IStageLockTransactionManager))
            ?? throw new InvalidOperationException("IStageLockTransactionManager is not registered.");
        services.Remove(descriptor);

        services.AddScoped<IStageLockTransactionManager>(sp =>
        {
            var inner = descriptor.ImplementationFactory is not null
                ? (IStageLockTransactionManager)descriptor.ImplementationFactory(sp)
                : (IStageLockTransactionManager)ActivatorUtilities.CreateInstance(sp, descriptor.ImplementationType!);

            return new DelegatingStageLockTransactionManager(inner, sp, beforeInnerLockAsync);
        });
    }

    private static void DecorateUnitOfWork(
        IServiceCollection services,
        Func<IUnitOfWork, ApplicationDbContext, CancellationToken, Task<Result>> saveOverrideAsync)
    {
        services.RemoveAll<IUnitOfWork>();
        services.AddScoped<IUnitOfWork>(sp =>
        {
            var dbContext = sp.GetRequiredService<ApplicationDbContext>();
            var coordination = sp.GetService<InputCoordinationOperationContext>();
            var inner = new UnitOfWork(dbContext, coordination);
            return new DelegatingUnitOfWork(inner, dbContext, saveOverrideAsync);
        });
    }

    private static Polygon CreatePolygon(double x1, double y1, double x2, double y2) =>
        GeometryFactory.CreatePolygon([
            new Coordinate(x1, y1),
            new Coordinate(x2, y1),
            new Coordinate(x2, y2),
            new Coordinate(x1, y2),
            new Coordinate(x1, y1)
        ]);

    private sealed record SeededReviewEnvironment(
        Guid OrchardId,
        Guid ZoneId,
        Guid VarietyId,
        Guid SeasonId,
        Guid Stage1Id,
        Guid Stage2Id,
        Guid Stage3Id,
        Guid Stage1ExpectedCareId,
        Guid Stage2RecurringActionId,
        Guid Stage2OneTimePruneId,
        Guid Stage2OneTimeSprayId,
        Guid Stage3RecurringActionId,
        DateOnly Stage1StartDate,
        DateOnly Stage1ExpectedReviewDate,
        DateOnly Stage2ExpectedReviewDate,
        DateOnly? SeasonEndDate,
        string RowVersion);

    private sealed class DelegatingStageLockTransactionManager(
        IStageLockTransactionManager inner,
        IServiceProvider serviceProvider,
        Func<Guid, IStageLockTransactionManager, IServiceProvider, Task<bool>> beforeInnerLockAsync) : IStageLockTransactionManager
    {
        public async Task<IStageLockTransactionScope> BeginStageLockAsync(Guid cropSeasonStageId, CancellationToken ct = default)
        {
            await beforeInnerLockAsync(cropSeasonStageId, inner, serviceProvider);
            return await inner.BeginStageLockAsync(cropSeasonStageId, ct);
        }
    }

    private sealed class DelegatingUnitOfWork(
        IUnitOfWork inner,
        ApplicationDbContext dbContext,
        Func<IUnitOfWork, ApplicationDbContext, CancellationToken, Task<Result>> saveOverrideAsync) : IUnitOfWork
    {
        public Task<Result> SaveChangesAsync(CancellationToken ct = default) =>
            saveOverrideAsync(inner, dbContext, ct);
    }

    private sealed class ReviewTrackerInspectorInterceptor : SaveChangesInterceptor
    {
        public Guid TargetStageId { get; set; }
        public bool Captured { get; private set; }
        public bool SeasonNameIsModified { get; private set; }
        public byte[]? SeasonRowVersionOriginalValue { get; private set; }
        public int ModifiedStageCount { get; private set; }
        public int AddedStageReviewCount { get; private set; }
        public int AddedExpectedCareCount { get; private set; }
        public int AddedCareTaskCount { get; private set; }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            var ctx = eventData.Context;
            if (ctx is not null &&
                ctx.ChangeTracker.Entries<StageReview>().Any(e => e.State == EntityState.Added && e.Entity.CropSeasonStageId == TargetStageId))
            {
                Captured = true;
                var seasonEntry = ctx.ChangeTracker.Entries<CropSeason>().Single();
                SeasonNameIsModified = seasonEntry.Property(x => x.SeasonName).IsModified;
                SeasonRowVersionOriginalValue = seasonEntry.Property(x => x.RowVersion).OriginalValue;
                ModifiedStageCount = ctx.ChangeTracker.Entries<CropSeasonStage>().Count(e => e.State == EntityState.Modified);
                AddedStageReviewCount = ctx.ChangeTracker.Entries<StageReview>().Count(e => e.State == EntityState.Added);
                AddedExpectedCareCount = ctx.ChangeTracker.Entries<ExpectedCare>().Count(e => e.State == EntityState.Added);
                AddedCareTaskCount = ctx.ChangeTracker.Entries<CareTask>().Count(e => e.State == EntityState.Added);
            }

            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }
    }

    private sealed class UpdLockSqlCommandInterceptor : DbCommandInterceptor
    {
        private int _updLockCount;
        public int UpdLockCommandCount => Volatile.Read(ref _updLockCount);

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            CheckCommand(command);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<object> result,
            CancellationToken cancellationToken = default)
        {
            CheckCommand(command);
            return base.ScalarExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            CheckCommand(command);
            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }

        private void CheckCommand(DbCommand command)
        {
            var sql = command.CommandText;
            if (sql.Contains("CropSeasonStages", StringComparison.OrdinalIgnoreCase) &&
                sql.Contains("UPDLOCK", StringComparison.OrdinalIgnoreCase) &&
                sql.Contains("HOLDLOCK", StringComparison.OrdinalIgnoreCase))
            {
                Interlocked.Increment(ref _updLockCount);
            }
        }
    }

    private sealed class StageReviewCommitFaultInterceptor(Guid targetStageId) : DbTransactionInterceptor
    {
        public bool FaultThrown { get; private set; }

        public override ValueTask<InterceptionResult> TransactionCommittingAsync(
            DbTransaction transaction,
            TransactionEventData eventData,
            InterceptionResult result,
            CancellationToken cancellationToken = default)
        {
            var ctx = eventData.Context;
            if (ctx is not null &&
                ctx.ChangeTracker.Entries<StageReview>().Any(e => e.Entity.CropSeasonStageId == targetStageId))
            {
                FaultThrown = true;
                throw new InvalidOperationException("Simulated persistence fault before commit.");
            }

            return base.TransactionCommittingAsync(transaction, eventData, result, cancellationToken);
        }
    }

    private sealed class PrePersistCancelInterceptor(Guid targetStageId, CancellationTokenSource cts) : SaveChangesInterceptor
    {
        public bool CancelTriggered { get; private set; }

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            var ctx = eventData.Context;
            if (ctx is not null &&
                ctx.ChangeTracker.Entries<StageReview>().Any(e => e.State == EntityState.Added && e.Entity.CropSeasonStageId == targetStageId))
            {
                CancelTriggered = true;
                await cts.CancelAsync();
            }

            return await base.SavingChangesAsync(eventData, result, cancellationToken);
        }
    }
}
