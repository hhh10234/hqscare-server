using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.CareTasks;
using HQSCare.Application.Features.CareTasks.Contracts;
using HQSCare.Application.Features.CareTasks.Queries.GetTaskLaborCost;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.CareTasks;

[TestFixture]
public class GetTaskLaborCostQueryHandlerTests
{
    private FakeOrchardQueries _orchardQueries = null!;
    private FakeCareTaskQueries _careTaskQueries = null!;
    private FakeCurrentUser _currentUser = null!;
    private Guid _ownerId;
    private Guid _orchardId;
    private Guid _taskId;
    private GetTaskLaborCostQueryHandler _handler = null!;

    [SetUp]
    public void SetUp()
    {
        _ownerId = Guid.NewGuid();
        _orchardId = Guid.NewGuid();
        _taskId = Guid.NewGuid();
        _currentUser = new FakeCurrentUser(_ownerId);
        _orchardQueries = new FakeOrchardQueries { OrchardBelongsToOwnerResult = true };
        _careTaskQueries = new FakeCareTaskQueries();
        _handler = new GetTaskLaborCostQueryHandler(_orchardQueries, _careTaskQueries, _currentUser);
    }

    [Test]
    public async Task Handle_OrchardMissingOrNotOwned_ReturnsOrchardNotFound()
    {
        _orchardQueries.OrchardBelongsToOwnerResult = false;
        var query = new GetTaskLaborCostQuery(_orchardId, _taskId);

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
    public async Task Handle_TaskNotInOrchard_ReturnsTaskNotFound()
    {
        _careTaskQueries.Response = null;
        var query = new GetTaskLaborCostQuery(_orchardId, _taskId);

        var result = await _handler.Handle(query, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.NotFoundCode));
            Assert.That(result.Error.Description, Is.EqualTo(CareTaskErrors.NotFound(_taskId).Description));
            Assert.That(_careTaskQueries.CallCount, Is.EqualTo(1));
            Assert.That(_careTaskQueries.LastRequest.HasValue, Is.True);
            Assert.That(_careTaskQueries.LastRequest!.Value.OrchardId, Is.EqualTo(_orchardId));
            Assert.That(_careTaskQueries.LastRequest!.Value.TaskId, Is.EqualTo(_taskId));
        });
    }

    [Test]
    public async Task Handle_Success_ReturnsDtoFromQueries()
    {
        var expectedDto = CreateSampleDto(_taskId);
        _careTaskQueries.Response = expectedDto;
        var query = new GetTaskLaborCostQuery(_orchardId, _taskId);

        var result = await _handler.Handle(query, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Value, Is.SameAs(expectedDto));
            Assert.That(_careTaskQueries.CallCount, Is.EqualTo(1));
            Assert.That(_careTaskQueries.LastRequest.HasValue, Is.True);
            Assert.That(_careTaskQueries.LastRequest!.Value.OrchardId, Is.EqualTo(_orchardId));
            Assert.That(_careTaskQueries.LastRequest!.Value.TaskId, Is.EqualTo(_taskId));
        });
    }

    [Test]
    public async Task Handle_PassesCancellationTokenToQueries()
    {
        _careTaskQueries.Response = CreateSampleDto(_taskId);
        using var cts = new CancellationTokenSource();
        var token = cts.Token;
        var query = new GetTaskLaborCostQuery(_orchardId, _taskId);

        var result = await _handler.Handle(query, token);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(_careTaskQueries.LastRequest.HasValue, Is.True);
            Assert.That(_careTaskQueries.LastRequest!.Value.Ct, Is.EqualTo(token));
        });
    }

    private static TaskLaborCostResponse CreateSampleDto(Guid taskId)
    {
        var workerId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var joinedAt = new DateTimeOffset(2026, 11, 10, 8, 0, 0, TimeSpan.FromHours(7));
        var completedAt = new DateTimeOffset(2026, 11, 10, 16, 0, 0, TimeSpan.FromHours(7));
        var workers = new List<TaskLaborCostWorkerResponse>
        {
            new(workerId, "Nguyễn Văn A", joinedAt, completedAt)
        };

        return new TaskLaborCostResponse(
            taskId,
            CareTaskType.RoutineCare,
            CareTaskStatus.Completed,
            CareTaskExecutionMethod.Worker,
            new DateOnly(2026, 11, 10),
            joinedAt,
            completedAt,
            null,
            workers,
            350000m,
            "Paid in cash",
            [1, 2, 3, 4, 5, 6, 7, 8]);
    }

    private sealed class FakeCareTaskQueries : ICareTaskQueries
    {
        public TaskLaborCostResponse? Response { get; set; }
        public int CallCount { get; private set; }
        public (Guid OrchardId, Guid TaskId, CancellationToken Ct)? LastRequest { get; private set; }

        public Task<TaskLaborCostResponse?> GetLaborCostAsync(Guid orchardId, Guid taskId, CancellationToken ct = default)
        {
            CallCount++;
            LastRequest = (orchardId, taskId, ct);
            return Task.FromResult(Response);
        }

        // The labor-cost handler never lists or loads management views; calling these would be a defect.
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

        public Task<PaginatedList<ExecutedCareTaskResponse>> GetExecutedPagedAsync(
            Guid orchardId,
            CareTaskStatus? status,
            bool? laborCostRecorded,
            DateOnly? fromDate,
            DateOnly? toDate,
            int pageNumber,
            int pageSize,
            CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<PaginatedList<CareTaskProgressUpdateResponse>?> GetProgressUpdatesAsync(
            Guid id, Guid ownerId, int pageNumber, int pageSize, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<CareTaskDetailResponse?> GetByIdAsync(Guid id, Guid ownerId, DateOnly todayInVietnam, CancellationToken ct = default)
            => throw new NotSupportedException();
    }
}
