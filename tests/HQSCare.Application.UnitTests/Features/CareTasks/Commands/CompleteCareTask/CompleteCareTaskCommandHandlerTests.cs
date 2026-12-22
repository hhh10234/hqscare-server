using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.CareTasks.Commands.CompleteCareTask;
using HQSCare.Application.Features.CareTasks.Common;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using Microsoft.Extensions.Time.Testing;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.CareTasks.Commands.CompleteCareTask;

[TestFixture]
public class CompleteCareTaskCommandHandlerTests
{
    private static readonly GeometryFactory _geometryFactory = new(new PrecisionModel(), 4326);
    private static readonly DateOnly _today = new(2026, 11, 25);
    private static readonly DateTimeOffset _now = new(2026, 11, 25, 11, 0, 0, TimeSpan.FromHours(7));
    private static readonly byte[] InitialRowVersion = [1, 2, 3, 4, 5, 6, 7, 8];
    private static readonly string InitialRowVersionBase64 = RowVersionHelper.ToBase64(InitialRowVersion);

    private FakeCareTaskRepository _careTaskRepo = null!;
    private FakeMemberOrchardRepository _orchardRepo = null!;
    private FakeAttachmentRepository _attachmentRepo = null!;
    private FakeFileStorage _fileStorage = null!;
    private FakeChangeHistoryRepository _historyRepo = null!;
    private CareTaskPhotoCompletionContext _completionContext = null!;
    private FakeCurrentUser _currentUser = null!;
    private FakeTimeProvider _timeProvider = null!;
    private FakeClientIpProvider _clientIpProvider = null!;

    private Guid _ownerId;
    private MemberOrchard _orchard = null!;
    private Zone _zone = null!;
    private CropSeason _season = null!;
    private CropSeasonStage _stage = null!;
    private CareTask _task = null!;

    [SetUp]
    public void SetUp()
    {
        _ownerId = Guid.NewGuid();
        _currentUser = new FakeCurrentUser(_ownerId);
        _timeProvider = new FakeTimeProvider(_now);
        _clientIpProvider = new FakeClientIpProvider("192.168.1.50");

        _careTaskRepo = new FakeCareTaskRepository();
        _orchardRepo = new FakeMemberOrchardRepository();
        _attachmentRepo = new FakeAttachmentRepository();
        _fileStorage = new FakeFileStorage();
        _historyRepo = new FakeChangeHistoryRepository();
        _completionContext = new CareTaskPhotoCompletionContext();

        _orchard = MemberOrchard.Create("Orchard Main", "Ben Tre");
        _orchard.AssignOwner(_ownerId);
        _orchardRepo.Orchards.Add(_orchard);

        _zone = CreateZone(_orchard.Id);
        (_season, _stage) = CreateActiveSeason(_orchard.Id, _zone);
        _task = CreateInProgressTask(_orchard.Id, _season, _stage, _zone, CareTaskExecutionMethod.Personal);
        _careTaskRepo.Tasks.Add(_task);
    }

    private CompleteCareTaskCommandHandler CreateHandler() =>
        new(
            _careTaskRepo,
            _orchardRepo,
            _attachmentRepo,
            _fileStorage,
            _historyRepo,
            _completionContext,
            _currentUser,
            _timeProvider,
            _clientIpProvider);

