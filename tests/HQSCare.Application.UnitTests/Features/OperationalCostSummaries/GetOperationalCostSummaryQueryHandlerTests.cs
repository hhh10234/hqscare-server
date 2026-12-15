using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.OperationalCostSummaries;
using HQSCare.Application.Features.OperationalCostSummaries.Contracts;
using HQSCare.Application.Features.OperationalCostSummaries.Queries.GetOperationalCostSummary;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using NUnit.Framework;
using HQSCare.Application.Features.OperationalCostSummaries.Common;

namespace HQSCare.Application.UnitTests.Features.OperationalCostSummaries;

[TestFixture]
public class GetOperationalCostSummaryQueryHandlerTests
{
    private Guid _ownerId;
    private Guid _orchardId;
    private FakeOrchardQueries _orchardQueries = null!;
    private FakeCostSummaryQueries _costQueries = null!;
    private FakeCurrentUser _currentUser = null!;
    private GetOperationalCostSummaryQueryHandler _handler = null!;

    [SetUp]
    public void SetUp()
    {
        _ownerId = Guid.NewGuid();
        _orchardId = Guid.NewGuid();
        _orchardQueries = new FakeOrchardQueries
        {
            OrchardBelongsToOwnerResult = true,
            ZoneBelongsToOrchardResult = true
        };
        _costQueries = new FakeCostSummaryQueries();
        _currentUser = new FakeCurrentUser(_ownerId);
        _handler = new GetOperationalCostSummaryQueryHandler(_orchardQueries, _costQueries, _currentUser);
    }

