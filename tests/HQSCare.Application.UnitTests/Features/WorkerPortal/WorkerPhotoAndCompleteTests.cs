using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FluentValidation.TestHelper;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.WorkerPortal;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Common.Security;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.WorkerPortal.Commands.CompleteWorkerTask;
using HQSCare.Application.Features.WorkerPortal.Commands.UploadWorkerPhoto;
using HQSCare.Application.Features.WorkerPortal.Common;
using HQSCare.Application.Features.WorkerPortal.Contracts;
using HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerPhoto;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using NetTopologySuite.Geometries;
using NUnit.Framework;
using HQSCare.Application.Features.WorkerPortal.Validation;

namespace HQSCare.Application.UnitTests.Features.WorkerPortal;

/// <summary>
/// Unit tests for Worker Portal Slice 57C: streaming photo upload (W11), private binary download (W12),
/// worker task completion (W13), partitioned idempotency and aggregate quotas, worker attachment provenance,
/// preflight blob validation ordering, and tagged photo provenance policy (E3.O).
/// Covers UT-WPT-026..034, UT-WPT-045..047, and UT-WPT-059 per SPEC §3.2-3.3, §5.3-5.4, §6.
/// </summary>
[TestFixture]
public sealed class WorkerPhotoAndCompleteTests
{
    private const long _twoMiB = 2L * 1024 * 1024;
    private const long _threeMiB = 3L * 1024 * 1024;
    private const long _elevenMiB = 11L * 1024 * 1024;

    private static readonly JsonSerializerOptions _camelCaseJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private static readonly GeometryFactory _geometryFactory = new(new PrecisionModel(), 4326);
    private static readonly DateOnly _today = new(2026, 11, 25);
    private static readonly DateTimeOffset _now = new(2026, 11, 25, 16, 0, 0, TimeSpan.Zero);
    private static readonly byte[] _initialRowVersion = [1, 2, 3, 4, 5, 6, 7, 8];
    private static readonly string _initialRowVersionBase64 = RowVersionHelper.ToBase64(_initialRowVersion);
    private static readonly byte[] _rotatedRowVersion = [2, 3, 4, 5, 6, 7, 8, 9];
    private static readonly string _rotatedRowVersionBase64 = RowVersionHelper.ToBase64(_rotatedRowVersion);
    private static readonly string[] ExpectedPhotoReadTrace = ["AuthorizePrivatePhotoRead", "BlobOpenRead"];

    private FakeTimeProvider _timeProvider = null!;
    private FakeWorkerCurrentUser _currentUser = null!;
    private FakeIngressUploadConcurrencyGate _concurrencyGate = null!;
    private FakeWorkerPhotoUploadCoordinator _uploadCoordinator = null!;
    private FakeWorkerTaskCompletionCoordinator _completionCoordinator = null!;
    private FakeWorkerPhotoReadAuthorizer _readAuthorizer = null!;
    private FakeImageValidator _imageValidator = null!;
    private FakeFileStorage _fileStorage = null!;
    private FakeLogger<UploadWorkerPhotoCommandHandler> _uploadLogger = null!;
    private FakeLogger<GetWorkerPhotoQueryHandler> _photoQueryLogger = null!;
    private List<string> _executionTrace = null!;

    private Guid _orchardId;
    private Guid _ownerId;
    private Guid _workerId;
    private Guid _workerSid;
    private CareTask _taskA = null!;
    private Worker _worker = null!;

    private static Polygon CreatePolygon(double x1, double y1, double x2, double y2) =>
        _geometryFactory.CreatePolygon([
            new Coordinate(x1, y1),
            new Coordinate(x2, y1),
            new Coordinate(x2, y2),
            new Coordinate(x1, y2),
            new Coordinate(x1, y1)
        ]);

    [SetUp]
    public void SetUp()
    {
        _executionTrace = [];
        _timeProvider = new FakeTimeProvider(_now);
        _orchardId = Guid.NewGuid();
        _ownerId = Guid.NewGuid();
        _workerId = Guid.NewGuid();
        _workerSid = Guid.NewGuid();

        var orchard = MemberOrchard.Create("Orchard Alpha", "Ben Tre", ownerId: _ownerId);
        typeof(MemberOrchard).GetProperty(nameof(MemberOrchard.Id))!.SetValue(orchard, _orchardId);

        var zone = Zone.Create(_orchardId, "Zone 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));
        _taskA = CreateTask(_orchardId, zone, CareTaskExecutionMethod.Worker, startTask: true);
        _worker = Worker.Create(_orchardId, "Nguyen Van Photo", "0905551122", _now).Value;
        typeof(Worker).GetProperty(nameof(Worker.Id))!.SetValue(_worker, _workerId);
        _taskA.JoinWorker(_worker, _now);

        _currentUser = new FakeWorkerCurrentUser(ActorContext.WorkerTask(_workerId, _workerSid, _taskA.Id, 1));
        _concurrencyGate = new FakeIngressUploadConcurrencyGate(_executionTrace);
        _uploadCoordinator = new FakeWorkerPhotoUploadCoordinator(_timeProvider, _executionTrace);
        _completionCoordinator = new FakeWorkerTaskCompletionCoordinator(_timeProvider, _executionTrace);
        _readAuthorizer = new FakeWorkerPhotoReadAuthorizer(_executionTrace);
        _imageValidator = new FakeImageValidator(_executionTrace);
        _fileStorage = new FakeFileStorage(_executionTrace, _uploadCoordinator, _completionCoordinator, _readAuthorizer);
        _uploadLogger = new FakeLogger<UploadWorkerPhotoCommandHandler>();
        _photoQueryLogger = new FakeLogger<GetWorkerPhotoQueryHandler>();
    }

    #region UT-WPT-026..028: CompleteWorkerTaskCommandValidator Rules (W13)

    [Test]
    public void UT_WPT_026_CompleteWorkerTaskValidator_Enforces1To10UniqueNonEmptyPhotoAttachmentIds()
    {
        var validator = new CompleteWorkerTaskCommandValidator();
        var taskId = Guid.NewGuid();
        var onePhoto = new[] { Guid.NewGuid() };
        var tenUniquePhotos = Enumerable.Range(0, 10).Select(_ => Guid.NewGuid()).ToArray();
        var elevenPhotos = Enumerable.Range(0, 11).Select(_ => Guid.NewGuid()).ToArray();
        var dupGuid = Guid.NewGuid();

        var singleValid = validator.TestValidate(new CompleteWorkerTaskCommand(taskId, onePhoto, null, _initialRowVersionBase64));
        var tenValid = validator.TestValidate(new CompleteWorkerTaskCommand(taskId, tenUniquePhotos, null, _initialRowVersionBase64));
        var emptyIds = validator.TestValidate(new CompleteWorkerTaskCommand(taskId, [], null, _initialRowVersionBase64));
        var nullIds = validator.TestValidate(new CompleteWorkerTaskCommand(taskId, null, null, _initialRowVersionBase64));
        var elevenIds = validator.TestValidate(new CompleteWorkerTaskCommand(taskId, elevenPhotos, null, _initialRowVersionBase64));
        var duplicateIds = validator.TestValidate(new CompleteWorkerTaskCommand(taskId, [dupGuid, dupGuid], null, _initialRowVersionBase64));
        var emptyItemIds = validator.TestValidate(new CompleteWorkerTaskCommand(taskId, [Guid.Empty], null, _initialRowVersionBase64));
        var emptyTaskId = validator.TestValidate(new CompleteWorkerTaskCommand(Guid.Empty, onePhoto, null, _initialRowVersionBase64));

        Assert.Multiple(() =>
        {
            singleValid.ShouldNotHaveAnyValidationErrors();
            tenValid.ShouldNotHaveAnyValidationErrors();

            emptyIds.ShouldHaveValidationErrorFor(x => x.PhotoAttachmentIds)
                .WithErrorCode(CareTaskValidationCodes.PhotoAttachmentIdsRequired);
            nullIds.ShouldHaveValidationErrorFor(x => x.PhotoAttachmentIds)
                .WithErrorCode(CareTaskValidationCodes.PhotoAttachmentIdsRequired);
            elevenIds.ShouldHaveValidationErrorFor(x => x.PhotoAttachmentIds)
                .WithErrorCode(CareTaskValidationCodes.PhotoAttachmentIdsExceedsLimit);
            duplicateIds.ShouldHaveValidationErrorFor(x => x.PhotoAttachmentIds)
                .WithErrorCode(WorkerPortalValidationCodes.PhotoAttachmentIdsDuplicate);
            emptyItemIds.ShouldHaveValidationErrorFor(x => x.PhotoAttachmentIds)
                .WithErrorCode(WorkerPortalValidationCodes.PhotoAttachmentIdsInvalidItem);
            emptyTaskId.ShouldHaveValidationErrorFor(x => x.TaskId)
                .WithErrorCode(WorkerPortalValidationCodes.TaskIdRequired);
        });
    }

    [Test]
    public async Task UT_WPT_027_CompleteWorkerTaskValidatorAndHandler_Enforces500CharMaxAndNormalizesWhitespaceCompletionNotesToNull()
    {
        var validator = new CompleteWorkerTaskCommandValidator();
        var validIds = new[] { Guid.NewGuid() };

        var nullNotes = validator.TestValidate(new CompleteWorkerTaskCommand(_taskA.Id, validIds, null, _initialRowVersionBase64));
        var shortNotes = validator.TestValidate(new CompleteWorkerTaskCommand(_taskA.Id, validIds, "Completed weeding", _initialRowVersionBase64));
        var maxNotes = validator.TestValidate(new CompleteWorkerTaskCommand(_taskA.Id, validIds, new string('C', 500), _initialRowVersionBase64));
        var overMaxNotes = validator.TestValidate(new CompleteWorkerTaskCommand(_taskA.Id, validIds, new string('C', 501), _initialRowVersionBase64));
        var whitespaceNotes = validator.TestValidate(new CompleteWorkerTaskCommand(_taskA.Id, validIds, "   ", _initialRowVersionBase64));

        var requestDtoJson = JsonSerializer.Serialize(
            new CompleteWorkerTaskRequest(validIds, "   ", _initialRowVersionBase64),
            _camelCaseJsonOptions);

        var photoId = SeedClaimablePhoto(_taskA.Id, _workerSid, generation: 1);
        _completionCoordinator.NextTask = _taskA;
        var handler = new CompleteWorkerTaskCommandHandler(_completionCoordinator, _fileStorage, _currentUser);
        var commitRes = await handler.Handle(
            new CompleteWorkerTaskCommand(_taskA.Id, [photoId], "   ", _initialRowVersionBase64),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            nullNotes.ShouldNotHaveAnyValidationErrors();
            shortNotes.ShouldNotHaveAnyValidationErrors();
            maxNotes.ShouldNotHaveAnyValidationErrors();
            overMaxNotes.ShouldHaveValidationErrorFor(x => x.CompletionNotes)
                .WithErrorCode(CareTaskValidationCodes.CompletionNotesMaxLength);
            whitespaceNotes.ShouldNotHaveAnyValidationErrors();

            Assert.That(requestDtoJson, Does.Contain("\"photoAttachmentIds\""));
            Assert.That(commitRes.IsSuccess, Is.True);
            Assert.That(_completionCoordinator.LastNormalizedNotes, Is.Null, "Whitespace completionNotes must normalize to null.");
        });
    }

