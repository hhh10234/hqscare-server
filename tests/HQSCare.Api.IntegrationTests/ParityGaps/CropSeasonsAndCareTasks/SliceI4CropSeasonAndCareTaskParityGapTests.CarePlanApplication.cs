using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Transactions;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.CropSeasons.Contracts;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.ParityGaps;

public sealed partial class SliceI4CropSeasonAndCareTaskParityGapTests
{
    [Test]
    public async Task IT_CSN_008_ApplyCarePlan_UsesPinnedVersion1WhenVersion2IsScheduled_AndCopiesV1StagesInSql()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId, seedSeason: true, applyCarePlan: false);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var lcV1 = await db.VarietyLifecycles.SingleAsync(l => l.Id == env.LifecycleId);
            var timeProvider = scope.ServiceProvider.GetRequiredService<TimeProvider>();
            var now = timeProvider.GetUtcNow();
            var today = now.ToVietnamDate();
            var lcV2 = lcV1.CreateNextPublishedVersion(
                lcV1.ProtocolName,
                today.AddDays(1),
                today,
                lcV1.ApprovedByUserId!.Value,
                "Cooperative Representative",
                "Agronomist",
                "CERT-V2",
                now,
                "V2 update").Value;
            Assert.Multiple(() =>
            {
                Assert.That(lcV1.Status, Is.EqualTo(ProtocolLifecycleStatus.Published));
                Assert.That(lcV1.IsCurrent, Is.True);
                Assert.That(lcV2.Status, Is.EqualTo(ProtocolLifecycleStatus.Published));
                Assert.That(lcV2.IsCurrent, Is.False);
            });

            var lsV2 = lcV2.AddLifecycleStage(1, "V2 Stage").Value;
            lsV2.AddSeasonalStage(1, "V2 Completely Different Stage");
            db.VarietyLifecycles.Add(lcV2);
            db.ProtocolAdoptions.Add(ProtocolAdoption.Create(lcV2.Id, env.OrchardId, now));
            await db.SaveChangesAsync();
        }

        var applyReq = new ApplySeasonalCarePlanRequest
        {
            RowVersion = env.CropSeasonRowVersion!,
            OneTimeDates = new Dictionary<Guid, DateOnly>
            {
                [env.OneTimeActionId] = new DateOnly(2026, 11, 20)
            }
        };

        var applyResp = await _client.PostAsJsonAsync($"/api/crop-seasons/{env.CropSeasonId}/care-plan", applyReq);
        Assert.That(applyResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var applied = (await applyResp.Content.ReadFromJsonAsync<ApplySeasonalCarePlanResponse>(_jsonOptions))!;

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var plan = await verifyDb.SeasonalCarePlans.AsNoTracking().SingleAsync(p => p.CropSeasonId == env.CropSeasonId);
        var copiedStages = await verifyDb.CropSeasonStages.AsNoTracking()
            .Where(s => s.CropSeasonId == env.CropSeasonId)
            .OrderBy(s => s.StageOrder)
            .ToListAsync();

        Guid[] expectedStageIds = [env.InitialSeasonalStageId, env.SecondSeasonalStageId];

        Assert.Multiple(() =>
        {
            Assert.That(applied.LifecycleVersion, Is.EqualTo(1));
            Assert.That(plan.AppliedLifecycleVersion, Is.EqualTo(1));
            Assert.That(copiedStages.Select(s => s.SeasonalStageId).ToArray(),
                Is.EqualTo(expectedStageIds));
            Assert.That(copiedStages.Any(s => s.StageName == "V2 Completely Different Stage"), Is.False);
        });
    }

    [Test]
    public async Task IT_CSN_009_ApplyCarePlan_HappyPathDefaultReviewDateZeroCareTasksAndAudit()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var envExplicitEnd = await SeedEnvironmentAsync(ownerId, seedSeason: true, applyCarePlan: false,
            startDate: new DateOnly(2026, 11, 15), endDate: new DateOnly(2027, 5, 15));
        var (tokNullEnd, _, envNullEnd) = await CreateOwnedEnvironmentAsync(seedSeason: true, applyCarePlan: false,
            startDate: new DateOnly(2026, 11, 15), endDate: null);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var respExplicit = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{envExplicitEnd.CropSeasonId}/care-plan",
            new ApplySeasonalCarePlanRequest
            {
                RowVersion = envExplicitEnd.CropSeasonRowVersion,
                OneTimeDates = new Dictionary<Guid, DateOnly> { [envExplicitEnd.OneTimeActionId] = new DateOnly(2026, 11, 20) },
                ExpectedReviewDates = null
            });
        Assert.That(respExplicit.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var rawExplicit = await respExplicit.Content.ReadAsStringAsync();
        var bodyExplicit = JsonSerializer.Deserialize<ApplySeasonalCarePlanResponse>(rawExplicit, _jsonOptions)!;

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokNullEnd);
        var respNullEnd = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{envNullEnd.CropSeasonId}/care-plan",
            new ApplySeasonalCarePlanRequest
            {
                RowVersion = envNullEnd.CropSeasonRowVersion,
                OneTimeDates = new Dictionary<Guid, DateOnly> { [envNullEnd.OneTimeActionId] = new DateOnly(2026, 11, 20) },
                ExpectedReviewDates = null
            });
        Assert.That(respNullEnd.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var bodyNullEnd = (await respNullEnd.Content.ReadFromJsonAsync<ApplySeasonalCarePlanResponse>(_jsonOptions))!;

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var dbSeasonExplicit = await db.CropSeasons.AsNoTracking().SingleAsync(s => s.Id == envExplicitEnd.CropSeasonId);
        var stagesExplicit = await db.CropSeasonStages.AsNoTracking()
            .Include(s => s.ExpectedCares)
            .Where(s => s.CropSeasonId == envExplicitEnd.CropSeasonId)
            .OrderBy(s => s.StageOrder)
            .ToListAsync();
        var careTaskCount = await db.CareTasks.CountAsync(t => t.CropSeasonId == envExplicitEnd.CropSeasonId || t.CropSeasonId == envNullEnd.CropSeasonId);
        var auditsExplicit = await db.ChangeHistories.AsNoTracking()
            .Where(h => h.EntityId == envExplicitEnd.CropSeasonId)
            .ToListAsync();
        var updateAudit = auditsExplicit.Single(h => h.Action == "Update");

        using var jsonDoc = JsonDocument.Parse(rawExplicit);
        var expectedCaresJson = jsonDoc.RootElement.GetProperty("activeStage").GetProperty("expectedCares").EnumerateArray().ToList();

        Assert.Multiple(() =>
        {
            Assert.That(bodyExplicit.PlanId, Is.Not.EqualTo(Guid.Empty));
            Assert.That(bodyExplicit.AppliedDate, Is.EqualTo(TimeProvider.System.GetVietnamToday()));
            Assert.That(bodyExplicit.Warnings, Is.Empty);
            Assert.That(Convert.FromBase64String(bodyExplicit.RowVersion), Is.EqualTo(dbSeasonExplicit.RowVersion));
            Assert.That(bodyExplicit.RowVersion, Is.Not.EqualTo(envExplicitEnd.CropSeasonRowVersion));

            Assert.That(stagesExplicit, Has.Count.EqualTo(2));
            Assert.That(stagesExplicit[0].StageOrder, Is.EqualTo(1));
            Assert.That(stagesExplicit[0].Status, Is.EqualTo(CropSeasonStageStatus.Active));
            Assert.That(stagesExplicit[0].StartDate, Is.EqualTo(new DateOnly(2026, 11, 15)));
            Assert.That(stagesExplicit[0].Id, Is.Not.EqualTo(envExplicitEnd.InitialSeasonalStageId));
            Assert.That(stagesExplicit[0].ExpectedReviewDate, Is.EqualTo(new DateOnly(2027, 5, 15)));
            Assert.That(stagesExplicit[1].Status, Is.EqualTo(CropSeasonStageStatus.NotStarted));
            Assert.That(stagesExplicit[1].StartDate, Is.Null);
            Assert.That(stagesExplicit[1].ExpectedCares, Is.Empty);

            Assert.That(bodyExplicit.ActiveStage.ExpectedCares.Single(ec => ec.CareActionId == envExplicitEnd.RecurringActionId).ExpectedDate,
                Is.EqualTo(new DateOnly(2026, 11, 15)));
            Assert.That(bodyExplicit.ActiveStage.ExpectedCares.Single(ec => ec.CareActionId == envExplicitEnd.OneTimeActionId).ExpectedDate,
                Is.EqualTo(new DateOnly(2026, 11, 20)));
            Assert.That(expectedCaresJson.All(item => !item.TryGetProperty("status", out _)), Is.True,
                "ExpectedCareResponse must omit status property.");

            Assert.That(bodyNullEnd.ActiveStage.ExpectedReviewDate, Is.EqualTo(new DateOnly(2026, 11, 15).AddDays(30)));
            Assert.That(careTaskCount, Is.EqualTo(0), "GBR-50: ApplyCarePlan must never auto-create CareTask rows.");
            Assert.That(updateAudit.ChangedFields, Is.EqualTo("CarePlanId,ActiveCropSeasonStageId,ExpectedCaresCount"));
            Assert.That(updateAudit.ChangedBy, Is.EqualTo(ownerId));
        });
    }

    [Test]
    public async Task IT_CSN_010_ApplyCarePlan_ZeroActionsWarningAndRecurringOnlyMaps_PersistAccurately()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var envEmpty = await SeedEnvironmentAsync(ownerId, seedSeason: true, applyCarePlan: false, includeCareActions: false);
        var (tokRecEmpty, _, envRecurringEmptyMap) = await CreateOwnedEnvironmentAsync(seedSeason: true, applyCarePlan: false, includeOneTimeAction: false);
        var (tokRecOmitted, _, envRecurringOmitted) = await CreateOwnedEnvironmentAsync(seedSeason: true, applyCarePlan: false, includeOneTimeAction: false);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var respEmpty = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{envEmpty.CropSeasonId}/care-plan",
            new ApplySeasonalCarePlanRequest { RowVersion = envEmpty.CropSeasonRowVersion });
        Assert.That(respEmpty.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var bodyEmpty = (await respEmpty.Content.ReadFromJsonAsync<ApplySeasonalCarePlanResponse>(_jsonOptions))!;

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokRecEmpty);
        var respRecEmpty = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{envRecurringEmptyMap.CropSeasonId}/care-plan",
            new ApplySeasonalCarePlanRequest
            {
                RowVersion = envRecurringEmptyMap.CropSeasonRowVersion,
                OneTimeDates = new Dictionary<Guid, DateOnly>(),
                ExpectedReviewDates = new Dictionary<Guid, DateOnly>()
            });
        Assert.That(respRecEmpty.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var bodyRecEmpty = (await respRecEmpty.Content.ReadFromJsonAsync<ApplySeasonalCarePlanResponse>(_jsonOptions))!;

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokRecOmitted);
        var respRecOmitted = await PostRawJsonAsync(
            _client,
            $"/api/crop-seasons/{envRecurringOmitted.CropSeasonId}/care-plan",
            $$"""{"rowVersion":"{{envRecurringOmitted.CropSeasonRowVersion}}"}""");
        Assert.That(respRecOmitted.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var bodyRecOmitted = (await respRecOmitted.Content.ReadFromJsonAsync<ApplySeasonalCarePlanResponse>(_jsonOptions))!;

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var emptyPlanExists = await db.SeasonalCarePlans.AnyAsync(p => p.CropSeasonId == envEmpty.CropSeasonId);
        var emptyStagesCount = await db.CropSeasonStages.CountAsync(s => s.CropSeasonId == envEmpty.CropSeasonId);
        var recOmittedPlanExists = await db.SeasonalCarePlans.AnyAsync(p => p.CropSeasonId == envRecurringOmitted.CropSeasonId);

        Assert.Multiple(() =>
        {
            Assert.That(bodyEmpty.ActiveStage.ExpectedCares, Is.Empty);
            Assert.That(bodyEmpty.Warnings, Is.EqualTo(_emptyStageWarnings));
            Assert.That(emptyPlanExists, Is.True);
            Assert.That(emptyStagesCount, Is.EqualTo(2));

            Assert.That(bodyRecEmpty.Warnings, Is.Empty);
            Assert.That(bodyRecEmpty.ActiveStage.ExpectedCares, Has.Count.EqualTo(1));
            Assert.That(bodyRecEmpty.ActiveStage.ExpectedCares[0].ExpectedDate, Is.EqualTo(new DateOnly(2026, 11, 15)));

            Assert.That(bodyRecOmitted.Warnings, Is.Empty);
            Assert.That(bodyRecOmitted.ActiveStage.ExpectedCares, Has.Count.EqualTo(1));
            Assert.That(bodyRecOmitted.ActiveStage.ExpectedCares[0].ExpectedDate, Is.EqualTo(new DateOnly(2026, 11, 15)));
            Assert.That(recOmittedPlanExists, Is.True);
        });
    }

    [Test]
    public async Task IT_CSN_011_ApplyCarePlan_PartialExpectedReviewDatesAndInclusiveDateBoundaries()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var startDate = new DateOnly(2026, 11, 15);
        var endDate = new DateOnly(2027, 5, 15);
        var envPartial = await SeedEnvironmentAsync(ownerId, seedSeason: true, applyCarePlan: false, startDate: startDate, endDate: endDate);
        var (tokStart, _, envStartBoundary) = await CreateOwnedEnvironmentAsync(seedSeason: true, applyCarePlan: false, startDate: startDate, endDate: endDate);
        var (tokEnd, _, envEndBoundary) = await CreateOwnedEnvironmentAsync(seedSeason: true, applyCarePlan: false, startDate: startDate, endDate: endDate);
        var (tokInvalid, _, envInvalid) = await CreateOwnedEnvironmentAsync(seedSeason: true, applyCarePlan: false, startDate: startDate, endDate: endDate);

        // Partial review override (only stage 1 supplied; stage 2 defaults to EndDate)
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var overrideReview = new DateOnly(2027, 1, 10);
        var respPartial = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{envPartial.CropSeasonId}/care-plan",
            new ApplySeasonalCarePlanRequest
            {
                RowVersion = envPartial.CropSeasonRowVersion,
                OneTimeDates = new Dictionary<Guid, DateOnly> { [envPartial.OneTimeActionId] = startDate.AddDays(5) },
                ExpectedReviewDates = new Dictionary<Guid, DateOnly> { [envPartial.InitialSeasonalStageId] = overrideReview }
            });
        Assert.That(respPartial.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // Exact StartDate inclusive boundary
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokStart);
        var respStart = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{envStartBoundary.CropSeasonId}/care-plan",
            new ApplySeasonalCarePlanRequest
            {
                RowVersion = envStartBoundary.CropSeasonRowVersion,
                OneTimeDates = new Dictionary<Guid, DateOnly> { [envStartBoundary.OneTimeActionId] = startDate },
                ExpectedReviewDates = new Dictionary<Guid, DateOnly> { [envStartBoundary.InitialSeasonalStageId] = startDate }
            });
        Assert.That(respStart.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // Exact EndDate inclusive boundary
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokEnd);
        var respEnd = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{envEndBoundary.CropSeasonId}/care-plan",
            new ApplySeasonalCarePlanRequest
            {
                RowVersion = envEndBoundary.CropSeasonRowVersion,
                OneTimeDates = new Dictionary<Guid, DateOnly> { [envEndBoundary.OneTimeActionId] = endDate },
                ExpectedReviewDates = new Dictionary<Guid, DateOnly> { [envEndBoundary.InitialSeasonalStageId] = endDate }
            });
        Assert.That(respEnd.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // Out-of-bounds (< StartDate and > EndDate)
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokInvalid);
        var respBefore = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{envInvalid.CropSeasonId}/care-plan",
            new ApplySeasonalCarePlanRequest
            {
                RowVersion = envInvalid.CropSeasonRowVersion,
                OneTimeDates = new Dictionary<Guid, DateOnly> { [envInvalid.OneTimeActionId] = startDate.AddDays(-1) }
            });
        var respAfter = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{envInvalid.CropSeasonId}/care-plan",
            new ApplySeasonalCarePlanRequest
            {
                RowVersion = envInvalid.CropSeasonRowVersion,
                OneTimeDates = new Dictionary<Guid, DateOnly> { [envInvalid.OneTimeActionId] = startDate.AddDays(1) },
                ExpectedReviewDates = new Dictionary<Guid, DateOnly> { [envInvalid.InitialSeasonalStageId] = endDate.AddDays(1) }
            });

        await AssertProblemDetailsAsync(respBefore, HttpStatusCode.BadRequest, "CropSeason.InvalidDates");
        await AssertProblemDetailsAsync(respAfter, HttpStatusCode.BadRequest, "CropSeason.InvalidDates");

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var partialStages = await db.CropSeasonStages.AsNoTracking()
            .Where(s => s.CropSeasonId == envPartial.CropSeasonId)
            .OrderBy(s => s.StageOrder)
            .ToListAsync();

        var invalidPlansExist = await db.SeasonalCarePlans.AnyAsync(p => p.CropSeasonId == envInvalid.CropSeasonId);
        var invalidStagesExist = await db.CropSeasonStages.AnyAsync(s => s.CropSeasonId == envInvalid.CropSeasonId);

        Assert.Multiple(() =>
        {
            Assert.That(partialStages[0].ExpectedReviewDate, Is.EqualTo(overrideReview));
            Assert.That(partialStages[1].ExpectedReviewDate, Is.EqualTo(endDate));
            Assert.That(invalidPlansExist, Is.False);
            Assert.That(invalidStagesExist, Is.False);
        });
    }

    [Test]
    public async Task IT_CSN_012_ApplyCarePlan_RejectsInvalidMapKeysRecurringKeyAndZeroSeasonalStages()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId, seedSeason: true, applyCarePlan: false);

        // (a) Missing OneTime key
        var respMissingOneTime = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{env.CropSeasonId}/care-plan",
            new ApplySeasonalCarePlanRequest
            {
                RowVersion = env.CropSeasonRowVersion,
                OneTimeDates = new Dictionary<Guid, DateOnly>()
            });

        // (b) Recurring care action ID sent inside oneTimeDates
        var respRecurringInOneTime = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{env.CropSeasonId}/care-plan",
            new ApplySeasonalCarePlanRequest
            {
                RowVersion = env.CropSeasonRowVersion,
                OneTimeDates = new Dictionary<Guid, DateOnly>
                {
                    [env.RecurringActionId] = new DateOnly(2026, 11, 20),
                    [env.OneTimeActionId] = new DateOnly(2026, 11, 20)
                }
            });

        // (c) Unknown seasonal stage ID inside expectedReviewDates
        var respInvalidReviewStage = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{env.CropSeasonId}/care-plan",
            new ApplySeasonalCarePlanRequest
            {
                RowVersion = env.CropSeasonRowVersion,
                OneTimeDates = new Dictionary<Guid, DateOnly> { [env.OneTimeActionId] = new DateOnly(2026, 11, 20) },
                ExpectedReviewDates = new Dictionary<Guid, DateOnly> { [Guid.NewGuid()] = new DateOnly(2026, 12, 20) }
            });

        // (d) Season pointing to a CurrentLifecycleStage with 0 SeasonalStages
        var (tokZeroSeasonal, _, envZeroSeasonal) = await CreateOwnedEnvironmentAsync(seedSeason: true, applyCarePlan: false, includeEmptyLifecycleStage: true);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.CropSeasons
                .Where(s => s.Id == envZeroSeasonal.CropSeasonId)
                .ExecuteUpdateAsync(u => u.SetProperty(s => s.CurrentLifecycleStageId, envZeroSeasonal.EmptyLifecycleStageId!.Value));
        }

        string zeroSeasonalRv;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var s = await db.CropSeasons.AsNoTracking().SingleAsync(x => x.Id == envZeroSeasonal.CropSeasonId);
            zeroSeasonalRv = Convert.ToBase64String(s.RowVersion);
        }

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokZeroSeasonal);
        var respZeroSeasonal = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{envZeroSeasonal.CropSeasonId}/care-plan",
            new ApplySeasonalCarePlanRequest { RowVersion = zeroSeasonalRv });

        await AssertProblemDetailsAsync(respMissingOneTime, HttpStatusCode.BadRequest, "CropSeason.OneTimeExpectedDateRequired");
        await AssertProblemDetailsAsync(respRecurringInOneTime, HttpStatusCode.BadRequest, "CropSeason.InvalidCareActionInOneTimeDates");
        await AssertProblemDetailsAsync(respInvalidReviewStage, HttpStatusCode.BadRequest, "CropSeason.InvalidSeasonalStageInExpectedReviewDates");
        await AssertProblemDetailsAsync(respZeroSeasonal, HttpStatusCode.BadRequest, "VarietyLifecycle.SeasonalStagesRequired");

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var freshEnvSeason = await verifyDb.CropSeasons.AsNoTracking().SingleAsync(s => s.Id == env.CropSeasonId);
        var plansExist = await verifyDb.SeasonalCarePlans.AnyAsync(p => p.CropSeasonId == env.CropSeasonId || p.CropSeasonId == envZeroSeasonal.CropSeasonId);
        var stagesExist = await verifyDb.CropSeasonStages.AnyAsync(s => s.CropSeasonId == env.CropSeasonId || s.CropSeasonId == envZeroSeasonal.CropSeasonId);
        Assert.Multiple(() =>
        {
            Assert.That(Convert.ToBase64String(freshEnvSeason.RowVersion), Is.EqualTo(env.CropSeasonRowVersion));
            Assert.That(plansExist, Is.False);
            Assert.That(stagesExist, Is.False);
        });
    }

    [Test]
    public async Task IT_CSN_013_ApplyCarePlan_EnforcesGuardPrecedenceIncludingUnappliedClosedSeason()
    {
        var (tokenA, _, _, _, ownerAId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (_, _, _, _, ownerBId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);

        var envB = await SeedEnvironmentAsync(ownerBId, seedSeason: true, applyCarePlan: false);
        var envApplied = await SeedEnvironmentAsync(ownerAId, seedSeason: true, applyCarePlan: true);
        var (tokClosed, _, envClosedUnapplied) = await CreateOwnedEnvironmentAsync(seedSeason: true, applyCarePlan: false);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenA);

        string closedMatchingRv;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var closedSeason = await db.CropSeasons.Include(s => s.Stages).SingleAsync(s => s.Id == envClosedUnapplied.CropSeasonId);
            var closeResult = closedSeason.CloseSeason(new DateOnly(2026, 12, 1), allTasksFinishedOrCancelled: true);
            Assert.That(closeResult.IsSuccess, Is.True);
            await db.SaveChangesAsync();
            closedMatchingRv = Convert.ToBase64String(closedSeason.RowVersion);
        }

        var staleToken = Convert.ToBase64String(_staleTokenBytes9);

        // (a) Foreign/missing season even with stale token -> 404 CropSeason.NotFound
        var respForeignWithStale = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{envB.CropSeasonId}/care-plan",
            new ApplySeasonalCarePlanRequest { RowVersion = staleToken });
        var respMissingWithStale = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{Guid.NewGuid()}/care-plan",
            new ApplySeasonalCarePlanRequest { RowVersion = staleToken });

        // (b) Owned applied season with stale token -> 409 Common.ConcurrencyConflict (stale preempts already-applied)
        var respAppliedStale = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{envApplied.CropSeasonId}/care-plan",
            new ApplySeasonalCarePlanRequest { RowVersion = staleToken });

        // (c) Owned applied season with fresh post-apply rowVersion -> 409 CropSeason.CarePlanAlreadyApplied
        var respReapply = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{envApplied.CropSeasonId}/care-plan",
            new ApplySeasonalCarePlanRequest { RowVersion = envApplied.CropSeasonRowVersion });

        // (d) Owned unapplied Closed season (CarePlan == null) with matching rowVersion -> 400 CropSeason.SeasonNotActive
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokClosed);
        var respClosed = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{envClosedUnapplied.CropSeasonId}/care-plan",
            new ApplySeasonalCarePlanRequest { RowVersion = closedMatchingRv });

        await AssertProblemDetailsAsync(respForeignWithStale, HttpStatusCode.NotFound, "CropSeason.NotFound");
        await AssertProblemDetailsAsync(respMissingWithStale, HttpStatusCode.NotFound, "CropSeason.NotFound");
        await AssertProblemDetailsAsync(respAppliedStale, HttpStatusCode.Conflict, "Common.ConcurrencyConflict");
        await AssertProblemDetailsAsync(respReapply, HttpStatusCode.Conflict, "CropSeason.CarePlanAlreadyApplied");
        await AssertProblemDetailsAsync(respClosed, HttpStatusCode.BadRequest, "CropSeason.SeasonNotActive");

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await verifyDb.SeasonalCarePlans.CountAsync(p => p.CropSeasonId == envClosedUnapplied.CropSeasonId), Is.EqualTo(0));
    }

    [Test]
    public async Task IT_CSN_014_ApplyCarePlan_ValidationAndModelBinding_ContrastsEmptyGuid400WithNonGuid404()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId, seedSeason: true, applyCarePlan: false);

        // Empty GUID route vs non-GUID route
        var respEmptyGuid = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{Guid.Empty}/care-plan",
            new ApplySeasonalCarePlanRequest { RowVersion = env.CropSeasonRowVersion });
        await AssertValidationProblemAsync(respEmptyGuid, "cropSeasonId", "CropSeason.Id.Required");

        var respNotGuid = await _client.PostAsJsonAsync(
            "/api/crop-seasons/not-a-guid/care-plan",
            new ApplySeasonalCarePlanRequest { RowVersion = env.CropSeasonRowVersion });
        await AssertProblemDetailsAsync(respNotGuid, HttpStatusCode.NotFound, "Common.EndpointNotFound");

        // Omitted / null / whitespace RowVersion -> CropSeason.RowVersion.Required
        var respRvOmitted = await PostRawJsonAsync(_client, $"/api/crop-seasons/{env.CropSeasonId}/care-plan", "{}");
        await AssertValidationProblemAsync(respRvOmitted, "rowVersion", "CropSeason.RowVersion.Required");

        var respRvBlank = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{env.CropSeasonId}/care-plan",
            new ApplySeasonalCarePlanRequest { RowVersion = "   " });
        await AssertValidationProblemAsync(respRvBlank, "rowVersion", "CropSeason.RowVersion.Required");

        // Invalid Base64 and non-8-byte Base64 -> 400 CropSeason.RowVersion.InvalidFormat
        var respBadBase64 = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{env.CropSeasonId}/care-plan",
            new ApplySeasonalCarePlanRequest { RowVersion = "not-base-64" });
        await AssertValidationProblemAsync(respBadBase64, "rowVersion", "CropSeason.RowVersion.InvalidFormat");

        var respShortBase64 = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{env.CropSeasonId}/care-plan",
            new ApplySeasonalCarePlanRequest { RowVersion = "AAAA" });
        await AssertValidationProblemAsync(respShortBase64, "rowVersion", "CropSeason.RowVersion.InvalidFormat");

        // Malformed / empty / null / type-mismatch JSON
        var respMalformed = await PostRawJsonAsync(_client, $"/api/crop-seasons/{env.CropSeasonId}/care-plan", "{ invalid_json }");
        await AssertValidationProblemAsync(respMalformed, string.Empty, "Common.InvalidJsonFormat");

        var respEmpty = await PostRawJsonAsync(_client, $"/api/crop-seasons/{env.CropSeasonId}/care-plan", string.Empty);
        await AssertValidationProblemAsync(respEmpty, string.Empty, "Common.InvalidInput");

        var respNull = await PostRawJsonAsync(_client, $"/api/crop-seasons/{env.CropSeasonId}/care-plan", "null");
        await AssertValidationProblemAsync(respNull, string.Empty, "Common.InvalidInput");

        var respOneTimeArray = await PostRawJsonAsync(_client, $"/api/crop-seasons/{env.CropSeasonId}/care-plan",
            $$"""{"rowVersion":"{{env.CropSeasonRowVersion}}","oneTimeDates":[]}""");
        await AssertModelBindingTypeMismatchAsync(respOneTimeArray, "oneTimeDates");

        var respRowVersionArray = await PostRawJsonAsync(_client, $"/api/crop-seasons/{env.CropSeasonId}/care-plan",
            """{"rowVersion":[]}""");
        await AssertModelBindingTypeMismatchAsync(respRowVersionArray, "rowVersion");

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await db.SeasonalCarePlans.CountAsync(p => p.CropSeasonId == env.CropSeasonId), Is.EqualTo(0));
    }

    [Test]
    public async Task IT_CSN_016_CreateAndApplyPrecommitFaults_Return500CommonUnexpectedErrorAndEnforceFailClosedUoW()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // 1. Precommit fault on POST /api/crop-seasons
        var envCreate = await SeedEnvironmentAsync(ownerId, seedSeason: false);
        _interceptor.ArmNextCommitFault();
        var createResp = await PostCreateCropSeasonAsync(envCreate, "Precommit Fault Create");
        await AssertProblemDetailsAsync(createResp, HttpStatusCode.InternalServerError, "Common.UnexpectedError");
        Assert.That(_interceptor.PrecommitFaultHitCount, Is.EqualTo(1));

        // 2. Precommit fault on POST /api/crop-seasons/{id}/care-plan
        var (tokApply, _, envApply) = await CreateOwnedEnvironmentAsync(seedSeason: true, applyCarePlan: false);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokApply);
        _interceptor.ArmNextCommitFault();
        var applyResp = await _client.PostAsJsonAsync(
            $"/api/crop-seasons/{envApply.CropSeasonId}/care-plan",
            new ApplySeasonalCarePlanRequest
            {
                RowVersion = envApply.CropSeasonRowVersion,
                OneTimeDates = new Dictionary<Guid, DateOnly> { [envApply.OneTimeActionId] = new DateOnly(2026, 11, 20) }
            });
        await AssertProblemDetailsAsync(applyResp, HttpStatusCode.InternalServerError, "Common.UnexpectedError");
        Assert.That(_interceptor.PrecommitFaultHitCount, Is.EqualTo(2));

        // 3. Verify complete rollback + fail-closed UnitOfWork guards
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        var createFaultSeasonCount = await db.CropSeasons.CountAsync(s => s.ZoneId == envCreate.ZoneId);
        var applyFaultSeason = await db.CropSeasons.AsNoTracking().SingleAsync(s => s.Id == envApply.CropSeasonId);
        var applyPlansCount = await db.SeasonalCarePlans.CountAsync(p => p.CropSeasonId == envApply.CropSeasonId);
        var applyStagesCount = await db.CropSeasonStages.CountAsync(s => s.CropSeasonId == envApply.CropSeasonId);
        var applyAudits = await db.ChangeHistories.AsNoTracking()
            .Where(h => h.EntityId == envApply.CropSeasonId)
            .ToListAsync();

        Assert.Multiple(() =>
        {
            Assert.That(createFaultSeasonCount, Is.EqualTo(0));
            Assert.That(Convert.ToBase64String(applyFaultSeason.RowVersion), Is.EqualTo(envApply.CropSeasonRowVersion));
            Assert.That(applyPlansCount, Is.EqualTo(0));
            Assert.That(applyStagesCount, Is.EqualTo(0));
            Assert.That(applyAudits.Any(h => h.Action == "Update"), Is.False);
        });

        // Fail-closed UoW invariants (external transaction & ambient TransactionScope)
        var trackedSeason = await db.CropSeasons
            .Include(s => s.BaselineLifecycle).ThenInclude(l => l!.Stages).ThenInclude(ls => ls.SeasonalStages).ThenInclude(ss => ss.CareActions)
            .SingleAsync(s => s.Id == envApply.CropSeasonId);
        var applyDomainResult = trackedSeason.ApplyCarePlan(
            new DateOnly(2026, 11, 15),
            new Dictionary<Guid, DateOnly> { [envApply.OneTimeActionId] = new DateOnly(2026, 11, 20) });
        Assert.That(applyDomainResult.IsSuccess, Is.True);
        db.SeasonalCarePlans.Add(applyDomainResult.Value);
        await db.CropSeasonStages.AddRangeAsync(trackedSeason.Stages);
        db.Entry(trackedSeason).Property(s => s.SeasonName).IsModified = true;

        await using (var externalTx = await db.Database.BeginTransactionAsync())
        {
            Assert.ThrowsAsync<InvalidOperationException>(() => uow.SaveChangesAsync());
            await externalTx.RollbackAsync();
        }

        // Unsupported root modification rejected
        db.Entry(trackedSeason).Property(s => s.EndDate).CurrentValue = new DateOnly(2027, 6, 1);
        db.Entry(trackedSeason).Property(s => s.EndDate).IsModified = true;
        Assert.ThrowsAsync<InvalidOperationException>(() => uow.SaveChangesAsync());
        db.Entry(trackedSeason).Property(s => s.EndDate).IsModified = false;

        // Ambient TransactionScope rejected
        using (new TransactionScope(TransactionScopeAsyncFlowOption.Enabled))
        {
            Assert.ThrowsAsync<InvalidOperationException>(() => uow.SaveChangesAsync());
        }
    }
}
