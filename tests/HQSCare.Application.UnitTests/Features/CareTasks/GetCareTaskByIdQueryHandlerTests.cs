using HQSCare.Application.Features.CareTasks.Contracts;
using HQSCare.Application.Features.CareTasks.Queries.GetCareTaskById;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.CareTasks;

[TestFixture]
public class GetCareTaskByIdQueryHandlerTests
{
    private FakeCareTaskQueries _careTaskQueries = null!;
    private FakeCurrentUser _currentUser = null!;
    private FakeTimeProvider _timeProvider = null!;
    private Guid _ownerId;

    [SetUp]
    public void SetUp()
    {
        _ownerId = Guid.NewGuid();
        _currentUser = new FakeCurrentUser(_ownerId);
        _timeProvider = new FakeTimeProvider(new DateTimeOffset(2026, 11, 9, 10, 0, 0, TimeSpan.Zero));
        _careTaskQueries = new FakeCareTaskQueries();
    }

    private GetCareTaskByIdQueryHandler CreateHandler(TimeProvider? timeProvider = null) =>
        new(_careTaskQueries, _currentUser, timeProvider ?? _timeProvider);

    [Test]
    public async Task WhenTaskNotFoundOrForeign_ShouldReturnCareTaskNotFound()
    {
        var handler = CreateHandler();
        _careTaskQueries.DetailResponse = null;

        var query = new GetCareTaskByIdQuery(Guid.NewGuid());
        var result = await handler.Handle(query, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.NotFoundCode));
            Assert.That(_careTaskQueries.GetByIdCallCount, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task WhenTaskFoundAndOwned_ShouldForwardAllArgumentsCorrectlyAndReturnSuccess()
    {
        var handler = CreateHandler();
        var taskId = Guid.NewGuid();
        var orchardId = Guid.NewGuid();
        using var cts = new CancellationTokenSource();

        var detail = new CareTaskDetailResponse
        {
            Id = taskId,
            MemberOrchardId = orchardId,
            TaskType = CareTaskType.RoutineCare,
            Status = CareTaskStatus.Scheduled,
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = Guid.NewGuid(),
            TargetRowId = null,
            TargetPlantId = null,
            SpecificPlantIds = [],
            ExecutionDate = new DateOnly(2026, 11, 10),
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            WorkInstructions = "Tưới nước",
            Notes = null,
            CropSeasonId = null,
            CropSeasonStageId = null,
            ExpectedCareId = null,
            FindingId = null,
            ChosenTreatment = null,
            CycleIntervalDays = null,
            IsOverdue = false,
            Resources = [],
            RowVersion = "AAAA"
        };

        _careTaskQueries.DetailResponse = detail;

        var query = new GetCareTaskByIdQuery(taskId);
        var result = await handler.Handle(query, cts.Token);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.Id, Is.EqualTo(taskId));
            Assert.That(result.Value.MemberOrchardId, Is.EqualTo(orchardId));
            Assert.That(result.Value.Status, Is.EqualTo(CareTaskStatus.Scheduled));

            // Verify exact parameter forwarding to ICareTaskQueries
            Assert.That(_careTaskQueries.GetByIdCallCount, Is.EqualTo(1));
            Assert.That(_careTaskQueries.LastGetByIdId, Is.EqualTo(taskId));
            Assert.That(_careTaskQueries.LastGetByIdOwnerId, Is.EqualTo(_ownerId), "OwnerId must strictly resolve from ICurrentUser.Id");
            Assert.That(_careTaskQueries.LastGetByIdTodayInVietnam, Is.EqualTo(new DateOnly(2026, 11, 9)));
            Assert.That(_careTaskQueries.LastGetByIdCancellationToken, Is.EqualTo(cts.Token));
        });
    }

    [Test]
    public async Task WhenHandlingQuery_ShouldReadTimeProviderExactlyOnce()
    {
        var countingTime = new CountingTimeProvider(new DateTimeOffset(2026, 11, 9, 10, 0, 0, TimeSpan.Zero));
        var handler = CreateHandler(countingTime);

        var query = new GetCareTaskByIdQuery(Guid.NewGuid());
        var result = await handler.Handle(query, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(countingTime.ReadCount, Is.EqualTo(1), "TimeProvider must be read exactly once per query execution.");
        });
    }

    [TestCase(2026, 11, 8, 16, 59, 59, 2026, 11, 8)] // 16:59:59 UTC = 23:59:59 VN -> same day
    [TestCase(2026, 11, 8, 17, 0, 0, 2026, 11, 9)]   // 17:00:00 UTC = 00:00:00 VN -> next day
    public async Task WhenHandlingQuery_ShouldCalculateVietnamDateAtUtcBoundaries(
        int utcYear, int utcMonth, int utcDay, int utcHour, int utcMinute, int utcSecond,
        int expectedVnYear, int expectedVnMonth, int expectedVnDay)
    {
        var boundaryTime = new FakeTimeProvider(new DateTimeOffset(utcYear, utcMonth, utcDay, utcHour, utcMinute, utcSecond, TimeSpan.Zero));
        var handler = CreateHandler(boundaryTime);

        var query = new GetCareTaskByIdQuery(Guid.NewGuid());
        var result = await handler.Handle(query, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(_careTaskQueries.LastGetByIdTodayInVietnam, Is.EqualTo(new DateOnly(expectedVnYear, expectedVnMonth, expectedVnDay)));
        });
    }
}