    [Test]
    public void UT_WPT_028_CompleteWorkerTaskValidator_EnforcesRequired8ByteBase64RowVersion()
    {
        var validator = new CompleteWorkerTaskCommandValidator();
        var ids = new[] { Guid.NewGuid() };

        var valid = validator.TestValidate(new CompleteWorkerTaskCommand(_taskA.Id, ids, null, _initialRowVersionBase64));
        var nullRv = validator.TestValidate(new CompleteWorkerTaskCommand(_taskA.Id, ids, null, null));
        var blankRv = validator.TestValidate(new CompleteWorkerTaskCommand(_taskA.Id, ids, null, "  "));
        var invalidRv = validator.TestValidate(new CompleteWorkerTaskCommand(_taskA.Id, ids, null, "invalid"));
        var shortByteRv = validator.TestValidate(new CompleteWorkerTaskCommand(_taskA.Id, ids, null, "AQID"));

        Assert.Multiple(() =>
        {
            valid.ShouldNotHaveAnyValidationErrors();
            nullRv.ShouldHaveValidationErrorFor(x => x.RowVersion)
                .WithErrorCode(CareTaskValidationCodes.RowVersionRequired);
            blankRv.ShouldHaveValidationErrorFor(x => x.RowVersion)
                .WithErrorCode(CareTaskValidationCodes.RowVersionRequired);
            invalidRv.ShouldHaveValidationErrorFor(x => x.RowVersion)
                .WithErrorCode(CareTaskValidationCodes.RowVersionInvalidFormat);
            shortByteRv.ShouldHaveValidationErrorFor(x => x.RowVersion)
                .WithErrorCode(CareTaskValidationCodes.RowVersionInvalidFormat);
        });
    }

    #endregion

    #region UT-WPT-029..032: CompleteWorkerTask Handler Invariants & Session Revocation (W13)

