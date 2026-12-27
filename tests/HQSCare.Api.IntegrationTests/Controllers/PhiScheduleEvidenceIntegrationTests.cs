using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.CropSeasons.Contracts;
using HQSCare.Application.Features.PhiEvidence.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public sealed class PhiScheduleEvidenceIntegrationTests
{
    private const decimal PlannedDose = 2m;
    private const int LabelPhiDays = 7;
    private const string ApplicationUse = "Pest control";
    private const string ApplicationMethod = "Foliar spray";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    [Test]
    public async Task Phi5_AdjustmentRequiresVerifiedApplicationScopeAndLabelAtProposedDate()
    {
        await using var factory = new CustomWebApplicationFactory();
        using var registration = factory.CreateClient();
        var ownerLogin = await registration.CreateAndLoginUserAsync(factory, Roles.OrchardOwner);
        var reviewerLogin = await registration.CreateAndLoginUserAsync(factory, Roles.CooperativeRepresentative);
        using var owner = factory.CreateClient();
        using var reviewer = factory.CreateClient();
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerLogin.Token);
        reviewer.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", reviewerLogin.Token);

        var now = TimeProvider.System.GetUtcNow();
        var today = TimeProvider.System.GetVietnamToday();
        var original = today.AddDays(1);
        var boundary = original.AddDays(1);
        var harvest = boundary.AddDays(LabelPhiDays);
        var applied = today.AddDays(-8);
        var seeded = await SeedScheduleAsync(factory, ownerLogin.UserId, reviewerLogin.UserId, now, original, applied);
        var planUrl = $"/api/crop-seasons/{seeded.SeasonId}/care-plan";
        var adjustmentUrl = $"{planUrl}/adjustments";
        var evidenceUrl = $"/api/crop-seasons/{seeded.SeasonId}/phi-evidence";
        var before = await ReadAsync<SeasonalCarePlanDetailResponse>(owner, planUrl);
        Assert.That(before.ExpectedCares.Single(c => c.CareActionId == seeded.ActionId).ExpectedDate, Is.EqualTo(original));

        var request = new AdjustCarePlanRequest
        {
            CareActionId = seeded.ActionId,
            AdjustedRule = "Move pest control by one day",
            Reason = "Field access after rain",
            EffectiveDate = today,
            NewOneTimeDate = boundary,
            RowVersion = before.RowVersion
        };

        var plannedHarvest = await SubmitEvidenceAsync(owner, evidenceUrl, PhiEvidenceKind.PlannedHarvest, Evidence(harvest));
        await VerifyEvidenceAsync(reviewer, evidenceUrl, plannedHarvest);

        var labelContent = Evidence(applied) with
        {
            EndDate = boundary.AddDays(1),
            RegistrationCode = seeded.RegistrationCode,
            RegistrationVersion = "Edition 1",
            ApplicationUse = ApplicationUse,
            ApplicationMethod = ApplicationMethod,
            MinimumDose = PlannedDose,
            MaximumDose = PlannedDose,
            DoseUnit = seeded.StockUnit,
            PreHarvestIntervalDays = LabelPhiDays,
            ReEntryApplies = false
        };
        var label = await SubmitEvidenceAsync(owner, evidenceUrl, PhiEvidenceKind.LabelBasis, labelContent, seeded.ProductId);
        label = await VerifyEvidenceAsync(reviewer, evidenceUrl, label);

        await RejectAdjustmentAsync(owner, adjustmentUrl, request, CropSeasonErrors.PhiEvidenceInsufficient.Code,
            "Verified sources outside the action, season, zone, variety, product or planned quantity");

        var applicationContent = Evidence(applied) with
        {
            LabelEvidenceRevisionId = label.RevisionId,
            ApplicationUse = ApplicationUse.ToLowerInvariant(),
            ApplicationMethod = ApplicationMethod.ToLowerInvariant(),
            Dose = PlannedDose,
            DoseUnit = $"{seeded.StockUnit}/HA"
        };
        var application = await SubmitEvidenceAsync(owner, evidenceUrl, PhiEvidenceKind.Application, applicationContent,
            seeded.ProductId, seeded.ResourceId);
        application = await VerifyEvidenceAsync(reviewer, evidenceUrl, application);
        await RejectAdjustmentAsync(owner, adjustmentUrl, request, CropSeasonErrors.PhiEvidenceInsufficient.Code,
            "Same numerical dose in a different unit from the stock");

        applicationContent = applicationContent with { DoseUnit = seeded.StockUnit, Dose = PlannedDose + 1m };
        application = await ReplaceEvidenceAsync(owner, evidenceUrl, application, applicationContent);
        application = await VerifyEvidenceAsync(reviewer, evidenceUrl, application);
        await RejectAdjustmentAsync(owner, adjustmentUrl, request, CropSeasonErrors.PhiEvidenceInsufficient.Code,
            "Application dose differs from the verified task's actual material quantity");

        applicationContent = applicationContent with { Dose = PlannedDose };
        application = await ReplaceEvidenceAsync(owner, evidenceUrl, application, applicationContent);
        application = await VerifyEvidenceAsync(reviewer, evidenceUrl, application);
        application = await ReplaceEvidenceAsync(owner, evidenceUrl, application, applicationContent);
        await RejectAdjustmentAsync(owner, adjustmentUrl, request, CropSeasonErrors.PhiEvidenceInsufficient.Code,
            "A superseded verified application cannot replace the current pending revision");
        await VerifyEvidenceAsync(reviewer, evidenceUrl, application);

        (string Scenario, PhiEvidenceInput Content)[] wrongLabels =
        [
            ("Same numerical dose in a different label unit", labelContent with { DoseUnit = $"{seeded.StockUnit}/HA" }),
            ("Different use on label", labelContent with { ApplicationUse = "Disease control" }),
            ("Different method on label", labelContent with { ApplicationMethod = "Soil drench" }),
            ("Dose above label range", labelContent with { MinimumDose = 1m, MaximumDose = 1.9m }),
            ("Dose below label range", labelContent with { MinimumDose = 2.1m, MaximumDose = 3m }),
            ("Label expired before proposed use", labelContent with { EndDate = boundary.AddDays(-1) }),
            ("Label effective after proposed use", labelContent with { Date = boundary.AddDays(1) })
        ];
        foreach (var (scenario, content) in wrongLabels)
        {
            label = await ReplaceEvidenceAsync(owner, evidenceUrl, label, content);
            label = await VerifyEvidenceAsync(reviewer, evidenceUrl, label);
            await RejectAdjustmentAsync(owner, adjustmentUrl, request, CropSeasonErrors.PhiEvidenceInsufficient.Code, scenario);
        }

        label = await ReplaceEvidenceAsync(owner, evidenceUrl, label, labelContent with { Date = boundary });
        await VerifyEvidenceAsync(reviewer, evidenceUrl, label);
        await RejectAdjustmentAsync(owner, adjustmentUrl, request with { NewOneTimeDate = boundary.AddDays(1) },
            CropSeasonErrors.PhiShorteningForbidden.Code, "One day less than the interval on the verified label");

        var afterDenials = await ReadAsync<SeasonalCarePlanDetailResponse>(owner, planUrl);
        var deniedHistory = await ReadAsync<PagedAdjustmentsResponse>(owner, adjustmentUrl);
        Assert.Multiple(() =>
        {
            Assert.That(afterDenials.RowVersion, Is.EqualTo(before.RowVersion));
            Assert.That(afterDenials.ExpectedCares.Single(c => c.CareActionId == seeded.ActionId).ExpectedDate, Is.EqualTo(original));
            Assert.That(deniedHistory.Items, Is.Empty);
        });

        using var allowed = await owner.PostAsJsonAsync(adjustmentUrl, request, JsonOptions);
        var adjustment = await ReadResponseAsync<AdjustCarePlanResponse>(allowed, HttpStatusCode.OK);
        var updated = await ReadAsync<SeasonalCarePlanDetailResponse>(owner, planUrl);
        var recorded = (await ReadAsync<PagedAdjustmentsResponse>(owner, adjustmentUrl)).Items.Single();
        Assert.Multiple(() =>
        {
            Assert.That(adjustment.AppliedExpectedDate, Is.EqualTo(boundary));
            Assert.That(adjustment.PhiDecision.CanSubmit, Is.True);
            Assert.That(adjustment.PhiDecision.ReasonCodes, Is.Empty);
            Assert.That(updated.ExpectedCares.Single(c => c.CareActionId == seeded.ActionId).ExpectedDate, Is.EqualTo(boundary));
            Assert.That(recorded.AdjustmentId, Is.EqualTo(adjustment.AdjustmentId));
            Assert.That(recorded.AppliedExpectedDate, Is.EqualTo(boundary));
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Rf26_LinkedRoutine_WhenMovedLaterWithoutEvidence_DeniesBeforeMutation(bool replaceCancelledTask)
    {
        await using var factory = new CustomWebApplicationFactory();
        using var owner = factory.CreateClient();
        var ownerLogin = await owner.CreateAndLoginUserAsync(factory, Roles.OrchardOwner);
        var reviewer = await owner.CreateAndLoginUserAsync(factory, Roles.CooperativeRepresentative);
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerLogin.Token);
        var now = TimeProvider.System.GetUtcNow();
        var today = now.ToVietnamDate();
        var original = today.AddDays(1);
        var fixture = await SeedScheduleAsync(factory, ownerLogin.UserId, reviewer.UserId, now, original, today.AddDays(-8));
        var task = await SeedRf26ScheduledAsync(factory, fixture, original, replaceCancelledTask);
        var proposed = original.AddDays(1);

        using var response = replaceCancelledTask
            ? await owner.PostAsJsonAsync("/api/care-tasks", new
            {
                cropSeasonId = fixture.SeasonId,
                cropSeasonStageId = task.StageId,
                expectedCareId = task.ExpectedCareId,
                targetScope = CareTaskTargetScope.Zone,
                targetZoneId = task.ZoneId,
                executionDate = proposed,
                executionMethod = CareTaskExecutionMethod.Personal
            }, JsonOptions)
            : await owner.PatchAsJsonAsync($"/api/care-tasks/{task.Id}/reschedule",
                new { newExecutionDate = proposed, task.RowVersion, reason = "Later field access" }, JsonOptions);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var stored = await db.CareTasks.AsNoTracking().SingleAsync(item => item.Id == task.Id);
        var count = await db.CareTasks.AsNoTracking().CountAsync(item => item.ExpectedCareId == task.ExpectedCareId);
        var problem = await ReadResponseAsync<JsonElement>(response, HttpStatusCode.Conflict);
        Assert.Multiple(() =>
        {
            Assert.That(problem.GetProperty("errorCode").GetString(), Is.EqualTo(CropSeasonErrors.PhiEvidenceInsufficient.Code));
            Assert.That(stored.ExecutionDate, Is.EqualTo(original));
            Assert.That(stored.RowVersion, Is.EqualTo(Convert.FromBase64String(task.RowVersion)));
            Assert.That(count, Is.EqualTo(task.ExpectedTaskCount));
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Rf26_LinkedRoutine_UsesExpectedDateAndEarlierCancelledDate(bool previouslyCancelled)
    {
        await using var factory = new CustomWebApplicationFactory();
        using var owner = factory.CreateClient();
        var ownerLogin = await owner.CreateAndLoginUserAsync(factory, Roles.OrchardOwner);
        var reviewer = await owner.CreateAndLoginUserAsync(factory, Roles.CooperativeRepresentative);
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerLogin.Token);
        var now = TimeProvider.System.GetUtcNow();
        var today = now.ToVietnamDate();
        var original = today.AddDays(2);
        var fixture = await SeedScheduleAsync(factory, ownerLogin.UserId, reviewer.UserId, now, original, today.AddDays(-8));
        var cancelled = previouslyCancelled
            ? await SeedRf26ScheduledAsync(factory, fixture, original.AddDays(-1), true)
            : null;

        Guid expectedCareId;
        Guid stageId;
        Guid zoneId;
        int taskCount;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var expected = await db.ExpectedCares.AsNoTracking().SingleAsync(care => care.CareActionId == fixture.ActionId);
            expectedCareId = expected.Id;
            stageId = expected.CropSeasonStageId;
            zoneId = await db.CropSeasons.Where(season => season.Id == fixture.SeasonId).Select(season => season.ZoneId).SingleAsync();
            taskCount = await db.CareTasks.CountAsync(task => task.ExpectedCareId == expectedCareId);
        }

        var proposed = previouslyCancelled ? original : original.AddDays(1);
        using var response = await owner.PostAsJsonAsync("/api/care-tasks", new
        {
            cropSeasonId = fixture.SeasonId,
            cropSeasonStageId = stageId,
            expectedCareId,
            targetScope = CareTaskTargetScope.Zone,
            targetZoneId = zoneId,
            executionDate = proposed,
            executionMethod = CareTaskExecutionMethod.Personal
        }, JsonOptions);

        var problem = await ReadResponseAsync<JsonElement>(response, HttpStatusCode.Conflict);
        using var verifyScope = factory.Services.CreateScope();
        var verifiedDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var actualCount = await verifiedDb.CareTasks.CountAsync(task => task.ExpectedCareId == expectedCareId);
        var denialCount = await verifiedDb.ChangeHistories.CountAsync(item => item.EntityId == fixture.SeasonId
            && item.ChangedFields == "PhiDecision" && item.Reason == CropSeasonErrors.PhiEvidenceInsufficient.Code);
        Assert.Multiple(() =>
        {
            Assert.That(problem.GetProperty("errorCode").GetString(), Is.EqualTo(CropSeasonErrors.PhiEvidenceInsufficient.Code));
            Assert.That(actualCount, Is.EqualTo(taskCount));
            Assert.That(denialCount, Is.EqualTo(1));
        });
        if (cancelled is not null)
        {
            var prior = await verifiedDb.CareTasks.AsNoTracking().SingleAsync(task => task.Id == cancelled.Id);
            Assert.Multiple(() =>
            {
                Assert.That(prior.Status, Is.EqualTo(CareTaskStatus.Cancelled));
                Assert.That(prior.ExecutionDate, Is.EqualTo(original.AddDays(-1)));
                Assert.That(prior.RowVersion, Is.EqualTo(Convert.FromBase64String(cancelled.RowVersion)));
            });
        }
    }

    [Test]
    public async Task Rf26_PendingScheduleWithoutProof_KeepsDateAndTokenUntilValidSchedule()
    {
        await using var factory = new CustomWebApplicationFactory();
        using var owner = factory.CreateClient();
        var ownerLogin = await owner.CreateAndLoginUserAsync(factory, Roles.OrchardOwner);
        var reviewer = await owner.CreateAndLoginUserAsync(factory, Roles.CooperativeRepresentative);
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerLogin.Token);
        var now = TimeProvider.System.GetUtcNow();
        var today = now.ToVietnamDate();
        var original = today.AddDays(2);
        var fixture = await SeedScheduleAsync(factory, ownerLogin.UserId, reviewer.UserId, now, original, today.AddDays(-8));

        Guid zoneId;
        Guid id;
        string rowVersion;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var season = await db.CropSeasons.Include(item => item.Zone).Include(item => item.Stages)
                .ThenInclude(stage => stage.ExpectedCares).SingleAsync(item => item.Id == fixture.SeasonId);
            var stage = season.Stages.Single();
            var care = stage.ExpectedCares.Single(item => item.CareActionId == fixture.ActionId);
            var pending = Require(CareTask.CreatePendingScheduling(season.Zone!.MemberOrchardId, season.Id, stage, care));
            db.CareTasks.Add(pending);
            await db.SaveChangesAsync();
            zoneId = season.ZoneId;
            id = pending.Id;
            rowVersion = Convert.ToBase64String(pending.RowVersion);
        }

        using var denied = await ScheduleAsync(original.AddDays(1));
        var problem = await ReadResponseAsync<JsonElement>(denied, HttpStatusCode.Conflict);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var unchanged = await db.CareTasks.AsNoTracking().SingleAsync(task => task.Id == id);
            var audit = await db.ChangeHistories.CountAsync(item => item.EntityId == fixture.SeasonId
                && item.ChangedFields == "PhiDecision" && item.Reason == CropSeasonErrors.PhiEvidenceInsufficient.Code);
            Assert.Multiple(() =>
            {
                Assert.That(problem.GetProperty("errorCode").GetString(), Is.EqualTo(CropSeasonErrors.PhiEvidenceInsufficient.Code));
                Assert.That(unchanged.Status, Is.EqualTo(CareTaskStatus.PendingScheduling));
                Assert.That(unchanged.ExecutionDate, Is.Null);
                Assert.That(unchanged.RowVersion, Is.EqualTo(Convert.FromBase64String(rowVersion)));
                Assert.That(audit, Is.EqualTo(1));
            });
        }

        using var allowed = await ScheduleAsync(original);
        await ReadResponseAsync<JsonElement>(allowed, HttpStatusCode.OK);
        using var verifyScope = factory.Services.CreateScope();
        var verifiedDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var scheduled = await verifiedDb.CareTasks.AsNoTracking().SingleAsync(task => task.Id == id);
        Assert.Multiple(() =>
        {
            Assert.That(scheduled.Status, Is.EqualTo(CareTaskStatus.Scheduled));
            Assert.That(scheduled.ExecutionDate, Is.EqualTo(original));
            Assert.That(scheduled.RowVersion, Is.Not.EqualTo(Convert.FromBase64String(rowVersion)));
        });

        using var replay = await ScheduleAsync(original);
        var stale = await ReadResponseAsync<JsonElement>(replay, HttpStatusCode.Conflict);
        var resources = await verifiedDb.TaskResources.AsNoTracking().Where(resource => resource.CareTaskId == id).ToListAsync();
        Assert.That(resources, Has.Count.EqualTo(1));
        Assert.Multiple(() =>
        {
            Assert.That(stale.GetProperty("errorCode").GetString(), Is.EqualTo(CommonErrors.ConcurrencyConflict.Code));
            Assert.That(resources[0].PlannedQuantity, Is.EqualTo(PlannedDose));
            Assert.That(resources[0].ReservedQuantity, Is.EqualTo(PlannedDose));
        });

        Task<HttpResponseMessage> ScheduleAsync(DateOnly executionDate)
            => owner.PutAsJsonAsync($"/api/care-tasks/{id}/schedule", new
            {
                targetScope = CareTaskTargetScope.Zone,
                targetZoneId = zoneId,
                executionDate,
                executionMethod = CareTaskExecutionMethod.Personal,
                rowVersion
            }, JsonOptions);
    }

    private static async Task<Rf26Task> SeedRf26ScheduledAsync(CustomWebApplicationFactory factory, SeededSchedule fixture,
        DateOnly original, bool cancelled)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var season = await db.CropSeasons.Include(item => item.Zone).Include(item => item.Stages)
            .ThenInclude(stage => stage.ExpectedCares).SingleAsync(item => item.Id == fixture.SeasonId);
        var stage = season.Stages.Single();
        var expected = stage.ExpectedCares.Single(item => item.CareActionId == fixture.ActionId);
        var zone = season.Zone!;
        var currentDate = expected.ExpectedDate;
        var tolerance = expected.DueWindowEnd.DayNumber - expected.DueWindowStart.DayNumber;
        // A cancelled task can precede the obligation's current window.
        if (cancelled && original < expected.DueWindowStart)
        {
            expected.UpdateDate(original, tolerance);
        }
        var task = Require(CareTask.CreateRoutine(zone.MemberOrchardId, season.Id, stage.Id, CareTaskTargetScope.Zone,
            original, cropSeason: season, cropSeasonStage: stage, expectedCareId: expected.Id, expectedCare: expected,
            targetZoneId: zone.Id, targetZone: zone));
        if (cancelled)
        {
            RequireSuccess(task.Cancel("Cancelled to arrange a replacement", TimeProvider.System.GetUtcNow()));
            expected.UpdateDate(currentDate, tolerance);
        }

        db.CareTasks.Add(task);
        await db.SaveChangesAsync();
        var count = await db.CareTasks.CountAsync(item => item.ExpectedCareId == expected.Id);
        return new Rf26Task(task.Id, zone.Id, stage.Id, expected.Id, Convert.ToBase64String(task.RowVersion), count);
    }

    private sealed record Rf26Task(Guid Id, Guid ZoneId, Guid StageId, Guid ExpectedCareId, string RowVersion, int ExpectedTaskCount);

    [TestCase(false)]
    [TestCase(true)]
    public async Task Rf27_CreateUnlinkedRoutine_RequiresSeasonZone(bool otherZone)
    {
        await using var factory = new CustomWebApplicationFactory();
        using var owner = factory.CreateClient();
        var ownerLogin = await owner.CreateAndLoginUserAsync(factory, Roles.OrchardOwner);
        var reviewer = await owner.CreateAndLoginUserAsync(factory, Roles.CooperativeRepresentative);
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerLogin.Token);

        var now = TimeProvider.System.GetUtcNow();
        var today = now.ToVietnamDate();
        var fixture = await SeedScheduleAsync(factory, ownerLogin.UserId, reviewer.UserId, now, today.AddDays(1), today.AddDays(-8));
        Guid stageId;
        Guid zoneId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var season = await db.CropSeasons.AsNoTracking().Include(item => item.Zone).Include(item => item.Stages)
                .SingleAsync(item => item.Id == fixture.SeasonId);
            stageId = season.Stages.Single().Id;
            zoneId = otherZone
                ? await db.Zones.Where(item => item.MemberOrchardId == season.Zone!.MemberOrchardId && item.Id != season.ZoneId)
                    .Select(item => item.Id).SingleAsync()
                : season.ZoneId;
        }

        using var response = await owner.PostAsJsonAsync("/api/care-tasks", new
        {
            cropSeasonId = fixture.SeasonId,
            cropSeasonStageId = stageId,
            targetScope = CareTaskTargetScope.Zone,
            targetZoneId = zoneId,
            executionDate = today.AddDays(1),
            executionMethod = CareTaskExecutionMethod.Personal
        }, JsonOptions);
        using var verifyScope = factory.Services.CreateScope();
        var verifiedDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var matching = await verifiedDb.CareTasks.AsNoTracking().CountAsync(task => task.CropSeasonId == fixture.SeasonId
            && task.CropSeasonStageId == stageId && task.ExpectedCareId == null && task.TargetZoneId == zoneId);
        Assert.That(matching, Is.EqualTo(otherZone ? 0 : 1));
        var result = await ReadResponseAsync<JsonElement>(response, otherZone ? HttpStatusCode.BadRequest : HttpStatusCode.Created);
        if (otherZone)
        {
            Assert.That(result.GetProperty("errorCode").GetString(), Is.EqualTo(CareTaskErrors.CrossOrchardTarget.Code));
        }
    }

    [TestCase(CareTaskTargetScope.Zone)]
    [TestCase(CareTaskTargetScope.Row)]
    [TestCase(CareTaskTargetScope.Plant)]
    [TestCase(CareTaskTargetScope.SpecificPlants)]
    public async Task Rf27_RoutineAndPending_AcceptOnlySeasonZoneForEveryScope(CareTaskTargetScope targetScope)
    {
        await using var factory = new CustomWebApplicationFactory();
        using var owner = factory.CreateClient();
        var ownerLogin = await owner.CreateAndLoginUserAsync(factory, Roles.OrchardOwner);
        var foreign = await owner.CreateAndLoginUserAsync(factory, Roles.OrchardOwner);
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerLogin.Token);
        var today = TimeProvider.System.GetVietnamToday();

        Guid seasonId;
        Guid stageId;
        Guid pendingId;
        string pendingVersion;
        (Guid ZoneId, Guid RowId, Guid PlantId) own, other, hidden;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var seed = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(
                db, ownerLogin.UserId, "Routine targets", CareEnforcementLevel.Mandatory);
            var foreignSeed = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, foreign.UserId, "Foreign targets");
            var otherZone = Zone.Create(seed.Orchard.Id, "Different section",
                MonitoringReportingTestHelpers.CreatePolygon(106.3, 10.3, 106.4, 10.4));
            db.Zones.Add(otherZone);
            db.Entry(otherZone).SetLegacyCatalogCode("ZoneCode", $"RZ{Guid.NewGuid().ToString("N")[..8]}");
            own = AddTarget(seed.Zone.Id, 106.12, 10.12);
            other = AddTarget(otherZone.Id, 106.32, 10.32);
            hidden = AddTarget(foreignSeed.Zone.Id, 106.12, 10.12);
            seasonId = seed.Season.Id;
            var stage = seed.Season.Stages.Single();
            stageId = stage.Id;
            var expected = stage.ExpectedCares.Single();
            expected.UpdateDate(today.AddDays(1), seed.CareAction.AllowedToleranceDays);
            var pending = Require(CareTask.CreatePendingScheduling(seed.Orchard.Id, seasonId, stage, expected));
            db.CareTasks.Add(pending);
            await db.SaveChangesAsync();
            pendingId = pending.Id;
            pendingVersion = Convert.ToBase64String(pending.RowVersion);

            (Guid ZoneId, Guid RowId, Guid PlantId) AddTarget(Guid zoneId, double x, double y)
            {
                var geometry = new NetTopologySuite.Geometries.GeometryFactory(new NetTopologySuite.Geometries.PrecisionModel(), 4326);
                var point = new NetTopologySuite.Geometries.Coordinate(x, y);
                var line = geometry.CreateLineString([point, new NetTopologySuite.Geometries.Coordinate(x + 0.01, y + 0.01)]);
                var row = PlantingRow.Create(zoneId, "First row", line);
                var position = PlantPosition.Create(row.Id, 1, geometry.CreatePoint(point));
                var plant = Require(Plant.Create(position.Id, seed.Variety.Id, today.AddDays(-60), today));
                db.AddRange(row, position, plant);
                db.Entry(row).SetLegacyCatalogCode("RowCode", $"RR{Guid.NewGuid().ToString("N")[..8]}");
                return (zoneId, row.Id, plant.Id);
            }
        }

        var foreignCode = targetScope switch
        {
            CareTaskTargetScope.Zone => ZoneErrors.NotFound(hidden.ZoneId).Code,
            CareTaskTargetScope.Row => PlantingRowErrors.NotFound(hidden.RowId).Code,
            _ => PlantErrors.NotFound(hidden.PlantId).Code
        };

        foreach (var isPending in new[] { false, true })
        {
            using var wrong = await SubmitAsync(isPending, other);
            var wrongProblem = await ReadResponseAsync<JsonElement>(wrong, HttpStatusCode.BadRequest, targetScope.ToString());
            Assert.That(wrongProblem.GetProperty("errorCode").GetString(), Is.EqualTo(CareTaskErrors.CrossOrchardTarget.Code));

            using var unauthorized = await SubmitAsync(isPending, hidden);
            var hiddenProblem = await ReadResponseAsync<JsonElement>(unauthorized, HttpStatusCode.NotFound, targetScope.ToString());
            Assert.That(hiddenProblem.GetProperty("errorCode").GetString(), Is.EqualTo(foreignCode));

            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var rejectedTasks = await db.CareTasks.AsNoTracking().Where(task => task.CropSeasonId == seasonId).ToListAsync();
                var pending = rejectedTasks.Single(task => task.Id == pendingId);
                Assert.Multiple(() =>
                {
                    Assert.That(rejectedTasks, Has.Count.EqualTo(isPending ? 2 : 1));
                    Assert.That(pending.Status, Is.EqualTo(CareTaskStatus.PendingScheduling));
                    Assert.That(pending.RowVersion, Is.EqualTo(Convert.FromBase64String(pendingVersion)));
                });
            }

            using var allowed = await SubmitAsync(isPending, own);
            await ReadResponseAsync<JsonElement>(allowed, isPending ? HttpStatusCode.OK : HttpStatusCode.Created);
        }

        using var verifyScope = factory.Services.CreateScope();
        var verifiedDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persisted = await verifiedDb.CareTasks.AsNoTracking().Where(task => task.CropSeasonId == seasonId).ToListAsync();
        Assert.Multiple(() =>
        {
            Assert.That(persisted, Has.Count.EqualTo(2));
            Assert.That(persisted.All(task => task.Status == CareTaskStatus.Scheduled && task.TargetScope == targetScope), Is.True);
            Assert.That(persisted.Single(task => task.Id == pendingId).RowVersion, Is.Not.EqualTo(Convert.FromBase64String(pendingVersion)));
        });

        var persistedIds = persisted.Select(task => task.Id).ToList();
        var storedTargets = await verifiedDb.CareTaskPlants.AsNoTracking()
            .Where(target => persistedIds.Contains(target.CareTaskId))
            .Select(target => target.PlantId).ToListAsync();
        Guid[] expectedTargets = targetScope == CareTaskTargetScope.SpecificPlants ? [own.PlantId, own.PlantId] : [];
        Assert.That(storedTargets, Is.EquivalentTo(expectedTargets));

        Task<HttpResponseMessage> SubmitAsync(bool isPending, (Guid ZoneId, Guid RowId, Guid PlantId) target)
        {
            var list = targetScope == CareTaskTargetScope.SpecificPlants;
            Guid? targetZoneId = list ? own.ZoneId : null;
            if (targetScope == CareTaskTargetScope.Zone)
            {
                targetZoneId = target.ZoneId;
            }

            var body = new
            {
                cropSeasonId = seasonId,
                cropSeasonStageId = stageId,
                rowVersion = isPending ? pendingVersion : null,
                targetScope,
                targetZoneId,
                targetRowId = targetScope == CareTaskTargetScope.Row ? target.RowId : (Guid?)null,
                targetPlantId = targetScope == CareTaskTargetScope.Plant ? target.PlantId : (Guid?)null,
                specificPlantIds = list ? new[] { target.PlantId } : null,
                executionDate = today.AddDays(1),
                executionMethod = CareTaskExecutionMethod.Personal
            };
            return isPending
                ? owner.PutAsJsonAsync($"/api/care-tasks/{pendingId}/schedule", body, JsonOptions)
                : owner.PostAsJsonAsync("/api/care-tasks", body, JsonOptions);
        }
    }

    private static async Task<SeededSchedule> SeedScheduleAsync(CustomWebApplicationFactory factory, Guid ownerId, Guid reviewerId,
        DateTimeOffset now, DateOnly original, DateOnly applied)
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var orchard = MemberOrchard.Create($"PHI orchard {suffix}", "Test address", ownerId: ownerId);
        var zone = Zone.Create(orchard.Id, $"PHI zone {suffix}", MonitoringReportingTestHelpers.CreatePolygon(106.1, 10.1, 106.2, 10.2));
        var otherZone = Zone.Create(orchard.Id, $"Other PHI zone {suffix}", MonitoringReportingTestHelpers.CreatePolygon(106.3, 10.3, 106.4, 10.4));
        var fruit = FruitType.Create($"PHI fruit {suffix}");
        var variety = Variety.Create(fruit.Id, "PHI variety");
        var otherVariety = Variety.Create(fruit.Id, "Other PHI variety");
        var unit = Unit.Create($"PHI-{suffix}", $"Stock unit {suffix}");
        var registrationCode = $"REG-{suffix}";
        var product = InputProduct.Create($"Pesticide {suffix}", "Pesticide", "Bottle",
            registrationCode: registrationCode, preHarvestIntervalDays: 3);
        var otherProduct = InputProduct.Create($"Other pesticide {suffix}", "Pesticide", "Bottle",
            registrationCode: $"OTHER-{suffix}", preHarvestIntervalDays: 3);
        var inventory = Require(InventoryItem.CreateConsumableMaterial(orchard.Id, $"Stock {suffix}", unit.Id, inputProductId: product.Id));
        RequireSuccess(inventory.RecordStockReceipt(100m, 1m, now.AddDays(-20)));

        await db.AddRangeAsync([orchard, zone, otherZone, fruit, variety, otherVariety, unit, product, otherProduct, inventory], ct);
        db.Entry(orchard).SetLegacyCatalogCode("OrchardCode", $"PO{suffix}");
        db.Entry(zone).SetLegacyCatalogCode("ZoneCode", $"PZ{suffix}");
        db.Entry(otherZone).SetLegacyCatalogCode("ZoneCode", $"QZ{suffix}");
        db.Entry(fruit).SetLegacyCatalogCode("Code", $"PF{suffix}");
        db.Entry(variety).SetLegacyCatalogCode("Code", $"PV{suffix}");
        db.Entry(otherVariety).SetLegacyCatalogCode("Code", $"QV{suffix}");

        var start = applied.AddDays(-10);
        var lifecycle = Require(VarietyLifecycle.Create(orchard.Id, variety.Id, start));
        var stage = Require(lifecycle.AddLifecycleStage(1, "Production"));
        var seasonal = Require(stage.AddSeasonalStage(1, "Fruit development"));
        var action = Require(seasonal.AddCareAction("Schedule spray", CareActionRecurrence.OneTime, null, "Pest control milestone",
            defaultInputProductId: product.Id, defaultQuantity: PlannedDose, defaultInputProduct: product,
            enforcementLevel: CareEnforcementLevel.Mandatory, vietGapCriterionCode: "TCVN-3.2.2.1", allowedToleranceDays: 2,
            preHarvestCutoffDays: 3));
        action.PinProductBasis(product);
        var otherAction = Require(seasonal.AddCareAction("Other spray", CareActionRecurrence.OneTime, null, "Other milestone"));
        var season = Require(CropSeason.Create(zone.Id, variety.Id, stage.Id, lifecycle.Id, seasonal.Id, $"PHI schedule {suffix}",
            start, original.AddDays(30), baselineLifecycle: lifecycle, zone: zone));
        var otherSeason = Require(CropSeason.Create(otherZone.Id, variety.Id, stage.Id, lifecycle.Id, seasonal.Id, $"Other schedule {suffix}",
            start, original.AddDays(30), baselineLifecycle: lifecycle, zone: otherZone));
        // Seed the past application in its own valid window before moving to the schedule under test.
        var dates = new Dictionary<Guid, DateOnly> { [action.Id] = applied, [otherAction.Id] = applied };
        Require(season.ApplyCarePlan(lifecycle, start, dates));
        await db.AddRangeAsync([lifecycle, season, otherSeason], ct);

        var taskStage = season.Stages.Single();
        var expected = taskStage.ExpectedCares.Single(c => c.CareActionId == action.Id);
        var otherExpected = taskStage.ExpectedCares.Single(c => c.CareActionId == otherAction.Id);
        var taskTime = now.AddDays(-8);
        var resourceId = AddVerifiedResource(db, ownerId, orchard, zone, season, taskStage, expected, inventory, applied, taskTime, PlannedDose);

        var applicationContent = new PhiEvidenceContent(applied, null, "Historical field log", "Signed spray entry",
            "Historical import", null, null, null, ApplicationUse, ApplicationMethod, PlannedDose, null, null, unit.Code, null, null);

        // Imported records can retain valid foreign keys without matching the action's evidence scope.
        AddHistoricalApplication(season.Id, zone.Id, variety.Id, product.Id, otherExpected, PlannedDose);
        AddHistoricalApplication(otherSeason.Id, zone.Id, variety.Id, product.Id, expected, PlannedDose);
        AddHistoricalApplication(season.Id, otherZone.Id, variety.Id, product.Id, expected, PlannedDose);
        AddHistoricalApplication(season.Id, zone.Id, otherVariety.Id, product.Id, expected, PlannedDose);
        AddHistoricalApplication(season.Id, zone.Id, variety.Id, otherProduct.Id, expected, PlannedDose);
        AddHistoricalApplication(season.Id, zone.Id, variety.Id, product.Id, expected, PlannedDose + 1m);

        expected.UpdateDate(original, action.AllowedToleranceDays);
        otherExpected.UpdateDate(original, otherAction.AllowedToleranceDays);
        await db.SaveChangesAsync(ct);
        return new SeededSchedule(season.Id, action.Id, product.Id, resourceId, unit.Code, registrationCode);

        void AddHistoricalApplication(Guid seasonId, Guid zoneId, Guid varietyId, Guid productId, ExpectedCare care, decimal plannedQuantity)
        {
            var historicalResource = AddVerifiedResource(db, ownerId, orchard, zone, season, taskStage, care, inventory, applied, taskTime, plannedQuantity);
            var source = PhiEvidenceDocument.Create(seasonId, zoneId, varietyId, PhiEvidenceKind.Application, null, productId, historicalResource);
            var revision = source.Submit(applicationContent, ownerId, now);
            RequireSuccess(source.Review(revision, true, "Checked the historical field log", reviewerId, now));
            db.AddRange(source, revision);
        }
    }

    private static Guid AddVerifiedResource(ApplicationDbContext db, Guid ownerId, MemberOrchard orchard, Zone zone,
        CropSeason season, CropSeasonStage stage, ExpectedCare expected, InventoryItem inventory,
        DateOnly applied, DateTimeOffset taskTime, decimal plannedQuantity)
    {
        var task = Require(CareTask.CreateRoutine(orchard.Id, season.Id, stage.Id, CareTaskTargetScope.Zone, applied,
            cropSeason: season, cropSeasonStage: stage, expectedCareId: expected.Id, expectedCare: expected, targetZoneId: zone.Id, targetZone: zone));
        RequireSuccess(task.AddPlannedResource(inventory, plannedQuantity, taskTime));
        RequireSuccess(task.Start(taskTime));
        RequireSuccess(task.ReportCompletion(taskTime.AddMinutes(15), [Guid.NewGuid()]));
        RequireSuccess(task.Verify(ownerId, ownerId, taskTime.AddMinutes(30),
            [TaskResourceVerificationInput.ForMaterial(inventory, PlannedDose)]));
        db.CareTasks.Add(task);
        return task.Resources.Single().Id;
    }

    private static PhiEvidenceInput Evidence(DateOnly date) => new(date, null, "Signed field record", "Checked source document",
        "Confirm schedule evidence", null, null, null, null, null, null, null, null, null, null, null, null);

    private static async Task<PhiEvidenceMutationResponse> SubmitEvidenceAsync(HttpClient owner, string url, PhiEvidenceKind kind,
        PhiEvidenceInput content, Guid? inputProductId = null, Guid? taskResourceId = null)
    {
        using var response = await owner.PostAsJsonAsync(url, new { kind, content, inputProductId, taskResourceId }, JsonOptions);
        return await ReadResponseAsync<PhiEvidenceMutationResponse>(response, HttpStatusCode.Created);
    }

    private static async Task<PhiEvidenceMutationResponse> ReplaceEvidenceAsync(HttpClient owner, string url, PhiEvidenceMutationResponse current,
        PhiEvidenceInput content)
    {
        using var response = await owner.PutAsJsonAsync($"{url}/{current.Id}", new { current.RowVersion, content }, JsonOptions);
        return await ReadResponseAsync<PhiEvidenceMutationResponse>(response, HttpStatusCode.OK);
    }

    private static async Task<PhiEvidenceMutationResponse> VerifyEvidenceAsync(HttpClient reviewer, string url, PhiEvidenceMutationResponse current)
    {
        using var response = await reviewer.PostAsJsonAsync($"{url}/{current.Id}/reviews",
            new { current.Version, verified = true, reason = "Verified the signed source" }, JsonOptions);
        var result = await ReadResponseAsync<PhiEvidenceMutationResponse>(response, HttpStatusCode.OK);
        Assert.That(result.Status, Is.EqualTo(PhiEvidenceStatus.Verified));
        return result;
    }

    private static async Task RejectAdjustmentAsync(HttpClient owner, string url, AdjustCarePlanRequest request, string code, string scenario)
    {
        using var response = await owner.PostAsJsonAsync(url, request, JsonOptions);
        var error = await ReadResponseAsync<JsonElement>(response, HttpStatusCode.Conflict, scenario);
        Assert.That(error.GetProperty("errorCode").GetString(), Is.EqualTo(code), scenario);
    }

    private static async Task<T> ReadAsync<T>(HttpClient client, string url) where T : class
    {
        using var response = await client.GetAsync(url);
        return await ReadResponseAsync<T>(response, HttpStatusCode.OK);
    }

    private static async Task<T> ReadResponseAsync<T>(HttpResponseMessage response, HttpStatusCode status, string? scenario = null)
    {
        Assert.That(response.StatusCode, Is.EqualTo(status), $"{scenario} {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<T>(JsonOptions))!;
    }

    private static T Require<T>(Result<T> result)
    {
        RequireSuccess(result);
        return result.Value;
    }

    private static void RequireSuccess(Result result) => Assert.That(result.IsSuccess, Is.True, result.Error.Description);

    private sealed record SeededSchedule(Guid SeasonId, Guid ActionId, Guid ProductId, Guid ResourceId, string StockUnit, string RegistrationCode);
}
