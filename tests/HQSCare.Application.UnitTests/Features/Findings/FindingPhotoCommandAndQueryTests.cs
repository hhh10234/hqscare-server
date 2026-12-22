using System.Data.Common;
using System.Security.Cryptography;
using FluentValidation.TestHelper;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Findings;
using HQSCare.Application.Features.Findings.Commands.UploadFindingPhoto;
using HQSCare.Application.Features.Findings.Queries.GetFindingPhoto;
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
using HQSCare.Application.Features.Findings.Validation;

namespace HQSCare.Application.UnitTests.Features.Findings;

/// <summary>
/// Test-First unit tests for UC-064 Finding Photo upload and private retrieval:
/// validates <see cref="UploadFindingPhotoCommandValidator"/>, <see cref="UploadFindingPhotoCommandHandler"/>,
/// <see cref="GetFindingPhotoQueryValidator"/>, and <see cref="GetFindingPhotoQueryHandler"/>.
/// </summary>
[TestFixture]
public sealed class UploadFindingPhotoCommandHandlerTests
{
    private static readonly GeometryFactory GeometryFactory = new(new PrecisionModel(), 4326);
    private static readonly DateOnly Today = new(2026, 11, 26);
    private static readonly DateTimeOffset FixedNow = new(2026, 11, 26, 10, 0, 0, TimeSpan.FromHours(7));

    private FakeMemberOrchardRepository _orchardRepo = null!;
    private InMemoryFindingRepository _findingRepo = null!;
    private InMemoryAttachmentRepository _attachmentRepo = null!;
    private StubIngressUploadConcurrencyGate _concurrencyGate = null!;
    private StubFindingPhotoUploadLeaseService _leaseService = null!;
    private StubImageValidator _imageValidator = null!;
    private StubFileStorage _fileStorage = null!;
    private FakeCurrentUser _currentUser = null!;
    private FakeTimeProvider _timeProvider = null!;

    private Guid _ownerId;
    private MemberOrchard _orchard = null!;
    private MemberOrchard _foreignOrchard = null!;
    private Zone _zone = null!;
    private Zone _foreignZone = null!;
    private Finding _finding = null!;

    [SetUp]
    public void SetUp()
    {
        _ownerId = Guid.NewGuid();
        _currentUser = new FakeCurrentUser(_ownerId);
        _timeProvider = new FakeTimeProvider(FixedNow);

        _orchardRepo = new FakeMemberOrchardRepository();
        _findingRepo = new InMemoryFindingRepository();
        _attachmentRepo = new InMemoryAttachmentRepository();
        _concurrencyGate = new StubIngressUploadConcurrencyGate();
        _leaseService = new StubFindingPhotoUploadLeaseService(FixedNow);
        _imageValidator = new StubImageValidator();
        _fileStorage = new StubFileStorage();

        _orchard = MemberOrchard.Create("Orchard Main", "Ben Tre", ownerId: _ownerId);
        _orchardRepo.Orchards.Add(_orchard);

        _foreignOrchard = MemberOrchard.Create("Orchard Foreign", "Tien Giang", ownerId: Guid.NewGuid());
        _orchardRepo.Orchards.Add(_foreignOrchard);

        _zone = Zone.Create(_orchard.Id, "Zone A", CreatePolygon(106.0, 10.0, 106.1, 10.1));
        _foreignZone = Zone.Create(_foreignOrchard.Id, "Zone B", CreatePolygon(106.2, 10.2, 106.3, 10.3));

        _finding = Finding.Create(
            _orchard.Id,
            Today.AddDays(-1),
            InspectionScope.Zone,
            "Leaf blight observed on canopy",
            affectedZoneId: _zone.Id,
            affectedZone: _zone).Value;
        _findingRepo.Findings.Add(_finding);
    }

    private UploadFindingPhotoCommandHandler CreateHandler() =>
        new(
            _orchardRepo,
            _findingRepo,
            _attachmentRepo,
            _concurrencyGate,
            _leaseService,
            _imageValidator,
            _fileStorage,
            _currentUser,
            _timeProvider,
            NullLogger<UploadFindingPhotoCommandHandler>.Instance);

    [Test]
    public void Validator_WhenOrchardIdEmpty_ShouldFailWithFindingOrchardIdRequired()
    {
        var validator = new UploadFindingPhotoCommandValidator();
        var cmd = new UploadFindingPhotoCommand(
            Guid.Empty,
            _finding.Id,
            new StubPhotoUploadStreamSource(CreatePngPayload(32, 32), "leaf.png", "image/png"));

        var result = validator.TestValidate(cmd);

        result.ShouldHaveValidationErrorFor(x => x.OrchardId)
            .WithErrorCode(FindingValidationCodes.OrchardIdRequired);
    }

    [Test]
    public void Validator_WhenFindingIdEmpty_ShouldFailWithFindingIdRequired()
    {
        var validator = new UploadFindingPhotoCommandValidator();
        var cmd = new UploadFindingPhotoCommand(
            _orchard.Id,
            Guid.Empty,
            new StubPhotoUploadStreamSource(CreatePngPayload(32, 32), "leaf.png", "image/png"));

        var result = validator.TestValidate(cmd);

        result.ShouldHaveValidationErrorFor(x => x.FindingId)
            .WithErrorCode(FindingValidationCodes.FindingIdRequired);
    }

    [Test]
    public void Validator_WhenFileSourceNull_ShouldFailWithFindingPhotoFileRequired()
    {
        var validator = new UploadFindingPhotoCommandValidator();
        var cmd = new UploadFindingPhotoCommand(_orchard.Id, _finding.Id, null!);

        var result = validator.TestValidate(cmd);

        result.ShouldHaveValidationErrorFor(x => x.FileSource)
            .WithErrorCode(FindingValidationCodes.PhotoFileRequired);
    }

