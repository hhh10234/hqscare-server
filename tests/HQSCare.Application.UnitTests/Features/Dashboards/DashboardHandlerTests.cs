using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Dashboards;
using HQSCare.Application.Features.Dashboards.Common;
using HQSCare.Application.Features.Dashboards.Contracts;
using HQSCare.Application.Features.Dashboards.Queries.GetCooperativeCoordinationDashboard;
using HQSCare.Application.Features.Dashboards.Queries.GetCooperativeCoordinationIndicator;
using HQSCare.Application.Features.Dashboards.Queries.GetOrchardOperationalDashboard;
using HQSCare.Application.Features.Dashboards.Queries.GetOrchardOperationalIndicator;
using HQSCare.Application.Features.Dashboards.Queries.GetRecordDetail;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Errors;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Dashboards;

[TestFixture]
public class DashboardHandlerTests
{
    private FakeOrchardDashboardQueries _orchardQueries = null!;
    private FakeCooperativeDashboardQueries _cooperativeQueries = null!;
    private FakeRecordDetailQueries _recordQueries = null!;
    private FakeTimeProvider _timeProvider = null!;
    private Guid _ownerId;
    private Guid _orchardId;
    private FakeCurrentUser _ownerUser = null!;

    [SetUp]
    public void SetUp()
    {
        _orchardQueries = new FakeOrchardDashboardQueries();
        _cooperativeQueries = new FakeCooperativeDashboardQueries();
        _recordQueries = new FakeRecordDetailQueries();
        _timeProvider = new FakeTimeProvider(new DateTimeOffset(2026, 11, 5, 10, 0, 0, TimeSpan.Zero));
        _ownerId = Guid.NewGuid();
        _orchardId = Guid.NewGuid();
        _ownerUser = new FakeCurrentUser(_ownerId, roles: [Roles.OrchardOwner]);
    }

    [Test]
    public async Task GetOrchardOperationalDashboard_OrchardNotFound_ShouldReturnError()
    {
        _orchardQueries.OrchardIdToReturn = null;
        var handler = new GetOrchardOperationalDashboardQueryHandler(_orchardQueries, _ownerUser, _timeProvider);

        var result = await handler.Handle(new GetOrchardOperationalDashboardQuery(5), CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(DashboardErrors.OrchardNotFoundCode));
    }

    [Test]
    public async Task GetOrchardOperationalDashboard_Success_ShouldReturnDto()
    {
        _orchardQueries.OrchardIdToReturn = _orchardId;
        var emptyCurrentSeasons = new BoundedIndicatorSectionResponse<CurrentSeasonZoneSummaryResponse>(0, []);
        var emptyTasks = new BoundedIndicatorSectionResponse<OrchardTaskSummaryResponse>(0, []);
        var emptyCare = new BoundedIndicatorSectionResponse<OrchardExpectedCareSummaryResponse>(0, []);
        var emptyFindings = new BoundedIndicatorSectionResponse<OrchardFindingSummaryResponse>(0, []);
        var emptyShortages = new BoundedIndicatorSectionResponse<OrchardInventoryShortageSummaryResponse>(0, []);

        _orchardQueries.DashboardDtoToReturn = new OrchardOperationalDashboardResponse(
            _orchardId,
            "Test Orchard",
            new DateOnly(2026, 11, 5),
            new OrchardFinancialKpiResponse(10_000_000m, 3_000_000m, false, 2_000_000m, 0, false, 0m, 5_000_000m, 5_000_000m, 0m),
            [],
            emptyCurrentSeasons,
            emptyTasks,
            emptyTasks,
            emptyTasks,
            emptyCare,
            emptyCare,
            emptyTasks,
            emptyFindings,
            emptyShortages);

        var handler = new GetOrchardOperationalDashboardQueryHandler(_orchardQueries, _ownerUser, _timeProvider);
        var result = await handler.Handle(new GetOrchardOperationalDashboardQuery(5), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.OrchardId, Is.EqualTo(_orchardId));
        Assert.That(result.Value.FinancialKpis.EstimatedOperationalCost, Is.EqualTo(5_000_000m));
    }

    [Test]
    public async Task GetOrchardOperationalIndicator_OrchardNotFound_ShouldReturnError()
    {
        _orchardQueries.OrchardIdToReturn = null;
        var handler = new GetOrchardOperationalIndicatorQueryHandler(_orchardQueries, _ownerUser, _timeProvider);

        var result = await handler.Handle(
            new GetOrchardOperationalIndicatorQuery(OrchardDashboardIndicators.DueCare, 1, 20),
            CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(DashboardErrors.OrchardNotFoundCode));
    }

    [Test]
    public async Task GetOrchardOperationalIndicator_Success_ShouldReturnPagedList()
    {
        _orchardQueries.OrchardIdToReturn = _orchardId;
        var indicatorItem = new OrchardIndicatorItemResponse(
            OrchardDashboardIndicators.DueCare, Guid.NewGuid(), "Pruning", "Open", new DateOnly(2026, 11, 5), "Subtitle", null);
        _orchardQueries.IndicatorResultToReturn = new PaginatedList<OrchardIndicatorItemResponse>([indicatorItem], 1, 1, 20);

        var handler = new GetOrchardOperationalIndicatorQueryHandler(_orchardQueries, _ownerUser, _timeProvider);
        var result = await handler.Handle(
            new GetOrchardOperationalIndicatorQuery(OrchardDashboardIndicators.DueCare, 1, 20),
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.Items, Has.Count.EqualTo(1));
        Assert.That(result.Value.Items[0].Title, Is.EqualTo("Pruning"));
    }

