using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.CareTasks.Contracts;
using HQSCare.Application.Features.CareTasks.Queries.GetCareTasksPaged;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.CareTasks;

[TestFixture]
public class GetCareTasksPagedQueryHandlerTests
{
    private FakeMemberOrchardRepository _orchardRepository = null!;
    private FakeCareTaskQueries _careTaskQueries = null!;
    private FakeCurrentUser _currentUser = null!;
    private FakeTimeProvider _timeProvider = null!;
    private Guid _ownerId;
    private MemberOrchard _orchard = null!;

    [SetUp]
    public void SetUp()
    {
        _ownerId = Guid.NewGuid();
        _currentUser = new FakeCurrentUser(_ownerId);
        _timeProvider = new FakeTimeProvider(new DateTimeOffset(2026, 11, 9, 10, 0, 0, TimeSpan.Zero));

        _orchard = MemberOrchard.Create("Vườn Thử Nghiệm", "Bến Tre");
        _orchard.AssignOwner(_ownerId);

        _orchardRepository = new FakeMemberOrchardRepository();
        _orchardRepository.Orchards.Add(_orchard);

        _careTaskQueries = new FakeCareTaskQueries();
    }

    private GetCareTasksPagedQueryHandler CreateHandler(TimeProvider? timeProvider = null) =>
        new(new FakeOrchardQueries { OwnershipOrchards = _orchardRepository.Orchards }, _careTaskQueries, _currentUser, timeProvider ?? _timeProvider);

    [Test]
    public async Task WhenOrchardNotFound_ShouldReturnOrchardNotFound_AndNotCallQueries()
    {
        var handler = CreateHandler();
        var missingOrchardId = Guid.NewGuid();
        var query = new GetCareTasksPagedQuery(missingOrchardId);

        var result = await handler.Handle(query, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFoundCode));
            Assert.That(_careTaskQueries.GetPagedCallCount, Is.EqualTo(0), "Must not execute queries when orchard is missing.");
        });
    }

    [Test]
    public async Task WhenOrchardNotOwnedByCurrentUser_ShouldReturnOrchardNotFound_AndNotCallQueries()
    {
        var handler = CreateHandler();
        var foreignOwnerId = Guid.NewGuid();
        var foreignOrchard = MemberOrchard.Create("Vườn Khác", "Tiền Giang");
        foreignOrchard.AssignOwner(foreignOwnerId);
        _orchardRepository.Orchards.Add(foreignOrchard);

        var query = new GetCareTasksPagedQuery(foreignOrchard.Id);

        var result = await handler.Handle(query, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFoundCode));
            Assert.That(_careTaskQueries.GetPagedCallCount, Is.EqualTo(0), "Must not execute queries when orchard is not owned.");
        });
    }

    [Test]
    public async Task WhenOwnerHasMultipleOrchards_ShouldForwardExplicitRequestedOrchardId_AndNotDefaultToFirst()
    {
        var handler = CreateHandler();
        var secondOrchard = MemberOrchard.Create("Vườn Thứ Hai", "Vĩnh Long");
        secondOrchard.AssignOwner(_ownerId);
        _orchardRepository.Orchards.Add(secondOrchard);

        var query = new GetCareTasksPagedQuery(secondOrchard.Id);

        var result = await handler.Handle(query, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_careTaskQueries.GetPagedCallCount, Is.EqualTo(1));
            Assert.That(_careTaskQueries.LastMemberOrchardId, Is.EqualTo(secondOrchard.Id),
                "Query handler must forward the explicitly requested memberOrchardId and not default to the first orchard owned by the user.");
        });
    }

    [Test]
    public async Task WhenOrchardOwnedByCurrentUser_ShouldForwardAllArgumentsCorrectly()
    {
        var handler = CreateHandler();
        var expectedSummary = new CareTaskSummaryResponse
        {
            Id = Guid.NewGuid(),
            TaskType = CareTaskType.RoutineCare,
            Status = CareTaskStatus.Scheduled,
            TargetScope = CareTaskTargetScope.Zone,
            TargetDescription = "Khu A",
            ExecutionDate = new DateOnly(2026, 11, 10),
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            IsOverdue = false,
            CropSeasonName = null,
            CropSeasonStageName = null,
            PlannedResourceCount = 1,
            RowVersion = "AAAA"
        };

        _careTaskQueries.PagedResponse = new PaginatedList<CareTaskSummaryResponse>([expectedSummary], 1, 2, 15);

        var zoneId = Guid.NewGuid();
        var seasonId = Guid.NewGuid();
        var fromDate = new DateOnly(2026, 11, 1);
        var toDate = new DateOnly(2026, 11, 30);
        using var cts = new CancellationTokenSource();

        var query = new GetCareTasksPagedQuery(
            _orchard.Id,
            PageNumber: 2,
            PageSize: 15,
            Status: CareTaskStatus.Scheduled,
            TaskType: CareTaskType.RoutineCare,
            ZoneId: zoneId,
            CropSeasonId: seasonId,
            FromDate: fromDate,
            ToDate: toDate,
            IsOverdueOnly: true);

        var result = await handler.Handle(query, cts.Token);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.Items, Has.Count.EqualTo(1));
            Assert.That(result.Value.Items[0].Id, Is.EqualTo(expectedSummary.Id));
            Assert.That(result.Value.Metadata.TotalCount, Is.EqualTo(1));

            // Verify exact parameter forwarding to ICareTaskQueries
            Assert.That(_careTaskQueries.GetPagedCallCount, Is.EqualTo(1));
            Assert.That(_careTaskQueries.LastMemberOrchardId, Is.EqualTo(_orchard.Id));
            Assert.That(_careTaskQueries.LastPageNumber, Is.EqualTo(2));
            Assert.That(_careTaskQueries.LastPageSize, Is.EqualTo(15));
            Assert.That(_careTaskQueries.LastStatus, Is.EqualTo(CareTaskStatus.Scheduled));
            Assert.That(_careTaskQueries.LastTaskType, Is.EqualTo(CareTaskType.RoutineCare));
            Assert.That(_careTaskQueries.LastZoneId, Is.EqualTo(zoneId));
            Assert.That(_careTaskQueries.LastCropSeasonId, Is.EqualTo(seasonId));
            Assert.That(_careTaskQueries.LastFromDate, Is.EqualTo(fromDate));
            Assert.That(_careTaskQueries.LastToDate, Is.EqualTo(toDate));
            Assert.That(_careTaskQueries.LastIsOverdueOnly, Is.True);
            Assert.That(_careTaskQueries.LastTodayInVietnam, Is.EqualTo(new DateOnly(2026, 11, 9)));
            Assert.That(_careTaskQueries.LastCancellationToken, Is.EqualTo(cts.Token));
        });
    }

    [Test]
    public async Task WhenHandlingQuery_ShouldReadTimeProviderExactlyOnce()
    {
        var countingTime = new CountingTimeProvider(new DateTimeOffset(2026, 11, 9, 10, 0, 0, TimeSpan.Zero));
        var handler = CreateHandler(countingTime);

        var query = new GetCareTasksPagedQuery(_orchard.Id);
        var result = await handler.Handle(query, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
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

        var query = new GetCareTasksPagedQuery(_orchard.Id);
        var result = await handler.Handle(query, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_careTaskQueries.LastTodayInVietnam, Is.EqualTo(new DateOnly(expectedVnYear, expectedVnMonth, expectedVnDay)));
        });
    }
}