    [Test]
    public async Task Handle_OrchardNotOwned_ReturnsMemberOrchardNotFoundWithoutQuerying()
    {
        _orchardQueries.OrchardBelongsToOwnerResult = false;
        var query = new GetOperationalCostSummaryQuery(
            _orchardId,
            CostSummaryScope.Task,
            new DateOnly(2026, 11, 1),
            new DateOnly(2026, 11, 30),
            Guid.NewGuid());

        var result = await _handler.Handle(query, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFoundCode));
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.NotFound));
            Assert.That(_costQueries.CareTaskCheckCount, Is.EqualTo(0));
            Assert.That(_costQueries.GetCallCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task Handle_TaskTargetNotInOrchard_ReturnsCareTaskNotFound()
    {
        _costQueries.CareTaskBelongsResult = false;
        var targetId = Guid.NewGuid();
        var query = new GetOperationalCostSummaryQuery(
            _orchardId,
            CostSummaryScope.Task,
            new DateOnly(2026, 11, 1),
            new DateOnly(2026, 11, 30),
            targetId);

        var result = await _handler.Handle(query, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.NotFoundCode));
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.NotFound));
            Assert.That(_costQueries.GetCallCount, Is.EqualTo(0));
            Assert.That(_costQueries.CropSeasonCheckCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task Handle_ZoneTargetNotInOrchard_ReturnsZoneNotFound()
    {
        _orchardQueries.ZoneBelongsToOrchardResult = false;
        var targetId = Guid.NewGuid();
        var query = new GetOperationalCostSummaryQuery(
            _orchardId,
            CostSummaryScope.Zone,
            new DateOnly(2026, 11, 1),
            new DateOnly(2026, 11, 30),
            targetId);

        var result = await _handler.Handle(query, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Code, Is.EqualTo(ZoneErrors.NotFoundCode));
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.NotFound));
            Assert.That(_costQueries.GetCallCount, Is.EqualTo(0));
            Assert.That(_costQueries.CareTaskCheckCount, Is.EqualTo(0));
            Assert.That(_costQueries.CropSeasonCheckCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task Handle_CropSeasonTargetNotInOrchard_ReturnsCropSeasonNotFound()
    {
        _costQueries.CropSeasonBelongsResult = false;
        var targetId = Guid.NewGuid();
        var query = new GetOperationalCostSummaryQuery(
            _orchardId,
            CostSummaryScope.CropSeason,
            new DateOnly(2026, 11, 1),
            new DateOnly(2026, 11, 30),
            targetId);

        var result = await _handler.Handle(query, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Code, Is.EqualTo(CropSeasonErrors.NotFoundCode));
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.NotFound));
            Assert.That(_costQueries.GetCallCount, Is.EqualTo(0));
            Assert.That(_costQueries.CareTaskCheckCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task Handle_NoTarget_SkipsTargetChecksAndReturnsSummary()
    {
        var query = new GetOperationalCostSummaryQuery(
            _orchardId,
            CostSummaryScope.Task,
            new DateOnly(2026, 11, 1),
            new DateOnly(2026, 11, 30),
            null);

        var result = await _handler.Handle(query, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Value, Is.SameAs(_costQueries.Response));
            Assert.That(_costQueries.CareTaskCheckCount, Is.EqualTo(0));
            Assert.That(_costQueries.CropSeasonCheckCount, Is.EqualTo(0));
            Assert.That(_costQueries.GetCallCount, Is.EqualTo(1));
        });
    }

    [TestCase(CostSummaryScope.Task)]
    [TestCase(CostSummaryScope.Zone)]
    [TestCase(CostSummaryScope.CropSeason)]
    public async Task Handle_OwnedTargetForEachScope_PassesAllParametersAndToken(CostSummaryScope scope)
    {
        using var cts = new CancellationTokenSource();
        var token = cts.Token;
        var targetId = Guid.NewGuid();
        var fromDate = new DateOnly(2026, 11, 1);
        var toDate = new DateOnly(2026, 11, 30);
        var query = new GetOperationalCostSummaryQuery(
            _orchardId,
            scope,
            fromDate,
            toDate,
            targetId,
            PageNumber: 3,
            PageSize: 50);

        var result = await _handler.Handle(query, token);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Value, Is.SameAs(_costQueries.Response));
            Assert.That(_costQueries.LastOrchardId, Is.EqualTo(_orchardId));
            Assert.That(_costQueries.LastScope, Is.EqualTo(scope));
            Assert.That(_costQueries.LastFromDate, Is.EqualTo(fromDate));
            Assert.That(_costQueries.LastToDate, Is.EqualTo(toDate));
            Assert.That(_costQueries.LastTargetId, Is.EqualTo(targetId));
            Assert.That(_costQueries.LastPageNumber, Is.EqualTo(3));
            Assert.That(_costQueries.LastPageSize, Is.EqualTo(50));
            Assert.That(_costQueries.LastToken, Is.EqualTo(token));
            Assert.That(_costQueries.GetCallCount, Is.EqualTo(1));

            if (scope == CostSummaryScope.Task)
            {
                Assert.That(_costQueries.CareTaskCheckCount, Is.EqualTo(1));
                Assert.That(_costQueries.CropSeasonCheckCount, Is.EqualTo(0));
            }
            else if (scope == CostSummaryScope.CropSeason)
            {
                Assert.That(_costQueries.CropSeasonCheckCount, Is.EqualTo(1));
                Assert.That(_costQueries.CareTaskCheckCount, Is.EqualTo(0));
            }
            else
            {
                Assert.That(_costQueries.CareTaskCheckCount, Is.EqualTo(0));
                Assert.That(_costQueries.CropSeasonCheckCount, Is.EqualTo(0));
            }
        });
    }

    private sealed class FakeCostSummaryQueries : IOperationalCostSummaryQueries
    {
        public bool CareTaskBelongsResult { get; set; } = true;
        public bool CropSeasonBelongsResult { get; set; } = true;

        public int CareTaskCheckCount { get; private set; }
        public int CropSeasonCheckCount { get; private set; }
        public int GetCallCount { get; private set; }

        public Guid LastOrchardId { get; private set; }
        public CostSummaryScope LastScope { get; private set; }
        public DateOnly LastFromDate { get; private set; }
        public DateOnly LastToDate { get; private set; }
        public Guid? LastTargetId { get; private set; }
        public int LastPageNumber { get; private set; }
        public int LastPageSize { get; private set; }
        public CancellationToken LastToken { get; private set; }

        public OperationalCostSummaryResponse Response { get; set; } = CreateSampleDto();

        public Task<bool> CareTaskBelongsToOrchardAsync(Guid orchardId, Guid careTaskId, CancellationToken ct = default)
        {
            CareTaskCheckCount++;
            return Task.FromResult(CareTaskBelongsResult);
        }

        public Task<bool> CropSeasonBelongsToOrchardAsync(Guid orchardId, Guid cropSeasonId, CancellationToken ct = default)
        {
            CropSeasonCheckCount++;
            return Task.FromResult(CropSeasonBelongsResult);
        }

        public Task<OperationalCostSummaryResponse> GetAsync(
            Guid orchardId,
            CostSummaryScope scope,
            DateOnly fromDate,
            DateOnly toDate,
            Guid? targetId,
            int pageNumber,
            int pageSize,
            CancellationToken ct = default)
        {
            GetCallCount++;
            LastOrchardId = orchardId;
            LastScope = scope;
            LastFromDate = fromDate;
            LastToDate = toDate;
            LastTargetId = targetId;
            LastPageNumber = pageNumber;
            LastPageSize = pageSize;
            LastToken = ct;

            return Task.FromResult(Response);
        }

        private static OperationalCostSummaryResponse CreateSampleDto()
        {
            var breakdown = new CostBreakdownResponse(0m, 0m, 0m, 0m, 0, 0, false, false, false);
            return new OperationalCostSummaryResponse(
                CostSummaryScope.Task,
                null,
                new DateOnly(2026, 11, 1),
                new DateOnly(2026, 11, 30),
                false,
                breakdown,
                null,
                [],
                null,
                0,
                false,
                new PaginatedList<CostSummaryRowResponse>([], 0, 1, 20));
        }
    }
}