    [Test]
    public async Task GetCooperativeCoordinationDashboard_Success_ShouldReturnDto()
    {
        _cooperativeQueries.DashboardDtoToReturn = new CooperativeCoordinationDashboardResponse(
            new DateOnly(2026, 11, 5),
            new CooperativeInputDemandKpiResponse(3, 5, 0, []),
            new BoundedIndicatorSectionResponse<CooperativeCampaignSummaryResponse>(0, []),
            new BoundedIndicatorSectionResponse<CooperativeContractSummaryResponse>(0, []),
            new BoundedIndicatorSectionResponse<CooperativeSupplementaryRequestSummaryResponse>(0, []),
            new BoundedIndicatorSectionResponse<PublishedSeasonSummaryResponse>(0, []),
            new BoundedIndicatorSectionResponse<UnpublishedOrchardSummaryResponse>(0, []));

        var handler = new GetCooperativeCoordinationDashboardQueryHandler(_cooperativeQueries, _timeProvider);
        var result = await handler.Handle(new GetCooperativeCoordinationDashboardQuery(5), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.InputDemandSummary.TotalCampaignsCount, Is.EqualTo(3));
    }

    [Test]
    public async Task GetCooperativeCoordinationIndicator_Success_ShouldReturnPagedList()
    {
        var indicatorItem = new CooperativeIndicatorItemResponse(
            CooperativeDashboardIndicators.PublishedSummaries, Guid.NewGuid(), "Season 2026", "Active", new DateOnly(2026, 11, 5), "Orchard A", null);
        _cooperativeQueries.IndicatorResultToReturn = new PaginatedList<CooperativeIndicatorItemResponse>([indicatorItem], 1, 1, 20);

        var handler = new GetCooperativeCoordinationIndicatorQueryHandler(_cooperativeQueries, _timeProvider);
        var result = await handler.Handle(
            new GetCooperativeCoordinationIndicatorQuery(CooperativeDashboardIndicators.PublishedSummaries, 1, 20),
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.Items, Has.Count.EqualTo(1));
        Assert.That(result.Value.Items[0].Title, Is.EqualTo("Season 2026"));
    }

    [Test]
    public async Task GetRecordDetail_NotFoundOrForeign_ShouldReturnNotFoundError()
    {
        _recordQueries.DetailToReturn = null;
        var handler = new GetRecordDetailQueryHandler(_recordQueries, _ownerUser);

        var result = await handler.Handle(new GetRecordDetailQuery("CareTask", Guid.NewGuid()), CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(DashboardErrors.NotFoundCode));
    }

    [Test]
    public async Task GetRecordDetail_Found_ShouldReturnDto()
    {
        var recordId = Guid.NewGuid();
        _recordQueries.DetailToReturn = new SafeRecordDetailResponse("CareTask", recordId, "Spraying", "Completed");
        var handler = new GetRecordDetailQueryHandler(_recordQueries, _ownerUser);

        var result = await handler.Handle(new GetRecordDetailQuery("CareTask", recordId), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.RecordId, Is.EqualTo(recordId));
        Assert.That(result.Value.Title, Is.EqualTo("Spraying"));
    }

    private sealed class FakeOrchardDashboardQueries : IOrchardDashboardQueries
    {
        public Guid? OrchardIdToReturn { get; set; }
        public OrchardOperationalDashboardResponse? DashboardDtoToReturn { get; set; }
        public PaginatedList<OrchardIndicatorItemResponse> IndicatorResultToReturn { get; set; } = new([], 0, 1, 20);

        public Task<Guid?> GetOrchardIdByOwnerAsync(Guid ownerId, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(OrchardIdToReturn);
        }

        public Task<OrchardOperationalDashboardResponse?> GetDashboardAsync(
            Guid orchardId, DateOnly asOfDate, int boundedLimit, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(DashboardDtoToReturn);
        }

        public Task<PaginatedList<OrchardIndicatorItemResponse>> GetIndicatorItemsAsync(
            Guid orchardId, string indicator, DateOnly asOfDate, int pageNumber, int pageSize, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(IndicatorResultToReturn);
        }
    }

    private sealed class FakeCooperativeDashboardQueries : ICooperativeDashboardQueries
    {
        public CooperativeCoordinationDashboardResponse? DashboardDtoToReturn { get; set; }
        public PaginatedList<CooperativeIndicatorItemResponse> IndicatorResultToReturn { get; set; } = new([], 0, 1, 20);

        public Task<CooperativeCoordinationDashboardResponse> GetDashboardAsync(
            DateOnly asOfDate, int boundedLimit, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(DashboardDtoToReturn!);
        }

        public Task<PaginatedList<CooperativeIndicatorItemResponse>> GetIndicatorItemsAsync(
            string indicator, DateOnly asOfDate, int pageNumber, int pageSize, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(IndicatorResultToReturn);
        }
    }

    private sealed class FakeRecordDetailQueries : IRecordDetailQueries
    {
        public SafeRecordDetailResponse? DetailToReturn { get; set; }

        public Task<SafeRecordDetailResponse?> GetRecordDetailAsync(
            string recordType, Guid recordId, Guid currentUserId, bool isHtx, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(DetailToReturn);
        }
    }
}
