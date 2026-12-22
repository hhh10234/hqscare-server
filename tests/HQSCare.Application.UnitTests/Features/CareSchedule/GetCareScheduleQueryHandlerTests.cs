using System.Reflection;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.CareSchedule;
using HQSCare.Application.Features.CareSchedule.Contracts;
using HQSCare.Application.Features.CareSchedule.Queries.GetCareSchedule;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using NetTopologySuite.Geometries;
using NUnit.Framework;
using HQSCare.Application.Features.CareSchedule.Common;

namespace HQSCare.Application.UnitTests.Features.CareSchedule;

[TestFixture]
public sealed class GetCareScheduleQueryHandlerTests
{
    private static readonly GeometryFactory _geometryFactory = new(new PrecisionModel(), 4326);
    private static readonly DateTimeOffset _fixedUtcNow = new(2026, 11, 23, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly _fixedAsOfDate = new(2026, 11, 23);

    private Guid _ownerAlphaId;
    private Guid _ownerBetaId;
    private MemberOrchard _orchardAlpha = null!;
    private MemberOrchard _foreignOrchard = null!;
    private Zone _zoneZ1 = null!;
    private Zone _zoneZ2 = null!;
    private CropSeason _seasonA = null!;
    private CropSeason _seasonB = null!;
    private CropSeason _seasonWithoutPlan = null!;
    private CropSeason _foreignSeason = null!;

    private FakeMemberOrchardRepository _orchardRepo = null!;
    private FakeCropSeasonRepository _seasonRepo = null!;
    private FakeCareScheduleQueries _queries = null!;
    private FakeCurrentUser _currentUser = null!;
    private CountingTimeProvider _timeProvider = null!;

    [SetUp]
    public void SetUp()
    {
        _ownerAlphaId = Guid.NewGuid();
        _ownerBetaId = Guid.NewGuid();

        _orchardAlpha = MemberOrchard.Create("Orchard Alpha", "Ben Tre", ownerId: _ownerAlphaId);
        _foreignOrchard = MemberOrchard.Create("Orchard Beta", "Tien Giang", ownerId: _ownerBetaId);

        _zoneZ1 = Zone.Create(_orchardAlpha.Id, "North Zone", CreateSquare(106.1, 10.1, 106.2, 10.2));
        _zoneZ2 = Zone.Create(_orchardAlpha.Id, "South Zone", CreateSquare(106.3, 10.3, 106.4, 10.4));
        var foreignZone = Zone.Create(_foreignOrchard.Id, "Foreign Zone", CreateSquare(106.5, 10.5, 106.6, 10.6));

        var varietyId = Guid.NewGuid();
        var lifecycleAlpha = VarietyLifecycle.Create(_orchardAlpha.Id, varietyId, new DateOnly(2026, 10, 1), 1).Value;
        var lStageAlpha = lifecycleAlpha.AddLifecycleStage(1, "Productive").Value;
        var sStageA1 = lStageAlpha.AddSeasonalStage(1, "Stage A1").Value;
        sStageA1.AddCareAction("Pruning", CareActionRecurrence.Recurring, 14, null);
        lStageAlpha.AddSeasonalStage(2, "Stage A2");

        _seasonA = CropSeason.Create(
            _zoneZ1.Id,
            varietyId,
            lStageAlpha.Id,
            lifecycleAlpha.Id,
            sStageA1.Id,
            "Season A",
            new DateOnly(2026, 11, 1),
            baselineLifecycle: lifecycleAlpha,
            zone: _zoneZ1).Value;
        _seasonA.ApplyCarePlan(lifecycleAlpha, new DateOnly(2026, 11, 1));

        _seasonB = CropSeason.Create(
            _zoneZ1.Id,
            varietyId,
            lStageAlpha.Id,
            lifecycleAlpha.Id,
            sStageA1.Id,
            "Season B",
            new DateOnly(2026, 10, 1),
            baselineLifecycle: lifecycleAlpha,
            zone: _zoneZ1).Value;
        _seasonB.ApplyCarePlan(lifecycleAlpha, new DateOnly(2026, 10, 1));
        _seasonB.CloseSeason(new DateOnly(2026, 11, 5), allTasksFinishedOrCancelled: true);

        _seasonWithoutPlan = CropSeason.Create(
            _zoneZ2.Id,
            varietyId,
            lStageAlpha.Id,
            lifecycleAlpha.Id,
            sStageA1.Id,
            "Season Without Plan",
            new DateOnly(2026, 11, 1),
            baselineLifecycle: lifecycleAlpha,
            zone: _zoneZ2).Value;
        _seasonWithoutPlan.AddStage(sStageA1.Id, 1, "Stage No Plan", new DateOnly(2026, 12, 30));

        var lifecycleBeta = VarietyLifecycle.Create(_foreignOrchard.Id, varietyId, new DateOnly(2026, 10, 1), 1).Value;
        var lStageBeta = lifecycleBeta.AddLifecycleStage(1, "Productive").Value;
        var sStageBeta = lStageBeta.AddSeasonalStage(1, "Foreign Stage").Value;
        _foreignSeason = CropSeason.Create(
            foreignZone.Id,
            varietyId,
            lStageBeta.Id,
            lifecycleBeta.Id,
            sStageBeta.Id,
            "Foreign Season",
            new DateOnly(2026, 11, 1),
            baselineLifecycle: lifecycleBeta,
            zone: foreignZone).Value;

        _orchardRepo = new FakeMemberOrchardRepository();
        _orchardRepo.Orchards.AddRange([_orchardAlpha, _foreignOrchard]);

        _seasonRepo = new FakeCropSeasonRepository();
        _seasonRepo.Seasons.AddRange([_seasonA, _seasonB, _seasonWithoutPlan, _foreignSeason]);

        _queries = new FakeCareScheduleQueries();
        _currentUser = new FakeCurrentUser(_ownerAlphaId);
        _timeProvider = new CountingTimeProvider(_fixedUtcNow);
    }

    private GetCareScheduleQueryHandler CreateHandler() =>
        new(_orchardRepo, _seasonRepo, _queries, _currentUser, _timeProvider);

    [Test]
    public async Task UT_SKD_001_CanonicalOverview_ReturnsUnifiedTimelineAndReadsClockOnce()
    {
        var expectedItems = BuildMasterOverviewItems();
        _queries.Response = BuildResponse(
            orchardId: _orchardAlpha.Id,
            orchardName: _orchardAlpha.OrchardName,
            cropSeasonId: null,
            cropSeasonName: null,
            hasSeasonalPlan: null,
            asOfDate: _fixedAsOfDate,
            summary: BuildSummary(9, 3, 1, 1, 2, 2),
            items: expectedItems,
            pageNumber: 1,
            pageSize: 20,
            totalCount: 9);

        var handler = CreateHandler();
        var query = new GetCareScheduleQuery(
            OrchardId: _orchardAlpha.Id,
            CropSeasonId: null,
            PageNumber: 1,
            PageSize: 20);

        var result = await handler.Handle(query, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.OrchardId, Is.EqualTo(_orchardAlpha.Id));
            Assert.That(result.Value.HasSeasonalPlan, Is.Null);
            Assert.That(result.Value.AsOfDate, Is.EqualTo(_fixedAsOfDate));
            Assert.That(result.Value.PagedTimeline.Items, Has.Count.EqualTo(9));
            Assert.That(result.Value.PagedTimeline.Items.Any(i => i.CropSeasonStageName == "Stage A2" && i.ItemKind == "ExpectedCare"), Is.False);
            Assert.That(_timeProvider.ReadCount, Is.EqualTo(1), "TimeProvider must be read exactly once per query operation.");
            Assert.That(_queries.CallCount, Is.EqualTo(1));
            Assert.That(_queries.LastOrchardId, Is.EqualTo(_orchardAlpha.Id));
            Assert.That(_queries.LastCropSeasonId, Is.Null);
            Assert.That(_queries.LastPageNumber, Is.EqualTo(1));
            Assert.That(_queries.LastPageSize, Is.EqualTo(20));
        });
    }

    [Test]
    public async Task UT_SKD_002_ConvenienceRouteByCropSeason_ResolvesOrchardOwnershipAndForwardsSeasonId()
    {
        var seasonAItems = BuildMasterOverviewItems()
            .Where(i => i.CropSeasonId == _seasonA.Id)
            .ToList();

        _queries.Response = BuildResponse(
            orchardId: _orchardAlpha.Id,
            orchardName: _orchardAlpha.OrchardName,
            cropSeasonId: _seasonA.Id,
            cropSeasonName: _seasonA.SeasonName,
            hasSeasonalPlan: true,
            asOfDate: _fixedAsOfDate,
            summary: BuildSummary(3, 3, 0, 0, 0, 1),
            items: seasonAItems,
            pageNumber: 1,
            pageSize: 20,
            totalCount: 3);

        var handler = CreateHandler();
        var query = new GetCareScheduleQuery(
            OrchardId: null,
            CropSeasonId: _seasonA.Id);

        var result = await handler.Handle(query, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.HasSeasonalPlan, Is.True);
            Assert.That(result.Value.OrchardId, Is.EqualTo(_orchardAlpha.Id));
            Assert.That(result.Value.CropSeasonId, Is.EqualTo(_seasonA.Id));
            Assert.That(result.Value.PagedTimeline.Items, Has.Count.EqualTo(3));
            Assert.That(_queries.CallCount, Is.EqualTo(1));
            Assert.That(_queries.LastOrchardId, Is.EqualTo(_orchardAlpha.Id));
            Assert.That(_queries.LastCropSeasonId, Is.EqualTo(_seasonA.Id));
        });
    }

    [Test]
    public async Task UT_SKD_003_SeasonWithoutSeasonalPlan_ReturnsHasSeasonalPlanFalseWithActualTasksOnly()
    {
        var unlinkedTasks = new List<CareScheduleItemResponse>
        {
            BuildActualItem("TSK-NP-1", new DateOnly(2026, 11, 20), "Scheduled", "Overdue", isOverdue: true, cropSeasonId: _seasonWithoutPlan.Id, cropSeasonName: _seasonWithoutPlan.SeasonName),
            BuildActualItem("TSK-NP-2", new DateOnly(2026, 11, 25), "Scheduled", "Normal", cropSeasonId: _seasonWithoutPlan.Id, cropSeasonName: _seasonWithoutPlan.SeasonName)
        };

        _queries.Response = BuildResponse(
            orchardId: _orchardAlpha.Id,
            orchardName: _orchardAlpha.OrchardName,
            cropSeasonId: _seasonWithoutPlan.Id,
            cropSeasonName: _seasonWithoutPlan.SeasonName,
            hasSeasonalPlan: false,
            asOfDate: _fixedAsOfDate,
            summary: BuildSummary(2, 1, 0, 0, 0, 0),
            items: unlinkedTasks,
            pageNumber: 1,
            pageSize: 20,
            totalCount: 2);

        var handler = CreateHandler();
        var query = new GetCareScheduleQuery(CropSeasonId: _seasonWithoutPlan.Id);

        var result = await handler.Handle(query, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.HasSeasonalPlan, Is.False);
            Assert.That(result.Value.PagedTimeline.Items, Has.Count.EqualTo(2));
            Assert.That(result.Value.PagedTimeline.Items.All(i => i.ItemKind == "ActualTask"), Is.True);
            Assert.That(result.Value.SummaryMetrics.TotalItems, Is.EqualTo(2));
            Assert.That(result.Value.SummaryMetrics.PlannedCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task UT_SKD_004_ClosedSeasonWithHistoricalPlan_PreservesHistoricalTasksAndZeroExpectedCares()
    {
        var closedItems = new List<CareScheduleItemResponse>
        {
            BuildActualItem("TSK-B-1", new DateOnly(2026, 10, 10), "Verified", "Normal", cropSeasonId: _seasonB.Id, cropSeasonName: _seasonB.SeasonName),
            BuildActualItem("TSK-B-2", new DateOnly(2026, 10, 15), "Cancelled", "Normal", cropSeasonId: _seasonB.Id, cropSeasonName: _seasonB.SeasonName)
        };

        _queries.Response = BuildResponse(
            orchardId: _orchardAlpha.Id,
            orchardName: _orchardAlpha.OrchardName,
            cropSeasonId: _seasonB.Id,
            cropSeasonName: _seasonB.SeasonName,
            hasSeasonalPlan: true,
            asOfDate: _fixedAsOfDate,
            summary: BuildSummary(2, 0, 0, 0, 1, 0),
            items: closedItems,
            pageNumber: 1,
            pageSize: 20,
            totalCount: 2);

        var handler = CreateHandler();
        var query = new GetCareScheduleQuery(CropSeasonId: _seasonB.Id);

        var result = await handler.Handle(query, CancellationToken.None);

        string[] expectedClosedNames = ["TSK-B-1", "TSK-B-2"];
        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.HasSeasonalPlan, Is.True);
            Assert.That(result.Value.PagedTimeline.Items.Where(i => i.ItemKind == "ExpectedCare"), Is.Empty);
            Assert.That(result.Value.PagedTimeline.Items.Select(i => i.TargetDescription), Is.EquivalentTo(expectedClosedNames));
        });
    }

    [TestCase("M1", new[] { "Scheduled" })]
    [TestCase("M2", new[] { "InProgress" })]
    [TestCase("M3", new[] { "Completed" })]
    [TestCase("M4", new[] { "Cancelled", "Scheduled" })]
    [TestCase("M4b", new[] { "Cancelled", "Completed" })]
    public async Task UT_SKD_005_ReconciliationOpenTasks_PropagatesHiddenExpectedAndPreservedActuals(string ruleCode, string[] actualStatuses)
    {
        var items = actualStatuses
            .Select((st, idx) => BuildActualItem($"TSK-{ruleCode}-{idx + 1}", new DateOnly(2026, 11, 20 + idx), st, st == "Completed" ? "WaitingVerification" : "Overdue"))
            .ToList();

        _queries.Response = BuildResponse(
            orchardId: _orchardAlpha.Id,
            orchardName: _orchardAlpha.OrchardName,
            cropSeasonId: null,
            cropSeasonName: null,
            hasSeasonalPlan: null,
            asOfDate: _fixedAsOfDate,
            summary: BuildSummary(items.Count, items.Count(i => i.IsOverdue), 0, items.Count(i => i.IsWaitingVerification), items.Count(i => i.Status == "Completed"), 0),
            items: items,
            pageNumber: 1,
            pageSize: 20,
            totalCount: items.Count);

        var handler = CreateHandler();
        var result = await handler.Handle(new GetCareScheduleQuery(OrchardId: _orchardAlpha.Id), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_queries.CallCount, Is.EqualTo(1));
            Assert.That(result.Value.PagedTimeline.Items.Any(i => i.ItemKind == "ExpectedCare"), Is.False);
            Assert.That(result.Value.PagedTimeline.Items.Select(i => i.Status), Is.EquivalentTo(actualStatuses));
        });
    }

    [TestCase("M5a", false)]
    [TestCase("M5b", true)]
    public async Task UT_SKD_006_ReconciliationFutureExpectedAfterVerified_PropagatesPlannedExpectedAndHistory(string subCase, bool includeCancelled)
    {
        var expectedId = Guid.NewGuid();
        var items = new List<CareScheduleItemResponse>
        {
            BuildActualItem($"TSK-{subCase}-V1", new DateOnly(2026, 11, 10), "Verified", "Normal", expectedCareId: expectedId),
            BuildActualItem($"TSK-{subCase}-V2", new DateOnly(2026, 11, 20), "Verified", "Normal", expectedCareId: expectedId)
        };
        if (includeCancelled)
        {
            items.Add(BuildActualItem($"TSK-{subCase}-C1", new DateOnly(2026, 11, 15), "Cancelled", "Normal", expectedCareId: expectedId));
        }

        items.Add(BuildExpectedItem($"EXP-{subCase}", new DateOnly(2026, 11, 25), "Normal", id: expectedId));

        _queries.Response = BuildResponse(
            orchardId: _orchardAlpha.Id,
            orchardName: _orchardAlpha.OrchardName,
            cropSeasonId: null,
            cropSeasonName: null,
            hasSeasonalPlan: null,
            asOfDate: _fixedAsOfDate,
            summary: BuildSummary(items.Count, 0, 0, 0, 2, 1),
            items: items,
            pageNumber: 1,
            pageSize: 20,
            totalCount: items.Count);

        var handler = CreateHandler();
        var result = await handler.Handle(new GetCareScheduleQuery(OrchardId: _orchardAlpha.Id), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            var expected = result.Value.PagedTimeline.Items.SingleOrDefault(i => i.ItemKind == "ExpectedCare");
            Assert.That(expected, Is.Not.Null);
            Assert.That(expected!.Status, Is.EqualTo("Planned"));
            Assert.That(expected.ScheduledDate, Is.EqualTo(new DateOnly(2026, 11, 25)));
            Assert.That(result.Value.PagedTimeline.Items.Count(i => i.ItemKind == "ActualTask"), Is.EqualTo(includeCancelled ? 3 : 2));
        });
    }

    [TestCase("M6a", 20, false)]
    [TestCase("M6b", 20, true)]
    [TestCase("M7a", 15, false)]
    [TestCase("M7b", 15, true)]
    public async Task UT_SKD_007_ReconciliationEqualOrPastExpectedOnVerified_HidesExpectedAndPreservesHistory(
        string subCase,
        int expectedDay,
        bool includeCancelled)
    {
        var expectedId = Guid.NewGuid();
        var items = new List<CareScheduleItemResponse>
        {
            BuildActualItem($"TSK-{subCase}-V1", new DateOnly(2026, 11, 10), "Verified", "Normal", expectedCareId: expectedId),
            BuildActualItem($"TSK-{subCase}-V2", new DateOnly(2026, 11, 20), "Verified", "Normal", expectedCareId: expectedId)
        };
        if (includeCancelled)
        {
            items.Add(BuildActualItem($"TSK-{subCase}-C1", new DateOnly(2026, 11, expectedDay), "Cancelled", "Normal", expectedCareId: expectedId));
        }

        _queries.Response = BuildResponse(
            orchardId: _orchardAlpha.Id,
            orchardName: _orchardAlpha.OrchardName,
            cropSeasonId: null,
            cropSeasonName: null,
            hasSeasonalPlan: null,
            asOfDate: _fixedAsOfDate,
            summary: BuildSummary(items.Count, 0, 0, 0, 2, 0),
            items: items,
            pageNumber: 1,
            pageSize: 20,
            totalCount: items.Count);

        var handler = CreateHandler();
        var result = await handler.Handle(new GetCareScheduleQuery(OrchardId: _orchardAlpha.Id), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.PagedTimeline.Items.Any(i => i.ItemKind == "ExpectedCare"), Is.False);
            Assert.That(result.Value.PagedTimeline.Items, Has.Count.EqualTo(includeCancelled ? 3 : 2));
        });
    }

    [Test]
    public async Task UT_SKD_008_ReconciliationZeroTasksAndAllCancelled_PropagatesPlannedExpectedCaresAndCancelledTasks()
    {
        var exp08Id = Guid.NewGuid();
        var exp09Id = Guid.NewGuid();
        var items = new List<CareScheduleItemResponse>
        {
            BuildActualItem("TSK-C2", new DateOnly(2026, 11, 24), "Cancelled", "Normal", expectedCareId: exp09Id),
            BuildActualItem("TSK-C3", new DateOnly(2026, 11, 25), "Cancelled", "Normal", expectedCareId: exp09Id),
            BuildExpectedItem("EXP-08", new DateOnly(2026, 11, 26), "Normal", id: exp08Id),
            BuildExpectedItem("EXP-09", new DateOnly(2026, 11, 27), "Normal", id: exp09Id)
        };

        _queries.Response = BuildResponse(
            orchardId: _orchardAlpha.Id,
            orchardName: _orchardAlpha.OrchardName,
            cropSeasonId: null,
            cropSeasonName: null,
            hasSeasonalPlan: null,
            asOfDate: _fixedAsOfDate,
            summary: BuildSummary(4, 0, 0, 0, 0, 2),
            items: items,
            pageNumber: 1,
            pageSize: 20,
            totalCount: 4);

        var handler = CreateHandler();
        var result = await handler.Handle(new GetCareScheduleQuery(OrchardId: _orchardAlpha.Id), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            var expected = result.Value.PagedTimeline.Items.Where(i => i.ItemKind == "ExpectedCare").ToList();
            Assert.That(expected, Has.Count.EqualTo(2));
            Assert.That(expected.All(e => e.Status == "Planned"), Is.True);
            var cancelled = result.Value.PagedTimeline.Items.Where(i => i.Status == "Cancelled").ToList();
            Assert.That(cancelled, Has.Count.EqualTo(2));
        });
    }

    [Test]
    public async Task UT_SKD_009_LinkedIdSubsumptionDisplayRule_PropagatesOpenTaskAndHidesPostponedExpected()
    {
        var exp10Id = Guid.NewGuid();
        var items = new List<CareScheduleItemResponse>
        {
            BuildActualItem("TSK-OPEN", new DateOnly(2026, 11, 10), "Scheduled", "Overdue", isOverdue: true, expectedCareId: exp10Id)
        };

        _queries.Response = BuildResponse(
            orchardId: _orchardAlpha.Id,
            orchardName: _orchardAlpha.OrchardName,
            cropSeasonId: null,
            cropSeasonName: null,
            hasSeasonalPlan: null,
            asOfDate: _fixedAsOfDate,
            summary: BuildSummary(1, 1, 0, 0, 0, 0),
            items: items,
            pageNumber: 1,
            pageSize: 20,
            totalCount: 1);

        var handler = CreateHandler();
        var result = await handler.Handle(new GetCareScheduleQuery(OrchardId: _orchardAlpha.Id), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.PagedTimeline.Items, Has.Count.EqualTo(1));
            Assert.That(result.Value.PagedTimeline.Items[0].ItemKind, Is.EqualTo("ActualTask"));
            Assert.That(result.Value.PagedTimeline.Items[0].Status, Is.EqualTo("Scheduled"));
            Assert.That(result.Value.PagedTimeline.Items[0].ScheduledDate, Is.EqualTo(new DateOnly(2026, 11, 10)));
            Assert.That(result.Value.PagedTimeline.Items[0].ExpectedCareId, Is.EqualTo(exp10Id));
        });
    }

    [Test]
    public async Task UT_SKD_010_QueryAbstractionBoundary_InvokesBoundedQueryServiceWithoutMaterializingEntities()
    {
        _queries.Response = BuildResponse(
            orchardId: _orchardAlpha.Id,
            orchardName: _orchardAlpha.OrchardName,
            cropSeasonId: null,
            cropSeasonName: null,
            hasSeasonalPlan: null,
            asOfDate: _fixedAsOfDate,
            summary: BuildSummary(0, 0, 0, 0, 0, 0),
            items: [],
            pageNumber: 1,
            pageSize: 20,
            totalCount: 0);

        var ctors = typeof(GetCareScheduleQueryHandler).GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        var paramTypes = ctors.Single().GetParameters().Select(p => p.ParameterType).ToArray();

        Assert.Multiple(() =>
        {
            Assert.That(paramTypes, Does.Contain(typeof(ICareScheduleQueries)));
            Assert.That(paramTypes, Does.Not.Contain(typeof(ICareTaskRepository)),
                "Handler must delegate bounded DTO projection to ICareScheduleQueries instead of loading task entities.");
            Assert.That(paramTypes, Does.Not.Contain(typeof(IUnitOfWork)),
                "Read-only query handler must not depend on IUnitOfWork.");
        });

        var handler = CreateHandler();
        var result = await handler.Handle(new GetCareScheduleQuery(OrchardId: _orchardAlpha.Id), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_queries.CallCount, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task UT_SKD_011_ActiveFilterConjunction_ForwardsAllQueryParametersWithoutOmission()
    {
        var stageA1Id = _seasonA.Stages.Single(s => s.Status == CropSeasonStageStatus.Active).Id;
        var fromDate = new DateOnly(2026, 11, 21);
        var toDate = new DateOnly(2026, 11, 30);
        using var cts = new CancellationTokenSource();

        _queries.Response = BuildResponse(
            orchardId: _orchardAlpha.Id,
            orchardName: _orchardAlpha.OrchardName,
            cropSeasonId: _seasonA.Id,
            cropSeasonName: _seasonA.SeasonName,
            hasSeasonalPlan: true,
            asOfDate: _fixedAsOfDate,
            summary: BuildSummary(1, 1, 0, 0, 0, 0),
            items: [BuildActualItem("TSK-A1-2", new DateOnly(2026, 11, 22), "InProgress", "Overdue", isOverdue: true)],
            pageNumber: 2,
            pageSize: 15,
            totalCount: 1);

        var handler = CreateHandler();
        var query = new GetCareScheduleQuery(
            OrchardId: _orchardAlpha.Id,
            CropSeasonId: _seasonA.Id,
            ZoneId: _zoneZ1.Id,
            StageId: stageA1Id,
            FromDate: fromDate,
            ToDate: toDate,
            CareType: "Recurring",
            Status: "Scheduled,InProgress",
            OperationalState: "Overdue",
            PageNumber: 2,
            PageSize: 15);

        var result = await handler.Handle(query, cts.Token);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_queries.CallCount, Is.EqualTo(1));
            Assert.That(_queries.LastOrchardId, Is.EqualTo(_orchardAlpha.Id));
            Assert.That(_queries.LastOwnerId, Is.EqualTo(_ownerAlphaId));
            Assert.That(_queries.LastCropSeasonId, Is.EqualTo(_seasonA.Id));
            Assert.That(_queries.LastZoneId, Is.EqualTo(_zoneZ1.Id));
            Assert.That(_queries.LastStageId, Is.EqualTo(stageA1Id));
            Assert.That(_queries.LastFromDate, Is.EqualTo(fromDate));
            Assert.That(_queries.LastToDate, Is.EqualTo(toDate));
            Assert.That(_queries.LastCareType, Is.EqualTo("Recurring"));
            Assert.That(_queries.LastStatus, Is.EqualTo("Scheduled,InProgress"));
            Assert.That(_queries.LastOperationalState, Is.EqualTo("Overdue"));
            Assert.That(_queries.LastPageNumber, Is.EqualTo(2));
            Assert.That(_queries.LastPageSize, Is.EqualTo(15));
            Assert.That(_queries.LastAsOfDate, Is.EqualTo(_fixedAsOfDate));
            Assert.That(_queries.LastCancellationToken, Is.EqualTo(cts.Token));
        });
    }

    [Test]
    public async Task UT_SKD_012_CareTypeRecurringFilter_ForwardsCareTypeAndPropagatesMatchingItems()
    {
        var recurringSubset = new List<CareScheduleItemResponse>
        {
            BuildActualItem("TSK-B-1", new DateOnly(2026, 11, 1), "Verified", "Normal"),
            BuildActualItem("TSK-B-2", new DateOnly(2026, 11, 2), "Cancelled", "Normal"),
            BuildActualItem("TSK-A1-1", new DateOnly(2026, 11, 10), "Scheduled", "Overdue", isOverdue: true),
            BuildExpectedItem("EXP-A1-1", new DateOnly(2026, 11, 20), "Overdue", isOverdue: true),
            BuildActualItem("TSK-A1-2", new DateOnly(2026, 11, 22), "InProgress", "Overdue", isOverdue: true)
        };

        _queries.Response = BuildResponse(
            orchardId: _orchardAlpha.Id,
            orchardName: _orchardAlpha.OrchardName,
            cropSeasonId: null,
            cropSeasonName: null,
            hasSeasonalPlan: null,
            asOfDate: _fixedAsOfDate,
            summary: BuildSummary(5, 3, 0, 0, 1, 1),
            items: recurringSubset,
            pageNumber: 1,
            pageSize: 20,
            totalCount: 5);

        var handler = CreateHandler();
        var result = await handler.Handle(
            new GetCareScheduleQuery(OrchardId: _orchardAlpha.Id, CareType: "Recurring"),
            CancellationToken.None);

        string[] expectedNames = ["TSK-B-1", "TSK-B-2", "TSK-A1-1", "EXP-A1-1", "TSK-A1-2"];
        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_queries.LastCareType, Is.EqualTo("Recurring"));
            Assert.That(result.Value.PagedTimeline.Items, Has.Count.EqualTo(5));
            Assert.That(result.Value.PagedTimeline.Items.Select(i => i.TargetDescription),
                Is.EqualTo(expectedNames));
        });
    }

    [Test]
    public async Task UT_SKD_013_SpatialZoneFilter_ForwardsZoneIdAcrossAbstraction()
    {
        _queries.Response = BuildResponse(
            orchardId: _orchardAlpha.Id,
            orchardName: _orchardAlpha.OrchardName,
            cropSeasonId: null,
            cropSeasonName: null,
            hasSeasonalPlan: null,
            asOfDate: _fixedAsOfDate,
            summary: BuildSummary(4, 1, 0, 0, 0, 0),
            items:
            [
                BuildActualItem("Zone task", new DateOnly(2026, 11, 20), "Scheduled", "Overdue", isOverdue: true, targetScope: "Zone"),
                BuildActualItem("Row task", new DateOnly(2026, 11, 24), "Scheduled", "Normal", targetScope: "Row"),
                BuildActualItem("Plant task", new DateOnly(2026, 11, 25), "Scheduled", "Normal", targetScope: "Plant"),
                BuildActualItem("SpecificPlants task", new DateOnly(2026, 11, 26), "Scheduled", "Normal", targetScope: "SpecificPlants")
            ],
            pageNumber: 1,
            pageSize: 20,
            totalCount: 4);

        var handler = CreateHandler();
        var result = await handler.Handle(
            new GetCareScheduleQuery(OrchardId: _orchardAlpha.Id, ZoneId: _zoneZ1.Id),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_queries.LastZoneId, Is.EqualTo(_zoneZ1.Id));
            Assert.That(result.Value.PagedTimeline.Items, Has.Count.EqualTo(4));
        });
    }

    [Test]
    public async Task UT_SKD_014_MultiPlantTaskDeduplication_ForwardsZoneIdAndPreservesSingleTaskItem()
    {
        var specificTaskId = Guid.NewGuid();
        _queries.Response = BuildResponse(
            orchardId: _orchardAlpha.Id,
            orchardName: _orchardAlpha.OrchardName,
            cropSeasonId: null,
            cropSeasonName: null,
            hasSeasonalPlan: null,
            asOfDate: _fixedAsOfDate,
            summary: BuildSummary(1, 0, 0, 0, 0, 0),
            items:
            [
                BuildActualItem("TSK-SPEC", new DateOnly(2026, 11, 25), "Scheduled", "Normal", id: specificTaskId, targetScope: "SpecificPlants")
            ],
            pageNumber: 1,
            pageSize: 20,
            totalCount: 1);

        var handler = CreateHandler();
        var result = await handler.Handle(
            new GetCareScheduleQuery(OrchardId: _orchardAlpha.Id, ZoneId: _zoneZ1.Id),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_queries.LastZoneId, Is.EqualTo(_zoneZ1.Id));
            Assert.That(result.Value.PagedTimeline.Items.Count(i => i.Id == specificTaskId), Is.EqualTo(1));
        });
    }

    [TestCase("ActualTask", "Completed", 2026, 11, 20, CareScheduleOperationalState.WaitingVerification)]
    [TestCase("ActualTask", "Scheduled", 2026, 11, 20, CareScheduleOperationalState.Overdue)]
    [TestCase("ActualTask", "Scheduled", 2026, 11, 23, CareScheduleOperationalState.Due)]
    [TestCase("ActualTask", "Verified", 2026, 11, 20, CareScheduleOperationalState.Normal)]
    [TestCase("ActualTask", "Cancelled", 2026, 11, 20, CareScheduleOperationalState.Normal)]
    [TestCase("ExpectedCare", "Planned", 2026, 11, 20, CareScheduleOperationalState.Overdue)]
    [TestCase("ExpectedCare", "Planned", 2026, 11, 23, CareScheduleOperationalState.Due)]
    [TestCase("ExpectedCare", "Planned", 2026, 11, 25, CareScheduleOperationalState.Normal)]
    public void UT_SKD_015_OperationalStatePrecedence_EvaluatesWaitingOverdueDueNormal(
        string itemKind,
        string status,
        int year,
        int month,
        int day,
        string expectedState)
    {
        var scheduledDate = new DateOnly(year, month, day);

        var actualState = CareScheduleOperationalState.ComputeState(itemKind, status, scheduledDate, _fixedAsOfDate);

        Assert.That(actualState, Is.EqualTo(expectedState));
    }

    [TestCase("Scheduled", true)]
    [TestCase("InProgress", true)]
    [TestCase("Planned", true)]
    [TestCase("Completed", false)]
    [TestCase("Verified", false)]
    [TestCase("Cancelled", false)]
    public void UT_SKD_016_IsOverdueEligibility_ReturnsExpectedFlagForPastScheduledDate(string status, bool expectedOverdue)
    {
        var yesterday = new DateOnly(2026, 11, 22);

        var isOverdue = CareScheduleOperationalState.ComputeIsOverdue(status, yesterday, _fixedAsOfDate);

        Assert.That(isOverdue, Is.EqualTo(expectedOverdue));
    }

    [TestCase("Scheduled", 2026, 11, 23, true)]
    [TestCase("InProgress", 2026, 11, 23, true)]
    [TestCase("Planned", 2026, 11, 23, true)]
    [TestCase("Completed", 2026, 11, 23, false)]
    [TestCase("Verified", 2026, 11, 23, false)]
    [TestCase("Cancelled", 2026, 11, 23, false)]
    [TestCase("Scheduled", 2026, 11, 24, false)]
    [TestCase("InProgress", 2026, 11, 24, false)]
    [TestCase("Planned", 2026, 11, 24, false)]
    public void UT_SKD_017_IsDueStrictSingleDayRule_ReturnsTrueOnlyOnAsOfDateForOpenStatuses(
        string status,
        int year,
        int month,
        int day,
        bool expectedDue)
    {
        var scheduledDate = new DateOnly(year, month, day);

        var isDue = CareScheduleOperationalState.ComputeIsDue(status, scheduledDate, _fixedAsOfDate);

        Assert.That(isDue, Is.EqualTo(expectedDue));
    }

    [Test]
    public async Task UT_SKD_018_SummaryMetricsComputedBeforePagination_PreservesFullCountsWhenPageSizeIsSmall()
    {
        var pagedTwoItems = BuildMasterOverviewItems().Take(2).ToList();
        _queries.Response = BuildResponse(
            orchardId: _orchardAlpha.Id,
            orchardName: _orchardAlpha.OrchardName,
            cropSeasonId: null,
            cropSeasonName: null,
            hasSeasonalPlan: null,
            asOfDate: _fixedAsOfDate,
            summary: BuildSummary(
                totalItems: 9,
                overdueCount: 3,
                dueCount: 1,
                waitingVerificationCount: 1,
                completedVerifiedCount: 2,
                plannedCount: 2),
            items: pagedTwoItems,
            pageNumber: 1,
            pageSize: 2,
            totalCount: 9);

        var handler = CreateHandler();
        var result = await handler.Handle(
            new GetCareScheduleQuery(OrchardId: _orchardAlpha.Id, PageNumber: 1, PageSize: 2),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.PagedTimeline.Items, Has.Count.EqualTo(2));
            Assert.That(result.Value.SummaryMetrics.TotalItems, Is.EqualTo(9));
            Assert.That(result.Value.SummaryMetrics.OverdueCount, Is.EqualTo(3));
            Assert.That(result.Value.SummaryMetrics.DueCount, Is.EqualTo(1));
            Assert.That(result.Value.SummaryMetrics.WaitingVerificationCount, Is.EqualTo(1));
            Assert.That(result.Value.SummaryMetrics.CompletedVerifiedCount, Is.EqualTo(2));
            Assert.That(result.Value.SummaryMetrics.PlannedCount, Is.EqualTo(2));
        });
    }

    [Test]
    public async Task UT_SKD_019_DtoProjectionAndRowVersionNullability_MapsExpectedVsActualFieldsAccurately()
    {
        var expectedId = Guid.NewGuid();
        var taskId = Guid.NewGuid();
        var actionId = Guid.NewGuid();
        var expectedDto = BuildExpectedItem("Zone North", new DateOnly(2026, 11, 20), "Overdue", isOverdue: true, id: expectedId, careActionId: actionId);
        var actualDto = BuildActualItem(
            "Zone North",
            new DateOnly(2026, 11, 22),
            "Scheduled",
            "Overdue",
            isOverdue: true,
            id: taskId,
            taskType: "RoutineCare",
            executionMethod: "Worker",
            rowVersion: "AQIDBAUGBwg=");

        _queries.Response = BuildResponse(
            orchardId: _orchardAlpha.Id,
            orchardName: _orchardAlpha.OrchardName,
            cropSeasonId: null,
            cropSeasonName: null,
            hasSeasonalPlan: null,
            asOfDate: _fixedAsOfDate,
            summary: BuildSummary(2, 2, 0, 0, 0, 1),
            items: [expectedDto, actualDto],
            pageNumber: 1,
            pageSize: 20,
            totalCount: 2);

        var handler = CreateHandler();
        var result = await handler.Handle(new GetCareScheduleQuery(OrchardId: _orchardAlpha.Id), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        var exp = result.Value.PagedTimeline.Items[0];
        var act = result.Value.PagedTimeline.Items[1];

        Assert.Multiple(() =>
        {
            Assert.That(exp.ItemKind, Is.EqualTo("ExpectedCare"));
            Assert.That(exp.Status, Is.EqualTo("Planned"));
            Assert.That(exp.RowVersion, Is.Null);
            Assert.That(exp.TaskType, Is.Null);
            Assert.That(exp.ExecutionMethod, Is.Null);
            Assert.That(exp.ExpectedCareId, Is.EqualTo(exp.Id));
            Assert.That(exp.CareActionId, Is.EqualTo(actionId));

            Assert.That(act.ItemKind, Is.EqualTo("ActualTask"));
            Assert.That(act.RowVersion, Is.EqualTo("AQIDBAUGBwg="));
            Assert.That(act.TaskType, Is.AnyOf("RoutineCare", "Corrective"));
            Assert.That(act.ExecutionMethod, Is.AnyOf("Personal", "Worker"));
        });
    }

    [Test]
    public async Task UT_SKD_020_StrictReadOnlyInvariant_DoesNotImplementCommandOrInjectMutationServices()
    {
        var queryInterfaces = typeof(GetCareScheduleQuery).GetInterfaces();
        var ctorParams = typeof(GetCareScheduleQueryHandler)
            .GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Single()
            .GetParameters()
            .Select(p => p.ParameterType)
            .ToArray();

        Assert.Multiple(() =>
        {
            Assert.That(queryInterfaces.Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(ICommand<>)), Is.False,
                "GetCareScheduleQuery must not implement ICommand<T> so UnitOfWorkBehaviour is never triggered.");
            Assert.That(ctorParams, Does.Not.Contain(typeof(IUnitOfWork)));
            Assert.That(ctorParams, Does.Not.Contain(typeof(IChangeHistoryRepository)));
            Assert.That(ctorParams, Does.Not.Contain(typeof(ICareTaskRepository)));
            Assert.That(ctorParams.Any(t => t.FullName?.Contains("EntityFrameworkCore", StringComparison.Ordinal) == true), Is.False);
        });

        _queries.Response = BuildResponse(
            orchardId: _orchardAlpha.Id,
            orchardName: _orchardAlpha.OrchardName,
            cropSeasonId: null,
            cropSeasonName: null,
            hasSeasonalPlan: null,
            asOfDate: _fixedAsOfDate,
            summary: BuildSummary(0, 0, 0, 0, 0, 0),
            items: [],
            pageNumber: 1,
            pageSize: 20,
            totalCount: 0);

        var handler = CreateHandler();
        var result = await handler.Handle(new GetCareScheduleQuery(OrchardId: _orchardAlpha.Id), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(_orchardRepo.Orchards, Has.Count.EqualTo(2));
        Assert.That(_seasonRepo.Seasons, Has.Count.EqualTo(4));
    }

    [Test]
    public async Task UT_SKD_027_VietnamUtcPlus7ClockBoundaryAndSingleOperationInvariance()
    {
        var scheduledDate = new DateOnly(2026, 11, 23);

        // Op 1: 2026-11-23T16:59:59Z == 2026-11-23 23:59:59 UTC+7 -> Due
        var clock1 = new CountingTimeProvider(new DateTimeOffset(2026, 11, 23, 16, 59, 59, TimeSpan.Zero));
        var queries1 = new FakeCareScheduleQueries
        {
            ResponseFactory = () => BuildResponse(
                _orchardAlpha.Id,
                _orchardAlpha.OrchardName,
                null,
                null,
                null,
                new DateOnly(2026, 11, 23),
                BuildSummary(1, 0, 1, 0, 0, 0),
                [BuildActualItem("TSK-MID", scheduledDate, "Scheduled", "Due", isDue: true)],
                1,
                20,
                1)
        };
        var handler1 = new GetCareScheduleQueryHandler(_orchardRepo, _seasonRepo, queries1, _currentUser, clock1);
        var res1 = await handler1.Handle(new GetCareScheduleQuery(OrchardId: _orchardAlpha.Id), CancellationToken.None);

        // Op 2: 2026-11-23T17:00:00Z == 2026-11-24 00:00:00 UTC+7 -> Overdue
        var clock2 = new CountingTimeProvider(new DateTimeOffset(2026, 11, 23, 17, 0, 0, TimeSpan.Zero));
        var queries2 = new FakeCareScheduleQueries
        {
            ResponseFactory = () => BuildResponse(
                _orchardAlpha.Id,
                _orchardAlpha.OrchardName,
                null,
                null,
                null,
                new DateOnly(2026, 11, 24),
                BuildSummary(1, 1, 0, 0, 0, 0),
                [BuildActualItem("TSK-MID", scheduledDate, "Scheduled", "Overdue", isOverdue: true)],
                1,
                20,
                1)
        };
        var handler2 = new GetCareScheduleQueryHandler(_orchardRepo, _seasonRepo, queries2, _currentUser, clock2);
        var res2 = await handler2.Handle(new GetCareScheduleQuery(OrchardId: _orchardAlpha.Id), CancellationToken.None);

        // Single operation ticking past midnight mid-execution: asOfDate cached once before query execution
        var singleOpClock = new CountingTimeProvider(new DateTimeOffset(2026, 11, 23, 16, 59, 59, TimeSpan.Zero));
        var queriesSingle = new FakeCareScheduleQueries
        {
            OnBeforeReturn = () => singleOpClock.SetUtcNow(new DateTimeOffset(2026, 11, 23, 17, 0, 1, TimeSpan.Zero)),
            ResponseFactory = () => BuildResponse(
                _orchardAlpha.Id,
                _orchardAlpha.OrchardName,
                null,
                null,
                null,
                new DateOnly(2026, 11, 23),
                BuildSummary(1, 0, 1, 0, 0, 0),
                [BuildActualItem("TSK-MID", scheduledDate, "Scheduled", "Due", isDue: true)],
                1,
                20,
                1)
        };
        var handlerSingle = new GetCareScheduleQueryHandler(_orchardRepo, _seasonRepo, queriesSingle, _currentUser, singleOpClock);
        var resSingle = await handlerSingle.Handle(new GetCareScheduleQuery(OrchardId: _orchardAlpha.Id), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(res1.IsSuccess, Is.True);
            Assert.That(clock1.ReadCount, Is.EqualTo(1));
            Assert.That(queries1.LastAsOfDate, Is.EqualTo(new DateOnly(2026, 11, 23)));
            Assert.That(CareScheduleOperationalState.ComputeState("ActualTask", "Scheduled", scheduledDate, queries1.LastAsOfDate),
                Is.EqualTo(CareScheduleOperationalState.Due));

            Assert.That(res2.IsSuccess, Is.True);
            Assert.That(clock2.ReadCount, Is.EqualTo(1));
            Assert.That(queries2.LastAsOfDate, Is.EqualTo(new DateOnly(2026, 11, 24)));
            Assert.That(CareScheduleOperationalState.ComputeState("ActualTask", "Scheduled", scheduledDate, queries2.LastAsOfDate),
                Is.EqualTo(CareScheduleOperationalState.Overdue));

            Assert.That(resSingle.IsSuccess, Is.True);
            Assert.That(singleOpClock.ReadCount, Is.EqualTo(1),
                "Single query operation must cache asOfDate once even if clock ticks past midnight during query execution.");
            Assert.That(queriesSingle.LastAsOfDate, Is.EqualTo(new DateOnly(2026, 11, 23)));
        });
    }

    [Test]
    public async Task UT_SKD_028_MissingOrForeignOrchard_ReturnsIdenticalNotFoundAndNeverInvokesQueries()
    {
        var handler = CreateHandler();
        var missingOrchardId = Guid.NewGuid();

        var missingResult = await handler.Handle(new GetCareScheduleQuery(OrchardId: missingOrchardId), CancellationToken.None);
        var foreignResult = await handler.Handle(new GetCareScheduleQuery(OrchardId: _foreignOrchard.Id), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(missingResult.IsFailure, Is.True);
            Assert.That(missingResult.Error.Type, Is.EqualTo(ErrorType.NotFound));
            Assert.That(missingResult.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFoundCode));

            Assert.That(foreignResult.IsFailure, Is.True);
            Assert.That(foreignResult.Error.Type, Is.EqualTo(ErrorType.NotFound));
            Assert.That(foreignResult.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFoundCode));

            Assert.That(_queries.CallCount, Is.EqualTo(0), "ICareScheduleQueries must never be called when orchard ownership fails.");
        });
    }

    [Test]
    public async Task UT_SKD_029_MissingOrForeignCropSeason_ReturnsCropSeasonNotFoundAndNeverInvokesQueries()
    {
        var handler = CreateHandler();
        var missingSeasonId = Guid.NewGuid();

        var missingResult = await handler.Handle(new GetCareScheduleQuery(CropSeasonId: missingSeasonId), CancellationToken.None);
        var foreignResult = await handler.Handle(new GetCareScheduleQuery(CropSeasonId: _foreignSeason.Id), CancellationToken.None);
        var crossOrchardFilterResult = await handler.Handle(
            new GetCareScheduleQuery(OrchardId: _orchardAlpha.Id, CropSeasonId: _foreignSeason.Id),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(missingResult.IsFailure, Is.True);
            Assert.That(missingResult.Error.Type, Is.EqualTo(ErrorType.NotFound));
            Assert.That(missingResult.Error.Code, Is.EqualTo(CropSeasonErrors.NotFoundCode));

            Assert.That(foreignResult.IsFailure, Is.True);
            Assert.That(foreignResult.Error.Type, Is.EqualTo(ErrorType.NotFound));
            Assert.That(foreignResult.Error.Code, Is.EqualTo(CropSeasonErrors.NotFoundCode));

            Assert.That(crossOrchardFilterResult.IsFailure, Is.True);
            Assert.That(crossOrchardFilterResult.Error.Type, Is.EqualTo(ErrorType.NotFound));
            Assert.That(crossOrchardFilterResult.Error.Code, Is.EqualTo(CropSeasonErrors.NotFoundCode));

            Assert.That(_queries.CallCount, Is.EqualTo(0), "ICareScheduleQueries must never be called when crop season ownership fails.");
        });
    }

    [Test]
    public async Task UT_SKD_030_SnapshotCapabilityUnavailable_ReturnsConsistentReadUnavailable_AndDoesNotSwallowOtherExceptions()
    {
        var handler = CreateHandler();

        _queries.ExceptionToThrow = new SnapshotIsolationUnavailableException();
        var unavailableResult = await handler.Handle(
            new GetCareScheduleQuery(OrchardId: _orchardAlpha.Id),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(unavailableResult.IsFailure, Is.True);
            Assert.That(unavailableResult.Error.Code, Is.EqualTo(CareScheduleErrors.ConsistentReadUnavailable.Code));
            Assert.That(unavailableResult.Error.Code, Is.EqualTo("CareSchedule.ConsistentReadUnavailable"));
            Assert.That(unavailableResult.Error.Description, Is.EqualTo("Consistent read snapshot isolation is unavailable."));
        });

        _queries.ExceptionToThrow = new InvalidOperationException("Simulated general connection loss");
        Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await handler.Handle(new GetCareScheduleQuery(OrchardId: _orchardAlpha.Id), CancellationToken.None));
    }

    private List<CareScheduleItemResponse> BuildMasterOverviewItems() =>
    [
        BuildActualItem("TSK-B-1", new DateOnly(2026, 11, 1), "Verified", "Normal", cropSeasonId: _seasonB.Id, cropSeasonName: _seasonB.SeasonName),
        BuildActualItem("TSK-B-2", new DateOnly(2026, 11, 2), "Cancelled", "Normal", cropSeasonId: _seasonB.Id, cropSeasonName: _seasonB.SeasonName),
        BuildActualItem("TSK-A1-1", new DateOnly(2026, 11, 10), "Scheduled", "Overdue", isOverdue: true, cropSeasonId: _seasonA.Id, cropSeasonName: _seasonA.SeasonName, cropSeasonStageName: "Stage A1"),
        BuildExpectedItem("EXP-A1-1", new DateOnly(2026, 11, 20), "Overdue", isOverdue: true, cropSeasonId: _seasonA.Id, cropSeasonName: _seasonA.SeasonName, cropSeasonStageName: "Stage A1"),
        BuildActualItem("TSK-C1-1", new DateOnly(2026, 11, 21), "Completed", "WaitingVerification", isWaitingVerification: true, cropSeasonName: "Season C", cropSeasonStageName: "Stage C1"),
        BuildActualItem("TSK-A1-2", new DateOnly(2026, 11, 22), "InProgress", "Overdue", isOverdue: true, cropSeasonId: _seasonA.Id, cropSeasonName: _seasonA.SeasonName, cropSeasonStageName: "Stage A1"),
        BuildActualItem("TSK-N-1", new DateOnly(2026, 11, 23), "Scheduled", "Due", isDue: true, taskType: "Corrective"),
        BuildExpectedItem("EXP-C1-1", new DateOnly(2026, 11, 28), "Normal", cropSeasonName: "Season C", cropSeasonStageName: "Stage C1"),
        BuildActualItem("TSK-N-2", new DateOnly(2026, 11, 29), "Scheduled", "Normal", taskType: "Corrective")
    ];

    private static CareScheduleResponse BuildResponse(
        Guid orchardId,
        string orchardName,
        Guid? cropSeasonId,
        string? cropSeasonName,
        bool? hasSeasonalPlan,
        DateOnly asOfDate,
        CareScheduleSummaryResponse summary,
        IReadOnlyList<CareScheduleItemResponse> items,
        int pageNumber,
        int pageSize,
        int totalCount)
    {
        var totalPages = pageSize > 0 ? (int)Math.Ceiling(totalCount / (double)pageSize) : 0;
        return new CareScheduleResponse
        {
            OrchardId = orchardId,
            OrchardName = orchardName,
            CropSeasonId = cropSeasonId,
            CropSeasonName = cropSeasonName,
            HasSeasonalPlan = hasSeasonalPlan,
            AsOfDate = asOfDate,
            SummaryMetrics = summary,
            PagedTimeline = new PagedTimelineResponse
            {
                Items = items,
                Metadata = new PaginationMetadata(
                    PageNumber: pageNumber,
                    PageSize: pageSize,
                    TotalCount: totalCount,
                    TotalPages: totalPages,
                    HasPreviousPage: pageNumber > 1,
                    HasNextPage: pageNumber < totalPages)
            }
        };
    }

    private static CareScheduleSummaryResponse BuildSummary(
        int totalItems,
        int overdueCount,
        int dueCount,
        int waitingVerificationCount,
        int completedVerifiedCount,
        int plannedCount) => new()
        {
            TotalItems = totalItems,
            OverdueCount = overdueCount,
            DueCount = dueCount,
            WaitingVerificationCount = waitingVerificationCount,
            CompletedVerifiedCount = completedVerifiedCount,
            PlannedCount = plannedCount
        };

    private static CareScheduleItemResponse BuildActualItem(
        string targetDescription,
        DateOnly scheduledDate,
        string status,
        string operationalState,
        bool isOverdue = false,
        bool isDue = false,
        bool isWaitingVerification = false,
        Guid? id = null,
        string taskType = "RoutineCare",
        string targetScope = "Zone",
        string executionMethod = "Personal",
        Guid? expectedCareId = null,
        Guid? cropSeasonId = null,
        string? cropSeasonName = null,
        string? cropSeasonStageName = null,
        string rowVersion = "AQIDBAUGBwg=") => new()
        {
            Id = id ?? Guid.NewGuid(),
            ItemKind = "ActualTask",
            ScheduledDate = scheduledDate,
            Status = status,
            OperationalState = operationalState,
            IsOverdue = isOverdue,
            IsDue = isDue,
            IsWaitingVerification = isWaitingVerification,
            TaskType = taskType,
            CareActionId = expectedCareId.HasValue ? Guid.NewGuid() : null,
            CareActionName = expectedCareId.HasValue ? "Care Action" : null,
            CropSeasonId = cropSeasonId,
            CropSeasonName = cropSeasonName,
            CropSeasonStageId = cropSeasonId.HasValue ? Guid.NewGuid() : null,
            CropSeasonStageName = cropSeasonStageName,
            TargetScope = targetScope,
            TargetDescription = targetDescription,
            ExecutionMethod = executionMethod,
            ExpectedCareId = expectedCareId,
            RowVersion = rowVersion
        };

    private static CareScheduleItemResponse BuildExpectedItem(
        string targetDescription,
        DateOnly scheduledDate,
        string operationalState,
        bool isOverdue = false,
        bool isDue = false,
        Guid? id = null,
        Guid? careActionId = null,
        Guid? cropSeasonId = null,
        string? cropSeasonName = null,
        string? cropSeasonStageName = null)
    {
        var itemId = id ?? Guid.NewGuid();
        return new CareScheduleItemResponse
        {
            Id = itemId,
            ItemKind = "ExpectedCare",
            ScheduledDate = scheduledDate,
            Status = "Planned",
            OperationalState = operationalState,
            IsOverdue = isOverdue,
            IsDue = isDue,
            IsWaitingVerification = false,
            TaskType = null,
            CareActionId = careActionId ?? Guid.NewGuid(),
            CareActionName = "Care Action",
            CropSeasonId = cropSeasonId ?? Guid.NewGuid(),
            CropSeasonName = cropSeasonName ?? "Season",
            CropSeasonStageId = Guid.NewGuid(),
            CropSeasonStageName = cropSeasonStageName ?? "Stage",
            TargetScope = "Zone",
            TargetDescription = targetDescription,
            ExecutionMethod = null,
            ExpectedCareId = itemId,
            RowVersion = null
        };
    }

    private static Polygon CreateSquare(double x1, double y1, double x2, double y2) =>
        _geometryFactory.CreatePolygon([
            new Coordinate(x1, y1),
            new Coordinate(x2, y1),
            new Coordinate(x2, y2),
            new Coordinate(x1, y2),
            new Coordinate(x1, y1)
        ]);

    private sealed class FakeCareScheduleQueries : ICareScheduleQueries
    {
        public CareScheduleResponse? Response { get; set; }
        public Func<CareScheduleResponse?>? ResponseFactory { get; set; }
        public Exception? ExceptionToThrow { get; set; }
        public Action? OnBeforeReturn { get; set; }
        public int CallCount { get; private set; }
        public Guid LastOrchardId { get; private set; }
        public Guid LastOwnerId { get; private set; }
        public Guid? LastCropSeasonId { get; private set; }
        public Guid? LastZoneId { get; private set; }
        public Guid? LastStageId { get; private set; }
        public DateOnly? LastFromDate { get; private set; }
        public DateOnly? LastToDate { get; private set; }
        public string? LastCareType { get; private set; }
        public string? LastStatus { get; private set; }
        public string? LastOperationalState { get; private set; }
        public int LastPageNumber { get; private set; }
        public int LastPageSize { get; private set; }
        public DateOnly LastAsOfDate { get; private set; }
        public CancellationToken LastCancellationToken { get; private set; }

        public Task<CareScheduleResponse?> GetScheduleTimelineAsync(
            Guid orchardId,
            Guid ownerId,
            Guid? cropSeasonId,
            Guid? zoneId,
            Guid? stageId,
            DateOnly? fromDate,
            DateOnly? toDate,
            string? careType,
            string? status,
            string? operationalState,
            int pageNumber,
            int pageSize,
            DateOnly asOfDate,
            CancellationToken ct = default)
        {
            CallCount++;
            LastOrchardId = orchardId;
            LastOwnerId = ownerId;
            LastCropSeasonId = cropSeasonId;
            LastZoneId = zoneId;
            LastStageId = stageId;
            LastFromDate = fromDate;
            LastToDate = toDate;
            LastCareType = careType;
            LastStatus = status;
            LastOperationalState = operationalState;
            LastPageNumber = pageNumber;
            LastPageSize = pageSize;
            LastAsOfDate = asOfDate;
            LastCancellationToken = ct;

            OnBeforeReturn?.Invoke();

            if (ExceptionToThrow is not null)
            {
                throw ExceptionToThrow;
            }

            if (ResponseFactory is not null)
            {
                return Task.FromResult(ResponseFactory());
            }

            return Task.FromResult(Response);
        }
    }
}