    [Test]
    public void Validator_WhenCommandValid_ShouldPass()
    {
        var validator = new UploadFindingPhotoCommandValidator();
        var cmd = new UploadFindingPhotoCommand(
            _orchard.Id,
            _finding.Id,
            new StubPhotoUploadStreamSource(CreatePngPayload(32, 32), "leaf.png", "image/png"));

        var result = validator.TestValidate(cmd);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public async Task Handle_WhenOrchardMissingOrForeign_ShouldReturn404WithoutReadingStreamOrGate()
    {
        var streamSource = new StubPhotoUploadStreamSource(CreateJpegPayload(2048), "photo.jpg", "image/jpeg");
        var handler = CreateHandler();

        var missingResult = await handler.Handle(
            new UploadFindingPhotoCommand(Guid.NewGuid(), _finding.Id, streamSource),
            CancellationToken.None);
        var foreignResult = await handler.Handle(
            new UploadFindingPhotoCommand(_foreignOrchard.Id, _finding.Id, streamSource),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(missingResult.IsFailure, Is.True);
            Assert.That(missingResult.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFoundCode));
            Assert.That(foreignResult.IsFailure, Is.True);
            Assert.That(foreignResult.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFoundCode));
            Assert.That(_concurrencyGate.TryEnterCallCount, Is.EqualTo(0));
            Assert.That(streamSource.ReadPrefixCallCount, Is.EqualTo(0));
            Assert.That(_leaseService.AcquireLeaseCallCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task Handle_WhenFindingMissingOrInDifferentOrchard_ShouldReturn404FindingNotFoundWithoutReadingStreamOrGate()
    {
        var foreignFinding = Finding.Create(
            _foreignOrchard.Id,
            Today.AddDays(-1),
            InspectionScope.Zone,
            "Foreign finding",
            affectedZoneId: _foreignZone.Id,
            affectedZone: _foreignZone).Value;
        _findingRepo.Findings.Add(foreignFinding);

        var streamSource = new StubPhotoUploadStreamSource(CreateJpegPayload(2048), "photo.jpg", "image/jpeg");
        var handler = CreateHandler();

        var missingResult = await handler.Handle(
            new UploadFindingPhotoCommand(_orchard.Id, Guid.NewGuid(), streamSource),
            CancellationToken.None);
        var crossOrchardResult = await handler.Handle(
            new UploadFindingPhotoCommand(_orchard.Id, foreignFinding.Id, streamSource),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(missingResult.IsFailure, Is.True);
            Assert.That(missingResult.Error.Code, Is.EqualTo(FindingErrors.NotFoundCode));
            Assert.That(crossOrchardResult.IsFailure, Is.True);
            Assert.That(crossOrchardResult.Error.Code, Is.EqualTo(FindingErrors.NotFoundCode));
            Assert.That(_concurrencyGate.TryEnterCallCount, Is.EqualTo(0));
            Assert.That(streamSource.ReadPrefixCallCount, Is.EqualTo(0));
            Assert.That(_leaseService.AcquireLeaseCallCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task Handle_WhenFindingIsResolved_ShouldReturn409AlreadyResolvedWithoutReadingStreamOrGate()
    {
        _finding.Resolve(Today);
        var streamSource = new StubPhotoUploadStreamSource(CreateJpegPayload(2048), "photo.jpg", "image/jpeg");
        var handler = CreateHandler();

        var result = await handler.Handle(
            new UploadFindingPhotoCommand(_orchard.Id, _finding.Id, streamSource),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(FindingErrors.AlreadyResolved.Code));
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.Conflict));
            Assert.That(_concurrencyGate.TryEnterCallCount, Is.EqualTo(0));
            Assert.That(streamSource.ReadPrefixCallCount, Is.EqualTo(0));
            Assert.That(_leaseService.AcquireLeaseCallCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task Handle_WhenFindingHas10PhotosAndNoIdempotencyKey_ShouldReturn400TooManyPhotosWithoutReadingStream()
    {
        for (var i = 0; i < 10; i++)
        {
            _attachmentRepo.Attachments.Add(Attachment.Create(
                "Finding",
                _finding.Id,
                FileType.Photo,
                DocumentKind.FindingPhoto,
                $"findings/{_finding.Id:N}/existing-{i}.bin",
                $"photo-{i}.png",
                "image/png",
                2048,
                _ownerId,
                ActorType.User,
                FixedNow.AddMinutes(-10 + i)));
        }

        var streamSource = new StubPhotoUploadStreamSource(CreatePngPayload(64, 64), "photo-11.png", "image/png");
        var handler = CreateHandler();

        var result = await handler.Handle(
            new UploadFindingPhotoCommand(_orchard.Id, _finding.Id, streamSource),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(FindingErrors.TooManyPhotos.Code));
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.Validation));
            Assert.That(_concurrencyGate.TryEnterCallCount, Is.EqualTo(0));
            Assert.That(streamSource.ReadPrefixCallCount, Is.EqualTo(0));
            Assert.That(_leaseService.AcquireLeaseCallCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task Handle_WhenIdempotencyKeyExceeds64Characters_ShouldReturnInvalidAttachment()
    {
        var streamSource = new StubPhotoUploadStreamSource(CreateJpegPayload(2048), "photo.jpg", "image/jpeg");
        var handler = CreateHandler();
        var tooLongKey = new string('k', TaskPhotoUploadReservation.MaxIdempotencyKeyLength + 1);

        var result = await handler.Handle(
            new UploadFindingPhotoCommand(_orchard.Id, _finding.Id, streamSource, tooLongKey),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.PhotoAttachment.InvalidAttachment.Code));
            Assert.That(_concurrencyGate.TryEnterCallCount, Is.EqualTo(0));
            Assert.That(_leaseService.AcquireLeaseCallCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task Handle_WhenIngressGateBusy_ShouldReturn503IngressBusy()
    {
        _concurrencyGate.NextResult = Result.Failure<IAsyncDisposable>(StorageErrors.IngressBusy);
        var streamSource = new StubPhotoUploadStreamSource(CreateJpegPayload(2048), "photo.jpg", "image/jpeg");
        var handler = CreateHandler();

        var result = await handler.Handle(
            new UploadFindingPhotoCommand(_orchard.Id, _finding.Id, streamSource),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(StorageErrors.IngressBusy.Code));
            Assert.That(streamSource.ReadPrefixCallCount, Is.EqualTo(0));
            Assert.That(_leaseService.AcquireLeaseCallCount, Is.EqualTo(0));
        });
    }

    [TestCase("GIF89a......", "anim.gif", "image/gif")]
    [TestCase("NOT_AN_IMAGE_1234", "bad.jpg", "image/jpeg")]
    [TestCase("RIFF0000AVI ", "video.webp", "image/webp")]
    public async Task Handle_WhenMagicBytesInvalid_ShouldReturnInvalidBinaryFormatWithoutAcquiringLease(
        string asciiPrefix,
        string fileName,
        string contentType)
    {
        var payload = System.Text.Encoding.ASCII.GetBytes(asciiPrefix.PadRight(2048, 'X'));
        var streamSource = new StubPhotoUploadStreamSource(payload, fileName, contentType);
        var handler = CreateHandler();

        var result = await handler.Handle(
            new UploadFindingPhotoCommand(_orchard.Id, _finding.Id, streamSource),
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
    public async Task Handle_WhenAcquireLeaseThrowsTransientDbExceptionAndResolveFails_ShouldReturn503DatabaseUnavailable()
    {
        _leaseService.AcquireException = new StubTransientDbException("Transient SQL drop");
        _leaseService.NextResolveAttemptResult = Result.Failure<UploadAttemptResolution>(StorageErrors.DatabaseUnavailable);
        var streamSource = new StubPhotoUploadStreamSource(CreatePngPayload(48, 48), "leaf.png", "image/png");
        var handler = CreateHandler();

        var result = await handler.Handle(
            new UploadFindingPhotoCommand(_orchard.Id, _finding.Id, streamSource, "idem-db-fail"),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(StorageErrors.DatabaseUnavailable.Code));
            Assert.That(_leaseService.ResolveUploadAttemptCallCount, Is.EqualTo(1));
            Assert.That(_fileStorage.UploadCallCount, Is.EqualTo(0));
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Handle_WhenIdempotentReplayMatches_ShouldReturnExistingAttachmentWithIsReplayTrueWithoutUploadingOrReconciling(
        bool publiclyVisible)
    {
        var payload = CreatePngPayload(128, 96);
        var existing = Attachment.Create(
            "Finding",
            _finding.Id,
            FileType.Photo,
            DocumentKind.FindingPhoto,
            $"findings/{_finding.Id:N}/saved.bin",
            "canopy.png",
            "image/png",
            payload.Length,
            _ownerId,
            ActorType.User,
            FixedNow.AddMinutes(-5));
        _attachmentRepo.Attachments.Add(existing);

        _leaseService.NextAcquireResult = Result.Success(new UploadLeaseResult(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            existing.FileUrl,
            IsReplayPending: true,
            FixedNow.AddMinutes(25)));
        _leaseService.NextVerifyReplayResult = Result.Success(existing.Id);

        var streamSource = new StubPhotoUploadStreamSource(payload, "canopy.png", "image/png", publiclyVisible, startPosition: 7);
        var handler = CreateHandler();

        var result = await handler.Handle(
            new UploadFindingPhotoCommand(_orchard.Id, _finding.Id, streamSource, "idem-replay"),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.IsIdempotentReplay, Is.True);
            Assert.That(result.Value.Attachment.Id, Is.EqualTo(existing.Id));
            Assert.That(result.Value.Attachment.FindingId, Is.EqualTo(_finding.Id));
            Assert.That(result.Value.Attachment.Width, Is.EqualTo(128));
            Assert.That(result.Value.Attachment.Height, Is.EqualTo(96));
            Assert.That(_leaseService.VerifyIdempotentReplayCallCount, Is.EqualTo(1));
            Assert.That(_leaseService.ReconcileActualSizeCallCount, Is.EqualTo(0));
            Assert.That(_imageValidator.ValidateCallCount, Is.EqualTo(0));
            Assert.That(_fileStorage.UploadCallCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task Handle_WhenIdempotentReplayHashMismatches_ShouldReturn422Mismatch()
    {
        var payload = CreatePngPayload(64, 64);
        _leaseService.NextAcquireResult = Result.Success(new UploadLeaseResult(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            $"findings/{_finding.Id:N}/saved.bin",
            IsReplayPending: true,
            FixedNow.AddMinutes(25)));
        _leaseService.NextVerifyReplayResult = Result.Failure<Guid>(CareTaskErrors.PhotoAttachment.IdempotencyKeyPayloadMismatch);

        var streamSource = new StubPhotoUploadStreamSource(payload, "mismatch.png", "image/png");
        var handler = CreateHandler();

        var result = await handler.Handle(
            new UploadFindingPhotoCommand(_orchard.Id, _finding.Id, streamSource, "idem-mismatch"),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.PhotoAttachment.IdempotencyKeyPayloadMismatch.Code));
            Assert.That(_fileStorage.UploadCallCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task Handle_WhenImageValidatorRejects_ShouldReleaseLeaseAndNotUploadBlob()
    {
        _imageValidator.NextResult = Result.Failure<ImageValidationResult>(CareTaskErrors.PhotoAttachment.DimensionsExceeded);
        var streamSource = new StubPhotoUploadStreamSource(CreatePngPayload(64, 64), "wide.png", "image/png");
        var handler = CreateHandler();

        var result = await handler.Handle(
            new UploadFindingPhotoCommand(_orchard.Id, _finding.Id, streamSource),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.PhotoAttachment.DimensionsExceeded.Code));
            Assert.That(_leaseService.FailOrReleaseLeaseCallCount, Is.EqualTo(1));
            Assert.That(_fileStorage.UploadCallCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task Handle_WhenStorageUploadThrowsIoException_ShouldTerminateWriterReleaseLeaseAndReturn503()
    {
        _fileStorage.UploadException = new IOException("Disk full");
        var streamSource = new StubPhotoUploadStreamSource(CreatePngPayload(64, 64), "leaf.png", "image/png");
        var handler = CreateHandler();

        var result = await handler.Handle(
            new UploadFindingPhotoCommand(_orchard.Id, _finding.Id, streamSource),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(StorageErrors.BlobUnavailable.Code));
            Assert.That(_fileStorage.TerminateAndFenceCallCount, Is.EqualTo(1));
            Assert.That(_leaseService.FailOrReleaseLeaseCallCount, Is.EqualTo(1));
            Assert.That(_leaseService.LastTerminalStatus, Is.EqualTo(UploadReservationStatus.Cancelled));
        });
    }

    [Test]
    public async Task Handle_WhenFinalizeFailsWithCommitAmbiguous_ShouldReturn503WithoutDeletingBlob()
    {
        _leaseService.FinalizeException = new StubTransientDbException("Commit interrupted");
        _leaseService.NextResolveOrRetryFinalizeResult = Result.Failure<FinalizeUploadResult>(StorageErrors.CommitAmbiguous);

        var streamSource = new StubPhotoUploadStreamSource(CreatePngPayload(64, 64), "leaf.png", "image/png");
        var handler = CreateHandler();

        var result = await handler.Handle(
            new UploadFindingPhotoCommand(_orchard.Id, _finding.Id, streamSource, "idem-ambig"),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(StorageErrors.CommitAmbiguous.Code));
            Assert.That(_leaseService.ResolveOrRetryFinalizeCallCount, Is.EqualTo(1));
            Assert.That(_fileStorage.DeleteIfExistsCallCount, Is.EqualTo(0), "Must not delete blob on CommitAmbiguous");
        });
    }

    [Test]
    public async Task Handle_WhenFinalizeFailsDefinitivelyWithTooManyPhotos_ShouldDeleteUploadedBlobAndFail()
    {
        _leaseService.NextFinalizeResult = Result.Failure<FinalizeUploadResult>(FindingErrors.TooManyPhotos);

        var streamSource = new StubPhotoUploadStreamSource(CreatePngPayload(64, 64), "leaf.png", "image/png");
        var handler = CreateHandler();

        var result = await handler.Handle(
            new UploadFindingPhotoCommand(_orchard.Id, _finding.Id, streamSource, "idem-cap"),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(FindingErrors.TooManyPhotos.Code));
            Assert.That(_fileStorage.DeleteIfExistsCallCount, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task Handle_WhenValidUpload_ShouldNormalizeFileNameValidateUploadFinalizeAndReturnDto()
    {
        var payload = CreatePngPayload(80, 60);
        _imageValidator.NextResult = Result.Success(new ImageValidationResult(80, 60, "image/png", payload.Length));
        var expectedAttachmentId = Guid.NewGuid();
        _leaseService.NextFinalizeResult = Result.Success(
            new FinalizeUploadResult(expectedAttachmentId, $"findings/{_finding.Id:N}/ok.bin", payload.Length));

        var streamSource = new StubPhotoUploadStreamSource(payload, "../../folder/canopy.png", "image/png");
        var handler = CreateHandler();

        var result = await handler.Handle(
            new UploadFindingPhotoCommand(_orchard.Id, _finding.Id, streamSource, "idem-ok"),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.IsIdempotentReplay, Is.False);
            Assert.That(result.Value.Attachment.Id, Is.EqualTo(expectedAttachmentId));
            Assert.That(result.Value.Attachment.FindingId, Is.EqualTo(_finding.Id));
            Assert.That(result.Value.Attachment.FileName, Is.EqualTo("canopy.png"));
            Assert.That(result.Value.Attachment.FileSize, Is.EqualTo(payload.Length));
            Assert.That(result.Value.Attachment.ContentType, Is.EqualTo("image/png"));
            Assert.That(result.Value.Attachment.Width, Is.EqualTo(80));
            Assert.That(result.Value.Attachment.Height, Is.EqualTo(60));
            Assert.That(result.Value.Attachment.UploadedAt, Is.EqualTo(FixedNow));
            Assert.That(_leaseService.LastNormalizedFileName, Is.EqualTo("canopy.png"));
            Assert.That(_fileStorage.UploadCallCount, Is.EqualTo(1));
            Assert.That(_fileStorage.DeleteIfExistsCallCount, Is.EqualTo(0));
            Assert.That(_concurrencyGate.LastPermit!.IsDisposed, Is.True);
        });
    }

    private static Polygon CreatePolygon(double x1, double y1, double x2, double y2) =>
        GeometryFactory.CreatePolygon([
            new Coordinate(x1, y1),
            new Coordinate(x2, y1),
            new Coordinate(x2, y2),
            new Coordinate(x1, y2),
            new Coordinate(x1, y1)
        ]);

    private static byte[] CreateJpegPayload(int length)
    {
        var bytes = new byte[length];
        bytes[0] = 0xFF;
        bytes[1] = 0xD8;
        bytes[2] = 0xFF;
        bytes[3] = 0xE0;
        bytes[6] = (byte)'J';
        bytes[7] = (byte)'F';
        bytes[8] = (byte)'I';
        bytes[9] = (byte)'F';
        return bytes;
    }

    private static byte[] CreatePngPayload(int width, int height)
    {
        var bytes = new byte[128];
        byte[] sig = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        Array.Copy(sig, bytes, sig.Length);
        bytes[12] = (byte)'I';
        bytes[13] = (byte)'H';
        bytes[14] = (byte)'D';
        bytes[15] = (byte)'R';
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(16, 4), width);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(20, 4), height);
        return bytes;
    }

    private static string ComputeSha256Hex(byte[] payload) =>
        Convert.ToHexStringLower(SHA256.HashData(payload));

    private sealed class StubTransientDbException(string message) : DbException(message);

    private sealed class InMemoryFindingRepository : IFindingRepository
    {
        public List<Finding> Findings { get; } = [];

        public Task<Finding?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult(Findings.FirstOrDefault(f => f.Id == id));

        public Task<Finding?> GetWithObservationsByIdAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult(Findings.FirstOrDefault(f => f.Id == id));

        public Task AddAsync(Finding finding, CancellationToken ct = default)
        {
            Findings.Add(finding);
            return Task.CompletedTask;
        }

        public void TouchRowVersion(Finding finding, byte[] expectedRowVersion)
        {
        }
    }

    private sealed class InMemoryAttachmentRepository : IAttachmentRepository
    {
        public List<Attachment> Attachments { get; } = [];

        public Task AddAsync(Attachment attachment, CancellationToken ct = default)
        {
            Attachments.Add(attachment);
            return Task.CompletedTask;
        }

        public Task<Attachment?> GetByIdAndTaskIdAsync(Guid id, Guid taskId, CancellationToken ct = default) =>
            Task.FromResult(Attachments.FirstOrDefault(a => a.Id == id && a.EntityType == "CareTask" && a.EntityId == taskId));

        public Task<IReadOnlyList<Attachment>> GetByIdsAndTaskIdAsync(IEnumerable<Guid> ids, Guid taskId, CancellationToken ct = default)
        {
            var idSet = ids.ToHashSet();
            return Task.FromResult<IReadOnlyList<Attachment>>(
                Attachments.Where(a => a.EntityType == "CareTask" && a.EntityId == taskId && idSet.Contains(a.Id)).ToList());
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

    private sealed class StubPhotoUploadStreamSource(
        byte[] payload, string fileName, string contentType, bool publiclyVisible = false, int startPosition = 0) : IPhotoUploadStreamSource
    {
        public int ReadPrefixCallCount { get; private set; }
        public int BufferAndHashCallCount { get; private set; }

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
            var ms = new MemoryStream(payload, 0, payload.Length, writable: false, publiclyVisible) { Position = startPosition };
            return Task.FromResult(Result.Success(
                new BufferedPhotoStream(ms, payload.LongLength, ComputeSha256Hex(payload), fileName, contentType)));
        }
    }

    private sealed class StubIngressUploadConcurrencyGate : IIngressUploadConcurrencyGate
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

    private sealed class StubImageValidator : IImageValidator
    {
        public int ValidateCallCount { get; private set; }
        public Result<ImageValidationResult>? NextResult { get; set; }

        public Task<Result<ImageValidationResult>> ValidateAsync(Stream imageStream, string declaredContentType, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            ValidateCallCount++;
            return Task.FromResult(NextResult ?? Result.Success(new ImageValidationResult(64, 64, declaredContentType, (int)imageStream.Length)));
        }
    }

    private sealed class StubFileStorage : IFileStorage
    {
        public int UploadCallCount { get; private set; }
        public int DeleteIfExistsCallCount { get; private set; }
        public int TerminateAndFenceCallCount { get; private set; }
        public Exception? UploadException { get; set; }

        public Task<string> UploadAsync(Stream content, string storageKey, string contentType, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            UploadCallCount++;
            if (UploadException is not null)
            {
                throw UploadException;
            }

            return Task.FromResult(storageKey);
        }

        public Task<Stream> OpenReadAsync(string storageKey, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<bool> ExistsAsync(string storageKey, CancellationToken ct = default) =>
            Task.FromResult(false);

        public Task<bool> DeleteIfExistsAsync(string storageKey, CancellationToken ct = default)
        {
            DeleteIfExistsCallCount++;
            return Task.FromResult(true);
        }

        public Task<StorageTerminationResult> TerminateAndFenceWriterAsync(string storageKey, Guid attemptKey, CancellationToken ct = default)
        {
            TerminateAndFenceCallCount++;
            return Task.FromResult(StorageTerminationResult.ConfirmedTerminated);
        }
    }

    private sealed class StubFindingPhotoUploadLeaseService(DateTimeOffset now) : IFindingPhotoUploadLeaseService
    {
        public int AcquireLeaseCallCount { get; private set; }
        public int ReconcileActualSizeCallCount { get; private set; }
        public int FinalizeUploadCallCount { get; private set; }
        public int FailOrReleaseLeaseCallCount { get; private set; }
        public int ResolveUploadAttemptCallCount { get; private set; }
        public int ResolveOrRetryFinalizeCallCount { get; private set; }
        public int VerifyIdempotentReplayCallCount { get; private set; }

        public UploadReservationStatus? LastTerminalStatus { get; private set; }
        public string? LastNormalizedFileName { get; private set; }

        public Exception? AcquireException { get; set; }
        public Exception? FinalizeException { get; set; }
        public Result<UploadLeaseResult>? NextAcquireResult { get; set; }
        public Result? NextReconcileResult { get; set; }
        public Result<FinalizeUploadResult>? NextFinalizeResult { get; set; }
        public Result<UploadAttemptResolution>? NextResolveAttemptResult { get; set; }
        public Result<FinalizeUploadResult>? NextResolveOrRetryFinalizeResult { get; set; }
        public Result<Guid>? NextVerifyReplayResult { get; set; }

        public Task<Result<UploadLeaseResult>> AcquireLeaseAsync(
            Guid orchardId,
            Guid findingId,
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

            return Task.FromResult(NextAcquireResult ?? Result.Success(new UploadLeaseResult(
                Guid.NewGuid(),
                Guid.NewGuid(),
                attemptKey,
                $"findings/{findingId:N}/{attemptKey:N}/{Guid.NewGuid():N}.bin",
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
            return Task.FromResult(NextReconcileResult ?? Result.Success());
        }

        public Task<Result<FinalizeUploadResult>> FinalizeUploadAsync(
            Guid reservationId,
            Guid leaseToken,
            Guid findingId,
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
            LastNormalizedFileName = fileName;
            if (FinalizeException is not null)
            {
                throw FinalizeException;
            }

            return Task.FromResult(NextFinalizeResult ?? Result.Success(
                new FinalizeUploadResult(Guid.NewGuid(), $"findings/{findingId:N}/{attemptKey:N}/photo.bin", fileSize)));
        }

        public Task<bool> FailOrReleaseLeaseAsync(
            Guid reservationId,
            Guid leaseToken,
            Guid findingId,
            UploadReservationStatus terminalStatus = UploadReservationStatus.Cancelled,
            CancellationToken ct = default)
        {
            FailOrReleaseLeaseCallCount++;
            LastTerminalStatus = terminalStatus;
            return Task.FromResult(true);
        }

        public Task<Result<UploadAttemptResolution>> ResolveUploadAttemptAsync(
            Guid findingId,
            Guid ownerId,
            Guid attemptKey,
            string? idempotencyKey,
            CancellationToken ct = default)
        {
            ResolveUploadAttemptCallCount++;
            return Task.FromResult(NextResolveAttemptResult ?? Result.Failure<UploadAttemptResolution>(StorageErrors.DatabaseUnavailable));
        }

        public Task<Result<FinalizeUploadResult>> ResolveOrRetryFinalizeAsync(
            Guid reservationId,
            Guid leaseToken,
            Guid findingId,
            Guid ownerId,
            Guid attemptKey,
            string sha256Hex,
            long fileSize,
            string fileName,
            string contentType,
            CancellationToken ct = default)
        {
            ResolveOrRetryFinalizeCallCount++;
            return Task.FromResult(NextResolveOrRetryFinalizeResult ?? Result.Failure<FinalizeUploadResult>(StorageErrors.CommitAmbiguous));
        }

        public Task<Result<Guid>> VerifyIdempotentReplayAsync(
            Guid findingId,
            Guid ownerId,
            string idempotencyKey,
            string sha256Hex,
            CancellationToken ct = default)
        {
            VerifyIdempotentReplayCallCount++;
            return Task.FromResult(NextVerifyReplayResult ?? Result.Failure<Guid>(CareTaskErrors.PhotoAttachment.InvalidAttachment));
        }
    }
}

[TestFixture]
public sealed class GetFindingPhotoQueryHandlerTests
{
    private static readonly GeometryFactory GeometryFactory = new(new PrecisionModel(), 4326);
    private static readonly DateOnly Today = new(2026, 11, 26);
    private static readonly DateTimeOffset FixedNow = new(2026, 11, 26, 10, 0, 0, TimeSpan.FromHours(7));

    private FakeMemberOrchardRepository _orchardRepo = null!;
    private InMemoryFindingRepository _findingRepo = null!;
    private InMemoryAttachmentRepository _attachmentRepo = null!;
    private StubReadFileStorage _fileStorage = null!;
    private FakeCurrentUser _currentUser = null!;

    private Guid _ownerId;
    private Guid _photoId;
    private MemberOrchard _orchard = null!;
    private MemberOrchard _foreignOrchard = null!;
    private Zone _zone = null!;
    private Zone _foreignZone = null!;
    private Finding _finding = null!;
    private Attachment _validAttachment = null!;

    [SetUp]
    public void SetUp()
    {
        _ownerId = Guid.NewGuid();
        _currentUser = new FakeCurrentUser(_ownerId);

        _orchardRepo = new FakeMemberOrchardRepository();
        _findingRepo = new InMemoryFindingRepository();
        _attachmentRepo = new InMemoryAttachmentRepository();
        _fileStorage = new StubReadFileStorage();

        _orchard = MemberOrchard.Create("Orchard Main", "Ben Tre", ownerId: _ownerId);
        _orchardRepo.Orchards.Add(_orchard);

        _foreignOrchard = MemberOrchard.Create("Orchard Foreign", "Tien Giang", ownerId: Guid.NewGuid());
        _orchardRepo.Orchards.Add(_foreignOrchard);

        _zone = Zone.Create(_orchard.Id, "Zone A", CreatePolygon(106.0, 10.0, 106.1, 10.1));
        _foreignZone = Zone.Create(_foreignOrchard.Id, "Zone B", CreatePolygon(106.2, 10.2, 106.3, 10.3));

        _finding = Finding.Create(
            _orchard.Id,
            Today.AddDays(-1),
            InspectionScope.Zone,
            "Root rot suspected",
            affectedZoneId: _zone.Id,
            affectedZone: _zone).Value;
        _findingRepo.Findings.Add(_finding);

        _validAttachment = Attachment.Create(
            "Finding",
            _finding.Id,
            FileType.Photo,
            DocumentKind.FindingPhoto,
            $"findings/{_finding.Id:N}/sample.bin",
            "finding_photo.jpg",
            "image/jpeg",
            2048,
            _ownerId,
            ActorType.User,
            FixedNow);
        _photoId = _validAttachment.Id;
        _attachmentRepo.Attachments.Add(_validAttachment);
    }

    private GetFindingPhotoQueryHandler CreateHandler() =>
        new(
            new FakeOrchardQueries { OwnershipOrchards = _orchardRepo.Orchards },
            _findingRepo,
            _attachmentRepo,
            _fileStorage,
            _currentUser,
            NullLogger<GetFindingPhotoQueryHandler>.Instance);

    [Test]
    public void Validator_WhenIdentifiersEmpty_ShouldFailWithFindingValidationCodes()
    {
        var validator = new GetFindingPhotoQueryValidator();

        var orchardResult = validator.TestValidate(new GetFindingPhotoQuery(Guid.Empty, _finding.Id, _photoId));
        var findingResult = validator.TestValidate(new GetFindingPhotoQuery(_orchard.Id, Guid.Empty, _photoId));
        var photoResult = validator.TestValidate(new GetFindingPhotoQuery(_orchard.Id, _finding.Id, Guid.Empty));
        var validResult = validator.TestValidate(new GetFindingPhotoQuery(_orchard.Id, _finding.Id, _photoId));

        Assert.Multiple(() =>
        {
            orchardResult.ShouldHaveValidationErrorFor(x => x.OrchardId)
                .WithErrorCode(FindingValidationCodes.OrchardIdRequired);
            findingResult.ShouldHaveValidationErrorFor(x => x.FindingId)
                .WithErrorCode(FindingValidationCodes.FindingIdRequired);
            photoResult.ShouldHaveValidationErrorFor(x => x.PhotoId)
                .WithErrorCode(FindingValidationCodes.PhotoIdRequired);
            validResult.ShouldNotHaveAnyValidationErrors();
        });
    }

    [Test]
    public async Task Handle_WhenOrchardMissingOrForeign_ShouldReturn404WithoutStorageRead()
    {
        var handler = CreateHandler();

        var missing = await handler.Handle(new GetFindingPhotoQuery(Guid.NewGuid(), _finding.Id, _photoId), CancellationToken.None);
        var foreign = await handler.Handle(new GetFindingPhotoQuery(_foreignOrchard.Id, _finding.Id, _photoId), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(missing.IsFailure, Is.True);
            Assert.That(missing.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFoundCode));
            Assert.That(foreign.IsFailure, Is.True);
            Assert.That(foreign.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFoundCode));
            Assert.That(_fileStorage.OpenReadCallCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task Handle_WhenFindingMissingOrForeignOrchard_ShouldReturn404WithoutStorageRead()
    {
        var foreignFinding = Finding.Create(
            _foreignOrchard.Id,
            Today.AddDays(-1),
            InspectionScope.Zone,
            "Foreign finding",
            affectedZoneId: _foreignZone.Id,
            affectedZone: _foreignZone).Value;
        _findingRepo.Findings.Add(foreignFinding);

        var handler = CreateHandler();

        var missing = await handler.Handle(new GetFindingPhotoQuery(_orchard.Id, Guid.NewGuid(), _photoId), CancellationToken.None);
        var crossOrchard = await handler.Handle(new GetFindingPhotoQuery(_orchard.Id, foreignFinding.Id, _photoId), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(missing.IsFailure, Is.True);
            Assert.That(missing.Error.Code, Is.EqualTo(FindingErrors.NotFoundCode));
            Assert.That(crossOrchard.IsFailure, Is.True);
            Assert.That(crossOrchard.Error.Code, Is.EqualTo(FindingErrors.NotFoundCode));
            Assert.That(_fileStorage.OpenReadCallCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task Handle_WhenPhotoMissingOrWrongKindOrEntity_ShouldReturn404PhotoNotFoundWithoutStorageRead()
    {
        var wrongKindAttachment = Attachment.Create(
            "Finding",
            _finding.Id,
            FileType.Photo,
            DocumentKind.CompletionPhoto,
            $"findings/{_finding.Id:N}/wrong-kind.bin",
            "wrong.jpg",
            "image/jpeg",
            1024,
            _ownerId,
            ActorType.User,
            FixedNow);
        _attachmentRepo.Attachments.Add(wrongKindAttachment);

        var wrongEntityAttachment = Attachment.Create(
            "CareTask",
            _finding.Id,
            FileType.Photo,
            DocumentKind.FindingPhoto,
            $"findings/{_finding.Id:N}/wrong-entity.bin",
            "wrong2.jpg",
            "image/jpeg",
            1024,
            _ownerId,
            ActorType.User,
            FixedNow);
        _attachmentRepo.Attachments.Add(wrongEntityAttachment);

        var handler = CreateHandler();

        var missing = await handler.Handle(new GetFindingPhotoQuery(_orchard.Id, _finding.Id, Guid.NewGuid()), CancellationToken.None);
        var wrongKind = await handler.Handle(new GetFindingPhotoQuery(_orchard.Id, _finding.Id, wrongKindAttachment.Id), CancellationToken.None);
        var wrongEntity = await handler.Handle(new GetFindingPhotoQuery(_orchard.Id, _finding.Id, wrongEntityAttachment.Id), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(missing.IsFailure, Is.True);
            Assert.That(missing.Error.Code, Is.EqualTo(FindingErrors.PhotoNotFoundCode));
            Assert.That(wrongKind.IsFailure, Is.True);
            Assert.That(wrongKind.Error.Code, Is.EqualTo(FindingErrors.PhotoNotFoundCode));
            Assert.That(wrongEntity.IsFailure, Is.True);
            Assert.That(wrongEntity.Error.Code, Is.EqualTo(FindingErrors.PhotoNotFoundCode));
            Assert.That(_fileStorage.OpenReadCallCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task Handle_WhenPhysicalBlobMissing_ShouldReturn404FindingPhotoNotFound()
    {
        _fileStorage.NextException = new FileNotFoundException("Blob missing");
        var handler = CreateHandler();

        var result = await handler.Handle(new GetFindingPhotoQuery(_orchard.Id, _finding.Id, _photoId), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(FindingErrors.PhotoNotFoundCode));
        });
    }

    [Test]
    public async Task Handle_WhenStorageThrowsIoException_ShouldReturn503BlobUnavailable()
    {
        _fileStorage.NextException = new IOException("Storage unreachable");
        var handler = CreateHandler();

        var result = await handler.Handle(new GetFindingPhotoQuery(_orchard.Id, _finding.Id, _photoId), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(StorageErrors.BlobUnavailable.Code));
        });
    }

    [Test]
    public async Task Handle_WhenPhotoExists_ShouldReturnOpenStreamAndMetadata()
    {
        var payload = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10 };
        var stream = new TrackableMemoryStream(payload);
        _fileStorage.NextStream = stream;
        var handler = CreateHandler();

        var result = await handler.Handle(new GetFindingPhotoQuery(_orchard.Id, _finding.Id, _photoId), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.ContentType, Is.EqualTo("image/jpeg"));
            Assert.That(result.Value.FileName, Is.EqualTo("finding_photo.jpg"));
            Assert.That(result.Value.FileSize, Is.EqualTo(2048));
            Assert.That(stream.IsDisposed, Is.False);
        });

        await result.Value.ContentStream.DisposeAsync();
    }

    [Test]
    public async Task Handle_WhenCancelledAfterOpeningStream_ShouldDisposeOpenedStream()
    {
        var stream = new TrackableMemoryStream([1, 2, 3, 4]);
        using var cts = new CancellationTokenSource();
        _fileStorage.NextStream = stream;
        _fileStorage.OnOpenRead = () => cts.Cancel();
        var handler = CreateHandler();

        Assert.That(
            async () => await handler.Handle(new GetFindingPhotoQuery(_orchard.Id, _finding.Id, _photoId), cts.Token),
            Throws.InstanceOf<OperationCanceledException>());

        Assert.That(stream.IsDisposed, Is.True);
    }

    private static Polygon CreatePolygon(double x1, double y1, double x2, double y2) =>
        GeometryFactory.CreatePolygon([
            new Coordinate(x1, y1),
            new Coordinate(x2, y1),
            new Coordinate(x2, y2),
            new Coordinate(x1, y2),
            new Coordinate(x1, y1)
        ]);

    private sealed class InMemoryFindingRepository : IFindingRepository
    {
        public List<Finding> Findings { get; } = [];

        public Task<Finding?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult(Findings.FirstOrDefault(f => f.Id == id));

        public Task<Finding?> GetWithObservationsByIdAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult(Findings.FirstOrDefault(f => f.Id == id));

        public Task AddAsync(Finding finding, CancellationToken ct = default)
        {
            Findings.Add(finding);
            return Task.CompletedTask;
        }

        public void TouchRowVersion(Finding finding, byte[] expectedRowVersion)
        {
        }
    }

    private sealed class InMemoryAttachmentRepository : IAttachmentRepository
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

    private sealed class TrackableMemoryStream(byte[] buffer) : MemoryStream(buffer)
    {
        public bool IsDisposed { get; private set; }

        protected override void Dispose(bool disposing)
        {
            IsDisposed = true;
            base.Dispose(disposing);
        }
    }

    private sealed class StubReadFileStorage : IFileStorage
    {
        public int OpenReadCallCount { get; private set; }
        public Stream? NextStream { get; set; }
        public Exception? NextException { get; set; }
        public Action? OnOpenRead { get; set; }

        public Task<string> UploadAsync(Stream content, string storageKey, string contentType, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<Stream> OpenReadAsync(string storageKey, CancellationToken ct = default)
        {
            OpenReadCallCount++;
            OnOpenRead?.Invoke();
            if (NextException is not null)
            {
                throw NextException;
            }

            return Task.FromResult(NextStream ?? new MemoryStream());
        }

        public Task<bool> ExistsAsync(string storageKey, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<bool> DeleteIfExistsAsync(string storageKey, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<StorageTerminationResult> TerminateAndFenceWriterAsync(string storageKey, Guid attemptKey, CancellationToken ct = default) =>
            throw new NotSupportedException();
    }
}