    [Test]
    public async Task Handle_WhenOwnerAttemptsHiredTaskCompletion_ShouldRejectWithoutChangingTheTask()
    {
        var hired = CreateInProgressTask(_orchard.Id, _season, _stage, _zone, CareTaskExecutionMethod.Worker);
        _careTaskRepo.Tasks.Add(hired);
        Assert.That(hired.ActivateInvitation("hash", "protected").IsSuccess, Is.True);

        var result = await CreateHandler().Handle(
            new CompleteCareTaskCommand(hired.Id, [Guid.NewGuid()], "Done", InitialRowVersionBase64),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(CareTaskErrors.OnlyWorkerCanReportCompletion));
            Assert.That(hired.CurrentCompletion, Is.Null);
            Assert.That(hired.IsInvitationActive, Is.True);
            Assert.That(hired.Status, Is.EqualTo(CareTaskStatus.InProgress));
        });
    }

    [TestCase(1)]
    [TestCase(3)]
    [TestCase(10)]
    public async Task Handle_WhenValidPhotosSubmitted_ShouldCompletePersonalTaskRecordHistoryAndStageContext(int photoCount)
    {
        var photoIds = new List<Guid>(photoCount);
        for (var i = 0; i < photoCount; i++)
        {
            var attachment = CreateValidAttachment(_task.Id, _ownerId, $"photo-{i}.jpg");
            _attachmentRepo.Attachments.Add(attachment);
            photoIds.Add(attachment.Id);
        }

        var handler = CreateHandler();
        var command = new CompleteCareTaskCommand(
            _task.Id,
            photoIds,
            "  Spraying completed smoothly  ",
            InitialRowVersionBase64);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.Id, Is.EqualTo(_task.Id));
            Assert.That(result.Value.Status, Is.EqualTo("Completed"));
            Assert.That(result.Value.CompletedAt, Is.EqualTo(_now));
            Assert.That(Convert.FromBase64String(result.Value.RowVersion), Has.Length.EqualTo(8));

            Assert.That(_task.Status, Is.EqualTo(CareTaskStatus.Completed));
            Assert.That(_task.CompletedAt, Is.EqualTo(_now));
            Assert.That(_task.IsInvitationActive, Is.False);
            Assert.That(_task.CurrentCompletion, Is.Not.Null);
            Assert.That(_task.CurrentCompletion!.CompletionNotes, Is.EqualTo("Spraying completed smoothly"));
            Assert.That(_task.CurrentCompletion.PhotoAttachmentIds, Is.EqualTo(photoIds));

            Assert.That(_fileStorage.ExistsCallCount, Is.EqualTo(photoCount));
            Assert.That(_historyRepo.Histories, Has.Count.EqualTo(1));
            Assert.That(_historyRepo.Histories[0].EntityType, Is.EqualTo("CareTask"));
            Assert.That(_historyRepo.Histories[0].EntityId, Is.EqualTo(_task.Id));
            Assert.That(_historyRepo.Histories[0].Action, Is.EqualTo("Update"));
            Assert.That(_historyRepo.Histories[0].ChangedBy, Is.EqualTo(_ownerId));
            Assert.That(_historyRepo.Histories[0].ClientIp, Is.EqualTo("192.168.1.50"));

            Assert.That(_completionContext.HasPendingCompletion, Is.True);
            Assert.That(_completionContext.TaskId, Is.EqualTo(_task.Id));
            Assert.That(_completionContext.OwnerId, Is.EqualTo(_ownerId));
            Assert.That(_completionContext.PhotoAttachmentIds, Is.EqualTo(photoIds));
        });
    }

    [Test]
    public async Task Handle_WhenTaskDoesNotExist_ShouldReturn404NotFound()
    {
        var handler = CreateHandler();
        var command = new CompleteCareTaskCommand(Guid.NewGuid(), [Guid.NewGuid()], null, InitialRowVersionBase64);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.NotFoundCode));
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.NotFound));
            Assert.That(_completionContext.HasPendingCompletion, Is.False);
            Assert.That(_fileStorage.ExistsCallCount, Is.EqualTo(0));
            Assert.That(_historyRepo.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_WhenTaskBelongsToForeignOrchard_ShouldReturn404NotFoundWithoutCheckingAttachments()
    {
        var foreignOrchard = MemberOrchard.Create("Foreign Orchard", "Long An");
        foreignOrchard.AssignOwner(Guid.NewGuid());
        _orchardRepo.Orchards.Add(foreignOrchard);

        var foreignZone = CreateZone(foreignOrchard.Id);
        var (foreignSeason, foreignStage) = CreateActiveSeason(foreignOrchard.Id, foreignZone);
        var foreignTask = CreateInProgressTask(foreignOrchard.Id, foreignSeason, foreignStage, foreignZone);
        _careTaskRepo.Tasks.Add(foreignTask);

        var foreignPhoto = CreateValidAttachment(foreignTask.Id, foreignOrchard.OwnerId!.Value, "foreign.jpg");
        _attachmentRepo.Attachments.Add(foreignPhoto);

        var handler = CreateHandler();
        var command = new CompleteCareTaskCommand(foreignTask.Id, [foreignPhoto.Id], null, InitialRowVersionBase64);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.NotFoundCode));
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.NotFound));
            Assert.That(_completionContext.HasPendingCompletion, Is.False);
            Assert.That(_fileStorage.ExistsCallCount, Is.EqualTo(0));
            Assert.That(_historyRepo.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_WhenRowVersionIsStale_ShouldReturn409ConcurrencyConflict()
    {
        var attachment = CreateValidAttachment(_task.Id, _ownerId, "photo.jpg");
        _attachmentRepo.Attachments.Add(attachment);

        var staleRowVersion = RowVersionHelper.ToBase64([9, 9, 9, 9, 9, 9, 9, 9]);
        var handler = CreateHandler();
        var command = new CompleteCareTaskCommand(_task.Id, [attachment.Id], null, staleRowVersion);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CommonErrors.ConcurrencyConflict.Code));
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.Conflict));
            Assert.That(_task.Status, Is.EqualTo(CareTaskStatus.InProgress));
            Assert.That(_completionContext.HasPendingCompletion, Is.False);
            Assert.That(_historyRepo.Histories, Is.Empty);
        });
    }

    [TestCase(CareTaskStatus.Scheduled)]
    [TestCase(CareTaskStatus.Completed)]
    [TestCase(CareTaskStatus.Verified)]
    [TestCase(CareTaskStatus.Cancelled)]
    public async Task Handle_WhenTaskStatusIsNotInProgress_ShouldReturn409InvalidStatusTransition(CareTaskStatus targetStatus)
    {
        var task = CareTask.CreateRoutine(
            _orchard.Id,
            _season.Id,
            _stage.Id,
            CareTaskTargetScope.Zone,
            _today.AddDays(1),
            CareTaskExecutionMethod.Personal,
            cropSeason: _season,
            cropSeasonStage: _stage,
            targetZoneId: _zone.Id,
            targetZone: _zone,
            workInstructions: "Pruning").Value;
        FakeCareTaskRepository.SetRowVersion(task, InitialRowVersion);

        switch (targetStatus)
        {
            case CareTaskStatus.Scheduled:
                break;
            case CareTaskStatus.Completed:
                task.Start(_now.AddHours(-2));
                task.ReportCompletion(_now.AddHours(-1), [Guid.NewGuid()], "Done");
                break;
            case CareTaskStatus.Verified:
                task.Start(_now.AddHours(-2));
                task.ReportCompletion(_now.AddHours(-1), [Guid.NewGuid()], "Done");
                task.Verify(_ownerId, _ownerId, _now);
                break;
            case CareTaskStatus.Cancelled:
                task.Cancel("Cancelled for test", _now);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(targetStatus), targetStatus, "Unsupported status.");
        }

        _careTaskRepo.Tasks.Add(task);
        var attachment = CreateValidAttachment(task.Id, _ownerId, "photo.jpg");
        _attachmentRepo.Attachments.Add(attachment);

        var handler = CreateHandler();
        var command = new CompleteCareTaskCommand(task.Id, [attachment.Id], null, InitialRowVersionBase64);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.InvalidStatusTransition.Code));
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.Conflict));
            Assert.That(_completionContext.HasPendingCompletion, Is.False);
            Assert.That(_historyRepo.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_WhenPhotoWasUsedInPriorCompletionHistoryAfterRework_ShouldReturn400ReusedHistoricPhoto()
    {
        var historicPhoto = CreateValidAttachment(_task.Id, _ownerId, "round1.jpg");
        var freshPhoto = CreateValidAttachment(_task.Id, _ownerId, "round2.jpg");
        _attachmentRepo.Attachments.Add(historicPhoto);
        _attachmentRepo.Attachments.Add(freshPhoto);

        _task.ReportCompletion(_now.AddHours(-2), [historicPhoto.Id], "Round 1");
        _task.RequestRework(_ownerId, _ownerId, "Needs clearer close-up", _now.AddHours(-1));

        var handler = CreateHandler();
        var command = new CompleteCareTaskCommand(_task.Id, [freshPhoto.Id, historicPhoto.Id], "Retry", InitialRowVersionBase64);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.PhotoAttachment.ReusedHistoricPhoto.Code));
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.Validation));
            Assert.That(_task.Status, Is.EqualTo(CareTaskStatus.InProgress));
            Assert.That(_task.CompletionHistory, Has.Count.EqualTo(1));
            Assert.That(_completionContext.HasPendingCompletion, Is.False);
            Assert.That(_historyRepo.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_WhenDuplicatePhotoIdsSubmitted_ShouldReturn400InvalidAttachment()
    {
        var attachment = CreateValidAttachment(_task.Id, _ownerId, "photo.jpg");
        _attachmentRepo.Attachments.Add(attachment);

        var handler = CreateHandler();
        var command = new CompleteCareTaskCommand(_task.Id, [attachment.Id, attachment.Id], null, InitialRowVersionBase64);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.PhotoAttachment.InvalidAttachment.Code));
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.Validation));
            Assert.That(_completionContext.HasPendingCompletion, Is.False);
        });
    }

    [Test]
    public async Task Handle_WhenSubmittedAttachmentMissingInDatabase_ShouldReturn400InvalidAttachment()
    {
        var validAttachment = CreateValidAttachment(_task.Id, _ownerId, "valid.jpg");
        _attachmentRepo.Attachments.Add(validAttachment);
        var missingAttachmentId = Guid.NewGuid();

        var handler = CreateHandler();
        var command = new CompleteCareTaskCommand(_task.Id, [validAttachment.Id, missingAttachmentId], null, InitialRowVersionBase64);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.PhotoAttachment.InvalidAttachment.Code));
            Assert.That(_completionContext.HasPendingCompletion, Is.False);
        });
    }

    [Test]
    public async Task Handle_WhenAttachmentHasWrongEntityType_ShouldReturn400InvalidAttachment()
    {
        _attachmentRepo.BypassTaskIdFilter = true;
        var invalidAttachment = Attachment.Create(
            "Finding",
            _task.Id,
            FileType.Photo,
            DocumentKind.CompletionPhoto,
            $"care-tasks/{_task.Id:N}/photo.jpg",
            "photo.jpg",
            "image/jpeg",
            2048,
            _ownerId,
            ActorType.User,
            _now.AddMinutes(-5));
        _attachmentRepo.Attachments.Add(invalidAttachment);

        var handler = CreateHandler();
        var result = await handler.Handle(
            new CompleteCareTaskCommand(_task.Id, [invalidAttachment.Id], null, InitialRowVersionBase64),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.PhotoAttachment.InvalidAttachment.Code));
            Assert.That(_completionContext.HasPendingCompletion, Is.False);
        });
    }

    [Test]
    public async Task Handle_WhenAttachmentBelongsToDifferentTaskId_ShouldReturn400InvalidAttachment()
    {
        _attachmentRepo.BypassTaskIdFilter = true;
        var otherTaskId = Guid.NewGuid();
        var invalidAttachment = CreateValidAttachment(otherTaskId, _ownerId, "other-task.jpg");
        _attachmentRepo.Attachments.Add(invalidAttachment);

        var handler = CreateHandler();
        var result = await handler.Handle(
            new CompleteCareTaskCommand(_task.Id, [invalidAttachment.Id], null, InitialRowVersionBase64),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.PhotoAttachment.InvalidAttachment.Code));
            Assert.That(_completionContext.HasPendingCompletion, Is.False);
        });
    }

    [Test]
    public async Task Handle_WhenAttachmentHasWrongFileType_ShouldReturn400InvalidAttachment()
    {
        var invalidAttachment = Attachment.Create(
            "CareTask",
            _task.Id,
            FileType.Document,
            DocumentKind.CompletionPhoto,
            $"care-tasks/{_task.Id:N}/doc.pdf",
            "doc.pdf",
            "application/pdf",
            2048,
            _ownerId,
            ActorType.User,
            _now.AddMinutes(-5));
        _attachmentRepo.Attachments.Add(invalidAttachment);

        var handler = CreateHandler();
        var result = await handler.Handle(
            new CompleteCareTaskCommand(_task.Id, [invalidAttachment.Id], null, InitialRowVersionBase64),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.PhotoAttachment.InvalidAttachment.Code));
            Assert.That(_completionContext.HasPendingCompletion, Is.False);
        });
    }

    [Test]
    public async Task Handle_WhenAttachmentHasWrongDocumentKind_ShouldReturn400InvalidAttachment()
    {
        var invalidAttachment = Attachment.Create(
            "CareTask",
            _task.Id,
            FileType.Photo,
            DocumentKind.FindingPhoto,
            $"care-tasks/{_task.Id:N}/finding.jpg",
            "finding.jpg",
            "image/jpeg",
            2048,
            _ownerId,
            ActorType.User,
            _now.AddMinutes(-5));
        _attachmentRepo.Attachments.Add(invalidAttachment);

        var handler = CreateHandler();
        var result = await handler.Handle(
            new CompleteCareTaskCommand(_task.Id, [invalidAttachment.Id], null, InitialRowVersionBase64),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.PhotoAttachment.InvalidAttachment.Code));
            Assert.That(_completionContext.HasPendingCompletion, Is.False);
        });
    }

    [Test]
    public async Task Handle_WhenAttachmentHasWrongActorType_ShouldReturn400InvalidAttachment()
    {
        var invalidAttachment = Attachment.Create(
            "CareTask",
            _task.Id,
            FileType.Photo,
            DocumentKind.CompletionPhoto,
            $"care-tasks/{_task.Id:N}/bg.jpg",
            "bg.jpg",
            "image/jpeg",
            2048,
            _ownerId,
            ActorType.BackgroundJob,
            _now.AddMinutes(-5));
        _attachmentRepo.Attachments.Add(invalidAttachment);

        var handler = CreateHandler();
        var result = await handler.Handle(
            new CompleteCareTaskCommand(_task.Id, [invalidAttachment.Id], null, InitialRowVersionBase64),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.PhotoAttachment.InvalidAttachment.Code));
            Assert.That(_completionContext.HasPendingCompletion, Is.False);
        });
    }

    [Test]
    public async Task Handle_WhenAttachmentWasUploadedByAnotherUser_ShouldReturn400InvalidAttachment()
    {
        var otherUploaderId = Guid.NewGuid();
        var invalidAttachment = CreateValidAttachment(_task.Id, otherUploaderId, "someone-else.jpg");
        _attachmentRepo.Attachments.Add(invalidAttachment);

        var handler = CreateHandler();
        var result = await handler.Handle(
            new CompleteCareTaskCommand(_task.Id, [invalidAttachment.Id], null, InitialRowVersionBase64),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.PhotoAttachment.InvalidAttachment.Code));
            Assert.That(_completionContext.HasPendingCompletion, Is.False);
        });
    }

    [Test]
    public async Task Handle_WhenStorageReportsBlobMissing_ShouldReturn400InvalidAttachment()
    {
        var attachment = CreateValidAttachment(_task.Id, _ownerId, "missing-blob.jpg");
        _attachmentRepo.Attachments.Add(attachment);
        _fileStorage.ExistsHandler = (_, _) => Task.FromResult(false);

        var handler = CreateHandler();
        var result = await handler.Handle(
            new CompleteCareTaskCommand(_task.Id, [attachment.Id], null, InitialRowVersionBase64),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.PhotoAttachment.InvalidAttachment.Code));
            Assert.That(_fileStorage.ExistsCallCount, Is.EqualTo(1));
            Assert.That(_completionContext.HasPendingCompletion, Is.False);
            Assert.That(_historyRepo.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_WhenStorageExistsThrowsIOException_ShouldPropagate503BlobUnavailableInsteadOfInvalidAttachment()
    {
        var attachment = CreateValidAttachment(_task.Id, _ownerId, "storage-outage.jpg");
        _attachmentRepo.Attachments.Add(attachment);
        _fileStorage.ExistsHandler = (_, _) => throw new IOException("Simulated transient storage outage.");

        var handler = CreateHandler();
        var result = await handler.Handle(
            new CompleteCareTaskCommand(_task.Id, [attachment.Id], null, InitialRowVersionBase64),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(StorageErrors.BlobUnavailable.Code));
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.Failure));
            Assert.That(_task.Status, Is.EqualTo(CareTaskStatus.InProgress));
            Assert.That(_completionContext.HasPendingCompletion, Is.False);
            Assert.That(_historyRepo.Histories, Is.Empty);
        });
    }

    #region Helpers & Test Doubles

    private static Zone CreateZone(Guid orchardId)
    {
        var polygon = _geometryFactory.CreatePolygon([
            new Coordinate(106.0, 10.0),
            new Coordinate(106.1, 10.0),
            new Coordinate(106.1, 10.1),
            new Coordinate(106.0, 10.1),
            new Coordinate(106.0, 10.0)
        ]);
        return Zone.Create(orchardId, "Zone 1", polygon);
    }

    private static (CropSeason Season, CropSeasonStage Stage) CreateActiveSeason(Guid orchardId, Zone zone)
    {
        var varietyId = Guid.NewGuid();
        var baseline = VarietyLifecycle.Create(orchardId, varietyId, _today, 1).Value;
        var lStage = baseline.AddLifecycleStage(10, "Business Stage").Value;
        var sStage = lStage.AddSeasonalStage(10, "Flowering").Value;
        var season = CropSeason.Create(zone.Id, varietyId, lStage.Id, baseline.Id, sStage.Id, "Season 2026", _today, baselineLifecycle: baseline, zone: zone).Value;
        var stage = season.AddStage(sStage.Id, 10, "Stage 1", _today.AddDays(30)).Value;
        return (season, stage);
    }

    private static CareTask CreateInProgressTask(
        Guid orchardId,
        CropSeason season,
        CropSeasonStage stage,
        Zone zone,
        CareTaskExecutionMethod executionMethod = CareTaskExecutionMethod.Personal)
    {
        var task = CareTask.CreateRoutine(
            orchardId,
            season.Id,
            stage.Id,
            CareTaskTargetScope.Zone,
            _today.AddDays(1),
            executionMethod,
            cropSeason: season,
            cropSeasonStage: stage,
            targetZoneId: zone.Id,
            targetZone: zone,
            workInstructions: "Apply treatment").Value;
        FakeCareTaskRepository.SetRowVersion(task, InitialRowVersion);
        task.Start(_now.AddHours(-2));
        return task;
    }

    private static Attachment CreateValidAttachment(Guid taskId, Guid ownerId, string fileName) =>
        Attachment.Create(
            "CareTask",
            taskId,
            FileType.Photo,
            DocumentKind.CompletionPhoto,
            $"care-tasks/{taskId:N}/{Guid.NewGuid():N}/{fileName}",
            fileName,
            "image/jpeg",
            2048,
            ownerId,
            ActorType.User,
            _now.AddMinutes(-10));

    private sealed class FakeAttachmentRepository : IAttachmentRepository
    {
        public List<Attachment> Attachments { get; } = [];
        public bool BypassTaskIdFilter { get; set; }

        public Task AddAsync(Attachment attachment, CancellationToken ct = default)
        {
            Attachments.Add(attachment);
            return Task.CompletedTask;
        }

        public Task<Attachment?> GetByIdAndTaskIdAsync(Guid id, Guid taskId, CancellationToken ct = default) =>
            Task.FromResult(Attachments.FirstOrDefault(a => a.Id == id && (BypassTaskIdFilter || a.EntityId == taskId)));

        public Task<IReadOnlyList<Attachment>> GetByIdsAndTaskIdAsync(IEnumerable<Guid> ids, Guid taskId, CancellationToken ct = default)
        {
            var idSet = ids.ToHashSet();
            var matches = Attachments.Where(a => idSet.Contains(a.Id) && (BypassTaskIdFilter || a.EntityId == taskId)).ToList();
            return Task.FromResult<IReadOnlyList<Attachment>>(matches);
        }

        public Task<Attachment?> GetByIdAndEntityAsync(
            Guid id,
            string entityType,
            Guid entityId,
            DocumentKind documentKind,
            CancellationToken ct = default) =>
            Task.FromResult(Attachments.FirstOrDefault(a =>
                a.Id == id &&
                string.Equals(a.EntityType, entityType, StringComparison.Ordinal) &&
                a.EntityId == entityId &&
                a.DocumentKind == documentKind));

        public Task<int> CountByEntityAndKindAsync(
            string entityType,
            Guid entityId,
            DocumentKind documentKind,
            CancellationToken ct = default) =>
            Task.FromResult(Attachments.Count(a =>
                string.Equals(a.EntityType, entityType, StringComparison.Ordinal) &&
                a.EntityId == entityId &&
                a.DocumentKind == documentKind));
    }

    private sealed class FakeFileStorage : IFileStorage
    {
        public Func<string, CancellationToken, Task<bool>>? ExistsHandler { get; set; }
        public int ExistsCallCount { get; private set; }

        public Task<bool> ExistsAsync(string storageKey, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            ExistsCallCount++;
            if (ExistsHandler is not null)
            {
                return ExistsHandler(storageKey, ct);
            }

            return Task.FromResult(true);
        }

        public Task<string> UploadAsync(Stream content, string storageKey, string contentType, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<Stream> OpenReadAsync(string storageKey, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<bool> DeleteIfExistsAsync(string storageKey, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<StorageTerminationResult> TerminateAndFenceWriterAsync(string storageKey, Guid attemptKey, CancellationToken ct = default) =>
            throw new NotSupportedException();
    }

    #endregion
}
