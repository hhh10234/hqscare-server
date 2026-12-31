using System.Collections.Concurrent;
using System.Data.Common;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.CropSeasons.Contracts;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
#if !NAME_KEY_DROP
using HQSCare.Infrastructure.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
#endif
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public sealed class CropSeasonCarePlanIntegrationTests
{
    private static readonly JsonSerializerOptions _carePlanJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }
    };

    private CustomWebApplicationFactory _factory = null!;
    private HttpClient _client = null!;
    private readonly ConcurrentBag<Guid> _seededCareTaskIds = [];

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
        if (!_seededCareTaskIds.IsEmpty)
        {
            var ids = _seededCareTaskIds.ToArray();
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.CareTasks
                .IgnoreQueryFilters()
                .Where(t => ids.Contains(t.Id))
                .ExecuteDeleteAsync();
        }

        await _factory.DisposeAsync();
    }

    [Test]
    public async Task Rename_ActiveOwnedSeasonWithTask_OnlyChangesDisplayNameAndAudits()
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (token, _, _, _, technicalId) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var today = TimeProvider.System.GetVietnamToday();
        var seeded = await SeedSeasonWithCarePlanAsync(ownerId, today.AddDays(-7), today.AddDays(30), recurringCycleDays: 7);
        await SeedCareTaskAsync(
            seeded.OrchardId, seeded.ZoneId, seeded.SeasonId, seeded.ActiveStageId,
            seeded.RecurringExpectedCareId, CareTaskStatus.Scheduled, seeded.InitialRecurringExpectedDate,
            TimeProvider.System.GetUtcNow(), ownerId);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var before = await db.CropSeasons.AsNoTracking().SingleAsync(season => season.Id == seeded.SeasonId);
        var taskBefore = await db.CareTasks.AsNoTracking().SingleAsync(task => task.CropSeasonId == seeded.SeasonId);
        var careBefore = await db.ExpectedCares.AsNoTracking().SingleAsync(care => care.Id == seeded.RecurringExpectedCareId);
        var url = $"/api/crop-seasons/{seeded.SeasonId}";
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var unexpectedFields = await _client.PatchAsJsonAsync(url, new
        {
            seasonName = "Unexpected mutation",
            rowVersion = Convert.ToBase64String(before.RowVersion),
            zoneId = Guid.NewGuid()
        });
        Assert.That(unexpectedFields.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        var request = new RenameCropSeasonRequest("  Updated season name  ", Convert.ToBase64String(before.RowVersion));
        using var renamed = await _client.PatchAsJsonAsync(url, request);
        using var stale = await _client.PatchAsJsonAsync(url, request);
        var after = await db.CropSeasons.AsNoTracking().SingleAsync(season => season.Id == seeded.SeasonId);
        var taskAfter = await db.CareTasks.AsNoTracking().SingleAsync(task => task.CropSeasonId == seeded.SeasonId);
        var careAfter = await db.ExpectedCares.AsNoTracking().SingleAsync(care => care.Id == seeded.RecurringExpectedCareId);
        var audit = await db.ChangeHistories.AsNoTracking().SingleAsync(item =>
            item.EntityId == seeded.SeasonId && item.ChangedFields == "SeasonName");

        Assert.Multiple(() =>
        {
            Assert.That(renamed.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
            Assert.That(stale.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            Assert.That(after.SeasonName, Is.EqualTo("Updated season name"));
            Assert.That(after.ZoneId, Is.EqualTo(before.ZoneId));
            Assert.That(after.VarietyId, Is.EqualTo(before.VarietyId));
            Assert.That(after.StartDate, Is.EqualTo(before.StartDate));
            Assert.That(after.EndDate, Is.EqualTo(before.EndDate));
            Assert.That(taskAfter.RowVersion, Is.EqualTo(taskBefore.RowVersion));
            Assert.That(careAfter.ExpectedDate, Is.EqualTo(careBefore.ExpectedDate));
            Assert.That(audit.ChangedBy, Is.EqualTo(technicalId));
            Assert.That(audit.OldValues, Does.Contain(before.SeasonName));
            Assert.That(audit.NewValues, Does.Contain(after.SeasonName));
        });

        var (otherToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", otherToken);
        using var foreign = await _client.PatchAsJsonAsync(url, request with { RowVersion = Convert.ToBase64String(after.RowVersion) });
        Assert.That(foreign.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task TC_UC049_001_IT_RecurringWithVerifiedTask_AnchorsToVerifiedDatePlusNewCycleAndWritesUserAudit()
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (token, _, _, _, technicalId) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var todayVn = TimeProvider.System.GetVietnamToday();
        var startDate = todayVn.AddDays(-10);
        var verifiedLocalDate = todayVn.AddDays(-2);
        var verifiedAtUtc = new DateTimeOffset(verifiedLocalDate.ToDateTime(new TimeOnly(10, 0)), TimeSpan.FromHours(7)).ToUniversalTime();

        var seeded = await SeedSeasonWithCarePlanAsync(
            ownerId,
            startDate: startDate,
            endDate: todayVn.AddDays(30),
            recurringCycleDays: 7);

        await SeedCareTaskAsync(
            seeded.OrchardId,
            seeded.ZoneId,
            seeded.SeasonId,
            seeded.ActiveStageId,
            seeded.RecurringExpectedCareId,
            CareTaskStatus.Verified,
            verifiedLocalDate,
            verifiedAtUtc,
            ownerId);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{seeded.SeasonId}/care-plan/adjustments",
            new AdjustCarePlanRequest
            {
                CareActionId = seeded.RecurringActionId,
                AdjustedRule = "Every 5 days",
                Reason = "Increase watering frequency during dry spell",
                EffectiveDate = todayVn,
                NewCycleIntervalDays = 5,
                RowVersion = seeded.RowVersionBase64
            });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var dto = await response.Content.ReadFromJsonAsync<AdjustCarePlanResponse>(_carePlanJsonOptions);
        Assert.That(dto, Is.Not.Null);

        var expectedNextDate = verifiedLocalDate.AddDays(5);
        Assert.Multiple(() =>
        {
            Assert.That(dto!.Status, Is.EqualTo("Applied"));
            Assert.That(dto.AnchorVerifiedDate, Is.EqualTo(verifiedLocalDate));
            Assert.That(dto.AppliedExpectedDate, Is.EqualTo(expectedNextDate));
            Assert.That(dto.AppliedAt, Is.Not.Null);
            Assert.That(dto.NewRowVersion, Is.Not.Empty.And.Not.EqualTo(seeded.RowVersionBase64));
        });

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var expectedCare = await db.ExpectedCares.AsNoTracking().SingleAsync(e => e.Id == seeded.RecurringExpectedCareId);
        var adjustment = await db.CarePlanAdjustments.AsNoTracking().SingleAsync(a => a.Id == dto!.AdjustmentId);
        var audit = await db.ChangeHistories.AsNoTracking()
            .Where(h => h.EntityType == "CropSeason" && h.EntityId == seeded.SeasonId)
            .OrderByDescending(h => h.ChangedAt)
            .FirstOrDefaultAsync();

        Assert.Multiple(() =>
        {
            Assert.That(expectedCare.ExpectedDate, Is.EqualTo(expectedNextDate));
            Assert.That(adjustment.Status, Is.EqualTo(CarePlanAdjustmentStatus.Applied));
            Assert.That(adjustment.AnchorVerifiedDate, Is.EqualTo(verifiedLocalDate));
            Assert.That(adjustment.AppliedExpectedDate, Is.EqualTo(expectedNextDate));
            Assert.That(adjustment.AppliedAt, Is.Not.Null);
            Assert.That(audit, Is.Not.Null);
            Assert.That(audit!.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(audit.ChangedBy, Is.EqualTo(technicalId));
            Assert.That(audit.ChangedFields, Is.EqualTo("CarePlanAdjustments,ExpectedCares"));
        });
    }

    [Test]
    public async Task TC_UC049_002_IT_RecurringWithoutVerifiedTask_AnchorsToActiveStageStartDate()
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var todayVn = TimeProvider.System.GetVietnamToday();
        var stageStartDate = todayVn.AddDays(-7);

        var seeded = await SeedSeasonWithCarePlanAsync(
            ownerId,
            startDate: stageStartDate,
            endDate: todayVn.AddDays(30),
            recurringCycleDays: 7);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{seeded.SeasonId}/care-plan/adjustments",
            new AdjustCarePlanRequest
            {
                CareActionId = seeded.RecurringActionId,
                AdjustedRule = "Every 4 days",
                Reason = "No verified task yet in active stage",
                EffectiveDate = todayVn,
                NewCycleIntervalDays = 4,
                RowVersion = seeded.RowVersionBase64
            });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var dto = await response.Content.ReadFromJsonAsync<AdjustCarePlanResponse>(_carePlanJsonOptions);
        Assert.That(dto, Is.Not.Null);

        Assert.Multiple(() =>
        {
            Assert.That(dto!.Status, Is.EqualTo("Applied"));
            Assert.That(dto.AnchorVerifiedDate, Is.Null);
            Assert.That(dto.AppliedExpectedDate, Is.EqualTo(stageStartDate));
        });

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var expectedCare = await db.ExpectedCares.AsNoTracking().SingleAsync(e => e.Id == seeded.RecurringExpectedCareId);
        Assert.That(expectedCare.ExpectedDate, Is.EqualTo(stageStartDate));
    }

    [Test]
    public async Task TC_UC049_003_IT_RecurringOverdueDateBeforeEffectiveDate_IsPreservedWithoutForwardClamp()
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var todayVn = TimeProvider.System.GetVietnamToday();
        var verifiedDate = todayVn.AddDays(-10);
        var verifiedAtUtc = new DateTimeOffset(verifiedDate.ToDateTime(new TimeOnly(9, 0)), TimeSpan.FromHours(7)).ToUniversalTime();

        var seeded = await SeedSeasonWithCarePlanAsync(
            ownerId,
            startDate: todayVn.AddDays(-15),
            endDate: todayVn.AddDays(30),
            recurringCycleDays: 7);

        await SeedCareTaskAsync(
            seeded.OrchardId,
            seeded.ZoneId,
            seeded.SeasonId,
            seeded.ActiveStageId,
            seeded.RecurringExpectedCareId,
            CareTaskStatus.Verified,
            verifiedDate,
            verifiedAtUtc,
            ownerId);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{seeded.SeasonId}/care-plan/adjustments",
            new AdjustCarePlanRequest
            {
                CareActionId = seeded.RecurringActionId,
                AdjustedRule = "Every 3 days",
                Reason = "Preserve computed overdue date",
                EffectiveDate = todayVn,
                NewCycleIntervalDays = 3,
                RowVersion = seeded.RowVersionBase64
            });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var dto = await response.Content.ReadFromJsonAsync<AdjustCarePlanResponse>(_carePlanJsonOptions);
        Assert.That(dto, Is.Not.Null);

        var overdueDate = verifiedDate.AddDays(3);
        Assert.Multiple(() =>
        {
            Assert.That(overdueDate, Is.LessThan(todayVn));
            Assert.That(dto!.AppliedExpectedDate, Is.EqualTo(overdueDate));
            Assert.That(dto.AnchorVerifiedDate, Is.EqualTo(verifiedDate));
        });
    }

    [Test]
    public async Task TC_UC049_004_IT_OneTimeAdjustment_UpdatesExpectedDateAndKeepsAnchorNull()
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var todayVn = TimeProvider.System.GetVietnamToday();
        var newOneTimeDate = todayVn.AddDays(5);

        var seeded = await SeedSeasonWithCarePlanAsync(
            ownerId,
            startDate: todayVn.AddDays(-5),
            endDate: todayVn.AddDays(25),
            recurringCycleDays: 7);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{seeded.SeasonId}/care-plan/adjustments",
            new AdjustCarePlanRequest
            {
                CareActionId = seeded.OneTimeActionId,
                AdjustedRule = $"Reschedule milestone to {newOneTimeDate:yyyy-MM-dd}",
                Reason = "Postpone basal fertilization after rain",
                EffectiveDate = todayVn,
                NewCycleIntervalDays = null,
                NewOneTimeDate = newOneTimeDate,
                RowVersion = seeded.RowVersionBase64
            });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var dto = await response.Content.ReadFromJsonAsync<AdjustCarePlanResponse>(_carePlanJsonOptions);
        Assert.That(dto, Is.Not.Null);

        Assert.Multiple(() =>
        {
            Assert.That(dto!.Status, Is.EqualTo("Applied"));
            Assert.That(dto.AppliedExpectedDate, Is.EqualTo(newOneTimeDate));
            Assert.That(dto.AnchorVerifiedDate, Is.Null);
        });

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var oneTimeCare = await db.ExpectedCares.AsNoTracking().SingleAsync(e => e.Id == seeded.OneTimeExpectedCareId);
        Assert.That(oneTimeCare.ExpectedDate, Is.EqualTo(newOneTimeDate));
    }

    [Test]
    public async Task TC_UC049_005_IT_OneTimeAdjustment_DoesNotMutateExistingFieldCareTasks()
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var todayVn = TimeProvider.System.GetVietnamToday();
        var newOneTimeDate = todayVn.AddDays(6);

        var seeded = await SeedSeasonWithCarePlanAsync(
            ownerId,
            startDate: todayVn.AddDays(-10),
            endDate: todayVn.AddDays(30),
            recurringCycleDays: 7);

        var scheduledDate = todayVn.AddDays(-3);
        var completedDate = todayVn.AddDays(-2);
        var verifiedDate = todayVn.AddDays(-1);
        var nowUtc = DateTimeOffset.UtcNow;

        var t1 = await SeedCareTaskAsync(seeded.OrchardId, seeded.ZoneId, seeded.SeasonId, seeded.ActiveStageId,
            seeded.OneTimeExpectedCareId, CareTaskStatus.Scheduled, scheduledDate, nowUtc, ownerId);
        var t2 = await SeedCareTaskAsync(seeded.OrchardId, seeded.ZoneId, seeded.SeasonId, seeded.ActiveStageId,
            seeded.OneTimeExpectedCareId, CareTaskStatus.Completed, completedDate, nowUtc, ownerId);
        var t3 = await SeedCareTaskAsync(seeded.OrchardId, seeded.ZoneId, seeded.SeasonId, seeded.ActiveStageId,
            seeded.OneTimeExpectedCareId, CareTaskStatus.Verified, verifiedDate, nowUtc, ownerId);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{seeded.SeasonId}/care-plan/adjustments",
            new AdjustCarePlanRequest
            {
                CareActionId = seeded.OneTimeActionId,
                AdjustedRule = "Shift one-time date",
                Reason = "Weather window shifted",
                EffectiveDate = todayVn,
                NewOneTimeDate = newOneTimeDate,
                RowVersion = seeded.RowVersionBase64
            });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var expectedCare = await db.ExpectedCares.AsNoTracking().SingleAsync(e => e.Id == seeded.OneTimeExpectedCareId);
        var tasks = await db.CareTasks.AsNoTracking()
            .Where(t => t.Id == t1 || t.Id == t2 || t.Id == t3)
            .ToDictionaryAsync(t => t.Id);

        Assert.Multiple(() =>
        {
            Assert.That(expectedCare.ExpectedDate, Is.EqualTo(newOneTimeDate));
            Assert.That(tasks[t1].Status, Is.EqualTo(CareTaskStatus.Scheduled));
            Assert.That(tasks[t1].ExecutionDate, Is.EqualTo(scheduledDate));
            Assert.That(tasks[t2].Status, Is.EqualTo(CareTaskStatus.Completed));
            Assert.That(tasks[t2].ExecutionDate, Is.EqualTo(completedDate));
            Assert.That(tasks[t3].Status, Is.EqualTo(CareTaskStatus.Verified));
            Assert.That(tasks[t3].ExecutionDate, Is.EqualTo(verifiedDate));
        });
    }

    [Test]
    public async Task TC_UC049_006_IT_InstructionsOnlyAdjustment_RetainsExpectedDate()
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var todayVn = TimeProvider.System.GetVietnamToday();

        var seeded = await SeedSeasonWithCarePlanAsync(
            ownerId,
            startDate: todayVn.AddDays(-4),
            endDate: todayVn.AddDays(30),
            recurringCycleDays: 7);

        var originalExpectedDate = seeded.InitialRecurringExpectedDate;

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{seeded.SeasonId}/care-plan/adjustments",
            new AdjustCarePlanRequest
            {
                CareActionId = seeded.RecurringActionId,
                AdjustedRule = "Use drip irrigation around canopy perimeter",
                Reason = "Switch application technique without altering cadence",
                EffectiveDate = todayVn,
                NewCycleIntervalDays = null,
                NewOneTimeDate = null,
                RowVersion = seeded.RowVersionBase64
            });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var dto = await response.Content.ReadFromJsonAsync<AdjustCarePlanResponse>(_carePlanJsonOptions);
        Assert.That(dto, Is.Not.Null);

        Assert.Multiple(() =>
        {
            Assert.That(dto!.Status, Is.EqualTo("Applied"));
            Assert.That(dto.AppliedExpectedDate, Is.EqualTo(originalExpectedDate));
            Assert.That(dto.AnchorVerifiedDate, Is.Null);
        });

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var expectedCare = await db.ExpectedCares.AsNoTracking().SingleAsync(e => e.Id == seeded.RecurringExpectedCareId);
        Assert.That(expectedCare.ExpectedDate, Is.EqualTo(originalExpectedDate));
    }

    [Test]
    public async Task TC_UC049_007_IT_PostAdjustmentByNonOwner_Returns403Forbidden()
    {
        var (_, _, _, _, ownerAId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (tokenB, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var todayVn = TimeProvider.System.GetVietnamToday();

        var seededA = await SeedSeasonWithCarePlanAsync(ownerAId, todayVn.AddDays(-5), todayVn.AddDays(30), 7);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenB);
        var response = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{seededA.SeasonId}/care-plan/adjustments",
            new AdjustCarePlanRequest
            {
                CareActionId = seededA.RecurringActionId,
                AdjustedRule = "Every 4 days",
                Reason = "Unauthorized user attempt",
                EffectiveDate = todayVn,
                NewCycleIntervalDays = 4,
                RowVersion = seededA.RowVersionBase64
            });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.That(problem.GetProperty("errorCode").GetString(), Is.EqualTo("Auth.Forbidden"));
    }

    [Test]
    public async Task TC_UC049_008_IT_MissingSeasonOrMissingCarePlan_Returns404WithDistinctErrorCodes()
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var todayVn = TimeProvider.System.GetVietnamToday();
        var env = await SeedEnvironmentWithoutCarePlanAsync(ownerId, todayVn.AddDays(-5), todayVn.AddDays(30));

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var missingSeasonResp = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{Guid.NewGuid()}/care-plan/adjustments",
            new AdjustCarePlanRequest
            {
                CareActionId = env.RecurringActionId,
                AdjustedRule = "Every 5 days",
                Reason = "Non-existent season",
                EffectiveDate = todayVn,
                NewCycleIntervalDays = 5,
                RowVersion = env.RowVersionBase64
            });

        Assert.That(missingSeasonResp.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        var missingSeasonProblem = await missingSeasonResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.That(missingSeasonProblem.GetProperty("errorCode").GetString(), Is.EqualTo("CropSeason.NotFound"));

        var noPlanResp = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{env.SeasonId}/care-plan/adjustments",
            new AdjustCarePlanRequest
            {
                CareActionId = env.RecurringActionId,
                AdjustedRule = "Every 5 days",
                Reason = "Season without applied care plan",
                EffectiveDate = todayVn,
                NewCycleIntervalDays = 5,
                RowVersion = env.RowVersionBase64
            });

        Assert.That(noPlanResp.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        var noPlanProblem = await noPlanResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.That(noPlanProblem.GetProperty("errorCode").GetString(), Is.EqualTo("CropSeason.NoCarePlan"));
    }

    [Test]
    public async Task TC_UC049_009_IT_ClosedSeason_Returns400SeasonNotActive()
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var todayVn = TimeProvider.System.GetVietnamToday();
        var seeded = await SeedSeasonWithCarePlanAsync(ownerId, todayVn.AddDays(-10), todayVn.AddDays(30), 7);

        string closedRowVersionBase64;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var season = await db.CropSeasons
                .Include(s => s.Stages)
                .SingleAsync(s => s.Id == seeded.SeasonId);
            var closeResult = season.CloseSeason(todayVn, allTasksFinishedOrCancelled: true);
            Assert.That(closeResult.IsSuccess, Is.True);
            await db.SaveChangesAsync();
            closedRowVersionBase64 = Convert.ToBase64String(season.RowVersion);
        }

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{seeded.SeasonId}/care-plan/adjustments",
            new AdjustCarePlanRequest
            {
                CareActionId = seeded.RecurringActionId,
                AdjustedRule = "Every 5 days",
                Reason = "Attempt on closed season",
                EffectiveDate = todayVn,
                NewCycleIntervalDays = 5,
                RowVersion = closedRowVersionBase64
            });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.That(problem.GetProperty("errorCode").GetString(), Is.EqualTo("CropSeason.SeasonNotActive"));
    }

    [Test]
    public async Task TC_UC049_010_IT_CareActionFromOtherStageOrUnknown_Returns404CareActionNotFound()
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var todayVn = TimeProvider.System.GetVietnamToday();
        var seeded = await SeedSeasonWithCarePlanAsync(ownerId, todayVn.AddDays(-5), todayVn.AddDays(30), 7);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{seeded.SeasonId}/care-plan/adjustments",
            new AdjustCarePlanRequest
            {
                CareActionId = seeded.SecondStageActionId,
                AdjustedRule = "Every 3 days",
                Reason = "Action belongs to non-active stage",
                EffectiveDate = todayVn,
                NewCycleIntervalDays = 3,
                RowVersion = seeded.RowVersionBase64
            });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.That(problem.GetProperty("errorCode").GetString(), Is.EqualTo("CropSeason.CareActionNotFound"));
    }

    [Test]
    public async Task TC_UC049_012_IT_OneTimeChangesWithoutEffectiveDate_ChainAndPageNewestFirst()
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var today = TimeProvider.System.GetVietnamToday();
        var seeded = await SeedSeasonWithCarePlanAsync(ownerId, today.AddDays(-5), today.AddDays(30), 7);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var path = $"/api/crop-seasons/{seeded.SeasonId}/care-plan/adjustments";
        var version = seeded.RowVersionBase64;
        var ids = new List<Guid>();
        for (var i = 1; i <= 3; i++)
        {
            using var response = await _client.PostAsJsonAsync(path, new
            {
                careActionId = seeded.OneTimeActionId,
                adjustedRule = $"Move to day {i}",
                reason = "Rain forecast changed",
                newOneTimeDate = today.AddDays(i),
                rowVersion = version
            });
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            var dto = await response.Content.ReadFromJsonAsync<AdjustCarePlanResponse>(_carePlanJsonOptions);
            Assert.That(dto!.EffectiveDate, Is.EqualTo(today));
            Assert.That(dto.NewRowVersion, Is.Not.EqualTo(version));
            Assert.That(dto.AppliedExpectedDate, Is.EqualTo(today.AddDays(i)));
            if (i > 1)
            {
                Assert.That(dto.OriginalRule, Is.EqualTo($"Move to day {i - 1}"));
            }

            ids.Add(dto.AdjustmentId);
            version = dto.NewRowVersion;
        }

        var first = await _client.GetFromJsonAsync<PagedAdjustmentsResponse>($"{path}?limit=2", _carePlanJsonOptions);
        Assert.That(first!.Items.Select(a => a.AdjustmentId), Is.EqualTo(new[] { ids[2], ids[1] }));
        var cursor = Uri.EscapeDataString(first.NextCursor!);
        var last = await _client.GetFromJsonAsync<PagedAdjustmentsResponse>($"{path}?limit=2&cursor={cursor}", _carePlanJsonOptions);
        Assert.That(last!.Items.Single().AdjustmentId, Is.EqualTo(ids[0]));
        Assert.That(last.HasMore, Is.False);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await db.ChangeHistories.CountAsync(h => h.EntityId == seeded.SeasonId && h.ChangedFields == "CarePlanAdjustments,ExpectedCares"),
            Is.EqualTo(3));
    }

    [TestCase(-2)]
    [TestCase(3)]
    public async Task TC_UC049_013_IT_ExplicitDateControlsApplicationAndDuplicateHandling(int offset)
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var today = TimeProvider.System.GetVietnamToday();
        var seeded = await SeedSeasonWithCarePlanAsync(ownerId, today.AddDays(-5), today.AddDays(30), 7);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var path = $"/api/crop-seasons/{seeded.SeasonId}/care-plan";
        var request = new AdjustCarePlanRequest
        {
            CareActionId = seeded.RecurringActionId,
            AdjustedRule = "Every 6 days",
            Reason = "Irrigation change",
            EffectiveDate = today.AddDays(offset),
            NewCycleIntervalDays = 6,
            RowVersion = seeded.RowVersionBase64
        };
        using var response = await _client.PostAsJsonAsync($"{path}/adjustments", request);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var dto = (await response.Content.ReadFromJsonAsync<AdjustCarePlanResponse>(_carePlanJsonOptions))!;
        Assert.That(dto.EffectiveDate, Is.EqualTo(today.AddDays(offset)));
        Assert.That(dto.Status, Is.EqualTo(offset > 0 ? "Pending" : "Applied"));
        Assert.That(dto.AppliedAt.HasValue, Is.EqualTo(offset <= 0));
        Assert.That(dto.NewRowVersion, Is.Not.EqualTo(seeded.RowVersionBase64));
        using var next = await _client.PostAsJsonAsync($"{path}/adjustments", request with
        {
            AdjustedRule = "Every 4 days", NewCycleIntervalDays = 4, RowVersion = dto.NewRowVersion
        });
        if (offset > 0)
        {
            Assert.That(next.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            var problem = await next.Content.ReadFromJsonAsync<JsonElement>();
            Assert.That(problem.GetProperty("errorCode").GetString(), Is.EqualTo("CropSeason.AdjustmentAlreadyExistsForDate"));
        }
        else
        {
            Assert.That(next.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            var applied = (await next.Content.ReadFromJsonAsync<AdjustCarePlanResponse>(_carePlanJsonOptions))!;
            Assert.That(applied.EffectiveDate, Is.EqualTo(today.AddDays(offset)));
            Assert.That(applied.Status, Is.EqualTo("Applied"));
            Assert.That(applied.AdjustmentId, Is.Not.EqualTo(dto.AdjustmentId));
        }
        var plan = await _client.GetFromJsonAsync<SeasonalCarePlanDetailResponse>(path, _carePlanJsonOptions);
        Assert.That(plan!.ExpectedCares.Single(e => e.CareActionId == seeded.RecurringActionId).CycleIntervalDays,
            Is.EqualTo(offset > 0 ? 7 : 4));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task TC_UC049_013_IT_LegacyClientWithoutDate_LatestCycleWins(bool omitDate)
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var today = TimeProvider.System.GetVietnamToday();
        var seeded = await SeedSeasonWithCarePlanAsync(ownerId, today.AddDays(-5), today.AddDays(30), 7);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var path = $"/api/crop-seasons/{seeded.SeasonId}/care-plan";
        var version = seeded.RowVersionBase64;
        foreach (var cycle in new[] { 6, 4 })
        {
            var body = JsonSerializer.SerializeToNode(new AdjustCarePlanRequest
            {
                CareActionId = seeded.RecurringActionId,
                AdjustedRule = $"Every {cycle} days",
                Reason = "Irrigation change",
                EffectiveDate = null,
                NewCycleIntervalDays = cycle,
                RowVersion = version
            }, JsonSerializerOptions.Web)!.AsObject();
            if (omitDate)
            {
                Assert.That(body.Remove("effectiveDate"), Is.True);
            }
            Assert.That(body.ContainsKey("effectiveDate"), Is.EqualTo(!omitDate));
            using var response = await _client.PostAsJsonAsync($"{path}/adjustments", body);
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            var dto = await response.Content.ReadFromJsonAsync<AdjustCarePlanResponse>(_carePlanJsonOptions);
            Assert.That(dto!.Status, Is.EqualTo("Applied"));
            Assert.That(dto.EffectiveDate, Is.EqualTo(today));
            version = dto.NewRowVersion;
        }

        var plan = await _client.GetFromJsonAsync<SeasonalCarePlanDetailResponse>(path, _carePlanJsonOptions);
        Assert.That(plan!.ExpectedCares.Single(e => e.CareActionId == seeded.RecurringActionId).CycleIntervalDays, Is.EqualTo(4));
    }

    [Test]
    public async Task TC_UC049_014_IT_BlockingFailedPredecessor_Returns409AdjustmentChainBlocked()
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var todayVn = TimeProvider.System.GetVietnamToday();
        var seeded = await SeedSeasonWithCarePlanAsync(ownerId, todayVn.AddDays(-10), todayVn.AddDays(30), 7);

        string latestRowVersion;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var season = await db.CropSeasons
                .AsSplitQuery()
                .Include(s => s.BaselineLifecycle).ThenInclude(l => l!.Stages).ThenInclude(ls => ls.SeasonalStages).ThenInclude(ss => ss.CareActions)
                .Include(s => s.CarePlan).ThenInclude(p => p!.Adjustments)
                .Include(s => s.Stages).ThenInclude(s => s.ExpectedCares)
                .SingleAsync(s => s.Id == seeded.SeasonId);

            var adjResult = season.AdjustCarePlan(
                seeded.RecurringActionId,
                "Every 7 days",
                "Every 5 days",
                "Failed earlier attempt",
                todayVn.AddDays(-2),
                todayVn.AddDays(-3),
                DateTimeOffset.UtcNow,
                newCycleIntervalDays: 5,
                targetStageId: seeded.ActiveStageId,
                baselineLifecycle: season.BaselineLifecycle);
            Assert.That(adjResult.IsSuccess, Is.True);
            db.Entry(adjResult.Value).State = EntityState.Added;

            for (var attempt = 0; attempt < CarePlanAdjustment.MaxFailureAttempts; attempt++)
            {
                Assert.That(
                    adjResult.Value.MarkFailed(CarePlanAdjustment.SafeFailureCodes.TransientTimeout, DateTimeOffset.UtcNow.AddMinutes(30)).IsSuccess,
                    Is.True);
            }

            Assert.That(adjResult.Value.Status, Is.EqualTo(CarePlanAdjustmentStatus.Failed));
            await db.SaveChangesAsync();
            latestRowVersion = Convert.ToBase64String(season.RowVersion);
        }

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{seeded.SeasonId}/care-plan/adjustments",
            new AdjustCarePlanRequest
            {
                CareActionId = seeded.RecurringActionId,
                AdjustedRule = "Every 4 days",
                Reason = "Blocked by earlier failed adjustment",
                EffectiveDate = todayVn,
                NewCycleIntervalDays = 4,
                RowVersion = latestRowVersion
            });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.That(problem.GetProperty("errorCode").GetString(), Is.EqualTo("CropSeason.AdjustmentChainBlocked"));
    }

    [Test]
    public async Task TC_UC049_015_IT_ApplyNowDrainsOlderDuePendingAdjustmentsAtomically()
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var todayVn = TimeProvider.System.GetVietnamToday();
        var seeded = await SeedSeasonWithCarePlanAsync(ownerId, todayVn.AddDays(-20), todayVn.AddDays(30), 7);

        var oldIds = new List<Guid>();
        string latestRowVersion;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var season = await db.CropSeasons
                .AsSplitQuery()
                .Include(s => s.BaselineLifecycle).ThenInclude(l => l!.Stages).ThenInclude(ls => ls.SeasonalStages).ThenInclude(ss => ss.CareActions)
                .Include(s => s.CarePlan).ThenInclude(p => p!.Adjustments)
                .Include(s => s.Stages).ThenInclude(s => s.ExpectedCares)
                .SingleAsync(s => s.Id == seeded.SeasonId);

            for (var i = 3; i >= 1; i--)
            {
                var pendingDate = todayVn.AddDays(-i);
                var created = season.AdjustCarePlan(
                    seeded.RecurringActionId,
                    "Every 7 days",
                    $"Every {7 + i} days",
                    $"Queued pending #{4 - i}",
                    pendingDate,
                    todayVn.AddDays(-5),
                    DateTimeOffset.UtcNow,
                    newCycleIntervalDays: 7 + i,
                    targetStageId: seeded.ActiveStageId,
                    baselineLifecycle: season.BaselineLifecycle);
                Assert.That(created.IsSuccess, Is.True);
                Assert.That(created.Value.Status, Is.EqualTo(CarePlanAdjustmentStatus.Pending));
                db.Entry(created.Value).State = EntityState.Added;
                oldIds.Add(created.Value.Id);
            }

            await db.SaveChangesAsync();
            latestRowVersion = Convert.ToBase64String(season.RowVersion);
        }

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{seeded.SeasonId}/care-plan/adjustments",
            new AdjustCarePlanRequest
            {
                CareActionId = seeded.RecurringActionId,
                AdjustedRule = "Every 4 days",
                Reason = "Apply now and drain pending queue",
                EffectiveDate = todayVn,
                NewCycleIntervalDays = 4,
                RowVersion = latestRowVersion
            });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var dto = await response.Content.ReadFromJsonAsync<AdjustCarePlanResponse>(_carePlanJsonOptions);
        Assert.That(dto!.Status, Is.EqualTo("Applied"));

        using (var verifyScope = _factory.Services.CreateScope())
        {
            var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var allAdjustments = await db.CarePlanAdjustments.AsNoTracking()
                .Where(a => a.SeasonalCarePlanId == seeded.CarePlanId)
                .OrderBy(a => a.EffectiveDate)
                .ToListAsync();

            Assert.That(allAdjustments, Has.Count.EqualTo(4));
            Assert.That(allAdjustments.All(a => a.Status == CarePlanAdjustmentStatus.Applied), Is.True);
            Assert.That(allAdjustments.Select(a => a.Id), Does.Contain(oldIds[0]).And.Contain(oldIds[1]).And.Contain(oldIds[2]).And.Contain(dto.AdjustmentId));
        }
    }

    [Test]
    public async Task TC_UC049_016_IT_BacklogPendingOverflowOver50_Returns409AdjustmentBacklogPending()
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var todayVn = TimeProvider.System.GetVietnamToday();
        var seeded = await SeedSeasonWithCarePlanAsync(ownerId, todayVn.AddDays(-80), todayVn.AddDays(30), 7);

        string latestRowVersion;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var season = await db.CropSeasons
                .AsSplitQuery()
                .Include(s => s.BaselineLifecycle).ThenInclude(l => l!.Stages).ThenInclude(ls => ls.SeasonalStages).ThenInclude(ss => ss.CareActions)
                .Include(s => s.CarePlan)
                .Include(s => s.Stages).ThenInclude(s => s.ExpectedCares)
                .SingleAsync(s => s.Id == seeded.SeasonId);

            for (var i = 1; i <= 51; i++)
            {
                var pendingDate = todayVn.AddDays(-i);
                var created = season.AdjustCarePlan(
                    seeded.RecurringActionId,
                    "Every 7 days",
                    "Every 6 days",
                    $"Backlog item {i}",
                    pendingDate,
                    todayVn.AddDays(-60),
                    DateTimeOffset.UtcNow,
                    newCycleIntervalDays: 6,
                    targetStageId: seeded.ActiveStageId,
                    baselineLifecycle: season.BaselineLifecycle);
                Assert.That(created.IsSuccess, Is.True);
                db.Entry(created.Value).State = EntityState.Added;
            }

            await db.SaveChangesAsync();
            latestRowVersion = Convert.ToBase64String(season.RowVersion);
        }

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{seeded.SeasonId}/care-plan/adjustments",
            new AdjustCarePlanRequest
            {
                CareActionId = seeded.RecurringActionId,
                AdjustedRule = "Every 4 days",
                Reason = "Overflow backlog test",
                EffectiveDate = todayVn,
                NewCycleIntervalDays = 4,
                RowVersion = latestRowVersion
            });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.That(problem.GetProperty("errorCode").GetString(), Is.EqualTo("CropSeason.AdjustmentBacklogPending"));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task TC_UC049_017_IT_TwoConcurrentHttpRequestsWithSameRowVersion_OneOkOne409AndNoOrphanAudit(bool future)
    {
        var race = new AdjustmentSeasonLockObserver();
        await using var localFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<IInterceptor>(race);
            });
        });

        using var setupClient = localFactory.CreateClient();
        var (_, ownerId) = await CreateAndLoginViaFactoryAsync(setupClient, localFactory, Roles.OrchardOwner);
        var (token, technicalId) = await CreateAndLoginViaFactoryAsync(setupClient, localFactory, Roles.CooperativeRepresentative);
        var todayVn = TimeProvider.System.GetVietnamToday();
        var seeded = await SeedSeasonWithCarePlanAsync(localFactory.Services, ownerId, todayVn.AddDays(-5), todayVn.AddDays(30), 7);
        race.SeasonId = seeded.SeasonId;

        using var client1 = localFactory.CreateClient();
        using var client2 = localFactory.CreateClient();
        client1.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        client2.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var url = $"/api/crop-seasons/{seeded.SeasonId}/care-plan/adjustments";
        var firstRequest = new AdjustCarePlanRequest
        {
            CareActionId = seeded.RecurringActionId,
            AdjustedRule = "Every 5 days",
            Reason = "Concurrent request 1",
            EffectiveDate = future ? todayVn.AddDays(1) : null,
            NewCycleIntervalDays = 5,
            RowVersion = seeded.RowVersionBase64
        };
        var secondRequest = new AdjustCarePlanRequest
        {
            CareActionId = seeded.RecurringActionId,
            AdjustedRule = "Every 4 days",
            Reason = "Concurrent request 2",
            EffectiveDate = todayVn.AddDays(2),
            NewCycleIntervalDays = 4,
            RowVersion = seeded.RowVersionBase64
        };

        var ct = TestContext.CurrentContext.CancellationToken;
        using var observationDeadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        observationDeadline.CancelAfter(TimeSpan.FromSeconds(10));
        var firstTask = client1.PostAsJsonAsync(url, firstRequest, ct);
        Task<HttpResponseMessage>? secondTask = null;
        try
        {
            var reached = await Task.WhenAny(race.FirstSession.Task, firstTask).WaitAsync(observationDeadline.Token);
            Assert.That(reached, Is.SameAs(race.FirstSession.Task), "The first request must acquire the season lock before writing.");
            var firstSession = await race.FirstSession.Task.WaitAsync(observationDeadline.Token);

            secondTask = client2.PostAsJsonAsync(url, secondRequest, ct);
            reached = await Task.WhenAny(race.SecondSession.Task, secondTask).WaitAsync(observationDeadline.Token);
            Assert.That(reached, Is.SameAs(race.SecondSession.Task), "The second request must try to acquire the same season lock.");
            var secondSession = await race.SecondSession.Task.WaitAsync(observationDeadline.Token);
            Assert.That(secondSession, Is.Not.EqualTo(firstSession));

            using var monitorScope = localFactory.Services.CreateScope();
            var monitor = monitorScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var waitType = await ObserveAdjustmentLockWaitAsync(monitor, firstSession, secondSession, secondTask, observationDeadline.Token);
            Assert.That(waitType, Is.Not.Null, "SQL Server must observe the second request waiting on the first request's season lock.");
            await TestContext.Out.WriteLineAsync($"Adjustment SQL session {secondSession} waited on {firstSession}: {waitType}.");
        }
        finally
        {
            race.ReleaseFirst.TrySetResult();
            // Drain the requests even if contention could not be observed.
            await Task.WhenAll(firstTask, secondTask ?? Task.CompletedTask).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }

        using var success = await firstTask;
        using var conflict = await secondTask!;

        Assert.Multiple(() =>
        {
            Assert.That(success.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(conflict.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        });

        var problem = await conflict.Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.That(problem.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ConcurrencyConflict"));
        var winner = await success.Content.ReadFromJsonAsync<AdjustCarePlanResponse>(_carePlanJsonOptions, ct);
        Assert.That(winner, Is.Not.Null);

        using var verifyScope = localFactory.Services.CreateScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var adjustments = await db.CarePlanAdjustments.AsNoTracking()
            .Where(a => a.SeasonalCarePlanId == seeded.CarePlanId)
            .ToListAsync(ct);
        var audits = await db.ChangeHistories.AsNoTracking()
            .Where(h => h.EntityType == nameof(CropSeason) && h.EntityId == seeded.SeasonId)
            .ToListAsync(ct);
        var rowVersion = await db.CropSeasons.AsNoTracking().Where(s => s.Id == seeded.SeasonId)
            .Select(s => s.RowVersion).SingleAsync(ct);
        var scheduledDate = await db.ExpectedCares.AsNoTracking().Where(care => care.Id == seeded.RecurringExpectedCareId)
            .Select(care => care.ExpectedDate).SingleAsync(ct);

        Assert.Multiple(() =>
        {
            Assert.That(adjustments, Has.Count.EqualTo(1));
            Assert.That(audits, Has.Count.EqualTo(1));
        });

        var adjustment = adjustments.Single();
        var audit = audits.Single();
        using var auditValues = JsonDocument.Parse(audit.NewValues!);
        Assert.Multiple(() =>
        {
            Assert.That(adjustment.Id, Is.EqualTo(winner!.AdjustmentId));
            Assert.That(adjustment.CareActionId, Is.EqualTo(firstRequest.CareActionId));
            Assert.That(adjustment.AdjustedRule, Is.EqualTo(firstRequest.AdjustedRule));
            Assert.That(adjustment.Reason, Is.EqualTo(firstRequest.Reason));
            Assert.That(adjustment.NewCycleIntervalDays, Is.EqualTo(firstRequest.NewCycleIntervalDays));
            Assert.That(winner.EffectiveDate, Is.EqualTo(adjustment.EffectiveDate));
            if (future)
            {
                Assert.That(adjustment.EffectiveDate, Is.EqualTo(todayVn.AddDays(1)));
                Assert.That(adjustment.Status, Is.EqualTo(CarePlanAdjustmentStatus.Pending));
                Assert.That(winner.Status, Is.EqualTo("Pending"));
                Assert.That(winner.AppliedExpectedDate, Is.Null);
                Assert.That(winner.AppliedAt, Is.Null);
                Assert.That(scheduledDate, Is.EqualTo(seeded.InitialRecurringExpectedDate));
            }
            else
            {
                Assert.That(adjustment.EffectiveDate, Is.EqualTo(todayVn));
                Assert.That(adjustment.Status, Is.EqualTo(CarePlanAdjustmentStatus.Applied));
                Assert.That(winner.Status, Is.EqualTo("Applied"));
                Assert.That(scheduledDate, Is.EqualTo(winner.AppliedExpectedDate));
            }
            Assert.That(auditValues.RootElement.GetProperty("adjustmentId").GetGuid(), Is.EqualTo(adjustment.Id));
            Assert.That(audit.ChangedBy, Is.EqualTo(technicalId));
            Assert.That(audit.Reason, Is.EqualTo(firstRequest.Reason));
            Assert.That(winner!.NewRowVersion, Is.EqualTo(Convert.ToBase64String(rowVersion)).And.Not.EqualTo(seeded.RowVersionBase64));
        });
    }

    [Test]
    public async Task TC_UC049_023_IT_GetCarePlanOverview_ReturnsEffectiveCycleAndEnforces200ItemHardLimit()
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var todayVn = TimeProvider.System.GetVietnamToday();
        var seeded = await SeedSeasonWithCarePlanAsync(ownerId, todayVn.AddDays(-5), todayVn.AddDays(30), 7);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var adjustResp = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{seeded.SeasonId}/care-plan/adjustments",
            new AdjustCarePlanRequest
            {
                CareActionId = seeded.RecurringActionId,
                AdjustedRule = "Every 4 days",
                Reason = "Update recurring interval before GET",
                EffectiveDate = todayVn,
                NewCycleIntervalDays = 4,
                RowVersion = seeded.RowVersionBase64
            });
        Assert.That(adjustResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var overviewResp = await _client.GetAsync($"/api/crop-seasons/{seeded.SeasonId}/care-plan");
        Assert.That(overviewResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var overview = await overviewResp.Content.ReadFromJsonAsync<SeasonalCarePlanDetailResponse>(_carePlanJsonOptions);
        Assert.That(overview, Is.Not.Null);

        var recurringItem = overview!.ExpectedCares.Single(e => e.CareActionId == seeded.RecurringActionId);
        var oneTimeItem = overview.ExpectedCares.Single(e => e.CareActionId == seeded.OneTimeActionId);
        Assert.Multiple(() =>
        {
            Assert.That(recurringItem.CycleIntervalDays, Is.EqualTo(4));
            Assert.That(oneTimeItem.CycleIntervalDays, Is.Null);
        });

        // Under hard limit (150 ExpectedCares): succeeds without side-effect mutation or audit entries
        var (ok150Token, _, _, _, ok150OwnerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var ok150SeasonId = await SeedOversizedCarePlanAsync(ok150OwnerId, expectedCareCount: 150);
        byte[] beforeRowVersion;
        int beforeAuditCount;
        using (var beforeScope = _factory.Services.CreateScope())
        {
            var beforeDb = beforeScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            beforeRowVersion = await beforeDb.CropSeasons.AsNoTracking()
                .Where(s => s.Id == ok150SeasonId)
                .Select(s => s.RowVersion)
                .SingleAsync();
            beforeAuditCount = await beforeDb.ChangeHistories.AsNoTracking()
                .CountAsync(h => h.EntityType == "CropSeason" && h.EntityId == ok150SeasonId);
        }

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ok150Token);
        var ok150Resp = await _client.GetAsync($"/api/crop-seasons/{ok150SeasonId}/care-plan");
        Assert.That(ok150Resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var ok150Overview = await ok150Resp.Content.ReadFromJsonAsync<SeasonalCarePlanDetailResponse>(_carePlanJsonOptions);
        Assert.That(ok150Overview, Is.Not.Null);
        Assert.That(ok150Overview!.ExpectedCares, Has.Count.EqualTo(150));

        using (var afterScope = _factory.Services.CreateScope())
        {
            var afterDb = afterScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var afterRowVersion = await afterDb.CropSeasons.AsNoTracking()
                .Where(s => s.Id == ok150SeasonId)
                .Select(s => s.RowVersion)
                .SingleAsync();
            var afterAuditCount = await afterDb.ChangeHistories.AsNoTracking()
                .CountAsync(h => h.EntityType == "CropSeason" && h.EntityId == ok150SeasonId);
            Assert.Multiple(() =>
            {
                Assert.That(afterRowVersion, Is.EqualTo(beforeRowVersion));
                Assert.That(afterAuditCount, Is.EqualTo(beforeAuditCount));
            });
        }

        var (token2, _, _, _, owner2Id) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var oversizedSeasonId = await SeedOversizedCarePlanAsync(owner2Id, expectedCareCount: 201);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token2);
        var limitResp = await _client.GetAsync($"/api/crop-seasons/{oversizedSeasonId}/care-plan");
        Assert.That(limitResp.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        var problem = await limitResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.That(problem.GetProperty("errorCode").GetString(), Is.EqualTo("CropSeason.CarePlanReadLimitExceeded"));
    }

    [Test]
    public async Task TC_UC049_024_IT_GetAdjustmentsHistory_CursorPaginationReturnsAll35ItemsWithoutDuplicatesOrGaps()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var todayVn = TimeProvider.System.GetVietnamToday();
        var seeded = await SeedSeasonWithCarePlanAsync(ownerId, todayVn.AddDays(-50), todayVn.AddDays(60), 7);

        var seededIds = new List<Guid>();
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var season = await db.CropSeasons
                .AsSplitQuery()
                .Include(s => s.BaselineLifecycle).ThenInclude(l => l!.Stages).ThenInclude(ls => ls.SeasonalStages).ThenInclude(ss => ss.CareActions)
                .Include(s => s.CarePlan).ThenInclude(p => p!.Adjustments)
                .Include(s => s.Stages).ThenInclude(s => s.ExpectedCares)
                .SingleAsync(s => s.Id == seeded.SeasonId);

            for (var i = 1; i <= 35; i++)
            {
                var adj = season.AdjustCarePlan(
                    seeded.RecurringActionId,
                    "Every 7 days",
                    $"Every {7 + (i % 5)} days",
                    $"History entry {i}",
                    todayVn.AddDays(i),
                    todayVn.AddDays(-1),
                    DateTimeOffset.UtcNow,
                    newCycleIntervalDays: 7 + (i % 5),
                    targetStageId: seeded.ActiveStageId,
                    baselineLifecycle: season.BaselineLifecycle);
                Assert.That(adj.IsSuccess, Is.True);
                db.Entry(adj.Value).State = EntityState.Added;
                seededIds.Add(adj.Value.Id);
            }

            await db.SaveChangesAsync();
        }

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var page1Resp = await _client.GetAsync($"/api/crop-seasons/{seeded.SeasonId}/care-plan/adjustments?limit=20");
        Assert.That(page1Resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var page1 = await page1Resp.Content.ReadFromJsonAsync<PagedAdjustmentsResponse>(_carePlanJsonOptions);
        Assert.That(page1, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(page1!.Items, Has.Count.EqualTo(20));
            Assert.That(page1.HasMore, Is.True);
            Assert.That(page1.NextCursor, Is.Not.Null.And.Not.Empty);
        });

        var encodedCursor = Uri.EscapeDataString(page1!.NextCursor!);
        var page2Resp = await _client.GetAsync($"/api/crop-seasons/{seeded.SeasonId}/care-plan/adjustments?limit=20&cursor={encodedCursor}");
        Assert.That(page2Resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var page2 = await page2Resp.Content.ReadFromJsonAsync<PagedAdjustmentsResponse>(_carePlanJsonOptions);
        Assert.That(page2, Is.Not.Null);

        var combinedIds = page1.Items.Select(x => x.AdjustmentId).Concat(page2!.Items.Select(x => x.AdjustmentId)).ToList();
        Assert.Multiple(() =>
        {
            Assert.That(page2.Items, Has.Count.EqualTo(15));
            Assert.That(page2.HasMore, Is.False);
            Assert.That(page2.NextCursor, Is.Null);
            Assert.That(combinedIds.Distinct().Count(), Is.EqualTo(35));
            Assert.That(combinedIds, Is.EquivalentTo(seededIds));
        });
    }

    [Test]
    public async Task TC_UC049_025_IT_PostAdjustmentsWithoutToken_Returns401Unauthorized()
    {
        var response = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{Guid.NewGuid()}/care-plan/adjustments",
            new AdjustCarePlanRequest
            {
                CareActionId = Guid.NewGuid(),
                AdjustedRule = "Every 5 days",
                Reason = "Unauthenticated check",
                EffectiveDate = TimeProvider.System.GetVietnamToday(),
                NewCycleIntervalDays = 5,
                RowVersion = Convert.ToBase64String(new byte[8])
            });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        var root = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("status").GetInt32(), Is.EqualTo(401));
            Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo("Auth.Unauthorized"));
        });
    }

    [Test]
    public async Task TC_UC049_026_IT_PostAdjustmentsWithWrongRole_Returns403Forbidden()
    {
        var (ownerToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);

        var response = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{Guid.NewGuid()}/care-plan/adjustments",
            new AdjustCarePlanRequest
            {
                CareActionId = Guid.NewGuid(),
                AdjustedRule = "Every 5 days",
                Reason = "Wrong role check",
                EffectiveDate = TimeProvider.System.GetVietnamToday(),
                NewCycleIntervalDays = 5,
                RowVersion = Convert.ToBase64String(new byte[8])
            });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        var root = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("status").GetInt32(), Is.EqualTo(403));
            Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo("Auth.Forbidden"));
        });
    }

    [Test]
    public async Task TC_UC049_027_IT_GetCarePlanWithoutToken_Returns401Unauthorized()
    {
        var response = await _client.GetAsync($"/api/crop-seasons/{Guid.NewGuid()}/care-plan");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        var root = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("status").GetInt32(), Is.EqualTo(401));
            Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo("Auth.Unauthorized"));
        });
    }

    [Test]
    public async Task TC_UC049_028_IT_GetAdjustmentsWithoutToken_Returns401Unauthorized()
    {
        var response = await _client.GetAsync($"/api/crop-seasons/{Guid.NewGuid()}/care-plan/adjustments");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        var root = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("status").GetInt32(), Is.EqualTo(401));
            Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo("Auth.Unauthorized"));
        });
    }

    [Test]
    public async Task TC_UC049_029_IT_GetCarePlanByNonOwner_Returns404NotFound()
    {
        var (_, _, _, _, ownerAId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (tokenB, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var todayVn = TimeProvider.System.GetVietnamToday();
        var seededA = await SeedSeasonWithCarePlanAsync(ownerAId, todayVn.AddDays(-5), todayVn.AddDays(30), 7);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenB);
        var response = await _client.GetAsync($"/api/crop-seasons/{seededA.SeasonId}/care-plan");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.That(problem.GetProperty("errorCode").GetString(), Is.EqualTo("CropSeason.NotFound"));
    }

    [Test]
    public async Task TC_UC049_030_IT_GetAdjustmentsByNonOwner_Returns404NotFound()
    {
        var (_, _, _, _, ownerAId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (tokenB, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var todayVn = TimeProvider.System.GetVietnamToday();
        var seededA = await SeedSeasonWithCarePlanAsync(ownerAId, todayVn.AddDays(-5), todayVn.AddDays(30), 7);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenB);
        var response = await _client.GetAsync($"/api/crop-seasons/{seededA.SeasonId}/care-plan/adjustments");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.That(problem.GetProperty("errorCode").GetString(), Is.EqualTo("CropSeason.NotFound"));
    }

    [Test]
    public async Task TC_UC049_031_IT_VerifiedTaskInClosedPreviousStage_IsExcludedFromActiveStageAnchor()
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var todayVn = TimeProvider.System.GetVietnamToday();
        var stage1Start = todayVn.AddDays(-20);
        var transitionDate = todayVn.AddDays(-5);
        var oldStageVerifiedDate = todayVn.AddDays(-8);

        var seeded = await SeedSeasonWithCarePlanAsync(
            ownerId,
            startDate: stage1Start,
            endDate: todayVn.AddDays(30),
            recurringCycleDays: 7);

        var stage1ForeignExpectedCareId = Guid.NewGuid();
        using (var prepScope = _factory.Services.CreateScope())
        {
            var prepDb = prepScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await prepDb.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO [ExpectedCares] (
                    [Id], [CropSeasonStageId], [CareActionId], [ExpectedDate],
                    [DueWindowStart], [DueWindowEnd], [ComplianceStatus])
                VALUES (
                    {stage1ForeignExpectedCareId}, {seeded.ActiveStageId}, {seeded.SecondStageActionId}, {oldStageVerifiedDate},
                    {oldStageVerifiedDate}, {oldStageVerifiedDate}, {ExpectedCareComplianceStatus.Verified.ToString()});
                """, TestContext.CurrentContext.CancellationToken);
        }

        var oldStageVerifiedAtUtc = new DateTimeOffset(oldStageVerifiedDate.ToDateTime(new TimeOnly(11, 0)), TimeSpan.FromHours(7)).ToUniversalTime();
        await SeedCareTaskAsync(
            seeded.OrchardId,
            seeded.ZoneId,
            seeded.SeasonId,
            seeded.ActiveStageId,
            stage1ForeignExpectedCareId,
            CareTaskStatus.Verified,
            oldStageVerifiedDate,
            oldStageVerifiedAtUtc,
            ownerId);

        string latestRowVersion;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var season = await db.CropSeasons
                .Include(s => s.BaselineLifecycle).ThenInclude(l => l!.Stages).ThenInclude(ls => ls.SeasonalStages).ThenInclude(ss => ss.CareActions)
                .Include(s => s.Stages).ThenInclude(s => s.ExpectedCares)
                .SingleAsync(s => s.Id == seeded.SeasonId);

            var reviewResult = season.ReviewStageTransition(
                seeded.ActiveStageId,
                transitionDate,
                "Stage 1 completed",
                StageReviewDecision.Transition,
                null,
                null,
                allTasksFinishedOrCancelled: true,
                baselineLifecycle: season.BaselineLifecycle,
                nextStageOneTimeDates: null);
            Assert.That(reviewResult.IsSuccess, Is.True, reviewResult.Error.Code);
            db.Entry(reviewResult.Value).State = EntityState.Added;
            foreach (var care in season.Stages.Single(s => s.Status == CropSeasonStageStatus.Active).ExpectedCares)
            {
                db.Entry(care).State = EntityState.Added;
            }

            await db.SaveChangesAsync();
            latestRowVersion = Convert.ToBase64String(season.RowVersion);
        }

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{seeded.SeasonId}/care-plan/adjustments",
            new AdjustCarePlanRequest
            {
                CareActionId = seeded.SecondStageActionId,
                AdjustedRule = "Every 4 days",
                Reason = "Active stage has no verified task of its own",
                EffectiveDate = todayVn,
                NewCycleIntervalDays = 4,
                RowVersion = latestRowVersion
            });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var dto = await response.Content.ReadFromJsonAsync<AdjustCarePlanResponse>(_carePlanJsonOptions);
        Assert.That(dto, Is.Not.Null);

        Assert.Multiple(() =>
        {
            Assert.That(dto!.AnchorVerifiedDate, Is.Null);
            Assert.That(dto.AppliedExpectedDate, Is.EqualTo(transitionDate));
        });
    }

    [Test]
    public async Task TC_UC049_032_IT_InvalidLimitQuery_Returns400LimitOutOfRange()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var todayVn = TimeProvider.System.GetVietnamToday();
        var seeded = await SeedSeasonWithCarePlanAsync(ownerId, todayVn.AddDays(-5), todayVn.AddDays(30), 7);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        foreach (var badLimit in new[] { 0, 51 })
        {
            var resp = await _client.GetAsync($"/api/crop-seasons/{seeded.SeasonId}/care-plan/adjustments?limit={badLimit}");
            Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(resp.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
            var root = await resp.Content.ReadFromJsonAsync<JsonElement>();
            var codes = root.GetProperty("validationErrors").EnumerateArray()
                .Select(e => e.GetProperty("code").GetString())
                .ToList();
            Assert.Multiple(() =>
            {
                Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ValidationFailed"));
                Assert.That(codes, Does.Contain("CropSeason.Limit.OutOfRange"));
            });
        }
    }

    [Test]
    public async Task TC_UC049_033_IT_InvalidCursorQuery_Returns400CursorInvalidFormat()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var todayVn = TimeProvider.System.GetVietnamToday();
        var seeded = await SeedSeasonWithCarePlanAsync(ownerId, todayVn.AddDays(-5), todayVn.AddDays(30), 7);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var resp = await _client.GetAsync($"/api/crop-seasons/{seeded.SeasonId}/care-plan/adjustments?cursor=not-a-valid-cursor");
        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(resp.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        var root = await resp.Content.ReadFromJsonAsync<JsonElement>();
        var codes = root.GetProperty("validationErrors").EnumerateArray()
            .Select(e => e.GetProperty("code").GetString())
            .ToList();
        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ValidationFailed"));
            Assert.That(codes, Does.Contain("CropSeason.Cursor.InvalidFormat"));
        });
    }

    [Test]
    public async Task TC_UC049_038_IT_PureReadEndpointsTenConsecutiveCalls_ProduceZeroRowVersionOrAuditMutations()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var todayVn = TimeProvider.System.GetVietnamToday();
        var seeded = await SeedSeasonWithCarePlanAsync(ownerId, todayVn.AddDays(-5), todayVn.AddDays(30), 7);

        int initialHistoryCount;
        byte[] initialRowVersion;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            initialHistoryCount = await db.ChangeHistories.AsNoTracking().CountAsync(h => h.EntityId == seeded.SeasonId);
            initialRowVersion = (await db.CropSeasons.AsNoTracking().SingleAsync(s => s.Id == seeded.SeasonId)).RowVersion;
        }

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        for (var i = 0; i < 10; i++)
        {
            var r1 = await _client.GetAsync($"/api/crop-seasons/{seeded.SeasonId}/care-plan");
            var r2 = await _client.GetAsync($"/api/crop-seasons/{seeded.SeasonId}/care-plan/adjustments");
            Assert.That(r1.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(r2.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }

        using (var verifyScope = _factory.Services.CreateScope())
        {
            var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var afterHistoryCount = await db.ChangeHistories.AsNoTracking().CountAsync(h => h.EntityId == seeded.SeasonId);
            var afterRowVersion = (await db.CropSeasons.AsNoTracking().SingleAsync(s => s.Id == seeded.SeasonId)).RowVersion;
            Assert.Multiple(() =>
            {
                Assert.That(afterHistoryCount, Is.EqualTo(initialHistoryCount));
                Assert.That(afterRowVersion, Is.EqualTo(initialRowVersion));
            });
        }
    }

    [Test]
    [Order(999)]
    [NonParallelizable]
    public async Task TC_UC049_021_IT_FailClosedMigration_AbortsWithSqlError51000WhenLegacyAdjustmentsExist()
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        await using var db = new ApplicationDbContext(HistoricalMigrationDatabase.CreateOptions());
        await using var lease = await HistoricalMigrationDatabase.ResetAndMigrateAsync(db, "20261116154227_AddDeliveryInformation");
        var today = TimeProvider.System.GetVietnamToday();
        var startDate = today.AddDays(-5);
        var endDate = today.AddDays(30);
        var suffix = Guid.NewGuid().ToString("N")[..7];

        try
        {
            var fruitType = FruitType.Create("Migration Test Fruit");
            var variety = Variety.Create(fruitType.Id, "Migration Test Variety");
            var orchardLegacyCode = $"MO_{suffix}".Trim().ToUpperInvariant();
            var orchard = MemberOrchard.Create("Migration Test Orchard", "Test Address");
            var polygon = new NetTopologySuite.Geometries.GeometryFactory(
                new NetTopologySuite.Geometries.PrecisionModel(), 4326).CreatePolygon(
                [
                    new NetTopologySuite.Geometries.Coordinate(106.1, 10.1),
                    new NetTopologySuite.Geometries.Coordinate(106.2, 10.1),
                    new NetTopologySuite.Geometries.Coordinate(106.2, 10.2),
                    new NetTopologySuite.Geometries.Coordinate(106.1, 10.2),
                    new NetTopologySuite.Geometries.Coordinate(106.1, 10.1)
                ]);
            var zoneLegacyCode = ($"MZ_{suffix}").Trim().ToUpperInvariant();
            var zone = Zone.Create(orchard.Id, "Migration Test Zone", polygon);
            await HistoricalMigrationDatabase.InsertFruitAsync(db, fruitType, $"MF_{suffix}".ToUpperInvariant(), ct);
            await HistoricalMigrationDatabase.InsertVarietyAsync(db, variety, $"MV_{suffix}".ToUpperInvariant(), ct);
            await HistoricalMigrationDatabase.InsertOrchardAsync(db, orchard, orchardLegacyCode, ct);
            await HistoricalMigrationDatabase.InsertZoneAsync(db, zone, zoneLegacyCode, ct);

            // The database is at the pre-receipt schema, before the current EF model's VietGAP columns.
            var lifecycleId = Guid.NewGuid();
            var stageId = Guid.NewGuid();
            var seasonalStageId = Guid.NewGuid();
            var actionId = Guid.NewGuid();
            var seasonId = Guid.NewGuid();
            var seasonStageId = Guid.NewGuid();
            var planId = Guid.NewGuid();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO [VarietyLifecycles] ([Id], [MemberOrchardId], [VarietyId], [EffectiveDate])
                VALUES ({lifecycleId}, {orchard.Id}, {variety.Id}, {new DateOnly(2026, 1, 1)});

                INSERT INTO [LifecycleStages] ([Id], [VarietyLifecycleId], [StageOrder], [StageName])
                VALUES ({stageId}, {lifecycleId}, 1, N'Vegetative');

                INSERT INTO [SeasonalStages] ([Id], [LifecycleStageId], [StageOrder], [StageName])
                VALUES ({seasonalStageId}, {stageId}, 1, N'Dry season');

                INSERT INTO [CareActions] ([Id], [SeasonalStageId], [CareType], [Recurrence], [CycleIntervalDays])
                VALUES ({actionId}, {seasonalStageId}, N'Watering', 'Recurring', 7);

                INSERT INTO [CropSeasons] (
                    [Id], [ZoneId], [VarietyId], [CurrentLifecycleStageId], [BaselineLifecycleId],
                    [InitialSeasonalStageId], [SeasonName], [StartDate], [EndDate])
                VALUES (
                    {seasonId}, {zone.Id}, {variety.Id}, {stageId}, {lifecycleId},
                    {seasonalStageId}, {$"Season_{suffix}"}, {startDate}, {endDate});

                INSERT INTO [CropSeasonStages] (
                    [Id], [CropSeasonId], [SeasonalStageId], [StageOrder], [StageName], [Status],
                    [ExpectedReviewDate], [StartDate])
                VALUES ({seasonStageId}, {seasonId}, {seasonalStageId}, 1, N'Dry season', 'Active', {startDate.AddDays(15)}, {startDate});

                INSERT INTO [SeasonalCarePlans] ([Id], [CropSeasonId], [AppliedLifecycleVersion], [CreatedDate])
                VALUES ({planId}, {seasonId}, 1, {startDate});

                INSERT INTO [ExpectedCares] ([Id], [CropSeasonStageId], [CareActionId], [ExpectedDate])
                VALUES ({Guid.NewGuid()}, {seasonStageId}, {actionId}, {startDate});

                INSERT INTO [CarePlanAdjustments] (
                    [Id], [AdjustedRule], [CareActionId], [EffectiveDate], [OriginalRule], [Reason], [SeasonalCarePlanId])
                VALUES ({Guid.NewGuid()}, N'Every 5 days', {actionId}, {today}, N'Every 7 days', N'Legacy non-receipt row', {planId});
                """, ct);

            SqlException? caught = null;
            try
            {
                await lease.MigrateAsync(ct, "20261118041500_AddCarePlanAdjustmentReceipts");
            }
            catch (SqlException ex)
            {
                caught = ex;
            }

            Assert.That(caught, Is.Not.Null, "Fail-closed migration must throw SqlException when legacy rows exist.");
            Assert.Multiple(() =>
            {
                Assert.That(caught!.Number, Is.EqualTo(51000));
                Assert.That(caught.Message, Does.Contain("Fail-closed migration aborted"));
            });
        }
        finally
        {
            db.ChangeTracker.Clear();
            await lease.ResetAndMigrateAsync();
#if !NAME_KEY_DROP
            // The default suite still uses its common database for this migration test.
            var initialiser = new ApplicationDbContextInitialiser(db, new PasswordHasher(), Options.Create(new SeedAdminOptions
            {
                Username = CustomWebApplicationFactory.DefaultTestAdminUsername,
                Email = CustomWebApplicationFactory.DefaultTestAdminEmail,
                Password = CustomWebApplicationFactory.DefaultTestAdminPassword,
            }), NullLogger<ApplicationDbContextInitialiser>.Instance);
            await initialiser.SeedAsync(ct);
#endif
        }
    }

    private Task<SeededCarePlanSeason> SeedSeasonWithCarePlanAsync(
        Guid ownerId,
        DateOnly startDate,
        DateOnly? endDate,
        int recurringCycleDays) =>
        SeedSeasonWithCarePlanAsync(_factory.Services, ownerId, startDate, endDate, recurringCycleDays);

    private static async Task<SeededCarePlanSeason> SeedSeasonWithCarePlanAsync(
        IServiceProvider services,
        Guid ownerId,
        DateOnly startDate,
        DateOnly? endDate,
        int recurringCycleDays)
    {
        var planted = await PlantSpatialSeeder.SeedPlantAsync(services, ownerId);

        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var lifecycle = VarietyLifecycle.Create(planted.OrchardId, planted.VarietyId, new DateOnly(2026, 1, 1), 1).Value;
        var stage = lifecycle.AddLifecycleStage(1, "Vegetative", "Standard care guidance").Value;
        var seasonalStage1 = stage.AddSeasonalStage(1, "Dry season").Value;
        var seasonalStage2 = stage.AddSeasonalStage(2, "Rainy season").Value;
        var recurringAction = seasonalStage1.AddCareAction("Watering", CareActionRecurrence.Recurring, recurringCycleDays, null, "Routine irrigation").Value;
        var oneTimeAction = seasonalStage1.AddCareAction("Fertilizing", CareActionRecurrence.OneTime, null, "Stage start", "Basal fertilizer").Value;
        var secondStageAction = seasonalStage2.AddCareAction(
            "Pruning",
            CareActionRecurrence.Recurring,
            10,
            null,
            "Second stage care").Value;

        db.VarietyLifecycles.Add(lifecycle);
        await db.SaveChangesAsync();

        var position = await db.PlantPositions
            .Include(pp => pp.PlantingRow!)
                .ThenInclude(r => r.Zone)
            .SingleAsync(pp => pp.Id == planted.PositionId);
        var zone = position.PlantingRow!.Zone!;

        var season = CropSeason.Create(
            zone.Id,
            planted.VarietyId,
            stage.Id,
            lifecycle.Id,
            seasonalStage1.Id,
            $"Season_{Guid.NewGuid():N}"[..20],
            startDate,
            endDate,
            lifecycle,
            zone).Value;

        var applyResult = season.ApplyCarePlan(
            lifecycle,
            startDate,
            new Dictionary<Guid, DateOnly> { [oneTimeAction.Id] = startDate.AddDays(3) },
            new Dictionary<Guid, DateOnly>
            {
                [seasonalStage1.Id] = startDate.AddDays(15),
                [seasonalStage2.Id] = startDate.AddDays(30)
            });
        Assert.That(applyResult.IsSuccess, Is.True);

        db.CropSeasons.Add(season);
        await db.SaveChangesAsync();

        var activeStage = season.Stages.Single(s => s.Status == CropSeasonStageStatus.Active);
        var recurringCare = activeStage.ExpectedCares.Single(e => e.CareActionId == recurringAction.Id);
        var oneTimeCare = activeStage.ExpectedCares.Single(e => e.CareActionId == oneTimeAction.Id);

        return new SeededCarePlanSeason(
            planted.OrchardId,
            zone.Id,
            season.Id,
            season.CarePlan!.Id,
            activeStage.Id,
            recurringAction.Id,
            oneTimeAction.Id,
            secondStageAction.Id,
            recurringCare.Id,
            oneTimeCare.Id,
            recurringCare.ExpectedDate,
            Convert.ToBase64String(season.RowVersion));
    }

    private async Task<(Guid SeasonId, Guid RecurringActionId, string RowVersionBase64)> SeedEnvironmentWithoutCarePlanAsync(
        Guid ownerId,
        DateOnly startDate,
        DateOnly? endDate)
    {
        var planted = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, ownerId);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var lifecycle = VarietyLifecycle.Create(planted.OrchardId, planted.VarietyId, new DateOnly(2026, 1, 1), 1).Value;
        var stage = lifecycle.AddLifecycleStage(1, "Vegetative", "Standard guidance").Value;
        var seasonalStage = stage.AddSeasonalStage(1, "Dry season").Value;
        var recurringAction = seasonalStage.AddCareAction("Watering", CareActionRecurrence.Recurring, 7, null, "Routine irrigation").Value;
        db.VarietyLifecycles.Add(lifecycle);
        await db.SaveChangesAsync();

        var position = await db.PlantPositions
            .Include(pp => pp.PlantingRow!)
                .ThenInclude(r => r.Zone)
            .SingleAsync(pp => pp.Id == planted.PositionId);
        var zone = position.PlantingRow!.Zone!;

        var season = CropSeason.Create(
            zone.Id,
            planted.VarietyId,
            stage.Id,
            lifecycle.Id,
            seasonalStage.Id,
            $"NoPlan_{Guid.NewGuid():N}"[..20],
            startDate,
            endDate,
            lifecycle,
            zone).Value;
        db.CropSeasons.Add(season);
        await db.SaveChangesAsync();

        return (season.Id, recurringAction.Id, Convert.ToBase64String(season.RowVersion));
    }

    private async Task<Guid> SeedOversizedCarePlanAsync(Guid ownerId, int expectedCareCount)
    {
        var planted = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, ownerId);
        var todayVn = TimeProvider.System.GetVietnamToday();

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var lifecycle = VarietyLifecycle.Create(planted.OrchardId, planted.VarietyId, new DateOnly(2026, 1, 1), 1).Value;
        var stage = lifecycle.AddLifecycleStage(1, "Oversized", "Oversized test stage").Value;
        var seasonalStage = stage.AddSeasonalStage(1, "Main season").Value;
        for (var i = 0; i < expectedCareCount; i++)
        {
            Assert.That(
                seasonalStage.AddCareAction($"Action_{i:D3}", CareActionRecurrence.Recurring, 7, null, "Care").IsSuccess,
                Is.True);
        }

        db.VarietyLifecycles.Add(lifecycle);
        await db.SaveChangesAsync();

        var position = await db.PlantPositions
            .Include(pp => pp.PlantingRow!)
                .ThenInclude(r => r.Zone)
            .SingleAsync(pp => pp.Id == planted.PositionId);
        var zone = position.PlantingRow!.Zone!;

        var season = CropSeason.Create(
            zone.Id,
            planted.VarietyId,
            stage.Id,
            lifecycle.Id,
            seasonalStage.Id,
            $"Oversized_{Guid.NewGuid():N}"[..20],
            todayVn.AddDays(-5),
            todayVn.AddDays(30),
            lifecycle,
            zone).Value;

        var applyResult = season.ApplyCarePlan(
            lifecycle,
            todayVn.AddDays(-5),
            expectedReviewDates: new Dictionary<Guid, DateOnly> { [seasonalStage.Id] = todayVn.AddDays(15) });
        Assert.That(applyResult.IsSuccess, Is.True);

        db.CropSeasons.Add(season);
        await db.SaveChangesAsync();
        return season.Id;
    }

    private async Task<Guid> SeedCareTaskAsync(
        Guid orchardId,
        Guid zoneId,
        Guid seasonId,
        Guid stageId,
        Guid expectedCareId,
        CareTaskStatus targetStatus,
        DateOnly executionDate,
        DateTimeOffset timestampUtc,
        Guid ownerId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var season = await db.CropSeasons
            .Include(s => s.Zone)
            .Include(s => s.Stages).ThenInclude(st => st.ExpectedCares)
            .SingleAsync(s => s.Id == seasonId);
        var stage = season.Stages.Single(s => s.Id == stageId);
        var expectedCare = stage.ExpectedCares.Single(e => e.Id == expectedCareId);
        var currentDate = expectedCare.ExpectedDate;
        var tolerance = expectedCare.DueWindowEnd.DayNumber - expectedCare.DueWindowStart.DayNumber;
        // These tasks can belong to an older cycle than the schedule being adjusted.
        if (!expectedCare.IsWithinDueWindow(executionDate))
        {
            expectedCare.UpdateDate(executionDate, tolerance);
        }

        var createResult = expectedCare.WithDueWindowOn(executionDate, () => CareTask.Create(
            orchardId,
            CareTaskType.RoutineCare,
            CareTaskTargetScope.Zone,
            executionDate,
            CareTaskExecutionMethod.Personal,
            seasonId,
            season,
            stageId,
            stage,
            expectedCareId,
            expectedCare,
            targetZoneId: zoneId,
            targetZone: season.Zone));
        Assert.That(createResult.IsSuccess, Is.True);
        var task = createResult.Value;

        if (targetStatus is CareTaskStatus.Completed or CareTaskStatus.Verified)
        {
            Assert.That(task.Start(timestampUtc.AddHours(-2)).IsSuccess, Is.True);
            Assert.That(task.ReportCompletion(timestampUtc.AddHours(-1), [Guid.NewGuid()], "Completed cleanly").IsSuccess, Is.True);
        }

        if (targetStatus == CareTaskStatus.Verified)
        {
            Assert.That(task.Verify(ownerId, ownerId, timestampUtc, actualVerifiedDate: executionDate).IsSuccess, Is.True);
        }

        expectedCare.UpdateDate(currentDate, tolerance);
        db.CareTasks.Add(task);
        await db.SaveChangesAsync();
        _seededCareTaskIds.Add(task.Id);
        return task.Id;
    }

    private sealed record SeededCarePlanSeason(
        Guid OrchardId,
        Guid ZoneId,
        Guid SeasonId,
        Guid CarePlanId,
        Guid ActiveStageId,
        Guid RecurringActionId,
        Guid OneTimeActionId,
        Guid SecondStageActionId,
        Guid RecurringExpectedCareId,
        Guid OneTimeExpectedCareId,
        DateOnly InitialRecurringExpectedDate,
        string RowVersionBase64);

    private static async Task<(string Token, Guid UserId)> CreateAndLoginViaFactoryAsync(
        HttpClient client,
        Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory,
        string role)
    {
        var unique = Guid.NewGuid().ToString("N")[..8];
        var username = $"user_{unique}";
        var email = $"user_{unique}@hqscare.com";
        const string password = "StrongPassword123!";
        var userId = await TestAuthHelpers.SeedUserAsync(factory, username, email, password, role: role);

        var loginResponse = await client.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = password });
        Assert.That(loginResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var authData = await loginResponse.Content.ReadFromJsonAsync<HQSCare.Application.Features.Auth.Contracts.AuthResponse>(TestJsonOptions.CaseInsensitive);
        Assert.That(authData, Is.Not.Null);
        return (authData!.AccessToken, userId);
    }

    private static async Task<string?> ObserveAdjustmentLockWaitAsync(
        ApplicationDbContext db, int firstSession, int secondSession, Task<HttpResponseMessage> secondRequest, CancellationToken ct)
    {
        using var ticks = new PeriodicTimer(TimeSpan.FromMilliseconds(25));
        while (!secondRequest.IsCompleted)
        {
            var waitType = await db.Database.SqlQuery<string>($"""
                SELECT wait_type AS [Value]
                FROM sys.dm_exec_requests
                WHERE session_id = {secondSession} AND blocking_session_id = {firstSession}
                    AND wait_type LIKE N'LCK[_]M[_]%'
                """).FirstOrDefaultAsync(ct);
            if (waitType is not null)
            {
                return waitType;
            }

            await ticks.WaitForNextTickAsync(ct);
        }

        return null;
    }

    private sealed class AdjustmentSeasonLockObserver : DbCommandInterceptor
    {
        public Guid SeasonId { get; set; }
        public TaskCompletionSource<int> FirstSession { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<int> SecondSession { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource ReleaseFirst { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (FirstSession.Task.IsCompleted && IsSeasonLock(command) && command.Connection is SqlConnection connection)
            {
                SecondSession.TrySetResult(connection.ServerProcessId);
            }

            return ValueTask.FromResult(result);
        }

        public override async ValueTask<int> NonQueryExecutedAsync(
            DbCommand command, CommandExecutedEventData eventData, int result, CancellationToken cancellationToken = default)
        {
            // Keep the first transaction open after it acquires the lock so SQL Server can report the real waiter.
            if (IsSeasonLock(command) && command.Connection is SqlConnection connection && FirstSession.TrySetResult(connection.ServerProcessId))
            {
                await ReleaseFirst.Task.WaitAsync(cancellationToken);
            }

            return result;
        }

        private bool IsSeasonLock(DbCommand command)
            => SeasonId != Guid.Empty && command.Transaction is not null
                && command.CommandText.Contains("FROM CropSeasons WITH (UPDLOCK, HOLDLOCK)", StringComparison.OrdinalIgnoreCase)
                && command.Parameters.Cast<DbParameter>().Any(parameter => parameter.Value is Guid id && id == SeasonId);
    }

}
