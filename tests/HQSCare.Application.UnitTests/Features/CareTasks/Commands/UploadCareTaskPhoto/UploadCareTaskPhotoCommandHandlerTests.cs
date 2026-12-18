using System.Data.Common;
using System.Security.Cryptography;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.CareTasks.Commands.UploadCareTaskPhoto;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.CareTasks.Commands.UploadCareTaskPhoto;

[TestFixture]
public class UploadCareTaskPhotoCommandHandlerTests
{
    private static readonly GeometryFactory _geometryFactory = new(new PrecisionModel(), 4326);
    private static readonly DateOnly _today = new(2026, 11, 25);
    private static readonly DateTimeOffset _now = new(2026, 11, 25, 10, 0, 0, TimeSpan.FromHours(7));

    private FakeCareTaskRepository _careTaskRepo = null!;
    private FakeMemberOrchardRepository _orchardRepo = null!;
    private FakeAttachmentRepository _attachmentRepo = null!;
    private FakeIngressUploadConcurrencyGate _concurrencyGate = null!;
    private FakeTaskPhotoUploadLeaseService _leaseService = null!;
    private FakeImageValidator _imageValidator = null!;
    private FakeFileStorage _fileStorage = null!;
    private FakeCurrentUser _currentUser = null!;
    private FakeTimeProvider _timeProvider = null!;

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

        _careTaskRepo = new FakeCareTaskRepository();
        _orchardRepo = new FakeMemberOrchardRepository();
        _attachmentRepo = new FakeAttachmentRepository();
        _concurrencyGate = new FakeIngressUploadConcurrencyGate();
        _leaseService = new FakeTaskPhotoUploadLeaseService(_now);
        _imageValidator = new FakeImageValidator();
        _fileStorage = new FakeFileStorage();

        _orchard = MemberOrchard.Create("Orchard Main", "Ben Tre");
        _orchard.AssignOwner(_ownerId);
        _orchardRepo.Orchards.Add(_orchard);