    [Test]
    public async Task UT_WPT_029_CompleteWorkerTaskHandler_AllowsInProgressOnly_RejectsScheduledCompletedVerifiedCancelledAndEnforcesBoundaries()
    {
        var handler = new CompleteWorkerTaskCommandHandler(_completionCoordinator, _fileStorage, _currentUser);
        var zone = Zone.Create(_orchardId, "Zone 2", CreatePolygon(106.2, 10.2, 106.3, 10.3));

        // 1) Scheduled must be strictly rejected (Complete is InProgress -> Completed only)
        var scheduledTask = CreateTask(_orchardId, zone, CareTaskExecutionMethod.Worker, startTask: false);
        var scheduledPhotoId = SeedClaimablePhoto(scheduledTask.Id, _workerSid, 1);
        _currentUser.SetContext(ActorContext.WorkerTask(_workerId, _workerSid, scheduledTask.Id, 1));
        _completionCoordinator.NextTask = scheduledTask;
        var scheduledRes = await handler.Handle(
            new CompleteWorkerTaskCommand(scheduledTask.Id, [scheduledPhotoId], null, _initialRowVersionBase64),
            CancellationToken.None);

        // 2) InProgress succeeds and transitions strictly to Completed (never Verified)
        var inProgressTask = CreateTask(_orchardId, zone, CareTaskExecutionMethod.Worker, startTask: true);
        var inProgressPhotoId = SeedClaimablePhoto(inProgressTask.Id, _workerSid, 1);
        _currentUser.SetContext(ActorContext.WorkerTask(_workerId, _workerSid, inProgressTask.Id, 1));
        _completionCoordinator.NextTask = inProgressTask;
        var inProgressRes = await handler.Handle(
            new CompleteWorkerTaskCommand(inProgressTask.Id, [inProgressPhotoId], "Done", _initialRowVersionBase64),
            CancellationToken.None);

        // 3) Already Completed is rejected
        _completionCoordinator.RevokedSessionIds.Clear();
        _completionCoordinator.NextTask = inProgressTask;
        var alreadyCompletedRes = await handler.Handle(
            new CompleteWorkerTaskCommand(inProgressTask.Id, [inProgressPhotoId], null, _rotatedRowVersionBase64),
            CancellationToken.None);

        // 4) Verified is rejected
        var verifiedTask = CreateTask(_orchardId, zone, CareTaskExecutionMethod.Worker, startTask: true);
        var verifiedPhotoId = SeedClaimablePhoto(verifiedTask.Id, _workerSid, 1);
        verifiedTask.ReportCompletion(_now.AddMinutes(-10), [verifiedPhotoId], "Finished", _workerId);
        Assert.That(verifiedTask.Verify(_ownerId, _ownerId, _now, [], _today, 10_000m).IsSuccess, Is.True);
        _currentUser.SetContext(ActorContext.WorkerTask(_workerId, _workerSid, verifiedTask.Id, 1));
        _completionCoordinator.NextTask = verifiedTask;
        var verifiedRes = await handler.Handle(
            new CompleteWorkerTaskCommand(verifiedTask.Id, [verifiedPhotoId], null, _initialRowVersionBase64),
            CancellationToken.None);

        // 5) Cancelled is rejected
        var cancelledTask = CreateTask(_orchardId, zone, CareTaskExecutionMethod.Worker, startTask: false);
        var cancelPhotoId = SeedClaimablePhoto(cancelledTask.Id, _workerSid, 1);
        cancelledTask.Cancel("Cancelled in field", _now);
        _currentUser.SetContext(ActorContext.WorkerTask(_workerId, _workerSid, cancelledTask.Id, 1));
        _completionCoordinator.NextTask = cancelledTask;
        var cancelledRes = await handler.Handle(
            new CompleteWorkerTaskCommand(cancelledTask.Id, [cancelPhotoId], null, _initialRowVersionBase64),
            CancellationToken.None);

        // 6) Foreign task route -> 404 CareTask.NotFound; wrong principal scheme -> 401 CredentialRejected
        var foreignRes = await handler.Handle(
            new CompleteWorkerTaskCommand(Guid.NewGuid(), [cancelPhotoId], null, _initialRowVersionBase64),
            CancellationToken.None);
        _currentUser.SetContext(ActorContext.WorkerJoin(Guid.NewGuid(), inProgressTask.Id, 1));
        var wrongSchemeRes = await handler.Handle(
            new CompleteWorkerTaskCommand(inProgressTask.Id, [inProgressPhotoId], null, _initialRowVersionBase64),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(scheduledRes.IsFailure && scheduledRes.Error.Code == CareTaskErrors.InvalidStatusTransition.Code, Is.True);
            Assert.That(inProgressRes.IsSuccess, Is.True);
            Assert.That(inProgressRes.Value.Status, Is.EqualTo("Completed"));
            Assert.That(inProgressTask.Status, Is.EqualTo(CareTaskStatus.Completed));
            Assert.That(alreadyCompletedRes.IsFailure && alreadyCompletedRes.Error.Code == CareTaskErrors.InvalidStatusTransition.Code, Is.True);
            Assert.That(verifiedRes.IsFailure && verifiedRes.Error.Code == CareTaskErrors.InvalidStatusTransition.Code, Is.True);
            Assert.That(cancelledRes.IsFailure && cancelledRes.Error.Code == CareTaskErrors.InvalidStatusTransition.Code, Is.True);
            Assert.That(foreignRes.IsFailure && foreignRes.Error.Code == CareTaskErrors.NotFoundCode, Is.True);
            Assert.That(wrongSchemeRes.IsFailure && wrongSchemeRes.Error.Code == WorkerPortalErrors.CredentialRejected.Code, Is.True);
        });
    }

    [Test]
    public async Task UT_WPT_030_CompleteWorkerTaskHandler_EnforcesAttachmentOwnershipAndRejectsReusedHistoricPhotos()
    {
        var handler = new CompleteWorkerTaskCommandHandler(_completionCoordinator, _fileStorage, _currentUser);
        _completionCoordinator.NextTask = _taskA;

        // 1) Valid photo uploaded in current worker session succeeds
        var validPhotoId = SeedClaimablePhoto(_taskA.Id, _workerSid, generation: 1);
        var validRes = await handler.Handle(
            new CompleteWorkerTaskCommand(_taskA.Id, [validPhotoId], "Valid", _initialRowVersionBase64),
            CancellationToken.None);

        // Reset task to fresh open InProgress for subsequent guard scenarios
        var taskOpen = CreateTask(_orchardId, Zone.Create(_orchardId, "Zone 3", CreatePolygon(106.0, 10.0, 106.1, 10.1)), CareTaskExecutionMethod.Worker, startTask: true);
        _currentUser.SetContext(ActorContext.WorkerTask(_workerId, _workerSid, taskOpen.Id, 1));
        _completionCoordinator.RevokedSessionIds.Clear();
        _completionCoordinator.NextTask = taskOpen;

        // 2) Photo belonging to a different task / unowned session fails with CareTask.PhotoAttachment.InvalidAttachment
        var foreignTaskPhotoId = SeedClaimablePhoto(Guid.NewGuid(), _workerSid, generation: 1);
        var invalidRes = await handler.Handle(
            new CompleteWorkerTaskCommand(taskOpen.Id, [foreignTaskPhotoId], null, _initialRowVersionBase64),
            CancellationToken.None);

        // 3) Photo previously used in historic completed round fails with CareTask.PhotoAttachment.ReusedHistoricPhoto
        var historicPhotoId = Guid.NewGuid();
        _completionCoordinator.HistoricPhotoIds.Add(historicPhotoId);
        var reusedRes = await handler.Handle(
            new CompleteWorkerTaskCommand(taskOpen.Id, [historicPhotoId], null, _initialRowVersionBase64),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(validRes.IsSuccess, Is.True);
            Assert.That(invalidRes.IsFailure && invalidRes.Error.Code == CareTaskErrors.PhotoAttachment.InvalidAttachment.Code, Is.True);
            Assert.That(reusedRes.IsFailure && reusedRes.Error.Code == CareTaskErrors.PhotoAttachment.ReusedHistoricPhoto.Code, Is.True);
        });
    }

    [Test]
    public async Task UT_WPT_031_CompleteWorkerTaskHandler_CommitsCompletedStateRotatesRowVersionAndLogsWorkerTokenProvenance()
    {
        var p1 = SeedClaimablePhoto(_taskA.Id, _workerSid, generation: 1);
        var p2 = SeedClaimablePhoto(_taskA.Id, _workerSid, generation: 1);
        _completionCoordinator.NextTask = _taskA;

        var handler = new CompleteWorkerTaskCommandHandler(_completionCoordinator, _fileStorage, _currentUser);
        var result = await handler.Handle(
            new CompleteWorkerTaskCommand(_taskA.Id, [p1, p2], "  All rows weeded cleanly  ", _initialRowVersionBase64),
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        var dto = result.Value;

        Assert.Multiple(() =>
        {
            Assert.That(dto.Id, Is.EqualTo(_taskA.Id));
            Assert.That(dto.Status, Is.EqualTo("Completed"));
            Assert.That(dto.StartedAt, Is.Not.Null);
            Assert.That(dto.CompletedAt, Is.EqualTo(_now));
            Assert.That(dto.RowVersion, Is.EqualTo(_rotatedRowVersionBase64));
            Assert.That(dto.RowVersion, Is.Not.EqualTo(_initialRowVersionBase64));
            Assert.That(_completionCoordinator.LastNormalizedNotes, Is.EqualTo("All rows weeded cleanly"));
            Assert.That(_completionCoordinator.LastRecordedAuditActorType, Is.EqualTo(ActorType.WorkerToken));
            Assert.That(_completionCoordinator.LastRecordedAuditChangedBy, Is.Null);
            Assert.That(_completionCoordinator.LastRecordedAuditWorkerId, Is.EqualTo(_workerId));
        });
    }

    [Test]
    public async Task UT_WPT_032_CompleteWorkerTaskHandler_RevokesWorkerSessionUponCommitAndRejectsSubsequentCalls()
    {
        var photoId = SeedClaimablePhoto(_taskA.Id, _workerSid, generation: 1);
        _completionCoordinator.NextTask = _taskA;

        var completeHandler = new CompleteWorkerTaskCommandHandler(_completionCoordinator, _fileStorage, _currentUser);
        var uploadHandler = new UploadWorkerPhotoCommandHandler(
            _concurrencyGate, _uploadCoordinator, _imageValidator, _fileStorage, _currentUser, _uploadLogger);
        var getPhotoHandler = new GetWorkerPhotoQueryHandler(
            _readAuthorizer, _fileStorage, _currentUser, _photoQueryLogger);

        var completeRes = await completeHandler.Handle(
            new CompleteWorkerTaskCommand(_taskA.Id, [photoId], "Finished", _initialRowVersionBase64),
            CancellationToken.None);

        // Simulate security authority revoking session on commit across coordinators/authorizers
        _uploadCoordinator.RevokedSessions.Add(_workerSid);
        _readAuthorizer.RevokedSessions.Add(_workerSid);

        var postCompleteUpload = await uploadHandler.Handle(
            new UploadWorkerPhotoCommand(_taskA.Id, FakePhotoUploadStreamSource.FromBytes(CreatePngBytes(_twoMiB), "late.png", "image/png")),
            CancellationToken.None);
        var postCompleteRead = await getPhotoHandler.Handle(
            new GetWorkerPhotoQuery(_taskA.Id, photoId),
            CancellationToken.None);
        var postCompleteSecondComplete = await completeHandler.Handle(
            new CompleteWorkerTaskCommand(_taskA.Id, [photoId], null, _rotatedRowVersionBase64),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(completeRes.IsSuccess, Is.True);
            Assert.That(_completionCoordinator.RevokedSessionIds, Does.Contain(_workerSid));
            Assert.That(_taskA.IsInvitationActive, Is.False);
            Assert.That(postCompleteUpload.IsFailure && postCompleteUpload.Error.Code == WorkerPortalErrors.CredentialRejected.Code, Is.True);
            Assert.That(postCompleteRead.IsFailure && postCompleteRead.Error.Code == WorkerPortalErrors.CredentialRejected.Code, Is.True);
            Assert.That(postCompleteSecondComplete.IsFailure && postCompleteSecondComplete.Error.Code == WorkerPortalErrors.CredentialRejected.Code, Is.True);
        });
    }

    #endregion

    #region UT-WPT-033..034, UT-WPT-045..047: Photo Upload Bounds, Protocol Ordering, Idempotency & Provenance (W11, W13)

    [Test]
    public async Task UT_WPT_033_UploadWorkerPhotoValidatorAndHandler_EnforcesPayloadSizeBounds1KiBTo10MiBAndMagicHeaders()
    {
        var validator = new UploadWorkerPhotoCommandValidator();
        var validSource = FakePhotoUploadStreamSource.FromBytes(CreateJpegBytes(2048), "ok.jpg", "image/jpeg");

        var validCmd = validator.TestValidate(new UploadWorkerPhotoCommand(_taskA.Id, validSource));
        var emptyTaskCmd = validator.TestValidate(new UploadWorkerPhotoCommand(Guid.Empty, validSource));
        var nullSourceCmd = validator.TestValidate(new UploadWorkerPhotoCommand(_taskA.Id, null!));

        var handler = new UploadWorkerPhotoCommandHandler(
            _concurrencyGate, _uploadCoordinator, _imageValidator, _fileStorage, _currentUser, _uploadLogger);

        // (1) Valid 2 MiB JPEG stream (HTTP 413 >12 MiB multipart envelope is enforced at ingress in IT-WPT-022)
        var jpegRes = await handler.Handle(
            new UploadWorkerPhotoCommand(_taskA.Id, FakePhotoUploadStreamSource.FromBytes(CreateJpegBytes(_twoMiB), "field.jpg", "image/jpeg")),
            CancellationToken.None);

        // (2) Valid 3 MiB PNG stream
        var pngRes = await handler.Handle(
            new UploadWorkerPhotoCommand(_taskA.Id, FakePhotoUploadStreamSource.FromBytes(CreatePngBytes(_threeMiB), "canopy.png", "image/png")),
            CancellationToken.None);

        // (3) < 1 KiB (500 bytes) -> InvalidBinaryFormat
        var tinyBytes = CreatePngBytes(2048)[..500];
        var tinyRes = await handler.Handle(
            new UploadWorkerPhotoCommand(_taskA.Id, FakePhotoUploadStreamSource.FromBytes(tinyBytes, "tiny.png", "image/png")),
            CancellationToken.None);

        // (4) > 10 MiB (11 MiB) -> InvalidBinaryFormat
        var hugeBytes = CreatePngBytes(_elevenMiB);
        var hugeRes = await handler.Handle(
            new UploadWorkerPhotoCommand(_taskA.Id, FakePhotoUploadStreamSource.FromBytes(hugeBytes, "huge.png", "image/png")),
            CancellationToken.None);

        // (5) Bad magic bytes -> InvalidBinaryFormat before lease acquisition
        var acquireCountBeforeBadMagic = _uploadCoordinator.AcquireCalls;
        var badMagicBytes = Encoding.ASCII.GetBytes(new string('X', 2048));
        var badMagicRes = await handler.Handle(
            new UploadWorkerPhotoCommand(_taskA.Id, FakePhotoUploadStreamSource.FromBytes(badMagicBytes, "fake.jpg", "image/jpeg")),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            validCmd.ShouldNotHaveAnyValidationErrors();
            emptyTaskCmd.ShouldHaveValidationErrorFor(x => x.TaskId).WithErrorCode(WorkerPortalValidationCodes.TaskIdRequired);
            nullSourceCmd.ShouldHaveValidationErrorFor(x => x.FileSource).WithErrorCode(CareTaskValidationCodes.FileSourceRequired);

            Assert.That(jpegRes.IsSuccess, Is.True);
            Assert.That(jpegRes.Value.Attachment.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(jpegRes.Value.Attachment.TaskId, Is.EqualTo(_taskA.Id));
            Assert.That(jpegRes.Value.Attachment.ContentType, Is.EqualTo("image/jpeg"));
            Assert.That(jpegRes.Value.Attachment.Width, Is.GreaterThan(0));
            Assert.That(jpegRes.Value.Attachment.Height, Is.GreaterThan(0));
            Assert.That(jpegRes.Value.Attachment.DownloadUrl, Is.EqualTo($"/api/worker-portal/tasks/{_taskA.Id}/photos/{jpegRes.Value.Attachment.Id}"));

            Assert.That(pngRes.IsSuccess, Is.True);
            Assert.That(pngRes.Value.Attachment.ContentType, Is.EqualTo("image/png"));
            Assert.That(pngRes.Value.Attachment.Width, Is.GreaterThan(0));
            Assert.That(pngRes.Value.Attachment.Height, Is.GreaterThan(0));

            Assert.That(tinyRes.IsFailure && tinyRes.Error.Code == CareTaskErrors.PhotoAttachment.InvalidBinaryFormat.Code, Is.True);
            Assert.That(hugeRes.IsFailure && hugeRes.Error.Code == CareTaskErrors.PhotoAttachment.InvalidBinaryFormat.Code, Is.True);
            Assert.That(badMagicRes.IsFailure && badMagicRes.Error.Code == CareTaskErrors.PhotoAttachment.InvalidBinaryFormat.Code, Is.True);
            Assert.That(_uploadCoordinator.AcquireCalls, Is.EqualTo(acquireCountBeforeBadMagic), "Invalid magic header must fail prior to acquiring upload lease.");
        });
    }

    [Test]
    public async Task UT_WPT_034_UploadWorkerPhotoHandler_ExecutesAcquireThenLockFreeStreamTransferThenFinalizeCas()
    {
        var handler = new UploadWorkerPhotoCommandHandler(
            _concurrencyGate, _uploadCoordinator, _imageValidator, _fileStorage, _currentUser, _uploadLogger);

        var source = FakePhotoUploadStreamSource.FromBytes(CreateJpegBytes(_twoMiB), "proto.jpg", "image/jpeg", _executionTrace);
        var res = await handler.Handle(new UploadWorkerPhotoCommand(_taskA.Id, source), CancellationToken.None);
        var happyTrace = _executionTrace.ToArray();

        // Verify strict Acquire -> lock-free stream & decode -> Finalize ordering
        string[] expectedOrder =
        [
            "GateEnter",
            "ReadPrefix",
            "SqlAcquireLease",
            "BufferAndHash",
            "ImageValidate",
            "BlobUpload",
            "SqlFinalize",
            "GateExit"
        ];

        // Failure paths: blob upload outage aborts/fences lease without Finalize; decode error avoids BlobUpload
        _fileStorage.ThrowOnUpload = true;
        var storageOutageRes = await handler.Handle(
            new UploadWorkerPhotoCommand(_taskA.Id, FakePhotoUploadStreamSource.FromBytes(CreateJpegBytes(4096), "outage.jpg", "image/jpeg")),
            CancellationToken.None);
        _fileStorage.ThrowOnUpload = false;

        _imageValidator.ForcedError = CareTaskErrors.PhotoAttachment.AnimatedImagesNotAllowed;
        var animRes = await handler.Handle(
            new UploadWorkerPhotoCommand(_taskA.Id, FakePhotoUploadStreamSource.FromBytes(CreatePngBytes(4096), "anim.png", "image/png")),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(res.IsSuccess, Is.True);
            Assert.That(happyTrace, Is.EqualTo(expectedOrder));
            Assert.That(_fileStorage.ObservedSqlTransactionOpenDuringUpload, Is.False, "Network blob stream transfer must execute with zero open SQL transactions/locks.");
            Assert.That(_uploadCoordinator.AbortOrFenceCalls, Is.EqualTo(2));
            Assert.That(storageOutageRes.IsFailure && storageOutageRes.Error.Code == StorageErrors.BlobUnavailable.Code, Is.True);
            Assert.That(animRes.IsFailure && animRes.Error.Code == CareTaskErrors.PhotoAttachment.AnimatedImagesNotAllowed.Code, Is.True);
        });
    }

    [Test]
    public async Task UT_WPT_045_UploadWorkerPhotoHandler_PartitionsIdempotencyBySessionAndGenerationWhileAggregatingQuotas()
    {
        var handler = new UploadWorkerPhotoCommandHandler(
            _concurrencyGate, _uploadCoordinator, _imageValidator, _fileStorage, _currentUser, _uploadLogger);

        var payloadA = CreatePngBytes(4096);
        var payloadB = CreatePngBytes(8192);
        const string idemKey = "idem-key-1";

        // 1) Initial upload indexed by (WorkerToken, sidA, gen 1, "idem-key-1")
        var first = await handler.Handle(
            new UploadWorkerPhotoCommand(_taskA.Id, FakePhotoUploadStreamSource.FromBytes(payloadA, "p1.png", "image/png"), idemKey),
            CancellationToken.None);
        var storageCallsAfterFirst = _fileStorage.UploadCalls;
        var finalizeCallsAfterFirst = _uploadCoordinator.FinalizeCalls;

        // 2) Identical replay from same session & generation returns cached outcome without re-uploading/re-finalizing
        var replay = await handler.Handle(
            new UploadWorkerPhotoCommand(_taskA.Id, FakePhotoUploadStreamSource.FromBytes(payloadA, "p1.png", "image/png"), idemKey),
            CancellationToken.None);

        // 3) Same key, same session, mismatched SHA-256 payload -> IdempotencyKeyPayloadMismatch
        var mismatch = await handler.Handle(
            new UploadWorkerPhotoCommand(_taskA.Id, FakePhotoUploadStreamSource.FromBytes(payloadB, "p2.png", "image/png"), idemKey),
            CancellationToken.None);
        var storageCallsAfterMismatch = _fileStorage.UploadCalls;
        var finalizeCallsAfterMismatch = _uploadCoordinator.FinalizeCalls;

        // 4) Same Idempotency-Key from distinct session (sidB) / actor / generation -> isolated, creates new attachment & still charges aggregate task/daily quota
        var otherSid = Guid.NewGuid();
        var otherWorkerId = Guid.NewGuid();
        _currentUser.SetContext(ActorContext.WorkerTask(otherWorkerId, otherSid, _taskA.Id, 1));
        var otherSessionUpload = await handler.Handle(
            new UploadWorkerPhotoCommand(_taskA.Id, FakePhotoUploadStreamSource.FromBytes(payloadA, "p1.png", "image/png"), idemKey),
            CancellationToken.None);

        // Generation mismatch isolation with same sidA
        _currentUser.SetContext(ActorContext.WorkerTask(_workerId, _workerSid, _taskA.Id, 2));
        var otherGenUpload = await handler.Handle(
            new UploadWorkerPhotoCommand(_taskA.Id, FakePhotoUploadStreamSource.FromBytes(payloadA, "p1.png", "image/png"), idemKey),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(first.IsSuccess, Is.True);
            Assert.That(first.Value.IsIdempotentReplay, Is.False);

            Assert.That(replay.IsSuccess, Is.True);
            Assert.That(replay.Value.IsIdempotentReplay, Is.True);
            Assert.That(replay.Value.Attachment.Id, Is.EqualTo(first.Value.Attachment.Id));
            Assert.That(storageCallsAfterMismatch, Is.EqualTo(storageCallsAfterFirst));
            Assert.That(finalizeCallsAfterMismatch, Is.EqualTo(finalizeCallsAfterFirst));

            Assert.That(mismatch.IsFailure && mismatch.Error.Code == CareTaskErrors.PhotoAttachment.IdempotencyKeyPayloadMismatch.Code, Is.True);

            Assert.That(otherSessionUpload.IsSuccess, Is.True);
            Assert.That(otherSessionUpload.Value.IsIdempotentReplay, Is.False);
            Assert.That(otherSessionUpload.Value.Attachment.Id, Is.Not.EqualTo(first.Value.Attachment.Id));

            Assert.That(otherGenUpload.IsSuccess, Is.True);
            Assert.That(otherGenUpload.Value.IsIdempotentReplay, Is.False);
            Assert.That(otherGenUpload.Value.Attachment.Id, Is.Not.EqualTo(first.Value.Attachment.Id));

            // Partitioning by session/generation must aggregate against shared task staging & daily ledger quotas
            Assert.That(_fileStorage.UploadCalls, Is.EqualTo(3));
            Assert.That(_uploadCoordinator.FinalizeCalls, Is.EqualTo(3));
            Assert.That(_uploadCoordinator.AggregateTaskReservationsCount(_taskA.Id), Is.EqualTo(3));
            Assert.That(_uploadCoordinator.AggregateDailyLedger.IngestedBytes, Is.EqualTo(3L * 10L * 1024 * 1024));
            Assert.That(_uploadCoordinator.AggregateVolumeAccounting.TotalAllocatedBytes, Is.EqualTo(payloadA.LongLength * 3));
        });
    }

    [Test]
    public async Task UT_WPT_046_UploadWorkerPhotoHandler_PersistsWorkerTokenAttachmentWithNullUploadedByAndWorkerPhotoBinding()
    {
        var handler = new UploadWorkerPhotoCommandHandler(
            _concurrencyGate, _uploadCoordinator, _imageValidator, _fileStorage, _currentUser, _uploadLogger);

        var bytes = CreatePngBytes(2048);
        var res = await handler.Handle(
            new UploadWorkerPhotoCommand(_taskA.Id, FakePhotoUploadStreamSource.FromBytes(bytes, "provenance.png", "image/png")),
            CancellationToken.None);

        Assert.That(res.IsSuccess, Is.True);
        var attachment = _uploadCoordinator.PersistedAttachments.Single(a => a.Id == res.Value.Attachment.Id);
        var binding = _uploadCoordinator.PersistedBindings.Single(b => b.AttachmentId == res.Value.Attachment.Id);
        var reservation = _uploadCoordinator.PersistedReservations.Single(r => r.AttachmentId == res.Value.Attachment.Id);

        Assert.Multiple(() =>
        {
            Assert.That(attachment.EntityType, Is.EqualTo("CareTask"));
            Assert.That(attachment.EntityId, Is.EqualTo(_taskA.Id));
            Assert.That(attachment.FileType, Is.EqualTo(FileType.Photo));
            Assert.That(attachment.DocumentKind, Is.EqualTo(DocumentKind.CompletionPhoto));
            Assert.That(attachment.ActorType, Is.EqualTo(ActorType.WorkerToken));
            Assert.That(attachment.UploadedBy, Is.Null, "Worker upload must NEVER assign WorkerId or Guid.Empty to UploadedBy FK.");

            Assert.That(binding.CareTaskId, Is.EqualTo(_taskA.Id));
            Assert.That(binding.WorkerId, Is.EqualTo(_workerId));
            Assert.That(binding.WorkerSessionId, Is.EqualTo(_workerSid));
            Assert.That(binding.InvitationGeneration, Is.EqualTo(1));

            Assert.That(reservation.Status, Is.EqualTo(UploadReservationStatus.Committed));
        });
    }

    [Test]
    public async Task UT_WPT_047_CompleteWorkerTaskHandler_ExecutesPreflightMetadataThenLockFreeBlobExistsThenAtomicCasAndMapsStorageOutageTo503()
    {
        var p1 = SeedClaimablePhoto(_taskA.Id, _workerSid, generation: 1);
        var p2 = SeedClaimablePhoto(_taskA.Id, _workerSid, generation: 1);
        _completionCoordinator.NextTask = _taskA;

        var handler = new CompleteWorkerTaskCommandHandler(_completionCoordinator, _fileStorage, _currentUser);

        // 1) Happy path verifies strict PreflightQuery -> lock-free BlobExists -> ExecuteAtomicCompletion order
        var okRes = await handler.Handle(
            new CompleteWorkerTaskCommand(_taskA.Id, [p1, p2], "Verified in field", _initialRowVersionBase64),
            CancellationToken.None);
        var happyTrace = _executionTrace.ToArray();

        string[] expectedOrder =
        [
            "PreflightQuery",
            $"BlobExists:{p1}",
            $"BlobExists:{p2}",
            "ExecuteAtomicCompletion"
        ];

        // Reset task for outage & missing-blob tests
        var taskB = CreateTask(_orchardId, Zone.Create(_orchardId, "Zone 4", CreatePolygon(106.0, 10.0, 106.1, 10.1)), CareTaskExecutionMethod.Worker, startTask: true);
        var pb1 = SeedClaimablePhoto(taskB.Id, _workerSid, generation: 1);
        _currentUser.SetContext(ActorContext.WorkerTask(_workerId, _workerSid, taskB.Id, 1));
        _completionCoordinator.RevokedSessionIds.Clear();
        _completionCoordinator.NextTask = taskB;

        // 2) Physical blob outage (ExistsAsync throws) -> Storage.BlobUnavailable (503) without invoking ExecuteAtomicCompletion
        var executeCallsBeforeOutage = _completionCoordinator.ExecuteCalls;
        _fileStorage.ThrowOnExists = true;
        var outageRes = await handler.Handle(
            new CompleteWorkerTaskCommand(taskB.Id, [pb1], null, _initialRowVersionBase64),
            CancellationToken.None);
        _fileStorage.ThrowOnExists = false;

        // 3) Missing blob (ExistsAsync == false) -> CareTask.PhotoAttachment.InvalidAttachment
        _fileStorage.ReturnExistsFalse = true;
        var missingRes = await handler.Handle(
            new CompleteWorkerTaskCommand(taskB.Id, [pb1], null, _initialRowVersionBase64),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(okRes.IsSuccess, Is.True);
            Assert.That(happyTrace, Is.EqualTo(expectedOrder));
            Assert.That(_fileStorage.ObservedSqlTransactionOpenDuringExists, Is.False, "Blob ExistsAsync preflight must execute outside SQL transactions/applocks.");

            Assert.That(outageRes.IsFailure && outageRes.Error.Code == StorageErrors.BlobUnavailable.Code, Is.True);
            Assert.That(outageRes.Error.Code, Is.Not.EqualTo("Storage.BlobMissing"));
            Assert.That(_completionCoordinator.ExecuteCalls, Is.EqualTo(executeCallsBeforeOutage));

            Assert.That(missingRes.IsFailure && missingRes.Error.Code == CareTaskErrors.PhotoAttachment.InvalidAttachment.Code, Is.True);
            Assert.That(_completionCoordinator.ExecuteCalls, Is.EqualTo(executeCallsBeforeOutage));
        });
    }

    #endregion

    #region UT-WPT-059: Tagged Photo Provenance Policy & Private Stream Query (W12, E3.O)

    [Test]
    public async Task UT_WPT_059_WorkerProjectionPhotoProvenancePolicy_AndPrivatePhotoQuery_EnforcesTaggedProvenanceAndBinaryRouteSeparation()
    {
        var taskId = _taskA.Id;
        var workerPhotoId = Guid.NewGuid();
        var ownerPhotoId = Guid.NewGuid();
        var missingTagPhotoId = Guid.NewGuid();
        var conflictingTagPhotoId = Guid.NewGuid();
        var unprovenPhotoId = Guid.NewGuid();
        var historicalSid = Guid.NewGuid(); // Distinct from current caller _workerSid (historical uploader session may differ)
        var historicalOwnerId = Guid.NewGuid();

        // 1) Valid Worker-origin provenance
        var workerRes = WorkerProjectionPhotoProvenancePolicy.Evaluate(new ProjectionPhotoProvenanceInput(
            TaskId: taskId,
            PhotoId: workerPhotoId,
            ProvenanceKind: CompletionPhotoProvenanceKind.WorkerSession,
            HasConflictingOriginTags: false,
            SourceWorkerSessionId: historicalSid,
            SourceInvitationGeneration: 1,
            SourceOwnerUserId: null,
            AttachmentEntityType: "CareTask",
            AttachmentEntityId: taskId,
            AttachmentFileType: FileType.Photo,
            AttachmentDocumentKind: DocumentKind.CompletionPhoto,
            AttachmentActorType: ActorType.WorkerToken,
            HasAuthoritativeProof: true));

        // 2) Valid Owner-origin provenance (E3.O)
        var ownerRes = WorkerProjectionPhotoProvenancePolicy.Evaluate(new ProjectionPhotoProvenanceInput(
            TaskId: taskId,
            PhotoId: ownerPhotoId,
            ProvenanceKind: CompletionPhotoProvenanceKind.OwnerOrigin,
            HasConflictingOriginTags: false,
            SourceWorkerSessionId: null,
            SourceInvitationGeneration: null,
            SourceOwnerUserId: historicalOwnerId,
            AttachmentEntityType: "CareTask",
            AttachmentEntityId: taskId,
            AttachmentFileType: FileType.Photo,
            AttachmentDocumentKind: DocumentKind.CompletionPhoto,
            AttachmentActorType: ActorType.User,
            HasAuthoritativeProof: true));

        // 3) Missing origin tag, conflicting origin tags, and unproven authoritative proof -> 503 WorkerPortal.ProjectionUnavailable without leaking PII/IDs
        var missingTagRes = WorkerProjectionPhotoProvenancePolicy.Evaluate(new ProjectionPhotoProvenanceInput(
            TaskId: taskId,
            PhotoId: missingTagPhotoId,
            ProvenanceKind: null,
            HasConflictingOriginTags: false,
            SourceWorkerSessionId: historicalSid,
            SourceInvitationGeneration: 1,
            SourceOwnerUserId: null,
            AttachmentEntityType: "CareTask",
            AttachmentEntityId: taskId,
            AttachmentFileType: FileType.Photo,
            AttachmentDocumentKind: DocumentKind.CompletionPhoto,
            AttachmentActorType: ActorType.WorkerToken,
            HasAuthoritativeProof: true));

        var conflictingRes = WorkerProjectionPhotoProvenancePolicy.Evaluate(new ProjectionPhotoProvenanceInput(
            TaskId: taskId,
            PhotoId: conflictingTagPhotoId,
            ProvenanceKind: CompletionPhotoProvenanceKind.OwnerOrigin,
            HasConflictingOriginTags: true,
            SourceWorkerSessionId: historicalSid,
            SourceInvitationGeneration: 1,
            SourceOwnerUserId: historicalOwnerId,
            AttachmentEntityType: "CareTask",
            AttachmentEntityId: taskId,
            AttachmentFileType: FileType.Photo,
            AttachmentDocumentKind: DocumentKind.CompletionPhoto,
            AttachmentActorType: ActorType.User,
            HasAuthoritativeProof: true));

        var unprovenRes = WorkerProjectionPhotoProvenancePolicy.Evaluate(new ProjectionPhotoProvenanceInput(
            TaskId: taskId,
            PhotoId: unprovenPhotoId,
            ProvenanceKind: CompletionPhotoProvenanceKind.OwnerOrigin,
            HasConflictingOriginTags: false,
            SourceWorkerSessionId: null,
            SourceInvitationGeneration: null,
            SourceOwnerUserId: historicalOwnerId,
            AttachmentEntityType: "CareTask",
            AttachmentEntityId: taskId,
            AttachmentFileType: FileType.Photo,
            AttachmentDocumentKind: DocumentKind.CompletionPhoto,
            AttachmentActorType: ActorType.User,
            HasAuthoritativeProof: false));

        // 4) Private GET photo validator & query handler separation (lock-free OpenRead, 404 missing vs 503 outage)
        var queryValidator = new GetWorkerPhotoQueryValidator();
        var invalidQuery = queryValidator.TestValidate(new GetWorkerPhotoQuery(Guid.Empty, Guid.Empty));

        _readAuthorizer.AuthorizedTargets[(taskId, ownerPhotoId)] =
            new WorkerAuthorizedPhotoTarget(ownerPhotoId, $"care-tasks/{taskId:N}/{ownerPhotoId:N}.jpg", "owner.jpg", "image/jpeg");
        _fileStorage.StoredBlobs[$"care-tasks/{taskId:N}/{ownerPhotoId:N}.jpg"] = CreateJpegBytes(2048);

        _executionTrace.Clear();
        var getPhotoHandler = new GetWorkerPhotoQueryHandler(_readAuthorizer, _fileStorage, _currentUser, _photoQueryLogger);
        var streamRes = await getPhotoHandler.Handle(new GetWorkerPhotoQuery(taskId, ownerPhotoId), CancellationToken.None);
        if (streamRes.IsSuccess)
        {
            await streamRes.Value.ContentStream.DisposeAsync();
        }

        var happyReadTrace = _executionTrace.ToArray();

        _fileStorage.ThrowOnOpenRead = true;
        var outageRes = await getPhotoHandler.Handle(new GetWorkerPhotoQuery(taskId, ownerPhotoId), CancellationToken.None);
        _fileStorage.ThrowOnOpenRead = false;

        _readAuthorizer.AuthorizedTargets.Remove((taskId, ownerPhotoId));
        var unreferencedOrInvalidRes = await getPhotoHandler.Handle(new GetWorkerPhotoQuery(taskId, ownerPhotoId), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(workerRes.IsSuccess, Is.True);
            Assert.That(workerRes.Value, Is.EqualTo(new ProjectionPhotoProvenanceDecision(
                workerPhotoId,
                CompletionPhotoProvenanceKind.WorkerSession,
                historicalSid,
                null,
                $"/api/worker-portal/tasks/{taskId}/photos/{workerPhotoId}")));

            Assert.That(ownerRes.IsSuccess, Is.True);
            Assert.That(ownerRes.Value, Is.EqualTo(new ProjectionPhotoProvenanceDecision(
                ownerPhotoId,
                CompletionPhotoProvenanceKind.OwnerOrigin,
                null,
                historicalOwnerId,
                $"/api/worker-portal/tasks/{taskId}/photos/{ownerPhotoId}")));

            Assert.That(missingTagRes.IsFailure && missingTagRes.Error.Code == WorkerPortalErrors.ProjectionUnavailable.Code, Is.True);
            Assert.That(conflictingRes.IsFailure && conflictingRes.Error.Code == WorkerPortalErrors.ProjectionUnavailable.Code, Is.True);
            Assert.That(unprovenRes.IsFailure && unprovenRes.Error.Code == WorkerPortalErrors.ProjectionUnavailable.Code, Is.True);
            Assert.That(conflictingRes.Error.Description, Does.Not.Contain(historicalOwnerId.ToString()));
            Assert.That(conflictingRes.Error.Description, Does.Not.Contain(historicalSid.ToString()));

            invalidQuery.ShouldHaveValidationErrorFor(x => x.TaskId).WithErrorCode(WorkerPortalValidationCodes.TaskIdRequired);
            invalidQuery.ShouldHaveValidationErrorFor(x => x.PhotoId).WithErrorCode(WorkerPortalValidationCodes.PhotoIdRequired);

            Assert.That(streamRes.IsSuccess, Is.True);
            Assert.That(streamRes.Value.ContentType, Is.EqualTo("image/jpeg"));
            Assert.That(streamRes.Value.FileName, Is.EqualTo("owner.jpg"));
            Assert.That(happyReadTrace, Is.EqualTo(ExpectedPhotoReadTrace));
            Assert.That(_fileStorage.ObservedSqlTransactionOpenDuringOpenRead, Is.False);
            Assert.That(outageRes.IsFailure && outageRes.Error.Code == StorageErrors.BlobUnavailable.Code, Is.True);
            Assert.That(unreferencedOrInvalidRes.IsFailure && unreferencedOrInvalidRes.Error.Code == CareTaskErrors.NotFoundCode, Is.True);
        });
    }

    #endregion

    #region Private Helpers & Test Doubles

    private Guid SeedClaimablePhoto(Guid taskId, Guid sessionId, int generation)
    {
        var photoId = Guid.NewGuid();
        var storageKey = $"care-tasks/{taskId:N}/{photoId:N}.png";
        _fileStorage.StoredBlobs[storageKey] = CreatePngBytes(2048);
        _completionCoordinator.ClaimablePhotos[photoId] = (
            taskId,
            sessionId,
            generation,
            new WorkerPhotoClaimCandidate(photoId, storageKey, "done.png", "image/png", 2048, _now));
        return photoId;
    }

    private static CareTask CreateTask(
        Guid orchardId,
        Zone zone,
        CareTaskExecutionMethod executionMethod,
        bool startTask)
    {
        var varietyId = Guid.NewGuid();
        var lifecycle = VarietyLifecycle.Create(orchardId, varietyId, _today, 1).Value;
        var lStage = lifecycle.AddLifecycleStage(10, "Productive").Value;
        var sStage = lStage.AddSeasonalStage(10, "Flowering").Value;
        var season = CropSeason.Create(zone.Id, varietyId, lStage.Id, lifecycle.Id, sStage.Id,
            "Season 57C", _today, baselineLifecycle: lifecycle, zone: zone).Value;
        var stage = season.AddStage(sStage.Id, 10, "Stage 1", _today.AddDays(30)).Value;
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
            targetZone: zone).Value;

        if (startTask)
        {
            task.Start(_now.AddMinutes(-30));
        }

        SetRowVersion(task, _initialRowVersion);
        return task;
    }

    private static void SetRowVersion(CareTask task, byte[] rowVersion) =>
        typeof(CareTask).GetProperty(nameof(CareTask.RowVersion))!.SetValue(task, rowVersion);

    private static byte[] CreatePngBytes(long totalSize)
    {
        var size = (int)Math.Max(totalSize, 64);
        var bytes = new byte[size];
        byte[] sig = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D];
        Array.Copy(sig, bytes, sig.Length);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(16, 4), 64);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(20, 4), 64);
        return bytes;
    }

    private static byte[] CreateJpegBytes(long totalSize)
    {
        var size = (int)Math.Max(totalSize, 64);
        var bytes = new byte[size];
        bytes[0] = 0xFF;
        bytes[1] = 0xD8;
        bytes[2] = 0xFF;
        bytes[3] = 0xE0;
        bytes[^2] = 0xFF;
        bytes[^1] = 0xD9;
        return bytes;
    }

    private sealed class FakeWorkerCurrentUser(ActorContext initialContext) : ICurrentUser
    {
        private ActorContext _context = initialContext;

        public void SetContext(ActorContext context) => _context = context;

        public Guid Id => _context is UserActorContext u ? u.UserId : throw new InvalidOperationException("Worker principal has no User Id.");
        public Guid? IdOrNull => _context is UserActorContext u ? u.UserId : null;
        public Guid SessionId => _context.SessionId;
        public ActorContext ActorContext => _context;
        public bool IsInRole(string role) => false;
    }

    private sealed class FakeIngressUploadConcurrencyGate(List<string> trace) : IIngressUploadConcurrencyGate
    {
        public Task<Result<IAsyncDisposable>> TryEnterAsync(CancellationToken ct = default)
        {
            trace.Add("GateEnter");
            return Task.FromResult(Result.Success<IAsyncDisposable>(new GatePermit(trace)));
        }

        private sealed class GatePermit(List<string> trace) : IAsyncDisposable
        {
            public ValueTask DisposeAsync()
            {
                trace.Add("GateExit");
                return ValueTask.CompletedTask;
            }
        }
    }

    private sealed class FakePhotoUploadStreamSource(
        byte[] bytes,
        string fileName,
        string contentType,
        List<string>? trace = null) : IPhotoUploadStreamSource
    {
        public static FakePhotoUploadStreamSource FromBytes(
            byte[] bytes,
            string fileName,
            string contentType,
            List<string>? trace = null) =>
            new(bytes, fileName, contentType, trace);

        public Task<Result<byte[]>> ReadPrefixAsync(int maxBytes, CancellationToken ct = default)
        {
            trace?.Add("ReadPrefix");
            return Task.FromResult(Result.Success(bytes[..Math.Min(maxBytes, bytes.Length)]));
        }

        public Task<Result<BufferedPhotoStream>> BufferAndHashAsync(CancellationToken ct = default)
        {
            trace?.Add("BufferAndHash");
            var shaHex = Convert.ToHexStringLower(SHA256.HashData(bytes));
            var stream = new BufferedPhotoStream(
                new MemoryStream(bytes, writable: false),
                bytes.LongLength,
                shaHex,
                fileName,
                contentType);
            return Task.FromResult(Result.Success(stream));
        }
    }

    private sealed class FakeImageValidator(List<string> trace) : IImageValidator
    {
        public Error? ForcedError { get; set; }

        public Task<Result<ImageValidationResult>> ValidateAsync(
            Stream imageStream,
            string declaredContentType,
            CancellationToken ct = default)
        {
            trace.Add("ImageValidate");
            if (ForcedError is not null)
            {
                return Task.FromResult(Result.Failure<ImageValidationResult>(ForcedError));
            }

            return Task.FromResult(Result.Success(new ImageValidationResult(
                Width: 640,
                Height: 480,
                MimeType: declaredContentType,
                FileSizeBytes: imageStream.Length)));
        }
    }

    private sealed class FakeWorkerPhotoUploadCoordinator(
        FakeTimeProvider timeProvider,
        List<string> trace) : IWorkerPhotoUploadCoordinator
    {
        private readonly Dictionary<(ActorType ActorKind, Guid SessionId, int Generation, string IdemKey), (string ShaHex, WorkerAttachmentResponse Dto)> _idempotencyIndex = [];

        public HashSet<Guid> RevokedSessions { get; } = [];
        public List<Attachment> PersistedAttachments { get; } = [];
        public List<WorkerPhotoBinding> PersistedBindings { get; } = [];
        public List<TaskPhotoUploadReservation> PersistedReservations { get; } = [];
        public StorageVolumeAccounting AggregateVolumeAccounting { get; } = StorageVolumeAccounting.CreateSingleton(
            maxVolumeBytes: 10L * 1024 * 1024 * 1024,
            totalAllocatedBytes: 0,
            outstandingWriterLiabilityBytes: 0,
            lastPhysicalBytesObserved: 0,
            lastObservedMetricTimestamp: timeProvider.GetUtcNow(),
            lastTelemetryPolledAt: timeProvider.GetUtcNow());
        public DailyStorageIngestionLedger AggregateDailyLedger { get; private set; } =
            DailyStorageIngestionLedger.Create(DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime), 0, 2L * 1024 * 1024 * 1024);

        public bool IsSqlTransactionOpen { get; private set; }
        public int AcquireCalls { get; private set; }
        public int FinalizeCalls { get; private set; }
        public int AbortOrFenceCalls { get; private set; }

        public int AggregateTaskReservationsCount(Guid taskId) => PersistedReservations.Count(r => r.TaskId == taskId);

        public Task<Result<WorkerUploadLeaseOutcome>> AcquireWorkerUploadLeaseAsync(
            WorkerUploadLeaseRequest request,
            CancellationToken ct = default)
        {
            IsSqlTransactionOpen = true;
            try
            {
                trace.Add("SqlAcquireLease");
                AcquireCalls++;

                if (RevokedSessions.Contains(request.WorkerSessionId))
                {
                    return Task.FromResult(Result.Failure<WorkerUploadLeaseOutcome>(WorkerPortalErrors.CredentialRejected));
                }

                if (!string.IsNullOrWhiteSpace(request.IdempotencyKey)
                    && _idempotencyIndex.TryGetValue(
                        (ActorType.WorkerToken, request.WorkerSessionId, request.InvitationGeneration, request.IdempotencyKey),
                        out var existing))
                {
                    return Task.FromResult(Result.Success(new WorkerUploadLeaseOutcome(
                        ReservationId: Guid.NewGuid(),
                        LeaseToken: Guid.NewGuid(),
                        AttemptKey: request.AttemptKey,
                        StorageKey: string.Empty,
                        IsCommittedReplay: true,
                        ExistingAttachmentId: existing.Dto.Id,
                        ExistingSha256Hex: existing.ShaHex,
                        ExpiresAt: timeProvider.GetUtcNow().AddMinutes(30),
                        ExistingAttachment: existing.Dto)));
                }

                var now = timeProvider.GetUtcNow();
                var reservationId = Guid.NewGuid();
                var leaseToken = Guid.NewGuid();
                var storageKey = $"care-tasks/{request.TaskId:N}/{request.AttemptKey:N}.bin";
                var reservation = TaskPhotoUploadReservation.CreateReserved(
                    request.TaskId,
                    request.WorkerId,
                    request.IdempotencyKey,
                    storageKey,
                    request.ReservedBytes,
                    request.AttemptKey,
                    leaseToken,
                    now,
                    now.AddMinutes(30));

                typeof(TaskPhotoUploadReservation).GetProperty(nameof(TaskPhotoUploadReservation.Id))!
                    .SetValue(reservation, reservationId);
                PersistedReservations.Add(reservation);

                var dateUtc = DateOnly.FromDateTime(now.UtcDateTime);
                AggregateDailyLedger = DailyStorageIngestionLedger.Create(
                    dateUtc,
                    AggregateDailyLedger.IngestedBytes + request.ReservedBytes,
                    AggregateDailyLedger.MaxDailyIngestionBytes);

                return Task.FromResult(Result.Success(new WorkerUploadLeaseOutcome(
                    ReservationId: reservationId,
                    LeaseToken: leaseToken,
                    AttemptKey: request.AttemptKey,
                    StorageKey: storageKey,
                    IsCommittedReplay: false,
                    ExistingAttachmentId: null,
                    ExistingSha256Hex: null,
                    ExpiresAt: reservation.ExpiresAt,
                    ExistingAttachment: null)));
            }
            finally
            {
                IsSqlTransactionOpen = false;
            }
        }

        public Task<Result<WorkerPhotoFinalizeOutcome>> FinalizeWorkerUploadAsync(
            WorkerPhotoFinalizeRequest request,
            CancellationToken ct = default)
        {
            IsSqlTransactionOpen = true;
            try
            {
                trace.Add("SqlFinalize");
                FinalizeCalls++;

                if (RevokedSessions.Contains(request.WorkerSessionId))
                {
                    return Task.FromResult(Result.Failure<WorkerPhotoFinalizeOutcome>(WorkerPortalErrors.CredentialRejected));
                }

                var now = timeProvider.GetUtcNow();
                var attachment = Attachment.Create(
                    "CareTask",
                    request.TaskId,
                    FileType.Photo,
                    DocumentKind.CompletionPhoto,
                    request.StorageKey,
                    request.FileName,
                    request.ContentType,
                    request.FileSize,
                    uploadedBy: null,
                    actorType: ActorType.WorkerToken,
                    uploadedAt: now);

                PersistedAttachments.Add(attachment);

                var binding = WorkerPhotoBinding.Create(
                    attachment.Id,
                    request.TaskId,
                    request.WorkerId,
                    request.WorkerSessionId,
                    request.InvitationGeneration,
                    now);
                PersistedBindings.Add(binding);

                var reservation = PersistedReservations.Single(r => r.Id == request.ReservationId);
                typeof(TaskPhotoUploadReservation).GetProperty(nameof(TaskPhotoUploadReservation.Status))!
                    .SetValue(reservation, UploadReservationStatus.Committed);
                typeof(TaskPhotoUploadReservation).GetProperty(nameof(TaskPhotoUploadReservation.AttachmentId))!
                    .SetValue(reservation, attachment.Id);

                typeof(StorageVolumeAccounting).GetProperty(nameof(StorageVolumeAccounting.TotalAllocatedBytes))!
                    .SetValue(AggregateVolumeAccounting, AggregateVolumeAccounting.TotalAllocatedBytes + request.FileSize);

                var dto = new WorkerAttachmentResponse(
                    attachment.Id,
                    request.TaskId,
                    attachment.FileName,
                    attachment.FileSize,
                    attachment.ContentType,
                    request.Width,
                    request.Height,
                    now,
                    string.IsNullOrWhiteSpace(request.DownloadUrl)
                        ? $"/api/worker-portal/tasks/{request.TaskId}/photos/{attachment.Id}"
                        : request.DownloadUrl);

                if (!string.IsNullOrWhiteSpace(reservation.IdempotencyKey))
                {
                    _idempotencyIndex[(ActorType.WorkerToken, request.WorkerSessionId, request.InvitationGeneration, reservation.IdempotencyKey)] =
                        (request.Sha256Hex, dto);
                }

                return Task.FromResult(Result.Success(new WorkerPhotoFinalizeOutcome(dto, IsIdempotentReplay: false)));
            }
            finally
            {
                IsSqlTransactionOpen = false;
            }
        }

        public Task<Result> AbortOrFenceWorkerUploadAsync(
            Guid reservationId,
            Guid leaseToken,
            CancellationToken ct = default)
        {
            AbortOrFenceCalls++;
            return Task.FromResult(Result.Success());
        }
    }

    private sealed class FakeWorkerTaskCompletionCoordinator(
        FakeTimeProvider timeProvider,
        List<string> trace) : IWorkerTaskCompletionCoordinator
    {
        public Dictionary<Guid, (Guid TaskId, Guid SessionId, int Generation, WorkerPhotoClaimCandidate Candidate)> ClaimablePhotos { get; } = [];
        public HashSet<Guid> HistoricPhotoIds { get; } = [];
        public HashSet<Guid> RevokedSessionIds { get; } = [];
        public CareTask? NextTask { get; set; }
        public bool IsSqlTransactionOpen { get; private set; }
        public int ExecuteCalls { get; private set; }
        public string? LastNormalizedNotes { get; private set; }
        public ActorType? LastRecordedAuditActorType { get; private set; }
        public Guid? LastRecordedAuditChangedBy { get; private set; }
        public Guid? LastRecordedAuditWorkerId { get; private set; }

        public Task<Result<IReadOnlyList<WorkerPhotoClaimCandidate>>> PreflightQueryCandidatePhotosAsync(
            WorkerTaskActorContext actor,
            IReadOnlyList<Guid> photoAttachmentIds,
            byte[] expectedRowVersion,
            CancellationToken ct = default)
        {
            IsSqlTransactionOpen = true;
            try
            {
                trace.Add("PreflightQuery");

                if (RevokedSessionIds.Contains(actor.SessionId))
                {
                    return Task.FromResult(Result.Failure<IReadOnlyList<WorkerPhotoClaimCandidate>>(WorkerPortalErrors.CredentialRejected));
                }

                if (NextTask is null)
                {
                    return Task.FromResult(Result.Failure<IReadOnlyList<WorkerPhotoClaimCandidate>>(CareTaskErrors.NotFound(actor.TaskId)));
                }

                if (NextTask.Status != CareTaskStatus.InProgress)
                {
                    return Task.FromResult(Result.Failure<IReadOnlyList<WorkerPhotoClaimCandidate>>(CareTaskErrors.InvalidStatusTransition));
                }

                if (!NextTask.RowVersion.AsSpan().SequenceEqual(expectedRowVersion))
                {
                    return Task.FromResult(Result.Failure<IReadOnlyList<WorkerPhotoClaimCandidate>>(CommonErrors.ConcurrencyConflict));
                }

                if (photoAttachmentIds.Any(HistoricPhotoIds.Contains))
                {
                    return Task.FromResult(Result.Failure<IReadOnlyList<WorkerPhotoClaimCandidate>>(CareTaskErrors.PhotoAttachment.ReusedHistoricPhoto));
                }

                var list = new List<WorkerPhotoClaimCandidate>(photoAttachmentIds.Count);
                foreach (var id in photoAttachmentIds)
                {
                    if (!ClaimablePhotos.TryGetValue(id, out var entry)
                        || entry.TaskId != actor.TaskId
                        || entry.SessionId != actor.SessionId
                        || entry.Generation != actor.Generation)
                    {
                        return Task.FromResult(Result.Failure<IReadOnlyList<WorkerPhotoClaimCandidate>>(CareTaskErrors.PhotoAttachment.InvalidAttachment));
                    }

                    list.Add(entry.Candidate);
                }

                return Task.FromResult(Result.Success<IReadOnlyList<WorkerPhotoClaimCandidate>>(list));
            }
            finally
            {
                IsSqlTransactionOpen = false;
            }
        }

        public Task<Result<WorkerCompleteTaskResponse>> ExecuteAtomicCompletionAsync(
            WorkerTaskActorContext actor,
            IReadOnlyList<Guid> photoAttachmentIds,
            string? normalizedCompletionNotes,
            byte[] expectedRowVersion,
            CancellationToken ct = default)
        {
            IsSqlTransactionOpen = true;
            try
            {
                trace.Add("ExecuteAtomicCompletion");
                ExecuteCalls++;
                LastNormalizedNotes = normalizedCompletionNotes;

                if (RevokedSessionIds.Contains(actor.SessionId))
                {
                    return Task.FromResult(Result.Failure<WorkerCompleteTaskResponse>(WorkerPortalErrors.CredentialRejected));
                }

                if (NextTask is null)
                {
                    return Task.FromResult(Result.Failure<WorkerCompleteTaskResponse>(CareTaskErrors.NotFound(actor.TaskId)));
                }

                if (!NextTask.RowVersion.AsSpan().SequenceEqual(expectedRowVersion))
                {
                    return Task.FromResult(Result.Failure<WorkerCompleteTaskResponse>(CommonErrors.ConcurrencyConflict));
                }

                var now = timeProvider.GetUtcNow();
                var report = NextTask.ReportCompletion(now, photoAttachmentIds, normalizedCompletionNotes, actor.WorkerId);
                if (report.IsFailure)
                {
                    return Task.FromResult(Result.Failure<WorkerCompleteTaskResponse>(report.Error));
                }

                SetRowVersion(NextTask, _rotatedRowVersion);
                RevokedSessionIds.Add(actor.SessionId);
                LastRecordedAuditActorType = ActorType.WorkerToken;
                LastRecordedAuditChangedBy = null;
                LastRecordedAuditWorkerId = actor.WorkerId;

                return Task.FromResult(Result.Success(new WorkerCompleteTaskResponse(
                    NextTask.Id,
                    NextTask.Status.ToString(),
                    NextTask.StartedAt,
                    NextTask.CompletedAt,
                    _rotatedRowVersionBase64)));
            }
            finally
            {
                IsSqlTransactionOpen = false;
            }
        }
    }

    private sealed class FakeWorkerPhotoReadAuthorizer(List<string> trace) : IWorkerPhotoReadAuthorizer
    {
        public HashSet<Guid> RevokedSessions { get; } = [];
        public Dictionary<(Guid TaskId, Guid PhotoId), WorkerAuthorizedPhotoTarget> AuthorizedTargets { get; } = [];
        public bool IsSqlTransactionOpen { get; private set; }

        public Task<Result<WorkerAuthorizedPhotoTarget>> AuthorizePrivatePhotoReadAsync(
            WorkerTaskActorContext actor,
            Guid photoId,
            CancellationToken ct = default)
        {
            IsSqlTransactionOpen = true;
            try
            {
                trace.Add("AuthorizePrivatePhotoRead");

                if (RevokedSessions.Contains(actor.SessionId))
                {
                    return Task.FromResult(Result.Failure<WorkerAuthorizedPhotoTarget>(WorkerPortalErrors.CredentialRejected));
                }

                if (!AuthorizedTargets.TryGetValue((actor.TaskId, photoId), out var target))
                {
                    return Task.FromResult(Result.Failure<WorkerAuthorizedPhotoTarget>(CareTaskErrors.NotFound(actor.TaskId)));
                }

                return Task.FromResult(Result.Success(target));
            }
            finally
            {
                IsSqlTransactionOpen = false;
            }
        }
    }

    private sealed class FakeFileStorage(
        List<string> trace,
        FakeWorkerPhotoUploadCoordinator uploadCoordinator,
        FakeWorkerTaskCompletionCoordinator completionCoordinator,
        FakeWorkerPhotoReadAuthorizer readAuthorizer) : IFileStorage
    {
        public Dictionary<string, byte[]> StoredBlobs { get; } = [];
        public bool ThrowOnUpload { get; set; }
        public bool ThrowOnExists { get; set; }
        public bool ThrowOnOpenRead { get; set; }
        public bool ReturnExistsFalse { get; set; }
        public bool ObservedSqlTransactionOpenDuringUpload { get; private set; }
        public bool ObservedSqlTransactionOpenDuringExists { get; private set; }
        public bool ObservedSqlTransactionOpenDuringOpenRead { get; private set; }
        public int UploadCalls { get; private set; }

        public async Task<string> UploadAsync(Stream content, string storageKey, string contentType, CancellationToken ct = default)
        {
            trace.Add("BlobUpload");
            UploadCalls++;
            ObservedSqlTransactionOpenDuringUpload |= uploadCoordinator.IsSqlTransactionOpen;

            if (ThrowOnUpload)
            {
                throw new IOException("Simulated blob storage write outage.");
            }

            using var ms = new MemoryStream();
            await content.CopyToAsync(ms, ct);
            StoredBlobs[storageKey] = ms.ToArray();
            return storageKey;
        }

        public Task<Stream> OpenReadAsync(string storageKey, CancellationToken ct = default)
        {
            trace.Add("BlobOpenRead");
            ObservedSqlTransactionOpenDuringOpenRead |= readAuthorizer.IsSqlTransactionOpen;

            if (ThrowOnOpenRead)
            {
                throw new IOException("Simulated blob storage read outage.");
            }

            if (!StoredBlobs.TryGetValue(storageKey, out var data))
            {
                throw new FileNotFoundException("Blob missing.", storageKey);
            }

            return Task.FromResult<Stream>(new MemoryStream(data, writable: false));
        }

        public Task<bool> ExistsAsync(string storageKey, CancellationToken ct = default)
        {
            ObservedSqlTransactionOpenDuringExists |= completionCoordinator.IsSqlTransactionOpen;
            var fileName = Path.GetFileNameWithoutExtension(storageKey);
            var keyTag = Guid.TryParse(fileName, out var parsed) ? parsed.ToString() : storageKey;
            trace.Add($"BlobExists:{keyTag}");

            if (ThrowOnExists)
            {
                throw new IOException("Simulated blob ExistsAsync outage.");
            }

            if (ReturnExistsFalse)
            {
                return Task.FromResult(false);
            }

            return Task.FromResult(StoredBlobs.ContainsKey(storageKey));
        }

        public Task<bool> DeleteIfExistsAsync(string storageKey, CancellationToken ct = default) =>
            Task.FromResult(StoredBlobs.Remove(storageKey));

        public Task<StorageTerminationResult> TerminateAndFenceWriterAsync(string storageKey, Guid attemptKey, CancellationToken ct = default) =>
            Task.FromResult(StorageTerminationResult.ConfirmedTerminated);
    }

    private sealed class FakeLogger<T> : ILogger<T>
    {
        public IDisposable BeginScope<TState>(TState state) where TState : notnull => NullScope.Instance;

        public bool IsEnabled(LogLevel logLevel) => false;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
        }

        private sealed class NullScope : IDisposable
        {
            public static readonly NullScope Instance = new();
            public void Dispose() { }
        }
    }

    #endregion
}
