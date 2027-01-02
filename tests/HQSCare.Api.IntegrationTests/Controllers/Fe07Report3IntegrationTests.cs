using System.Data.Common;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.Dashboards;
using HQSCare.Application.Features.Dashboards.Common;
using HQSCare.Application.Features.Notifications.Contracts;
using HQSCare.Application.Features.ProtocolCompliance;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
[NonParallelizable]
public sealed class Fe07Report3IntegrationTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };
    private ObservedFactory _factory = null!;

    private sealed class ObservedFactory : CustomWebApplicationFactory
    {
        internal ReadCounter Reads { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureServices(services => services.AddSingleton<IInterceptor>(Reads));
        }
    }

    private sealed class ReadCounter : DbCommandInterceptor
    {
        internal int Count { get; private set; }
        internal void Reset() => Count = 0;

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            Count++;
            return ValueTask.FromResult(result);
        }
    }
    private HttpClient _client = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp() => _factory = new ObservedFactory();

    [SetUp]
    public void SetUp() => _client = _factory.CreateClient();

    [TearDown]
    public void TearDown() => _client.Dispose();

    [OneTimeTearDown]
    public async Task OneTimeTearDownAsync() => await _factory.DisposeAsync();

    [TestCase(0, ExpectedCareComplianceStatus.Planned, true, false)]
    [TestCase(3, ExpectedCareComplianceStatus.Planned, true, false)]
    [TestCase(4, ExpectedCareComplianceStatus.Planned, false, true)]
    [TestCase(-1, ExpectedCareComplianceStatus.Planned, false, false)]
    [TestCase(4, ExpectedCareComplianceStatus.Verified, false, false)]
    [TestCase(4, ExpectedCareComplianceStatus.ExceptionApproved, false, false)]
    public async Task OwnerObligation_WindowAndTerminalStatesAgreeAcrossViews(
        int daysAfterStart, ExpectedCareComplianceStatus status, bool due, bool overdue)
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var data = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId, "Window", CareEnforcementLevel.Mandatory);
        var stage = data.Season.Stages.Single();
        var care = stage.ExpectedCares.Single();
        var start = TimeProvider.System.GetVietnamToday();
        care.UpdateDate(start, 3);
        db.Entry(stage).Property(s => s.StageName).CurrentValue = "Season stage snapshot";
        var task = CareTask.CreatePendingScheduling(data.Orchard.Id, data.Season.Id, stage, care).Value;
        db.CareTasks.Add(task);
        if (status == ExpectedCareComplianceStatus.Verified)
        {
            care.MarkVerified(task.Id, care.OccurrenceNumber);
        }
        else if (status == ExpectedCareComplianceStatus.ExceptionApproved)
        {
            care.MarkExceptionApproved();
        }
        await db.SaveChangesAsync();

        var queries = scope.ServiceProvider.GetRequiredService<IOrchardDashboardQueries>();
        var asOf = start.AddDays(daysAfterStart);
        var dashboard = (await queries.GetDashboardAsync(data.Orchard.Id, asOf, 10))!;
        var duePage = await queries.GetIndicatorItemsAsync(data.Orchard.Id, OrchardDashboardIndicators.DueCare, asOf, 1, 20);
        var overduePage = await queries.GetIndicatorItemsAsync(data.Orchard.Id, OrchardDashboardIndicators.OverdueCare, asOf, 1, 20);
        var details = scope.ServiceProvider.GetRequiredService<IRecordDetailQueries>();
        var detail = (await details.GetRecordDetailAsync(RecordTypeWhitelist.ExpectedCare, care.Id, ownerId, false))!;
        Assert.Multiple(() =>
        {
            Assert.That(dashboard.DueCare.TotalCount, Is.EqualTo(due ? 1 : 0));
            Assert.That(dashboard.OverdueCare.TotalCount, Is.EqualTo(overdue ? 1 : 0));
            Assert.That(duePage.Metadata.TotalCount, Is.EqualTo(dashboard.DueCare.TotalCount));
            Assert.That(overduePage.Metadata.TotalCount, Is.EqualTo(dashboard.OverdueCare.TotalCount));
            Assert.That(detail.ExpectedCare!.ComplianceStatus, Is.EqualTo(status.ToString()));
            Assert.That(detail.ExpectedCare.DueWindowEnd, Is.EqualTo(start.AddDays(3)));
            Assert.That(detail.ExpectedCare.LinkedCareTaskId, Is.EqualTo(task.Id));
            Assert.That(detail.ExpectedCare.LinkedCareTaskStatus, Is.EqualTo(nameof(CareTaskStatus.PendingScheduling)));
            Assert.That(dashboard.TodayWork.Items.Select(t => t.Id), Does.Not.Contain(task.Id));
            Assert.That(dashboard.UpcomingWork.Items.Select(t => t.Id), Does.Not.Contain(task.Id));
            Assert.That(dashboard.OverdueWork.Items.Select(t => t.Id), Does.Not.Contain(task.Id));
        });
        foreach (var paged in duePage.Items.Concat(overduePage.Items))
        {
            Assert.Multiple(() =>
            {
                Assert.That(paged.ExpectedCare!.StageName, Is.EqualTo(detail.ExpectedCare!.StageName));
                Assert.That(paged.ExpectedCare.LinkedCareTaskId, Is.EqualTo(task.Id));
                Assert.That(paged.ExpectedCare.DueWindowStart, Is.EqualTo(start));
                Assert.That(paged.ExpectedCare.ComplianceStatus, Is.EqualTo(status.ToString()));
            });
        }
        foreach (var item in dashboard.DueCare.Items.Concat(dashboard.OverdueCare.Items))
        {
            Assert.Multiple(() =>
            {
                Assert.That(item.LinkedCareTaskId, Is.EqualTo(task.Id));
                Assert.That(item.OccurrenceNumber, Is.EqualTo(care.OccurrenceNumber));
                Assert.That(item.ComplianceStatus, Is.EqualTo(detail.Status));
            });
        }
    }

    [Test]
    public async Task OwnerObligation_LinkedTaskMustMatchCurrentOccurrence()
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var data = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId, "Roll", CareEnforcementLevel.Mandatory);
        var stage = data.Season.Stages.Single();
        var care = stage.ExpectedCares.Single();
        var oldTask = CareTask.CreatePendingScheduling(data.Orchard.Id, data.Season.Id, stage, care).Value;
        db.CareTasks.Add(oldTask);
        care.AdvanceRecurringCycle(TimeProvider.System.GetVietnamToday().AddDays(7), 3);
        await db.SaveChangesAsync();
        var detail = await scope.ServiceProvider.GetRequiredService<IRecordDetailQueries>()
            .GetRecordDetailAsync(RecordTypeWhitelist.ExpectedCare, care.Id, ownerId, false);
        Assert.That(detail!.ExpectedCare!.LinkedCareTaskId, Is.Null);
    }

    [Test]
    public async Task TechnicalObligation_EnforcesOwnershipWithoutOpeningPrivateTargets()
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (repToken, _, _, _, repId) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var (_, _, _, _, foreignId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var data = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId, "Target", CareEnforcementLevel.Mandatory);
        var care = data.Season.Stages.Single().ExpectedCares.Single();
        var notification = Notification.Create(repId, "CooperativeMandatoryCareEscalation", "Review obligation",
            TimeProvider.System.GetUtcNow(), RecordTypeWhitelist.ProtocolCareObligation, care.Id);
        db.Notifications.Add(notification);
        await db.SaveChangesAsync();
        var queries = scope.ServiceProvider.GetRequiredService<IRecordDetailQueries>();
        var foreignTarget = await queries.GetRecordDetailAsync(RecordTypeWhitelist.ProtocolCareObligation, care.Id, foreignId, false);
        var privateCare = await queries.GetRecordDetailAsync(RecordTypeWhitelist.ExpectedCare, care.Id, repId, true);
        var privateSeason = await queries.GetRecordDetailAsync(RecordTypeWhitelist.CropSeason, data.Season.Id, repId, true);
        Assert.Multiple(() =>
        {
            Assert.That(foreignTarget, Is.Null);
            Assert.That(privateCare, Is.Null);
            Assert.That(privateSeason, Is.Null);
        });
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", repToken);
        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var response = await _client.PostAsync($"/api/notifications/{notification.Id}/open", null);
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            var opened = (await response.Content.ReadFromJsonAsync<OpenNotificationResultResponse>(JsonOptions))!;
            Assert.Multiple(() =>
            {
                Assert.That(opened.IsRead, Is.True);
                Assert.That(opened.TargetAvailability, Is.EqualTo("Available"));
                Assert.That(opened.Target!.ProtocolCareObligation!.Id, Is.EqualTo(care.Id));
                Assert.That(opened.Target.ExpectedCare, Is.Null);
                Assert.That(opened.Target.CareTask, Is.Null);
                Assert.That(opened.Target.CropSeason, Is.Null);
            });
        }
    }

    [Test]
    public async Task TechnicalProtocol_DesignatedAdoptionDoesNotAuthorizeForeignOwnerOrDraft()
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (_, _, _, _, foreignId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (_, _, _, _, repId) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var data = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId, "Protocol");
        var today = TimeProvider.System.GetVietnamToday();
        var protocol = VarietyLifecycle.CreatePublished(data.Variety.Id, "TARGET-PROTOCOL", "Designated protocol",
            today.AddDays(1), today, repId, "Reviewer", "Agronomist", "Credential", TimeProvider.System.GetUtcNow(),
            scopeType: ProtocolScopeType.DesignatedOrchards, version: 2).Value;
        db.VarietyLifecycles.Add(protocol);
        db.ProtocolAdoptions.Add(ProtocolAdoption.Create(protocol.Id, data.Orchard.Id, TimeProvider.System.GetUtcNow()));
        var draft = VarietyLifecycle.CreateDraft(data.Variety.Id, "DRAFT-TARGET", "Unpublished", today).Value;
        db.VarietyLifecycles.Add(draft);
        db.Entry(draft).Property(p => p.Version).CurrentValue = 3;
        await db.SaveChangesAsync();
        var queries = scope.ServiceProvider.GetRequiredService<IRecordDetailQueries>();
        var own = await queries.GetRecordDetailAsync(RecordTypeWhitelist.VarietyLifecycle, protocol.Id, ownerId, false);
        var foreign = await queries.GetRecordDetailAsync(RecordTypeWhitelist.VarietyLifecycle, protocol.Id, foreignId, false);
        var unpublished = await queries.GetRecordDetailAsync(RecordTypeWhitelist.VarietyLifecycle, draft.Id, ownerId, false);
        var technical = await queries.GetRecordDetailAsync(RecordTypeWhitelist.VarietyLifecycle, draft.Id, repId, true);
        Assert.Multiple(() =>
        {
            Assert.That(own!.VarietyLifecycle!.Id, Is.EqualTo(protocol.Id));
            Assert.That(foreign, Is.Null);
            Assert.That(unpublished, Is.Null);
            Assert.That(technical!.VarietyLifecycle!.Id, Is.EqualTo(draft.Id));
            Assert.That(own.CropSeason, Is.Null);
        });
    }

    [Test]
    public async Task TechnicalProtocol_AllMatchingVarietyRequiresActiveOwnedPlant()
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (_, _, _, _, foreignId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var data = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId, "Matching");
        db.ProtocolAdoptions.Add(ProtocolAdoption.Create(data.Season.BaselineLifecycleId, data.Orchard.Id, TimeProvider.System.GetUtcNow()));
        await db.SaveChangesAsync();
        var queries = scope.ServiceProvider.GetRequiredService<IRecordDetailQueries>();
        var withoutMatchingPlant = await queries.GetRecordDetailAsync(
            RecordTypeWhitelist.VarietyLifecycle, data.Season.BaselineLifecycleId, ownerId, false);
        Assert.That(withoutMatchingPlant, Is.Null, "An adoption row must not bypass AllMatchingVariety applicability.");
        var geometry = new GeometryFactory(new PrecisionModel(), 4326);
        var row = PlantingRow.Create(data.Zone.Id, "Matching row", geometry.CreateLineString(
            [new Coordinate(106.12, 10.12), new Coordinate(106.18, 10.18)]));
        var position = PlantPosition.Create(row.Id, 1, geometry.CreatePoint(new Coordinate(106.15, 10.15)));
        var today = TimeProvider.System.GetVietnamToday();
        var plant = Plant.Create(position.Id, data.Variety.Id, today.AddDays(-60), today).Value;
        await db.AddRangeAsync(row, position, plant);