        _zone = CreateZone(_orchard.Id);
        (_season, _stage) = CreateActiveSeason(_orchard.Id, _zone);
        _task = CreateInProgressTask(_orchard.Id, _season, _stage, _zone);
        _careTaskRepo.Tasks.Add(_task);
    }

    private UploadCareTaskPhotoCommandHandler CreateHandler() =>
        new(
            _careTaskRepo,
            _orchardRepo,
            _attachmentRepo,
            _concurrencyGate,
            _leaseService,
            _imageValidator,
            _fileStorage,
            _currentUser,
            _timeProvider,
            NullLogger<UploadCareTaskPhotoCommandHandler>.Instance);

    [Test]
    public async Task Handle_WhenTaskDoesNotExist_ShouldReturn404NotFoundWithoutReadingStreamOrGate()
    {
        var missingTaskId = Guid.NewGuid();
        var streamSource = new FakePhotoUploadStreamSource(CreateJpegPayload(2048), "photo.jpg", "image/jpeg");
        var handler = CreateHandler();

        var result = await handler.Handle(
            new UploadCareTaskPhotoCommand(missingTaskId, streamSource, IdempotencyKey: null),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.NotFoundCode));
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.NotFound));
            Assert.That(_concurrencyGate.TryEnterCallCount, Is.EqualTo(0));
            Assert.That(streamSource.ReadPrefixCallCount, Is.EqualTo(0));
            Assert.That(streamSource.BufferAndHashCallCount, Is.EqualTo(0));
            Assert.That(_leaseService.AcquireLeaseCallCount, Is.EqualTo(0));
            Assert.That(_imageValidator.ValidateCallCount, Is.EqualTo(0));
            Assert.That(_fileStorage.UploadCallCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task Handle_WhenTaskBelongsToForeignOrchard_ShouldReturn404NotFoundWithoutReadingStreamOrGate()
    {
        var foreignOwnerId = Guid.NewGuid();
        var foreignOrchard = MemberOrchard.Create("Foreign Orchard", "Tien Giang");
        foreignOrchard.AssignOwner(foreignOwnerId);
        _orchardRepo.Orchards.Add(foreignOrchard);

        var foreignZone = CreateZone(foreignOrchard.Id);
        var (foreignSeason, foreignStage) = CreateActiveSeason(foreignOrchard.Id, foreignZone);
        var foreignTask = CreateInProgressTask(foreignOrchard.Id, foreignSeason, foreignStage, foreignZone);
        _careTaskRepo.Tasks.Add(foreignTask);

        var streamSource = new FakePhotoUploadStreamSource(CreateJpegPayload(2048), "photo.jpg", "image/jpeg");
        var handler = CreateHandler();

        var result = await handler.Handle(
            new UploadCareTaskPhotoCommand(foreignTask.Id, streamSource, IdempotencyKey: null),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.NotFoundCode));
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.NotFound));
            Assert.That(_concurrencyGate.TryEnterCallCount, Is.EqualTo(0));
            Assert.That(streamSource.ReadPrefixCallCount, Is.EqualTo(0));
            Assert.That(_leaseService.AcquireLeaseCallCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task Handle_WhenOrchardHasNoAssignedOwner_ShouldReturn404NotFoundWithoutReadingStreamOrGate()
    {
        var unownedOrchard = MemberOrchard.Create("Unowned Orchard", "Can Tho");
        _orchardRepo.Orchards.Add(unownedOrchard);

        var zone = CreateZone(unownedOrchard.Id);
        var (season, stage) = CreateActiveSeason(unownedOrchard.Id, zone);
        var task = CreateInProgressTask(unownedOrchard.Id, season, stage, zone);
        _careTaskRepo.Tasks.Add(task);

        var streamSource = new FakePhotoUploadStreamSource(CreateJpegPayload(2048), "photo.jpg", "image/jpeg");
        var handler = CreateHandler();

        var result = await handler.Handle(
            new UploadCareTaskPhotoCommand(task.Id, streamSource, IdempotencyKey: null),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.NotFoundCode));
            Assert.That(_concurrencyGate.TryEnterCallCount, Is.EqualTo(0));
            Assert.That(streamSource.ReadPrefixCallCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task Handle_WhenIdempotencyKeyExceeds64Characters_ShouldReturnInvalidAttachment()
    {
        var streamSource = new FakePhotoUploadStreamSource(CreateJpegPayload(2048), "photo.jpg", "image/jpeg");
        var handler = CreateHandler();
        var tooLongKey = new string('a', TaskPhotoUploadReservation.MaxIdempotencyKeyLength + 1);

        var result = await handler.Handle(
            new UploadCareTaskPhotoCommand(_task.Id, streamSource, tooLongKey),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.PhotoAttachment.InvalidAttachment.Code));
            Assert.That(streamSource.BufferAndHashCallCount, Is.EqualTo(0));
            Assert.That(_imageValidator.ValidateCallCount, Is.EqualTo(0));
            Assert.That(_fileStorage.UploadCallCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task Handle_WhenIngressConcurrencyGateIsFull_ShouldReturn503IngressBusy()
    {
        _concurrencyGate.NextResult = Result.Failure<IAsyncDisposable>(StorageErrors.IngressBusy);
        var streamSource = new FakePhotoUploadStreamSource(CreateJpegPayload(2048), "photo.jpg", "image/jpeg");
        var handler = CreateHandler();

        var result = await handler.Handle(
            new UploadCareTaskPhotoCommand(_task.Id, streamSource, IdempotencyKey: null),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(StorageErrors.IngressBusy.Code));
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.Failure));
            Assert.That(streamSource.ReadPrefixCallCount, Is.EqualTo(0));
            Assert.That(_leaseService.AcquireLeaseCallCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task Handle_WhenPrefixIsShorterThan12Bytes_ShouldReturnInvalidBinaryFormatWithoutAcquiringLease()
    {
        byte[] shortPayload = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00];
        var streamSource = new FakePhotoUploadStreamSource(shortPayload, "tiny.jpg", "image/jpeg");
        var handler = CreateHandler();

        var result = await handler.Handle(
            new UploadCareTaskPhotoCommand(_task.Id, streamSource, IdempotencyKey: null),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.PhotoAttachment.InvalidBinaryFormat.Code));
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.Validation));
            Assert.That(_leaseService.AcquireLeaseCallCount, Is.EqualTo(0));
            Assert.That(streamSource.BufferAndHashCallCount, Is.EqualTo(0));
            Assert.That(_concurrencyGate.LastPermit!.IsDisposed, Is.True);
        });
    }

    [TestCase("GIF89a......", "anim.gif", "image/gif")]
    [TestCase("NOT_AN_IMAGE_1234", "bad.jpg", "image/jpeg")]
    [TestCase("RIFF0000AVI ", "video.webp", "image/webp")]
    public async Task Handle_WhenPrefixMagicBytesAreInvalid_ShouldReturnInvalidBinaryFormatWithoutAcquiringLease(
        string asciiPrefix,
        string fileName,
        string contentType)
    {
        var payload = System.Text.Encoding.ASCII.GetBytes(asciiPrefix.PadRight(2048, 'X'));
        var streamSource = new FakePhotoUploadStreamSource(payload, fileName, contentType);
        var handler = CreateHandler();

        var result = await handler.Handle(
            new UploadCareTaskPhotoCommand(_task.Id, streamSource, IdempotencyKey: null),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.PhotoAttachment.InvalidBinaryFormat.Code));
            Assert.That(_leaseService.AcquireLeaseCallCount, Is.EqualTo(0));
            Assert.That(streamSource.BufferAndHashCallCount, Is.EqualTo(0));
            Assert.That(_imageValidator.ValidateCallCount, Is.EqualTo(0));
            Assert.That(_fileStorage.UploadCallCount, Is.EqualTo(0));
            Assert.That(_concurrencyGate.LastPermit!.IsDisposed, Is.True);
        });
    }

    [Test]
    public async Task Handle_WhenStagingQuotaExceeded_ShouldPropagateErrorWithoutBufferingOrDecoding()
    {
        _leaseService.NextAcquireResult = Result.Failure<UploadLeaseResult>(CareTaskErrors.PhotoAttachment.StagingQuotaExceeded);
        var streamSource = new FakePhotoUploadStreamSource(CreateJpegPayload(2048), "photo.jpg", "image/jpeg");
        var handler = CreateHandler();

        var result = await handler.Handle(
            new UploadCareTaskPhotoCommand(_task.Id, streamSource, IdempotencyKey: null),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.PhotoAttachment.StagingQuotaExceeded.Code));
            Assert.That(streamSource.BufferAndHashCallCount, Is.EqualTo(0));
            Assert.That(_imageValidator.ValidateCallCount, Is.EqualTo(0));
            Assert.That(_fileStorage.UploadCallCount, Is.EqualTo(0));
            Assert.That(_concurrencyGate.LastPermit!.IsDisposed, Is.True);
        });
    }

    [TestCase(1023)]
    [TestCase((10 * 1024 * 1024) + 1)]
    public async Task Handle_WhenBufferedPayloadViolatesSizeBounds_ShouldReturnInvalidBinaryFormatAndDisposeStream(int sizeBytes)
    {
        var payload = CreateJpegPayload(sizeBytes);
        var streamSource = new FakePhotoUploadStreamSource(payload, "bounds.jpg", "image/jpeg");
        var handler = CreateHandler();

        var result = await handler.Handle(
            new UploadCareTaskPhotoCommand(_task.Id, streamSource, IdempotencyKey: null),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.PhotoAttachment.InvalidBinaryFormat.Code));
            Assert.That(_leaseService.ReconcileActualSizeCallCount, Is.EqualTo(0));
            Assert.That(_imageValidator.ValidateCallCount, Is.EqualTo(0));
            Assert.That(_fileStorage.UploadCallCount, Is.EqualTo(0));
            Assert.That(streamSource.LastBufferedStream!.Content.CanRead, Is.False, "Buffered stream must be disposed on size rejection.");
            Assert.That(_concurrencyGate.LastPermit!.IsDisposed, Is.True);
        });
    }

    [Test]
    public async Task Handle_WhenImageValidatorFails_ShouldPropagateErrorWithoutUploadingBlob()
    {
        _imageValidator.NextResult = Result.Failure<ImageValidationResult>(CareTaskErrors.PhotoAttachment.AnimatedImagesNotAllowed);
        var streamSource = new FakePhotoUploadStreamSource(CreatePngPayload(2048), "anim.png", "image/png");
        var handler = CreateHandler();

        var result = await handler.Handle(
            new UploadCareTaskPhotoCommand(_task.Id, streamSource, IdempotencyKey: null),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.PhotoAttachment.AnimatedImagesNotAllowed.Code));
            Assert.That(_leaseService.ReconcileActualSizeCallCount, Is.EqualTo(1));
            Assert.That(_fileStorage.UploadCallCount, Is.EqualTo(0));
            Assert.That(_leaseService.FinalizeUploadCallCount, Is.EqualTo(0));
            Assert.That(streamSource.LastBufferedStream!.Content.CanRead, Is.False);
            Assert.That(_concurrencyGate.LastPermit!.IsDisposed, Is.True);
        });
    }

    [Test]
    public async Task Handle_WhenAcquireLeaseThrowsTransientDbExceptionAndResolutionMissing_ShouldReturn503DatabaseUnavailable()
    {
        _leaseService.AcquireException = new FakeTransientDbException("Simulated transient connection drop on Acquire.");
        _leaseService.NextResolveAttemptResult = Result.Success(
            new UploadAttemptResolution(false, null, null, null, null));

        var streamSource = new FakePhotoUploadStreamSource(CreateJpegPayload(2048), "photo.jpg", "image/jpeg");
        var handler = CreateHandler();

        var result = await handler.Handle(
            new UploadCareTaskPhotoCommand(_task.Id, streamSource, "idem-db-down"),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(StorageErrors.DatabaseUnavailable.Code));
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.Failure));
            Assert.That(_leaseService.ResolveUploadAttemptCallCount, Is.EqualTo(1));
            Assert.That(streamSource.BufferAndHashCallCount, Is.EqualTo(0));
            Assert.That(_fileStorage.UploadCallCount, Is.EqualTo(0));
            Assert.That(_concurrencyGate.LastPermit!.IsDisposed, Is.True);
        });
    }

    [Test]
    public async Task Handle_WhenFinalizeThrowsTransientDbExceptionAndRetrySucceeds_ShouldReturnCreatedAttachmentWithoutReuploading()
    {
        var expectedAttachmentId = Guid.NewGuid();
        var storageKey = $"care-tasks/{_task.Id:N}/retry/photo.jpg";
        _leaseService.NextAcquireResult = Result.Success(
            new UploadLeaseResult(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), storageKey, false, _now.AddMinutes(30)));
        _leaseService.FinalizeException = new FakeTransientDbException("Commit-unknown timeout during Finalize.");
        _leaseService.NextResolveOrRetryFinalizeResult = Result.Success(
            new FinalizeUploadResult(expectedAttachmentId, storageKey, 2048));
        _imageValidator.NextResult = Result.Success(new ImageValidationResult(1200, 800, "image/jpeg", 2048));

        var streamSource = new FakePhotoUploadStreamSource(CreateJpegPayload(2048), "photo.jpg", "image/jpeg");
        var handler = CreateHandler();

        var result = await handler.Handle(
            new UploadCareTaskPhotoCommand(_task.Id, streamSource, "idem-retry-finalize"),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.IsIdempotentReplay, Is.False);
            Assert.That(result.Value.Attachment.Id, Is.EqualTo(expectedAttachmentId));
            Assert.That(result.Value.Attachment.TaskId, Is.EqualTo(_task.Id));
            Assert.That(result.Value.Attachment.Width, Is.EqualTo(1200));
            Assert.That(result.Value.Attachment.Height, Is.EqualTo(800));
            Assert.That(_fileStorage.UploadCallCount, Is.EqualTo(1));
            Assert.That(_leaseService.ResolveOrRetryFinalizeCallCount, Is.EqualTo(1));
            Assert.That(_fileStorage.DeleteIfExistsCallCount, Is.EqualTo(0));
            Assert.That(streamSource.LastBufferedStream!.Content.CanRead, Is.False);
            Assert.That(_concurrencyGate.LastPermit!.IsDisposed, Is.True);
        });
    }

    [Test]
    public async Task Handle_WhenFinalizeThrowsTransientDbExceptionAndRecoveryReturnsCommitAmbiguous_ShouldReturn503WithoutDeletingBlob()
    {
        _leaseService.FinalizeException = new FakeTransientDbException("Lost commit confirmation on Finalize.");
        _leaseService.NextResolveOrRetryFinalizeResult = Result.Failure<FinalizeUploadResult>(StorageErrors.CommitAmbiguous);
        _imageValidator.NextResult = Result.Success(new ImageValidationResult(1000, 750, "image/jpeg", 2048));

        var streamSource = new FakePhotoUploadStreamSource(CreateJpegPayload(2048), "photo.jpg", "image/jpeg");
        var handler = CreateHandler();

        var result = await handler.Handle(
            new UploadCareTaskPhotoCommand(_task.Id, streamSource, "idem-ambiguous"),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(StorageErrors.CommitAmbiguous.Code));
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.Failure));
            Assert.That(_leaseService.ResolveOrRetryFinalizeCallCount, Is.EqualTo(1));
            Assert.That(_fileStorage.UploadCallCount, Is.EqualTo(1));
            Assert.That(_fileStorage.DeleteIfExistsCallCount, Is.EqualTo(0), "Blob must NEVER be deleted while commit outcome is ambiguous.");
            Assert.That(streamSource.LastBufferedStream!.Content.CanRead, Is.False);
            Assert.That(_concurrencyGate.LastPermit!.IsDisposed, Is.True);
        });
    }

    [Test]
    public async Task Handle_WhenStorageUploadThrowsIOException_ShouldReturn503BlobUnavailable()
    {
        _fileStorage.UploadException = new IOException("Simulated blob storage write failure.");
        var streamSource = new FakePhotoUploadStreamSource(CreateJpegPayload(2048), "photo.jpg", "image/jpeg");
        var handler = CreateHandler();

        var result = await handler.Handle(
            new UploadCareTaskPhotoCommand(_task.Id, streamSource, IdempotencyKey: null),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(StorageErrors.BlobUnavailable.Code));
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.Failure));
            Assert.That(_leaseService.FinalizeUploadCallCount, Is.EqualTo(0));
            Assert.That(streamSource.LastBufferedStream!.Content.CanRead, Is.False);
            Assert.That(_concurrencyGate.LastPermit!.IsDisposed, Is.True);
        });
    }

    [TestCase(false, 0, 0)]
    [TestCase(true, 32, 16)]
    public async Task Handle_WhenIdempotentReplayMatchesHash_ShouldReturnExistingAttachmentWithoutDecodingOrUploading(
        bool publiclyVisible, int expectedWidth, int expectedHeight)
    {
        var payload = CreatePngPayload(4096);
        "IHDR"u8.CopyTo(payload.AsSpan(12));
        payload[19] = 32;
        payload[23] = 16;
        var sha256Hex = ComputeSha256Hex(payload);
        var uploadedAt = _now.AddMinutes(-5);
        var existingAttachment = Attachment.Create(
            "CareTask",
            _task.Id,
            FileType.Photo,
            DocumentKind.CompletionPhoto,
            $"care-tasks/{_task.Id:N}/attempt/existing.jpg",
            "existing.png",
            "image/png",
            payload.Length,
            _ownerId,
            ActorType.User,
            uploadedAt);
        _attachmentRepo.Attachments.Add(existingAttachment);

        _leaseService.NextAcquireResult = Result.Success(
            new UploadLeaseResult(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), existingAttachment.FileUrl, IsReplayPending: true, _now.AddMinutes(25)));
        _leaseService.NextVerifyReplayResult = Result.Success(existingAttachment.Id);

        var streamSource = new FakePhotoUploadStreamSource(payload, "existing.png", "image/png", publiclyVisible);
        var handler = CreateHandler();

        var result = await handler.Handle(
            new UploadCareTaskPhotoCommand(_task.Id, streamSource, "idem-replay-ok"),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.IsIdempotentReplay, Is.True);
            Assert.That(result.Value.Attachment.Id, Is.EqualTo(existingAttachment.Id));
            Assert.That(result.Value.Attachment.TaskId, Is.EqualTo(_task.Id));
            Assert.That(result.Value.Attachment.FileName, Is.EqualTo("existing.png"));
            Assert.That(result.Value.Attachment.FileSize, Is.EqualTo(payload.Length));
            Assert.That(result.Value.Attachment.ContentType, Is.EqualTo("image/png"));
            Assert.That(result.Value.Attachment.Width, Is.EqualTo(expectedWidth));
            Assert.That(result.Value.Attachment.Height, Is.EqualTo(expectedHeight));
            Assert.That(result.Value.Attachment.UploadedAt, Is.EqualTo(uploadedAt));

            Assert.That(_leaseService.VerifyIdempotentReplayCallCount, Is.EqualTo(1));
            Assert.That(_leaseService.LastVerifiedSha256Hex, Is.EqualTo(sha256Hex));
            Assert.That(_leaseService.ReconcileActualSizeCallCount, Is.EqualTo(0));
            Assert.That(_imageValidator.ValidateCallCount, Is.EqualTo(0));
            Assert.That(_fileStorage.UploadCallCount, Is.EqualTo(0));
            Assert.That(_leaseService.FinalizeUploadCallCount, Is.EqualTo(0));
            Assert.That(streamSource.LastBufferedStream!.Content.CanRead, Is.False);
            Assert.That(_concurrencyGate.LastPermit!.IsDisposed, Is.True);
        });
    }

    [Test]
    public async Task Handle_WhenIdempotentReplayPayloadDiffers_ShouldReturn422MismatchWithoutDecodingOrUploading()
    {
        var differentPayload = CreateJpegPayload(3072, fillByte: 0x2A);
        _leaseService.NextAcquireResult = Result.Success(
            new UploadLeaseResult(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), $"care-tasks/{_task.Id:N}/k/file.jpg", IsReplayPending: true, _now.AddMinutes(25)));
        _leaseService.NextVerifyReplayResult = Result.Failure<Guid>(CareTaskErrors.PhotoAttachment.IdempotencyKeyPayloadMismatch);

        var streamSource = new FakePhotoUploadStreamSource(differentPayload, "other.jpg", "image/jpeg");
        var handler = CreateHandler();

        var result = await handler.Handle(
            new UploadCareTaskPhotoCommand(_task.Id, streamSource, "idem-mismatch"),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.PhotoAttachment.IdempotencyKeyPayloadMismatch.Code));
            Assert.That(_imageValidator.ValidateCallCount, Is.EqualTo(0));
            Assert.That(_fileStorage.UploadCallCount, Is.EqualTo(0));
            Assert.That(streamSource.LastBufferedStream!.Content.CanRead, Is.False);
        });
    }

    [Test]
    public async Task Handle_WhenIdempotentUploadIsStillInProgress_ShouldReturn409UploadInProgress()
    {
        _leaseService.NextAcquireResult = Result.Failure<UploadLeaseResult>(CareTaskErrors.PhotoAttachment.UploadInProgress);
        var streamSource = new FakePhotoUploadStreamSource(CreateJpegPayload(2048), "photo.jpg", "image/jpeg");
        var handler = CreateHandler();

        var result = await handler.Handle(
            new UploadCareTaskPhotoCommand(_task.Id, streamSource, "idem-in-flight"),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.PhotoAttachment.UploadInProgress.Code));
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.Conflict));
            Assert.That(_fileStorage.UploadCallCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task Handle_WhenIdempotentLeaseIsExpired_ShouldReturn410LeaseExpired()
    {
        _leaseService.NextAcquireResult = Result.Failure<UploadLeaseResult>(CareTaskErrors.PhotoAttachment.LeaseExpired);
        var streamSource = new FakePhotoUploadStreamSource(CreateJpegPayload(2048), "photo.jpg", "image/jpeg");
        var handler = CreateHandler();

        var result = await handler.Handle(
            new UploadCareTaskPhotoCommand(_task.Id, streamSource, "idem-expired"),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.PhotoAttachment.LeaseExpired.Code));
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.Failure));
            Assert.That(_fileStorage.UploadCallCount, Is.EqualTo(0));
        });
    }

    [TestCase("image/jpeg", "capture.jpg")]
    [TestCase("image/png", "capture.png")]
    [TestCase("image/webp", "capture.webp")]
    public async Task Handle_WhenFreshUploadIsValid_ShouldValidateUploadFinalizeAndReturnDto(
        string mimeType,
        string fileName)
    {
        var payload = mimeType switch
        {
            "image/jpeg" => CreateJpegPayload(4096),
            "image/png" => CreatePngPayload(4096),
            "image/webp" => CreateWebpPayload(4096),
            _ => throw new ArgumentOutOfRangeException(nameof(mimeType), mimeType, "Unsupported MIME type.")
        };

        var sha256Hex = ComputeSha256Hex(payload);
        var expectedAttachmentId = Guid.NewGuid();
        var storageKey = $"care-tasks/{_task.Id:N}/attempt-1/{fileName}";

        _leaseService.NextAcquireResult = Result.Success(
            new UploadLeaseResult(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), storageKey, IsReplayPending: false, _now.AddMinutes(30)));
        _leaseService.NextFinalizeResult = Result.Success(
            new FinalizeUploadResult(expectedAttachmentId, storageKey, payload.Length));
        _imageValidator.NextResult = Result.Success(
            new ImageValidationResult(1200, 800, mimeType, payload.Length));

        var streamSource = new FakePhotoUploadStreamSource(payload, fileName, mimeType);
        var handler = CreateHandler();

        var result = await handler.Handle(
            new UploadCareTaskPhotoCommand(_task.Id, streamSource, "idem-fresh-1"),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.IsIdempotentReplay, Is.False);
            Assert.That(result.Value.Attachment.Id, Is.EqualTo(expectedAttachmentId));
            Assert.That(result.Value.Attachment.TaskId, Is.EqualTo(_task.Id));
            Assert.That(result.Value.Attachment.FileName, Is.EqualTo(fileName));
            Assert.That(result.Value.Attachment.FileSize, Is.EqualTo(payload.Length));
            Assert.That(result.Value.Attachment.ContentType, Is.EqualTo(mimeType));
            Assert.That(result.Value.Attachment.Width, Is.EqualTo(1200));
            Assert.That(result.Value.Attachment.Height, Is.EqualTo(800));
            Assert.That(result.Value.Attachment.UploadedAt, Is.EqualTo(_now));

            Assert.That(streamSource.ReadPrefixCallCount, Is.EqualTo(1));
            Assert.That(_leaseService.AcquireLeaseCallCount, Is.EqualTo(1));
            Assert.That(streamSource.BufferAndHashCallCount, Is.EqualTo(1));
            Assert.That(_leaseService.ReconcileActualSizeCallCount, Is.EqualTo(1));
            Assert.That(_leaseService.LastReconciledActualBytes, Is.EqualTo(payload.Length));
            Assert.That(_leaseService.LastReconciledSha256Hex, Is.EqualTo(sha256Hex));
            Assert.That(_imageValidator.ValidateCallCount, Is.EqualTo(1));
            Assert.That(_imageValidator.LastStreamRuntimeType, Is.EqualTo(typeof(MemoryStream)));
            Assert.That(_fileStorage.UploadCallCount, Is.EqualTo(1));
            Assert.That(_fileStorage.LastUploadKey, Does.StartWith($"care-tasks/{_task.Id:N}/"));
            Assert.That(_leaseService.FinalizeUploadCallCount, Is.EqualTo(1));
            Assert.That(streamSource.LastBufferedStream!.Content.CanRead, Is.False, "Buffered MemoryStream must be disposed after handler returns.");
            Assert.That(_concurrencyGate.LastPermit!.IsDisposed, Is.True, "Concurrency gate lease must be disposed after handler returns.");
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

    private static CareTask CreateInProgressTask(Guid orchardId, CropSeason season, CropSeasonStage stage, Zone zone)
    {
        var task = CareTask.CreateRoutine(
            orchardId,
            season.Id,
            stage.Id,
            CareTaskTargetScope.Zone,
            _today.AddDays(1),
            CareTaskExecutionMethod.Personal,
            cropSeason: season,
            cropSeasonStage: stage,
            targetZoneId: zone.Id,
            targetZone: zone,
            workInstructions: "Spray foliage").Value;
        task.Start(_now.AddHours(-1));
        return task;
    }

    private static byte[] CreateJpegPayload(int totalBytes, byte fillByte = 0x11)
    {
        var bytes = new byte[totalBytes];
        Array.Fill(bytes, fillByte);
        if (bytes.Length >= 4)
        {
            bytes[0] = 0xFF;
            bytes[1] = 0xD8;
            bytes[2] = 0xFF;
            bytes[3] = 0xE0;
        }
        return bytes;
    }

    private static byte[] CreatePngPayload(int totalBytes)
    {
        var bytes = new byte[totalBytes];
        byte[] sig = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D];
        Array.Copy(sig, bytes, Math.Min(sig.Length, bytes.Length));
        return bytes;
    }

    private static byte[] CreateWebpPayload(int totalBytes)
    {
        var bytes = new byte[totalBytes];
        byte[] sig = [0x52, 0x49, 0x46, 0x46, 0x24, 0x00, 0x00, 0x00, 0x57, 0x45, 0x42, 0x50];
        Array.Copy(sig, bytes, Math.Min(sig.Length, bytes.Length));
        return bytes;
    }

    private static string ComputeSha256Hex(byte[] bytes) =>
        Convert.ToHexStringLower(SHA256.HashData(bytes));

    private sealed class FakeTransientDbException(string message) : DbException(message);

    private sealed class FakePhotoUploadStreamSource(
        byte[] payload, string fileName, string contentType, bool publiclyVisible = false) : IPhotoUploadStreamSource
    {
        public int ReadPrefixCallCount { get; private set; }
        public int BufferAndHashCallCount { get; private set; }
        public BufferedPhotoStream? LastBufferedStream { get; private set; }

        public Task<Result<byte[]>> ReadPrefixAsync(int maxBytes, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            ReadPrefixCallCount++;
            var take = Math.Min(maxBytes, payload.Length);
            return Task.FromResult(Result.Success(payload.AsSpan(0, take).ToArray()));
        }

        public Task<Result<BufferedPhotoStream>> BufferAndHashAsync(CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            BufferAndHashCallCount++;
            var ms = new MemoryStream(payload, 0, payload.Length, writable: false, publiclyVisible);
            var buffered = new BufferedPhotoStream(ms, payload.LongLength, ComputeSha256Hex(payload), fileName, contentType);
            LastBufferedStream = buffered;
            return Task.FromResult(Result.Success(buffered));
        }
    }

    private sealed class FakeIngressUploadConcurrencyGate : IIngressUploadConcurrencyGate
    {
        public int TryEnterCallCount { get; private set; }
        public Result<IAsyncDisposable>? NextResult { get; set; }
        public TrackedGatePermit? LastPermit { get; private set; }

        public Task<Result<IAsyncDisposable>> TryEnterAsync(CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            TryEnterCallCount++;
            if (NextResult is not null)
            {
                return Task.FromResult(NextResult);
            }

            LastPermit = new TrackedGatePermit();
            return Task.FromResult(Result.Success<IAsyncDisposable>(LastPermit));
        }
    }

    private sealed class TrackedGatePermit : IAsyncDisposable
    {
        public bool IsDisposed { get; private set; }

        public ValueTask DisposeAsync()
        {
            IsDisposed = true;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class FakeImageValidator : IImageValidator
    {
        public int ValidateCallCount { get; private set; }
        public Type? LastStreamRuntimeType { get; private set; }
        public Result<ImageValidationResult>? NextResult { get; set; }

        public Task<Result<ImageValidationResult>> ValidateAsync(Stream imageStream, string declaredContentType, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            ValidateCallCount++;
            LastStreamRuntimeType = imageStream.GetType();
            return Task.FromResult(NextResult ?? Result.Success(new ImageValidationResult(800, 600, declaredContentType, (int)imageStream.Length)));
        }
    }

    private sealed class FakeFileStorage : IFileStorage
    {
        public int UploadCallCount { get; private set; }
        public int DeleteIfExistsCallCount { get; private set; }
        public string? LastUploadKey { get; private set; }
        public Exception? UploadException { get; set; }

        public Task<string> UploadAsync(Stream content, string storageKey, string contentType, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            UploadCallCount++;
            LastUploadKey = storageKey;
            if (UploadException is not null)
            {
                throw UploadException;
            }

            return Task.FromResult(storageKey);
        }

        public Task<Stream> OpenReadAsync(string storageKey, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<bool> ExistsAsync(string storageKey, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<bool> DeleteIfExistsAsync(string storageKey, CancellationToken ct = default)
        {
            DeleteIfExistsCallCount++;
            return Task.FromResult(true);
        }

        public Task<StorageTerminationResult> TerminateAndFenceWriterAsync(string storageKey, Guid attemptKey, CancellationToken ct = default) =>
            throw new NotSupportedException();
    }

    private sealed class FakeAttachmentRepository : IAttachmentRepository
    {
        public List<Attachment> Attachments { get; } = [];

        public Task AddAsync(Attachment attachment, CancellationToken ct = default)
        {
            Attachments.Add(attachment);
            return Task.CompletedTask;
        }

        public Task<Attachment?> GetByIdAndTaskIdAsync(Guid id, Guid taskId, CancellationToken ct = default) =>
            Task.FromResult(Attachments.FirstOrDefault(a => a.Id == id && a.EntityId == taskId));

        public Task<IReadOnlyList<Attachment>> GetByIdsAndTaskIdAsync(IEnumerable<Guid> ids, Guid taskId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<Attachment>>([]);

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

    private sealed class FakeTaskPhotoUploadLeaseService(DateTimeOffset now) : ITaskPhotoUploadLeaseService
    {
        public int AcquireLeaseCallCount { get; private set; }
        public int ReconcileActualSizeCallCount { get; private set; }
        public int FinalizeUploadCallCount { get; private set; }
        public int ResolveUploadAttemptCallCount { get; private set; }
        public int ResolveOrRetryFinalizeCallCount { get; private set; }
        public int VerifyIdempotentReplayCallCount { get; private set; }

        public long LastReconciledActualBytes { get; private set; }
        public string? LastReconciledSha256Hex { get; private set; }
        public string? LastVerifiedSha256Hex { get; private set; }

        public Exception? AcquireException { get; set; }
        public Exception? FinalizeException { get; set; }
        public Result<UploadLeaseResult>? NextAcquireResult { get; set; }
        public Result? NextReconcileResult { get; set; }
        public Result<FinalizeUploadResult>? NextFinalizeResult { get; set; }
        public Result<UploadAttemptResolution>? NextResolveAttemptResult { get; set; }
        public Result<FinalizeUploadResult>? NextResolveOrRetryFinalizeResult { get; set; }
        public Result<Guid>? NextVerifyReplayResult { get; set; }

        public Task<Result<UploadLeaseResult>> AcquireLeaseAsync(
            Guid taskId,
            Guid ownerId,
            Guid attemptKey,
            string? idempotencyKey,
            long worstCaseBytes,
            CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            AcquireLeaseCallCount++;
            if (AcquireException is not null)
            {
                throw AcquireException;
            }

            if (NextAcquireResult is not null)
            {
                return Task.FromResult(NextAcquireResult);
            }

            return Task.FromResult(Result.Success(new UploadLeaseResult(
                Guid.NewGuid(),
                Guid.NewGuid(),
                attemptKey,
                $"care-tasks/{taskId:N}/{attemptKey:N}/{Guid.NewGuid():N}.bin",
                IsReplayPending: false,
                now.AddMinutes(30))));
        }

        public Task<Result> ReconcileActualSizeAsync(
            Guid reservationId,
            Guid leaseToken,
            long actualBytes,
            string sha256Hex,
            CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            ReconcileActualSizeCallCount++;
            LastReconciledActualBytes = actualBytes;
            LastReconciledSha256Hex = sha256Hex;
            return Task.FromResult(NextReconcileResult ?? Result.Success());
        }

        public Task<Result<FinalizeUploadResult>> FinalizeUploadAsync(
            Guid reservationId,
            Guid leaseToken,
            Guid taskId,
            Guid ownerId,
            Guid attemptKey,
            string sha256Hex,
            long fileSize,
            string fileName,
            string contentType,
            CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            FinalizeUploadCallCount++;
            if (FinalizeException is not null)
            {
                throw FinalizeException;
            }

            return Task.FromResult(NextFinalizeResult ?? Result.Success(
                new FinalizeUploadResult(Guid.NewGuid(), $"care-tasks/{taskId:N}/{attemptKey:N}/photo.bin", fileSize)));
        }

        public Task<Result<UploadAttemptResolution>> ResolveUploadAttemptAsync(
            Guid taskId,
            Guid ownerId,
            Guid attemptKey,
            string? idempotencyKey,
            CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            ResolveUploadAttemptCallCount++;
            return Task.FromResult(NextResolveAttemptResult ?? Result.Failure<UploadAttemptResolution>(StorageErrors.DatabaseUnavailable));
        }

        public Task<Result<FinalizeUploadResult>> ResolveOrRetryFinalizeAsync(
            Guid reservationId,
            Guid leaseToken,
            Guid taskId,
            Guid ownerId,
            Guid attemptKey,
            string sha256Hex,
            long fileSize,
            string fileName,
            string contentType,
            CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            ResolveOrRetryFinalizeCallCount++;
            return Task.FromResult(NextResolveOrRetryFinalizeResult ?? Result.Failure<FinalizeUploadResult>(StorageErrors.CommitAmbiguous));
        }

        public Task<Result<Guid>> VerifyIdempotentReplayAsync(
            Guid taskId,
            Guid ownerId,
            string idempotencyKey,
            string sha256Hex,
            CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            VerifyIdempotentReplayCallCount++;
            LastVerifiedSha256Hex = sha256Hex;
            return Task.FromResult(NextVerifyReplayResult ?? Result.Failure<Guid>(CareTaskErrors.PhotoAttachment.InvalidAttachment));
        }

        public Task<Result> MarkAttachmentsReferencedAsync(
            Guid taskId,
            Guid ownerId,
            IReadOnlyCollection<Guid> attachmentIds,
            CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<Result> EvaluateExpiredUnfinalizedAsync(Guid reservationId, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<int> ClaimExpiredForCleanupAsync(Guid taskId, Guid workerClaimToken, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<Result<bool>> ExecuteCleanupPurgeAndRefundAsync(Guid reservationId, Guid workerClaimToken, CancellationToken ct = default) =>
            throw new NotSupportedException();
    }

    #endregion
}
