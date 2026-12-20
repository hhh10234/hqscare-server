using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Dashboards;
using HQSCare.Application.Features.Dashboards.Contracts;
using HQSCare.Application.Features.Notifications;
using HQSCare.Application.Features.Notifications.Commands.OpenNotification;
using HQSCare.Application.Features.Notifications.Contracts;
using HQSCare.Application.Features.Notifications.Queries.GetNotifications;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Notifications;

[TestFixture]
public class NotificationHandlerTests
{
    private FakeNotificationRepository _repository = null!;
    private FakeRecordDetailQueries _recordQueries = null!;
    private FakeNotificationQueries _notificationQueries = null!;
    private Guid _userId;
    private FakeCurrentUser _currentUser = null!;

    [SetUp]
    public void SetUp()
    {
        _repository = new FakeNotificationRepository();
        _recordQueries = new FakeRecordDetailQueries();
        _notificationQueries = new FakeNotificationQueries();
        _userId = Guid.NewGuid();
        _currentUser = new FakeCurrentUser(_userId, roles: [Roles.OrchardOwner]);
    }

    [Test]
    public async Task GetNotifications_ShouldReturnPagedListFromQueries()
    {
        var expectedItems = new List<NotificationResponse>
        {
            new(Guid.NewGuid(), "CareTaskDue", "Task due tomorrow", false, DateTimeOffset.UtcNow, "CareTask", Guid.NewGuid())
        };
        _notificationQueries.ResultToReturn = new PaginatedList<NotificationResponse>(expectedItems, 1, 1, 20);

        var handler = new GetNotificationsQueryHandler(_notificationQueries, _currentUser);
        var result = await handler.Handle(new GetNotificationsQuery(1, 20, null), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.Items, Has.Count.EqualTo(1));
        Assert.That(result.Value.Items[0].EventType, Is.EqualTo("CareTaskDue"));
    }

    [Test]
    public async Task OpenNotification_NotFound_ShouldReturnNotFoundError()
    {
        var handler = new OpenNotificationCommandHandler(_repository, _recordQueries, _currentUser);
        var result = await handler.Handle(new OpenNotificationCommand(Guid.NewGuid()), CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(NotificationErrors.NotFoundCode));
    }

    [Test]
    public async Task OpenNotification_DifferentUser_ShouldReturnNotFoundError()
    {
        var otherUserId = Guid.NewGuid();
        var notification = Notification.Create(otherUserId, "SystemAlert", "Alert", DateTimeOffset.UtcNow);
        await _repository.AddAsync(notification);

        var handler = new OpenNotificationCommandHandler(_repository, _recordQueries, _currentUser);
        var result = await handler.Handle(new OpenNotificationCommand(notification.Id), CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(NotificationErrors.NotFoundCode));
    }

    [Test]
    public async Task OpenNotification_NoTarget_ShouldMarkReadAndReturnUnavailable()
    {
        var notification = Notification.Create(_userId, "SystemAlert", "Alert", DateTimeOffset.UtcNow);
        await _repository.AddAsync(notification);

        var handler = new OpenNotificationCommandHandler(_repository, _recordQueries, _currentUser);
        var result = await handler.Handle(new OpenNotificationCommand(notification.Id), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Value.TargetAvailability, Is.EqualTo("Unavailable"));
            Assert.That(result.Value.Target, Is.Null);
            Assert.That(notification.IsRead, Is.True);
        });
    }

    [Test]
    public async Task OpenNotification_UnsupportedTargetType_ShouldReturnUnsupportedType()
    {
        var notification = Notification.Create(_userId, "SystemAlert", "Alert", DateTimeOffset.UtcNow, "UnknownType", Guid.NewGuid());
        await _repository.AddAsync(notification);

        var handler = new OpenNotificationCommandHandler(_repository, _recordQueries, _currentUser);
        var result = await handler.Handle(new OpenNotificationCommand(notification.Id), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Value.TargetAvailability, Is.EqualTo("UnsupportedType"));
            Assert.That(result.Value.Target, Is.Null);
            Assert.That(notification.IsRead, Is.True);
        });
    }

    [Test]
    public async Task OpenNotification_TargetNotFoundInQueries_ShouldReturnUnavailable()
    {
        var targetId = Guid.NewGuid();
        var notification = Notification.Create(_userId, "TaskDue", "Task due", DateTimeOffset.UtcNow, "CareTask", targetId);
        await _repository.AddAsync(notification);

        // RecordDetailQueries returns null (foreign/deleted)
        _recordQueries.DetailToReturn = null;

        var handler = new OpenNotificationCommandHandler(_repository, _recordQueries, _currentUser);
        var result = await handler.Handle(new OpenNotificationCommand(notification.Id), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Value.TargetAvailability, Is.EqualTo("Unavailable"));
            Assert.That(result.Value.Target, Is.Null);
            Assert.That(notification.IsRead, Is.True);
        });
    }

    [Test]
    public async Task OpenNotification_TargetFound_ShouldReturnAvailableWithDetail()
    {
        var targetId = Guid.NewGuid();
        var notification = Notification.Create(_userId, "TaskDue", "Task due", DateTimeOffset.UtcNow, "CareTask", targetId);
        await _repository.AddAsync(notification);

        var safeDetail = new SafeRecordDetailResponse("CareTask", targetId, "Pruning", "Completed");
        _recordQueries.DetailToReturn = safeDetail;

        var handler = new OpenNotificationCommandHandler(_repository, _recordQueries, _currentUser);
        var result = await handler.Handle(new OpenNotificationCommand(notification.Id), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Value.TargetAvailability, Is.EqualTo("Available"));
            Assert.That(result.Value.Target, Is.Not.Null);
            Assert.That(result.Value.Target!.RecordId, Is.EqualTo(targetId));
            Assert.That(notification.IsRead, Is.True);
        });
    }

    private sealed class FakeNotificationRepository : INotificationRepository
    {
        public List<Notification> Notifications { get; } = [];

        public Task<Notification?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(Notifications.FirstOrDefault(n => n.Id == id));
        }

        public Task AddRangeAsync(IReadOnlyList<Notification> notifications, CancellationToken ct)
        {
            Notifications.AddRange(notifications);
            return Task.CompletedTask;
        }

        public Task AddAsync(Notification notification, CancellationToken cancellationToken = default)
        {
            Notifications.Add(notification);
            return Task.CompletedTask;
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

    private sealed class FakeNotificationQueries : INotificationQueries
    {
        public PaginatedList<NotificationResponse> ResultToReturn { get; set; } = new([], 0, 1, 20);

        public Task<PaginatedList<NotificationResponse>> GetPagedByUserIdAsync(
            Guid userId, bool? isRead, int pageNumber, int pageSize, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(ResultToReturn);
        }
    }
}