#if !NAME_KEY_DROP
        db.Entry(row).Property<string>("RowCode").CurrentValue = $"RW_{Guid.NewGuid():N}"[..11].ToUpperInvariant();
#endif
        await db.SaveChangesAsync();
        var own = await queries.GetRecordDetailAsync(RecordTypeWhitelist.VarietyLifecycle, data.Season.BaselineLifecycleId, ownerId, false);
        var foreign = await queries.GetRecordDetailAsync(RecordTypeWhitelist.VarietyLifecycle, data.Season.BaselineLifecycleId, foreignId, false);
        var missing = await queries.GetRecordDetailAsync(RecordTypeWhitelist.VarietyLifecycle, Guid.NewGuid(), ownerId, false);
        Assert.Multiple(() =>
        {
            Assert.That(own!.VarietyLifecycle!.Id, Is.EqualTo(data.Season.BaselineLifecycleId));
            Assert.That(foreign, Is.Null);
            Assert.That(missing, Is.Null);
        });
    }

    [Test]
    public async Task TechnicalException_ReturnsOnlyOwnedOrCooperativeTechnicalProjection()
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (_, _, _, _, foreignId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (_, _, _, _, repId) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var data = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId, "Exception", CareEnforcementLevel.Mandatory);
        var today = TimeProvider.System.GetVietnamToday();
        var adjustment = data.Season.AdjustCarePlan(data.CareAction.Id, "Every 7 days", "Every 14 days",
            "Technical exception requested", today, today, TimeProvider.System.GetUtcNow(),
            newCycleIntervalDays: 14, targetStageId: data.Season.Stages.Single().Id,
            baselineLifecycle: data.Season.BaselineLifecycle);
        Assert.That(adjustment.IsSuccess, Is.True, adjustment.Error.Description);
        db.CarePlanAdjustments.Add(adjustment.Value);
        await db.SaveChangesAsync();
        var queries = scope.ServiceProvider.GetRequiredService<IRecordDetailQueries>();
        var own = await queries.GetRecordDetailAsync(RecordTypeWhitelist.ProtocolException, adjustment.Value.Id, ownerId, false);
        var foreign = await queries.GetRecordDetailAsync(RecordTypeWhitelist.ProtocolException, adjustment.Value.Id, foreignId, false);
        var technical = await queries.GetRecordDetailAsync(RecordTypeWhitelist.ProtocolException, adjustment.Value.Id, repId, true);
        var missing = await queries.GetRecordDetailAsync(RecordTypeWhitelist.ProtocolException, Guid.NewGuid(), repId, true);
        Assert.Multiple(() =>
        {
            Assert.That(own!.ProtocolException!.Id, Is.EqualTo(adjustment.Value.Id));
            Assert.That(technical!.ProtocolException, Is.EqualTo(own.ProtocolException));
            Assert.That(foreign, Is.Null);
            Assert.That(missing, Is.Null);
            Assert.That(technical.CropSeason, Is.Null);
            Assert.That(technical.CareTask, Is.Null);
        });
    }

    [Test]
    public async Task ComplianceReport_FiltersByLifecycleIdentityAndPreservesOrchardVarietyContext()
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var first = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId, "VersionA", CareEnforcementLevel.Mandatory);
        var (_, _, _, _, otherOwnerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var second = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, otherOwnerId, "VersionB", CareEnforcementLevel.Mandatory);
        var today = TimeProvider.System.GetVietnamToday();
        first.Season.Stages.Single().ExpectedCares.Single().UpdateDate(today, 0);
        second.Season.Stages.Single().ExpectedCares.Single().UpdateDate(today, 0);
        foreach (var data in new[] { first, second })
        {
            db.ProtocolAdoptions.Add(ProtocolAdoption.Create(data.Season.BaselineLifecycleId, data.Orchard.Id, TimeProvider.System.GetUtcNow()));
            var adjustment = data.Season.AdjustCarePlan(data.CareAction.Id, "Every 7 days", "Every 14 days",
                "Version filter exception", today, today, TimeProvider.System.GetUtcNow(),
                newCycleIntervalDays: 14, targetStageId: data.Season.Stages.Single().Id,
                baselineLifecycle: data.Season.BaselineLifecycle).Value;
            db.CarePlanAdjustments.Add(adjustment);
            db.HarvestRecords.Add(HarvestRecord.Create(data.Season.Id, data.Zone.Id, data.Unit.Id, "KG", today, 10m, data.Season).Value);
        }
        db.HarvestRecords.Add(HarvestRecord.Create(first.Season.Id, first.Zone.Id, first.Unit.Id, "KG", today.AddDays(-1), 10m, first.Season).Value);
        await db.SaveChangesAsync();
        var queries = scope.ServiceProvider.GetRequiredService<IProtocolComplianceQueries>();
        var report = await queries.GetComplianceReportAsync(today, today, today, 7, null, null, null,
            varietyLifecycleId: first.Season.BaselineLifecycleId);
        var detail = (await queries.GetOrchardComplianceDetailAsync(first.Orchard.Id, today, today, today, 7, null,
            varietyId: first.Variety.Id, varietyLifecycleId: first.Season.BaselineLifecycleId))!;
        var mismatch = (await queries.GetOrchardComplianceDetailAsync(first.Orchard.Id, today, today, today, 7, null,
            varietyId: second.Variety.Id, varietyLifecycleId: first.Season.BaselineLifecycleId))!;
        Assert.Multiple(() =>
        {
            Assert.That(report.UpcomingMandatoryCareItems.Select(e => e.CropSeasonId), Is.EqualTo(new[] { first.Season.Id }));
            Assert.That(report.Overview.DueMandatoryOccurrencesCount, Is.EqualTo(1));
            Assert.That(report.Adoptions.Single().VarietyLifecycleId, Is.EqualTo(first.Season.BaselineLifecycleId));
            Assert.That(report.Deviations.Single().CropSeasonId, Is.EqualTo(first.Season.Id));
            Assert.That(report.PhiWarnings.Single().CropSeasonId, Is.EqualTo(first.Season.Id));
            Assert.That(report.PhiWarnings.Single().HarvestDate, Is.EqualTo(today));
            Assert.That(detail.Adoptions, Is.EqualTo(report.Adoptions));
            Assert.That(detail.Deviations, Is.EqualTo(report.Deviations));
            Assert.That(detail.PhiWarnings.Select(w => w.HarvestRecordId), Is.EqualTo(report.PhiWarnings.Select(w => w.HarvestRecordId)));
            Assert.That(detail.DueMandatoryOccurrences.Single().CropSeasonId, Is.EqualTo(first.Season.Id));
            Assert.That(mismatch.Adoptions, Is.Empty);
            Assert.That(mismatch.Deviations, Is.Empty);
            Assert.That(mismatch.PhiWarnings, Is.Empty);
            Assert.That(detail.Summary, Is.EqualTo(report.OrchardSummaries.Single()));
            Assert.That(detail.VarietyId, Is.EqualTo(first.Variety.Id));
            Assert.That(detail.VarietyLifecycleId, Is.EqualTo(first.Season.BaselineLifecycleId));
            Assert.That(mismatch.Summary.SeasonsCount, Is.Zero);
            Assert.That(mismatch.DueMandatoryOccurrences, Is.Empty);
        });
    }

    [Test]
    public async Task ComplianceReport_PhiReassessesCurrentEvidenceInsteadOfStoredWarningFlag()
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (_, _, _, _, repId) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var data = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId, "Phi");
        var today = TimeProvider.System.GetVietnamToday();
        var harvest = HarvestRecord.Create(data.Season.Id, data.Zone.Id, data.Unit.Id, "KG", today, 10m, data.Season).Value;
        db.HarvestRecords.Add(harvest);
        await db.SaveChangesAsync();
        var queries = scope.ServiceProvider.GetRequiredService<IProtocolComplianceQueries>();
        var missing = await queries.GetComplianceReportAsync(today, today, today, 7, null, data.Orchard.Id, null);
        var dashboardQueries = scope.ServiceProvider.GetRequiredService<ICooperativeDashboardQueries>();
        var missingDashboard = await dashboardQueries.GetDashboardAsync(today, 10);
        Assert.That(missing.PhiWarnings.Single().PhiStatus, Is.EqualTo(PhiAssessmentStatus.InsufficientEvidence));
        await PhiHarvestTestData.SeedCoverageAsync(db, data.Season, ownerId, repId, today, nonUse: true);
        var safe = await queries.GetComplianceReportAsync(today, today, today, 7, null, data.Orchard.Id, null);
        Assert.That(safe.PhiWarnings, Is.Empty);
        var safeDashboard = await dashboardQueries.GetDashboardAsync(today, 10);
        Assert.That(safeDashboard.ProtocolGovernance!.ActivePhiWarningsCount,
            Is.EqualTo(missingDashboard.ProtocolGovernance!.ActivePhiWarningsCount - 1));
        await PhiHarvestTestData.SeedApplicationAsync(db, data.Season, ownerId, repId, today.AddDays(-1), 7);
        var violation = await queries.GetComplianceReportAsync(today, today, today, 7, null, data.Orchard.Id, null);
        var violationDashboard = await dashboardQueries.GetDashboardAsync(today, 10);
        Assert.That(violationDashboard.ProtocolGovernance!.ActivePhiWarningsCount,
            Is.EqualTo(missingDashboard.ProtocolGovernance!.ActivePhiWarningsCount));

        _factory.Reads.Reset();
        await queries.GetComplianceReportAsync(today, today, today, 7, null, data.Orchard.Id, null);
        var singleHarvestReads = _factory.Reads.Count;
        _factory.Reads.Reset();
        await dashboardQueries.GetDashboardAsync(today, 10);
        var singleDashboardReads = _factory.Reads.Count;
        for (var i = 0; i < 8; i++)
        {
            db.HarvestRecords.Add(HarvestRecord.Create(data.Season.Id, data.Zone.Id, data.Unit.Id, "KG", today, 10m, data.Season).Value);
        }
        await db.SaveChangesAsync();
        _factory.Reads.Reset();
        var manyHarvests = await queries.GetComplianceReportAsync(today, today, today, 7, null, data.Orchard.Id, null);
        var manyHarvestReads = _factory.Reads.Count;
        _factory.Reads.Reset();
        var manyDashboard = await dashboardQueries.GetDashboardAsync(today, 10);
        Assert.Multiple(() =>
        {
            Assert.That(manyHarvests.PhiWarnings, Has.Count.EqualTo(9));
            Assert.That(singleHarvestReads, Is.GreaterThan(0));
            Assert.That(manyHarvestReads, Is.EqualTo(singleHarvestReads), "Report SQL reads must not grow per harvest.");
            Assert.That(_factory.Reads.Count, Is.EqualTo(singleDashboardReads), "Dashboard SQL reads must not grow per harvest.");
            Assert.That(manyDashboard.ProtocolGovernance!.ActivePhiWarningsCount,
                Is.EqualTo(violationDashboard.ProtocolGovernance!.ActivePhiWarningsCount + 8));
        });
        Assert.Multiple(() =>
        {
            Assert.That(harvest.HasPhiWarning, Is.False);
            Assert.That(violation.PhiWarnings.Single().PhiStatus, Is.EqualTo(PhiAssessmentStatus.Violation));
            Assert.That(violation.PhiWarnings.Single().EarliestSafeHarvestDate, Is.EqualTo(today.AddDays(6)));
            Assert.That(violation.PhiWarnings.Single().ReasonCodes, Is.Not.Empty);
        });
    }
}
