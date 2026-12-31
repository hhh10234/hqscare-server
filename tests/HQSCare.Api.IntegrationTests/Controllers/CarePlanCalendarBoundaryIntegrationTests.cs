using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.CareTasks.Contracts;
using HQSCare.Application.Features.CropSeasons.Contracts;
using HQSCare.Application.Features.VarietyLifecycles.Contracts;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.BackgroundJobs;
using HQSCare.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public sealed class CarePlanCalendarBoundaryIntegrationTests
{
    private const int Tolerance = 1;
    private const int StandardCycle = 7;

    private static readonly DateTimeOffset VietnamMidnightUtc = new(2026, 12, 14, 17, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 15);
    private static readonly DateOnly LastDateWithTolerance = DateOnly.MaxValue.AddDays(-Tolerance);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private BoundaryFactory _factory = null!;

    [OneTimeSetUp]
    public void SetUpFactory() => _factory = new BoundaryFactory();

    [OneTimeTearDown]
    public async Task TearDownFactoryAsync() => await _factory.DisposeAsync();

    [Test]
    public async Task ApplyCarePlan_WhenOneTimeDateExceedsEitherBoundary_RejectsWithoutPublishingAndAllowsRetry()
    {
        using var owner = _factory.CreateClient();
        var firstDate = DateOnly.MinValue.AddDays(1);
        var fixture = await SeedSeasonAsync(owner, firstDate);
        await AuthorizeTechnicalAsync(_factory, owner);

        await AssertProblemAsync(owner, fixture.CarePlanPath, ApplyRequest(fixture, DateOnly.MinValue),
            HttpStatusCode.BadRequest, "CropSeason.InvalidDates");
        await AssertUnappliedAsync(fixture);
        await AssertProblemAsync(owner, fixture.CarePlanPath, ApplyRequest(fixture, DateOnly.MaxValue),
            HttpStatusCode.BadRequest, "CropSeason.CarePlanDateOutOfRange");
        await AssertUnappliedAsync(fixture);

        var applied = await PostOkAsync<ApplySeasonalCarePlanResponse>(owner, fixture.CarePlanPath,
            ApplyRequest(fixture, LastDateWithTolerance));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var plan = await db.SeasonalCarePlans.AsNoTracking().SingleAsync(p => p.CropSeasonId == fixture.SeasonId);
        var stage = await db.CropSeasonStages.AsNoTracking().SingleAsync(s => s.CropSeasonId == fixture.SeasonId);
        var expected = await db.ExpectedCares.AsNoTracking().Where(care => care.CropSeasonStageId == stage.Id).ToListAsync();
        var oneTime = expected.Single(care => care.CareActionId == fixture.OneTimeActionId);
        var recurring = expected.Single(care => care.CareActionId == fixture.RecurringActionId);
        var season = await db.CropSeasons.AsNoTracking().SingleAsync(s => s.Id == fixture.SeasonId);
        Assert.Multiple(() =>
        {
            Assert.That(plan.Id, Is.EqualTo(applied.PlanId));
            Assert.That(plan.CreatedDate, Is.EqualTo(Today));
            Assert.That(recurring.DueWindowStart, Is.EqualTo(firstDate));
            Assert.That(oneTime.ExpectedDate, Is.EqualTo(LastDateWithTolerance));
            Assert.That(oneTime.DueWindowStart, Is.EqualTo(LastDateWithTolerance));
            Assert.That(oneTime.DueWindowEnd, Is.EqualTo(DateOnly.MaxValue));
            Assert.That(applied.RowVersion, Is.Not.EqualTo(fixture.RowVersion));
            Assert.That(Convert.ToBase64String(season.RowVersion), Is.EqualTo(applied.RowVersion));
        });
    }

    [Test]
    public async Task ApplyCarePlan_WhenDefaultReviewDateOverflows_ExplicitLastCalendarDaySucceeds()
    {
        using var owner = _factory.CreateClient();
        var startDate = DateOnly.MaxValue.AddDays(-29);
        var fixture = await SeedSeasonAsync(owner, startDate);
        await AuthorizeTechnicalAsync(_factory, owner);
        var request = ApplyRequest(fixture, startDate);

        await AssertProblemAsync(owner, fixture.CarePlanPath, request,
            HttpStatusCode.BadRequest, "CropSeason.CarePlanDateOutOfRange");
        await AssertUnappliedAsync(fixture);

        var applied = await PostOkAsync<ApplySeasonalCarePlanResponse>(owner, fixture.CarePlanPath, request with
        {
            ExpectedReviewDates = new Dictionary<Guid, DateOnly> { [fixture.SeasonalStageId] = DateOnly.MaxValue }
        });

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var stage = await db.CropSeasonStages.AsNoTracking().SingleAsync(s => s.CropSeasonId == fixture.SeasonId);
        var season = await db.CropSeasons.AsNoTracking().SingleAsync(s => s.Id == fixture.SeasonId);
        Assert.Multiple(() =>
        {
            Assert.That(stage.Id, Is.EqualTo(applied.ActiveStage.StageId));
            Assert.That(stage.ExpectedReviewDate, Is.EqualTo(DateOnly.MaxValue));
            Assert.That(applied.ActiveStage.ExpectedReviewDate, Is.EqualTo(DateOnly.MaxValue));
            Assert.That(applied.RowVersion, Is.Not.EqualTo(fixture.RowVersion));
            Assert.That(Convert.ToBase64String(season.RowVersion), Is.EqualTo(applied.RowVersion));
        });
    }

    [Test]
    public async Task AdjustCarePlan_WhenProposedDateOrSavedPredecessorOverflows_PreservesStateAndAllowsValidWrite()
    {
        using var owner = _factory.CreateClient();
        var startDate = Today.AddDays(-10);
        var fixture = await SeedSeasonAsync(owner, startDate);
        await AuthorizeTechnicalAsync(_factory, owner);
        var applied = await PostOkAsync<ApplySeasonalCarePlanResponse>(owner, fixture.CarePlanPath,
            ApplyRequest(fixture, startDate));
        var pendingId = await SeedPendingAdjustmentAndVerifiedTaskAsync(fixture);
        var before = await ReadAdjustmentStateAsync(fixture, applied.PlanId, pendingId);
        Assert.Multiple(() =>
        {
            Assert.That(before.PendingStatus, Is.EqualTo(CarePlanAdjustmentStatus.Pending));
            Assert.That(before.PendingAppliedAt, Is.Null);
            Assert.That(before.AdjustmentCount, Is.EqualTo(1));
        });

        var request = new AdjustCarePlanRequest
        {
            CareActionId = fixture.RecurringActionId,
            EffectiveDate = Today,
            NewCycleIntervalDays = StandardCycle,
            AdjustedRule = "Update the field schedule",
            Reason = "Account for available field time",
            RowVersion = applied.RowVersion
        };
        var path = $"{fixture.CarePlanPath}/adjustments";
        await AssertProblemAsync(owner, path, request,
            HttpStatusCode.Conflict, "CropSeason.CarePlanOccurrenceDateOutOfRange");
        Assert.That(await ReadAdjustmentStateAsync(fixture, applied.PlanId, pendingId), Is.EqualTo(before));

        var oneTime = request with { CareActionId = fixture.OneTimeActionId, NewCycleIntervalDays = null };
        await AssertProblemAsync(owner, path, oneTime with { NewOneTimeDate = DateOnly.MaxValue },
            HttpStatusCode.BadRequest, "CropSeason.CarePlanDateOutOfRange");
        Assert.That(await ReadAdjustmentStateAsync(fixture, applied.PlanId, pendingId), Is.EqualTo(before));

        var adjusted = await PostOkAsync<AdjustCarePlanResponse>(owner, path,
            oneTime with { NewOneTimeDate = LastDateWithTolerance });
        var after = await ReadAdjustmentStateAsync(fixture, applied.PlanId, pendingId);
        Assert.Multiple(() =>
        {
            Assert.That(adjusted.Status, Is.EqualTo("Applied"));
            Assert.That(adjusted.AppliedExpectedDate, Is.EqualTo(LastDateWithTolerance));
            Assert.That(after.OneTime.ExpectedDate, Is.EqualTo(LastDateWithTolerance));
            Assert.That(after.OneTime.DueWindowEnd, Is.EqualTo(DateOnly.MaxValue));
            Assert.That(after.Recurring, Is.EqualTo(before.Recurring));
            Assert.That(after.PendingStatus, Is.EqualTo(before.PendingStatus));
            Assert.That(after.PendingAppliedAt, Is.Null);
            Assert.That(after.AdjustmentCount, Is.EqualTo(2));
            Assert.That(after.AuditCount, Is.EqualTo(before.AuditCount + 1));
            Assert.That(after.SeasonVersion, Is.EqualTo(adjusted.NewRowVersion).And.Not.EqualTo(before.SeasonVersion));
        });
    }

    [TestCase(0)]
    [TestCase(1)]
    public async Task Verify_WhenPersistedCycleExceedsCalendar_RetryWithPriorVietnamDateSucceeds(int tolerance)
    {
        using var owner = _factory.CreateClient();
        var startDate = Today.AddDays(-10);
        var previousDate = Today.AddDays(-1);
        var lastExpectedDate = DateOnly.MaxValue.AddDays(-tolerance);
        var cycle = lastExpectedDate.DayNumber - previousDate.DayNumber;
        var fixture = await SeedSeasonAsync(owner, startDate, CareEnforcementLevel.Mandatory, tolerance);
        var taskId = await SeedCompletedRecurringTaskAsync(fixture, startDate, previousDate, cycle);
        var before = await ReadVerificationStateAsync(taskId);
        var path = $"/api/care-tasks/{taskId}/verify";
        const decimal laborCost = 125m;
        var verify = new VerifyCareTaskRequest(null, Today, laborCost, before.TaskVersion);

        Assert.Multiple(() =>
        {
            Assert.That(before.Status, Is.EqualTo(CareTaskStatus.Completed));
            Assert.That(before.CycleIntervalDays, Is.EqualTo(cycle));
            Assert.That(before.HistoryCount, Is.Zero);
        });
        await AssertProblemAsync(owner, path, verify with { ActualVerifiedDate = Today.AddDays(1) },
            HttpStatusCode.BadRequest, "Common.ValidationFailed", "CareTask.ActualVerifiedDate.FutureDate");
        Assert.That(await ReadVerificationStateAsync(taskId), Is.EqualTo(before));

        await AssertProblemAsync(owner, path, verify, HttpStatusCode.Conflict, "CareTask.NextOccurrenceDateOutOfRange");
        Assert.That(await ReadVerificationStateAsync(taskId), Is.EqualTo(before));

        var verified = await PostOkAsync<CareTaskActionResponse>(owner, path,
            verify with { ActualVerifiedDate = previousDate });
        var after = await ReadVerificationStateAsync(taskId);
        Assert.Multiple(() =>
        {
            Assert.That(verified.Id, Is.EqualTo(taskId));
            Assert.That(after.Status, Is.EqualTo(CareTaskStatus.Verified));
            Assert.That(after.VerifiedAt, Is.EqualTo(VietnamMidnightUtc));
            Assert.That(after.VerifiedByUserId, Is.EqualTo(fixture.OwnerId));
            Assert.That(after.TotalLaborCost, Is.EqualTo(laborCost));
            Assert.That(after.TaskVersion, Is.EqualTo(verified.RowVersion).And.Not.EqualTo(before.TaskVersion));
            Assert.That(after.NextExpectedDate, Is.EqualTo(lastExpectedDate));
            Assert.That(verified.NextExpectedDate, Is.EqualTo(lastExpectedDate));
            Assert.That(after.Care.ExpectedDate, Is.EqualTo(lastExpectedDate));
            Assert.That(after.Care.DueWindowEnd, Is.EqualTo(DateOnly.MaxValue));
            Assert.That(after.Care.OccurrenceNumber, Is.EqualTo(before.Care.OccurrenceNumber + 1));
            Assert.That(after.Care.Version, Is.Not.EqualTo(before.Care.Version));
            Assert.That(after.HistoryCount, Is.EqualTo(1));
            Assert.That(after.HistoryTaskId, Is.EqualTo(taskId));
            Assert.That(after.AuditCount, Is.EqualTo(before.AuditCount + 1));
        });
    }

    [Test]
    public async Task ReviewStage_WhenNextOneTimeToleranceExceedsCalendar_RejectsAndAllowsTransition()
    {
        using var owner = _factory.CreateClient();
        var startDate = Today.AddDays(-10);
        var fixture = await SeedSeasonAsync(owner, startDate, addNextStage: true);
        await AuthorizeTechnicalAsync(_factory, owner);
        var applied = await PostOkAsync<ApplySeasonalCarePlanResponse>(owner, fixture.CarePlanPath,
            ApplyRequest(fixture, startDate));
        var before = await ReadStageReviewStateAsync(fixture);
        Assert.That(fixture.NextOneTimeActionId, Is.Not.Null);
        var nextActionId = fixture.NextOneTimeActionId.GetValueOrDefault();
        var path = $"/api/crop-seasons/{fixture.SeasonId}/stages/{applied.ActiveStage.StageId}/reviews";
        var review = new ReviewStageRequest
        {
            Decision = "Transition",
            ReviewDate = Today,
            FieldObservations = "The season is ready for the next stage.",
            RowVersion = applied.RowVersion,
            NextStageOneTimeDates = new Dictionary<Guid, DateOnly> { [nextActionId] = DateOnly.MaxValue }
        };

        Assert.Multiple(() =>
        {
            Assert.That(before.Current.Status, Is.EqualTo(CropSeasonStageStatus.Active));
            Assert.That(before.Next.Status, Is.EqualTo(CropSeasonStageStatus.NotStarted));
            Assert.That(before.NextCare, Is.Null);
        });
        await AssertProblemAsync(owner, path, review,
            HttpStatusCode.BadRequest, "CropSeason.CarePlanDateOutOfRange");
        Assert.That(await ReadStageReviewStateAsync(fixture), Is.EqualTo(before));

        var accepted = await PostOkAsync<ReviewStageResponse>(owner, path, review with
        {
            NextStageOneTimeDates = new Dictionary<Guid, DateOnly> { [nextActionId] = LastDateWithTolerance }
        });
        var after = await ReadStageReviewStateAsync(fixture);
        Assert.Multiple(() =>
        {
            Assert.That(after.Current.Status, Is.EqualTo(CropSeasonStageStatus.Closed));
            Assert.That(after.Current.EndDate, Is.EqualTo(Today));
            Assert.That(after.Next.Id, Is.EqualTo(accepted.NextActivatedStage?.StageId));
            Assert.That(after.Next.Status, Is.EqualTo(CropSeasonStageStatus.Active));
            Assert.That(after.Next.StartDate, Is.EqualTo(Today));
            Assert.That(after.NextCare?.ExpectedDate, Is.EqualTo(LastDateWithTolerance));
            Assert.That(after.NextCare?.DueWindowEnd, Is.EqualTo(DateOnly.MaxValue));
            Assert.That(after.CurrentRecurring, Is.EqualTo(before.CurrentRecurring));
            Assert.That(after.CurrentOneTime, Is.EqualTo(before.CurrentOneTime));
            Assert.That(after.ReviewCount, Is.EqualTo(before.ReviewCount + 1));
            Assert.That(after.TaskCount, Is.EqualTo(before.TaskCount));
            Assert.That(after.AuditCount, Is.EqualTo(before.AuditCount + 1));
            Assert.That(after.SeasonVersion, Is.EqualTo(accepted.RowVersion).And.Not.EqualTo(before.SeasonVersion));
        });
    }

    [Test]
    public async Task ReviewProtocolException_WhenSavedCycleOverflowsAfterVerification_RejectsApprovalWithoutWrites()
    {
        using var owner = _factory.CreateClient();
        using var reviewer = _factory.CreateClient();
        var (token, _, _, _, reviewerId) = await reviewer.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        reviewer.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var fixture = await SeedSeasonAsync(owner, Today.AddDays(-10), CareEnforcementLevel.Mandatory);
        var (adjustment, taskId) = await SaveCycleThenVerifyTaskAsync(_factory, owner, fixture, Today);
        var before = await ReadAdjustmentReceiptAsync(_factory, fixture.SeasonId, adjustment.AdjustmentId);
        var verifiedTask = await ReadVerificationStateAsync(taskId);
        var path = $"/api/variety-lifecycles/exceptions/{adjustment.AdjustmentId}/review";
        var review = new ReviewProtocolExceptionRequest("Approve", "Reviewed the irrigation interval.",
            "AGRO-CERT-1", before.SeasonVersion);

        Assert.Multiple(() =>
        {
            Assert.That(adjustment.DeviationClassification, Is.EqualTo(CarePlanDeviationClassification.MajorExceptionRequired));
            Assert.That(before.ApprovalStatus, Is.EqualTo(CarePlanAdjustmentApprovalStatus.PendingExceptionReview));
            Assert.That(before.Status, Is.EqualTo(CarePlanAdjustmentStatus.Pending));
            Assert.That(before.ReviewedAt, Is.Null);
            Assert.That(before.AppliedAt, Is.Null);
            Assert.That(before.NotificationCount, Is.Zero);
        });
        await AssertProblemAsync(reviewer, path, review,
            HttpStatusCode.Conflict, "CropSeason.CarePlanOccurrenceDateOutOfRange");
        Assert.That(await ReadAdjustmentReceiptAsync(_factory, fixture.SeasonId, adjustment.AdjustmentId), Is.EqualTo(before));
        Assert.That(await ReadVerificationStateAsync(taskId), Is.EqualTo(verifiedTask));

        var rejected = await PostOkAsync<ProtocolExceptionReviewResponse>(reviewer, path, review with { Decision = "Reject" });
        var after = await ReadAdjustmentReceiptAsync(_factory, fixture.SeasonId, adjustment.AdjustmentId);
        Assert.Multiple(() =>
        {
            Assert.That(rejected.AdjustmentId, Is.EqualTo(adjustment.AdjustmentId));
            Assert.That(after.ApprovalStatus, Is.EqualTo(CarePlanAdjustmentApprovalStatus.Rejected));
            Assert.That(after.ReviewedByUserId, Is.EqualTo(reviewerId));
            Assert.That(after.AppliedAt, Is.Null);
            Assert.That(after.AdjustmentAuditCount, Is.EqualTo(before.AdjustmentAuditCount + 1));
            Assert.That(after.NotificationCount, Is.EqualTo(1));
        });
    }

    [Test]
    [NonParallelizable]
    public async Task DeferredAdjustment_WhenSavedCycleOverflowsAfterVerification_RetriesAndQuarantines()
    {
        var today = new DateOnly(2000, 1, 4);
        var clock = new FakeTimeProvider(VietnamTime.GetStartOfVietnamDay(today));
        await using var factory = new BoundaryFactory(clock);
        using var owner = factory.CreateClient();
        var fixture = await SeedSeasonAsync(owner, today.AddDays(-10), factory: factory);
        var taskId = await SeedCompletedRecurringTaskAsync(fixture, today.AddDays(-10), today.AddDays(-1), StandardCycle, factory);
        var adjustmentId = await SeedDeferredOverflowingCycleAsync(factory, fixture, today, today.AddDays(1));
        await VerifyCompletedTaskAsync(factory, owner, taskId, today);
        var before = await ReadAdjustmentReceiptAsync(factory, fixture.SeasonId, adjustmentId);
        var verifiedTask = await ReadVerificationStateAsync(taskId, factory);
        Assert.Multiple(() =>
        {
            Assert.That(before.Status, Is.EqualTo(CarePlanAdjustmentStatus.Pending));
            Assert.That(before.ApprovalStatus, Is.EqualTo(CarePlanAdjustmentApprovalStatus.AutoApproved));
            Assert.That(before.FailureCount, Is.Zero);
            Assert.That(before.NextAttemptAt, Is.Null);
        });

        clock.Advance(TimeSpan.FromDays(1));
        for (var attempt = 1; attempt <= CarePlanAdjustment.MaxFailureAttempts; attempt++)
        {
            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            // The executor scans all seasons. Use an earlier clock and check the eligible rows before it can write.
            var now = clock.GetUtcNow();
            var runDate = clock.GetVietnamToday();
            var eligible = await db.CarePlanAdjustments.AsNoTracking().Where(a => a.Status == CarePlanAdjustmentStatus.Pending
                && (a.ApprovalStatus == CarePlanAdjustmentApprovalStatus.AutoApproved
                    || a.ApprovalStatus == CarePlanAdjustmentApprovalStatus.ApprovedException)
                && a.EffectiveDate <= runDate
                && (a.NextAttemptAt == null || a.NextAttemptAt <= now)).Select(a => a.Id).ToListAsync();
            Assert.That(eligible, Is.EqualTo(new[] { adjustmentId }));

            var executor = scope.ServiceProvider.GetRequiredService<ISeasonalCarePlanAdjustmentCycleExecutor>();
            await executor.ExecuteCycleAsync(Guid.Empty, CancellationToken.None);

            var nextAttempt = now.Add(SeasonalCarePlanEffectiveAdjustmentProcessor.RetryBackoff);
            var expected = before with
            {
                Status = attempt == CarePlanAdjustment.MaxFailureAttempts
                    ? CarePlanAdjustmentStatus.Failed : CarePlanAdjustmentStatus.Pending,
                FailureCount = attempt,
                NextAttemptAt = nextAttempt,
                ErrorMessage = CarePlanAdjustment.SafeFailureCodes.InvalidAdjustmentState
            };
            Assert.That(await ReadAdjustmentReceiptAsync(factory, fixture.SeasonId, adjustmentId), Is.EqualTo(expected));
            Assert.That(await ReadVerificationStateAsync(taskId, factory), Is.EqualTo(verifiedTask));
            clock.Advance(SeasonalCarePlanEffectiveAdjustmentProcessor.RetryBackoff);
        }
    }

    private static async Task AuthorizeTechnicalAsync(BoundaryFactory factory, HttpClient client)
    {
        var (token, _, _, _, _) = await client.CreateAndLoginUserAsync(factory, Roles.CooperativeRepresentative);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    private async Task<SeasonFixture> SeedSeasonAsync(HttpClient owner, DateOnly startDate,
        CareEnforcementLevel recurringEnforcement = CareEnforcementLevel.Advisory, int recurringTolerance = Tolerance,
        bool addNextStage = false, BoundaryFactory? factory = null)
    {
        var testFactory = factory ?? _factory;
        var (token, _, _, _, ownerId) = await owner.CreateAndLoginUserAsync(testFactory);
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var planted = await PlantSpatialSeeder.SeedPlantAsync(testFactory.Services, ownerId);
        using var cooperative = testFactory.CreateClient();
        var (_, _, _, _, approverId) = await cooperative.CreateAndLoginUserAsync(testFactory, Roles.CooperativeRepresentative);

        using var scope = testFactory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var zone = await db.Zones.SingleAsync(z => z.Id == planted.ZoneId);
        var approvedAt = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow();
        var today = approvedAt.ToVietnamDate();
        var lifecycle = VarietyLifecycle.CreatePublished(planted.VarietyId, "VG-CALENDAR", "Calendar boundary protocol",
            today.AddDays(-30), today, approverId, "Cooperative Representative", "Agronomist", "VG-CERT-001", approvedAt).Value;
        var lifecycleStage = lifecycle.AddLifecycleStage(1, "Productive").Value;
        var stage = lifecycleStage.AddSeasonalStage(1, "Rainy season").Value;
        var recurring = stage.AddCareAction("Irrigation", CareActionRecurrence.Recurring, StandardCycle, null,
            enforcementLevel: recurringEnforcement, allowedToleranceDays: recurringTolerance).Value;
        var oneTime = stage.AddCareAction("Sanitation", CareActionRecurrence.OneTime, null, "Initial care",
            enforcementLevel: CareEnforcementLevel.Advisory, allowedToleranceDays: Tolerance).Value;
        Guid? nextOneTimeActionId = null;
        if (addNextStage)
        {
            var nextStage = lifecycleStage.AddSeasonalStage(2, "Dry season").Value;
            nextOneTimeActionId = nextStage.AddCareAction("Mulching", CareActionRecurrence.OneTime, null, "Dry season starts",
                enforcementLevel: CareEnforcementLevel.Advisory, allowedToleranceDays: Tolerance).Value.Id;
        }
        db.VarietyLifecycles.Add(lifecycle);
        db.ProtocolAdoptions.Add(ProtocolAdoption.Create(lifecycle.Id, planted.OrchardId, approvedAt));
        var season = CropSeason.Create(zone.Id, planted.VarietyId, lifecycleStage.Id, lifecycle.Id, stage.Id,
            "Calendar boundary fixture", startDate, baselineLifecycle: lifecycle, zone: zone).Value;
        db.CropSeasons.Add(season);
        await db.SaveChangesAsync();

        return new SeasonFixture(season.Id, lifecycle.Id, stage.Id, recurring.Id, oneTime.Id, planted.OrchardId,
            ownerId, Convert.ToBase64String(season.RowVersion), nextOneTimeActionId);
    }

    private async Task<Guid> SeedPendingAdjustmentAndVerifiedTaskAsync(SeasonFixture fixture)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var season = await LoadSeasonAsync(db, fixture.SeasonId);
        var stage = season.Stages.Single();
        var pending = season.AdjustCarePlan(fixture.RecurringActionId, "Weekly", "Extended interval", "Schedule review",
            effectiveDate: Today.AddDays(-1), asOfDate: Today.AddDays(-2), nowUtc: VietnamMidnightUtc.AddDays(-2),
            newCycleIntervalDays: DateOnly.MaxValue.DayNumber - Today.DayNumber + 1, targetStageId: stage.Id,
            baselineLifecycle: season.BaselineLifecycle);
        Assert.That(pending.IsSuccess, Is.True, () => pending.Error.Code);
        db.CarePlanAdjustments.Add(pending.Value);

        var task = CreateCompletedTask(fixture, season, Today, StandardCycle, VietnamMidnightUtc);
        Assert.That(task.Verify(fixture.OwnerId, fixture.OwnerId, VietnamMidnightUtc).IsSuccess, Is.True);
        db.CareTasks.Add(task);
        await db.SaveChangesAsync();
        return pending.Value.Id;
    }

    private async Task<Guid> SeedCompletedRecurringTaskAsync(SeasonFixture fixture, DateOnly startDate,
        DateOnly executionDate, int cycle, BoundaryFactory? factory = null)
    {
        using var scope = (factory ?? _factory).Services.CreateScope();
        var clock = scope.ServiceProvider.GetRequiredService<TimeProvider>();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var season = await LoadSeasonAsync(db, fixture.SeasonId);
        var applied = season.ApplyCarePlan(clock.GetVietnamToday(),
            new Dictionary<Guid, DateOnly> { [fixture.OneTimeActionId] = startDate });
        Assert.That(applied.IsSuccess, Is.True, () => applied.Error.Code);
        db.SeasonalCarePlans.Add(applied.Value);
        db.CropSeasonStages.AddRange(season.Stages);
        var task = CreateCompletedTask(fixture, season, executionDate, cycle, clock.GetUtcNow());
        db.CareTasks.Add(task);
        await db.SaveChangesAsync();
        return task.Id;
    }

    private async Task<(AdjustCarePlanResponse Adjustment, Guid TaskId)> SaveCycleThenVerifyTaskAsync(
        BoundaryFactory factory, HttpClient owner, SeasonFixture fixture, DateOnly effectiveDate)
    {
        var clock = factory.Services.GetRequiredService<TimeProvider>();
        var today = clock.GetVietnamToday();
        var overflowingCycle = DateOnly.MaxValue.DayNumber - today.DayNumber + 1;
        var taskId = await SeedCompletedRecurringTaskAsync(fixture, today.AddDays(-10), today.AddDays(-1), StandardCycle, factory);
        string seasonVersion;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var version = await db.CropSeasons.AsNoTracking().Where(s => s.Id == fixture.SeasonId)
                .Select(s => s.RowVersion).SingleAsync();
            seasonVersion = Convert.ToBase64String(version);
        }

        using var technician = factory.CreateClient();
        await AuthorizeTechnicalAsync(factory, technician);
        var adjustment = await PostOkAsync<AdjustCarePlanResponse>(technician, $"{fixture.CarePlanPath}/adjustments",
            new AdjustCarePlanRequest
            {
                CareActionId = fixture.RecurringActionId,
                EffectiveDate = effectiveDate,
                NewCycleIntervalDays = overflowingCycle,
                AdjustedRule = "Extend irrigation cycle",
                Reason = "Respect field availability",
                RowVersion = seasonVersion
            });
        Assert.That(adjustment.NewCycleIntervalDays, Is.EqualTo(overflowingCycle));
        await VerifyCompletedTaskAsync(factory, owner, taskId, today);
        return (adjustment, taskId);
    }

    /// <summary>Seeds an adjustment saved for a later day; the API now applies every adjustment on the day it is submitted.</summary>
    private static async Task<Guid> SeedDeferredOverflowingCycleAsync(BoundaryFactory factory, SeasonFixture fixture,
        DateOnly today, DateOnly effectiveDate)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var season = await LoadSeasonAsync(db, fixture.SeasonId);
        var deferred = season.AdjustCarePlan(fixture.RecurringActionId, "Weekly", "Extend irrigation cycle", "Respect field availability",
            effectiveDate, asOfDate: today, nowUtc: scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow(),
            newCycleIntervalDays: DateOnly.MaxValue.DayNumber - today.DayNumber + 1, targetStageId: season.Stages.Single().Id,
            baselineLifecycle: season.BaselineLifecycle);
        Assert.That(deferred.IsSuccess, Is.True, () => deferred.Error.Code);
        db.CarePlanAdjustments.Add(deferred.Value);
        await db.SaveChangesAsync();
        return deferred.Value.Id;
    }

    private async Task VerifyCompletedTaskAsync(BoundaryFactory factory, HttpClient owner, Guid taskId, DateOnly today)
    {
        var beforeTask = await ReadVerificationStateAsync(taskId, factory);
        await PostOkAsync<CareTaskActionResponse>(owner, $"/api/care-tasks/{taskId}/verify",
            new VerifyCareTaskRequest(null, today, null, beforeTask.TaskVersion));
        var verified = await ReadVerificationStateAsync(taskId, factory);
        Assert.Multiple(() =>
        {
            Assert.That(verified.Status, Is.EqualTo(CareTaskStatus.Verified));
            Assert.That(verified.VerifiedAt?.ToVietnamDate(), Is.EqualTo(today));
            Assert.That(verified.NextExpectedDate, Is.EqualTo(today.AddDays(StandardCycle)));
        });
    }

    private static CareTask CreateCompletedTask(SeasonFixture fixture, CropSeason season, DateOnly executionDate,
        int cycle, DateTimeOffset now)
    {
        var stage = season.Stages.Single();
        var expected = stage.ExpectedCares.Single(care => care.CareActionId == fixture.RecurringActionId);
        var task = expected.WithDueWindowOn(executionDate, () => CareTask.Create(fixture.OrchardId, CareTaskType.RoutineCare, CareTaskTargetScope.Zone,
            executionDate, cropSeasonId: season.Id, cropSeason: season, cropSeasonStageId: stage.Id, cropSeasonStage: stage,
            expectedCareId: expected.Id, expectedCare: expected, targetZoneId: season.ZoneId, targetZone: season.Zone,
            cycleIntervalDays: cycle)).Value;
        Assert.That(task.Start(now.AddHours(-2)).IsSuccess, Is.True);
        Assert.That(task.ReportCompletion(now.AddHours(-1), [Guid.NewGuid()], "Irrigation completed").IsSuccess, Is.True);
        return task;
    }

    private static Task<CropSeason> LoadSeasonAsync(ApplicationDbContext db, Guid seasonId) => db.CropSeasons
        .Include(s => s.Zone)
        .Include(s => s.CarePlan)
        .Include(s => s.Stages).ThenInclude(s => s.ExpectedCares)
        .Include(s => s.BaselineLifecycle).ThenInclude(l => l!.Stages).ThenInclude(s => s.SeasonalStages)
            .ThenInclude(s => s.CareActions)
        .AsSplitQuery().SingleAsync(s => s.Id == seasonId);

    private async Task AssertUnappliedAsync(SeasonFixture fixture)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var season = await db.CropSeasons.AsNoTracking().SingleAsync(s => s.Id == fixture.SeasonId);
        var stages = db.CropSeasonStages.AsNoTracking().Where(s => s.CropSeasonId == fixture.SeasonId);
        var hasStage = await stages.AnyAsync();
        var hasCare = await db.ExpectedCares.AsNoTracking().AnyAsync(care => stages.Any(s => s.Id == care.CropSeasonStageId));
        var hasPlan = await db.SeasonalCarePlans.AsNoTracking().AnyAsync(plan => plan.CropSeasonId == fixture.SeasonId);
        var hasTask = await db.CareTasks.AsNoTracking().AnyAsync(task => task.CropSeasonId == fixture.SeasonId);
        var adoption = await db.ProtocolAdoptions.AsNoTracking().SingleAsync(adoption =>
            adoption.VarietyLifecycleId == fixture.LifecycleId && adoption.MemberOrchardId == fixture.OrchardId);
        var auditCount = await CountChangesAsync(db, nameof(CropSeason), fixture.SeasonId);
        Assert.Multiple(() =>
        {
            Assert.That(Convert.ToBase64String(season.RowVersion), Is.EqualTo(fixture.RowVersion));
            Assert.That(hasStage, Is.False);
            Assert.That(hasCare, Is.False);
            Assert.That(hasPlan, Is.False);
            Assert.That(hasTask, Is.False);
            Assert.That(adoption.AdoptionStatus, Is.EqualTo(ProtocolAdoptionStatus.PendingAcknowledgment));
            Assert.That(adoption.FirstAppliedCropSeasonId, Is.Null);
            Assert.That(adoption.AcknowledgedAt, Is.Null);
            Assert.That(auditCount, Is.Zero);
        });
    }

    private async Task<AdjustmentState> ReadAdjustmentStateAsync(SeasonFixture fixture, Guid planId, Guid pendingId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var season = await db.CropSeasons.AsNoTracking().Include(s => s.CarePlan)
            .Include(s => s.Stages).ThenInclude(s => s.ExpectedCares).AsSplitQuery().SingleAsync(s => s.Id == fixture.SeasonId);
        var operations = await db.CarePlanAdjustments.AsNoTracking().Where(a => a.SeasonalCarePlanId == planId).ToListAsync();
        var pending = operations.Single(a => a.Id == pendingId);
        var cares = season.Stages.Single().ExpectedCares;
        Assert.That(season.CarePlan?.Id, Is.EqualTo(planId));
        return new AdjustmentState(Convert.ToBase64String(season.RowVersion), pending.Status, pending.AppliedAt,
            ReadCare(cares.Single(care => care.CareActionId == fixture.RecurringActionId)),
            ReadCare(cares.Single(care => care.CareActionId == fixture.OneTimeActionId)), operations.Count,
            await CountChangesAsync(db, nameof(CropSeason), season.Id));
    }

    private async Task<StageReviewState> ReadStageReviewStateAsync(SeasonFixture fixture)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var seasonId = fixture.SeasonId;
        var version = await db.CropSeasons.AsNoTracking().Where(s => s.Id == seasonId).Select(s => s.RowVersion).SingleAsync();
        var stages = await db.CropSeasonStages.AsNoTracking().Include(s => s.ExpectedCares)
            .Where(s => s.CropSeasonId == seasonId).OrderBy(s => s.StageOrder).ToListAsync();
        Assert.That(stages, Has.Count.EqualTo(2));
        var current = stages[0];
        var next = stages[1];
        var nextCare = next.ExpectedCares.SingleOrDefault();
        var reviewCount = await db.StageReviews.AsNoTracking().CountAsync(r =>
            r.CropSeasonStageId == current.Id || r.CropSeasonStageId == next.Id);
        var taskCount = await db.CareTasks.AsNoTracking().CountAsync(t => t.CropSeasonId == seasonId);
        return new StageReviewState(Convert.ToBase64String(version),
            (current.Id, current.Status, current.StartDate, current.EndDate), (next.Id, next.Status, next.StartDate, next.EndDate),
            ReadCare(current.ExpectedCares.Single(c => c.CareActionId == fixture.RecurringActionId)),
            ReadCare(current.ExpectedCares.Single(c => c.CareActionId == fixture.OneTimeActionId)),
            nextCare is null ? null : ReadCare(nextCare), reviewCount, taskCount,
            await CountChangesAsync(db, nameof(CropSeason), seasonId));
    }

    private static async Task<AdjustmentReceiptState> ReadAdjustmentReceiptAsync(BoundaryFactory factory, Guid seasonId, Guid adjustmentId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var version = await db.CropSeasons.AsNoTracking().Where(s => s.Id == seasonId).Select(s => s.RowVersion).SingleAsync();
        var adjustment = await db.CarePlanAdjustments.AsNoTracking().SingleAsync(a => a.Id == adjustmentId);
        var notificationKey = $"protocol-exception-reviewed:{adjustmentId}";
        var notifications = await db.Notifications.AsNoTracking().CountAsync(n => n.DeduplicationKey == notificationKey);
        return new AdjustmentReceiptState(Convert.ToBase64String(version), adjustment.Status, adjustment.ApprovalStatus,
            adjustment.ReviewedAt, adjustment.ReviewedByUserId, adjustment.ReviewerCredentialRef, adjustment.ReviewDecisionNote,
            adjustment.AppliedAt, adjustment.AppliedExpectedDate, adjustment.AnchorVerifiedDate,
            adjustment.FailureCount, adjustment.NextAttemptAt, adjustment.ErrorMessage,
            await CountChangesAsync(db, nameof(CropSeason), seasonId),
            await CountChangesAsync(db, nameof(CarePlanAdjustment), adjustmentId), notifications);
    }

    private async Task<VerificationState> ReadVerificationStateAsync(Guid taskId, BoundaryFactory? factory = null)
    {
        using var scope = (factory ?? _factory).Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var task = await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == taskId);
        var care = await db.ExpectedCares.AsNoTracking().SingleAsync(e => e.Id == task.ExpectedCareId);
        var occurrences = await db.Set<VerifiedCareOccurrence>().AsNoTracking().Where(o => o.ExpectedCareId == care.Id).ToListAsync();
        return new VerificationState(task.Status, task.VerifiedAt, task.VerifiedByUserId, task.TotalLaborCost,
            task.CycleIntervalDays, task.NextExpectedDate,
            Convert.ToBase64String(task.RowVersion), ReadCare(care), occurrences.Count, occurrences.SingleOrDefault()?.VerifiedCareTaskId,
            await CountChangesAsync(db, nameof(CareTask), taskId));
    }

    private static ExpectedCareState ReadCare(ExpectedCare care) => new(care.ExpectedDate, care.DueWindowStart, care.DueWindowEnd,
        care.OccurrenceNumber, care.ComplianceStatus, care.VerifiedCareTaskId, Convert.ToBase64String(care.RowVersion));

    private static Task<int> CountChangesAsync(ApplicationDbContext db, string entity, Guid id) =>
        db.ChangeHistories.AsNoTracking().CountAsync(history => history.EntityType == entity && history.EntityId == id);

    private static ApplySeasonalCarePlanRequest ApplyRequest(SeasonFixture fixture, DateOnly oneTimeDate) => new()
    {
        RowVersion = fixture.RowVersion,
        OneTimeDates = new Dictionary<Guid, DateOnly> { [fixture.OneTimeActionId] = oneTimeDate }
    };

    private static async Task<TResponse> PostOkAsync<TResponse>(HttpClient client, string path, object request)
        where TResponse : class
    {
        using var response = await client.PostAsJsonAsync(path, request, JsonOptions);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync());
        var result = await response.Content.ReadFromJsonAsync<TResponse>(JsonOptions);
        Assert.That(result, Is.Not.Null);
        return result!;
    }

    private static async Task AssertProblemAsync(HttpClient client, string path, object request, HttpStatusCode status,
        string errorCode, string? validationCode = null)
    {
        using var response = await client.PostAsJsonAsync(path, request, JsonOptions);
        var body = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(status), body);
        using var document = JsonDocument.Parse(body);
        var problem = document.RootElement;
        Assert.Multiple(() =>
        {
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
            Assert.That(problem.GetProperty("errorCode").GetString(), Is.EqualTo(errorCode));
            if (validationCode is not null)
            {
                Assert.That(problem.GetProperty("validationErrors").EnumerateArray().Single().GetProperty("code").GetString(),
                    Is.EqualTo(validationCode));
            }
        });
    }

    private sealed class BoundaryFactory(TimeProvider? fixtureClock = null)
        : CustomWebApplicationFactory(timeProvider: fixtureClock ?? new FakeTimeProvider(VietnamMidnightUtc))
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureServices(services => services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
                .Configure<TimeProvider>((options, clock) =>
                {
                    options.TokenValidationParameters.LifetimeValidator = (notBefore, expires, _, _) =>
                    {
                        var now = clock.GetUtcNow().UtcDateTime;
                        return expires is { } end && end >= now && (notBefore is null || (notBefore <= now && notBefore <= end));
                    };
                }));
        }
    }

    private sealed record SeasonFixture(Guid SeasonId, Guid LifecycleId, Guid SeasonalStageId, Guid RecurringActionId,
        Guid OneTimeActionId, Guid OrchardId, Guid OwnerId, string RowVersion, Guid? NextOneTimeActionId)
    {
        internal string CarePlanPath => $"/api/crop-seasons/{SeasonId}/care-plan";
    }

    private sealed record ExpectedCareState(DateOnly ExpectedDate, DateOnly DueWindowStart, DateOnly DueWindowEnd,
        int OccurrenceNumber, ExpectedCareComplianceStatus ComplianceStatus, Guid? VerifiedCareTaskId, string Version);

    private sealed record AdjustmentState(string SeasonVersion, CarePlanAdjustmentStatus PendingStatus,
        DateTimeOffset? PendingAppliedAt, ExpectedCareState Recurring, ExpectedCareState OneTime, int AdjustmentCount, int AuditCount);

    private sealed record StageReviewState(string SeasonVersion,
        (Guid Id, CropSeasonStageStatus Status, DateOnly? StartDate, DateOnly? EndDate) Current,
        (Guid Id, CropSeasonStageStatus Status, DateOnly? StartDate, DateOnly? EndDate) Next,
        ExpectedCareState CurrentRecurring, ExpectedCareState CurrentOneTime, ExpectedCareState? NextCare,
        int ReviewCount, int TaskCount, int AuditCount);

    private sealed record AdjustmentReceiptState(string SeasonVersion, CarePlanAdjustmentStatus Status,
        CarePlanAdjustmentApprovalStatus ApprovalStatus, DateTimeOffset? ReviewedAt, Guid? ReviewedByUserId,
        string? ReviewerCredentialRef, string? ReviewDecisionNote, DateTimeOffset? AppliedAt, DateOnly? AppliedExpectedDate,
        DateOnly? AnchorVerifiedDate, int FailureCount, DateTimeOffset? NextAttemptAt, string? ErrorMessage,
        int SeasonAuditCount, int AdjustmentAuditCount, int NotificationCount);

    private sealed record VerificationState(CareTaskStatus Status, DateTimeOffset? VerifiedAt, Guid? VerifiedByUserId,
        decimal? TotalLaborCost, int? CycleIntervalDays, DateOnly? NextExpectedDate, string TaskVersion, ExpectedCareState Care,
        int HistoryCount, Guid? HistoryTaskId, int AuditCount);
}
