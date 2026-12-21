using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.CareTasks;
using HQSCare.Application.Features.CareTasks.Contracts;
using HQSCare.Application.Features.CareTasks.Queries.GetExecutedCareTasks;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.CareTasks;

[TestFixture]
public class GetExecutedCareTasksQueryHandlerTests
{
    private FakeOrchardQueries _orchardQueries = null!;
    private RecordingCareTaskQueries _careTaskQueries = null!;
    private FakeCurrentUser _currentUser = null!;
    private Guid _ownerId;
    private Guid _orchardId;
    private GetExecutedCareTasksQueryHandler _handler = null!;

    [SetUp]
    public void SetUp()
    {
        _ownerId = Guid.NewGuid();
        _orchardId = Guid.NewGuid();
        _currentUser = new FakeCurrentUser(_ownerId);
        _orchardQueries = new FakeOrchardQueries { OrchardBelongsToOwnerResult = true };
        _careTaskQueries = new RecordingCareTaskQueries();
        _handler = new GetExecutedCareTasksQueryHandler(_orchardQueries, _careTaskQueries, _currentUser);
    }

    [Test]
    public async Task Handle_OrchardMissingOrNotOwned_ReturnsOrchardNotFoundWithoutQuerying()
    {
        _orchardQueries.OrchardBelongsToOwnerResult = false;
        var query = new GetExecutedCareTasksQuery(_orchardId);

        var result = await _handler.Handle(query, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFoundCode));
            Assert.That(result.Error.Description, Is.EqualTo(MemberOrchardErrors.NotFound(_orchardId).Description));
            Assert.That(_careTaskQueries.CallCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task Handle_PassesFiltersAndPagingUnchanged()
    {
        var fromDate = new DateOnly(2026, 11, 1);
        var toDate = new DateOnly(2026, 11, 10);
        var query = new GetExecutedCareTasksQuery(
            _orchardId,
            Status: CareTaskStatus.Verified,
            LaborCostRecorded: false,
            FromDate: fromDate,
            ToDate: toDate,
            PageNumber: 3,
            PageSize: 50);

        var result = await _handler.Handle(query, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(_careTaskQueries.CallCount, Is.EqualTo(1));
            Assert.That(_careTaskQueries.LastRequest.HasValue, Is.True);
            var req = _careTaskQueries.LastRequest!.Value;
            Assert.That(req.OrchardId, Is.EqualTo(_orchardId));
            Assert.That(req.Status, Is.EqualTo(CareTaskStatus.Verified));
            Assert.That(req.LaborCostRecorded, Is.False);
            Assert.That(req.FromDate, Is.EqualTo(fromDate));
            Assert.That(req.ToDate, Is.EqualTo(toDate));
            Assert.That(req.PageNumber, Is.EqualTo(3));
            Assert.That(req.PageSize, Is.EqualTo(50));
        });
    }

    [Test]
    public async Task Handle_Success_ReturnsPageFromQueries()
    {
        var sampleDto = CreateSampleExecutedDto();
        var expectedPage = new PaginatedList<ExecutedCareTaskResponse>([sampleDto], 1, 1, 20);
        _careTaskQueries.Response = expectedPage;
        var query = new GetExecutedCareTasksQuery(_orchardId);

        var result = await _handler.Handle(query, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Value, Is.SameAs(expectedPage));
            Assert.That(_careTaskQueries.CallCount, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task Handle_PassesCancellationToken()
    {
        using var cts = new CancellationTokenSource();
        var token = cts.Token;
        var query = new GetExecutedCareTasksQuery(_orchardId);

        var result = await _handler.Handle(query, token);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(_careTaskQueries.CallCount, Is.EqualTo(1));
            Assert.That(_careTaskQueries.LastRequest.HasValue, Is.True);
            Assert.That(_careTaskQueries.LastRequest!.Value.Ct, Is.EqualTo(token));
        });
    }

    private static ExecutedCareTaskResponse CreateSampleExecutedDto()
    {
        return new ExecutedCareTaskResponse(
            Guid.NewGuid(),
            CareTaskType.RoutineCare,
            CareTaskStatus.Completed,
            CareTaskExecutionMethod.Personal,
            CareTaskTargetScope.Zone,
            new DateOnly(2026, 11, 10),
            new DateTimeOffset(2026, 11, 10, 16, 0, 0, TimeSpan.FromHours(7)),
            null,
            null,
            null,
            Guid.NewGuid(),
            "Zone 01",
            null,
            null,
            null,
            null,
            null,
            0,
            null);
    }

    private sealed class RecordingCareTaskQueries : ICareTaskQueries
    {
        public PaginatedList<ExecutedCareTaskResponse> Response { get; set; } = new([], 0, 1, 20);
        public int CallCount { get; private set; }
        public (Guid OrchardId, CareTaskStatus? Status, bool? LaborCostRecorded, DateOnly? FromDate, DateOnly? ToDate, int PageNumber, int PageSize, CancellationToken Ct)? LastRequest { get; private set; }

        public Task<PaginatedList<ExecutedCareTaskResponse>> GetExecutedPagedAsync(
            Guid orchardId,
            CareTaskStatus? status,
            bool? laborCostRecorded,
            DateOnly? fromDate,
            DateOnly? toDate,
            int pageNumber,
            int pageSize,
            CancellationToken ct = default)
        {
            CallCount++;
            LastRequest = (orchardId, status, laborCostRecorded, fromDate, toDate, pageNumber, pageSize, ct);
            return Task.FromResult(Response);
        }

        public Task<PaginatedList<CareTaskSummaryResponse>> GetPagedAsync(
            Guid memberOrchardId,
            int pageNumber,
            int pageSize,
            CareTaskStatus? status,
            CareTaskType? taskType,
            Guid? zoneId,
            Guid? cropSeasonId,
            DateOnly? fromDate,
            DateOnly? toDate,
            bool isOverdueOnly,
            DateOnly todayInVietnam,
            CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<PaginatedList<CareTaskProgressUpdateResponse>?> GetProgressUpdatesAsync(
            Guid id, Guid ownerId, int pageNumber, int pageSize, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<CareTaskDetailResponse?> GetByIdAsync(
            Guid id,
            Guid ownerId,
            DateOnly todayInVietnam,
            CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<TaskLaborCostResponse?> GetLaborCostAsync(
            Guid orchardId,
            Guid taskId,
            CancellationToken ct = default)
            => throw new NotSupportedException();
    }
}
