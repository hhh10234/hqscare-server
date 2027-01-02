using FluentValidation.TestHelper;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.CareTasks.Queries.GetCareTaskPhoto;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using Microsoft.Extensions.Logging;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.CareTasks.Queries;

/// <summary>
/// Unit tests for Package 5A Private Photo Streaming GET:
/// Validates <see cref="GetCareTaskPhotoQueryValidator"/> and <see cref="GetCareTaskPhotoQueryHandler"/>.
/// Traceability: SPEC §2 SEC-01..03, §3.2 PHOTO-04..06, §3.3 ERR-26, ERR-31; HOW §4.2; Report 5.1 UT-PHR-001..007.
/// Status: Authored Test-First; Compile/Runtime/Execution is UNVERIFIED prior to G5A-D implementation.
/// </summary>
[TestFixture]
public sealed class GetCareTaskPhotoQueryHandlerTests
{
    private FakeCareTaskRepository _careTaskRepo = null!;
    private FakeMemberOrchardRepository _orchardRepo = null!;
    private FakeAttachmentRepository _attachmentRepo = null!;
    private FakeFileStorage _fileStorage = null!;
    private TestLogger<GetCareTaskPhotoQueryHandler> _logger = null!;
    private TestCurrentUser _currentUser = null!;

    private Guid _ownerId;
    private Guid _taskId;
    private Guid _photoId;
    private MemberOrchard _orchard = null!;
    private CareTask _task = null!;
    private Attachment _validAttachment = null!;

    [SetUp]
    public void SetUp()
    {
        _ownerId = Guid.NewGuid();
        _taskId = Guid.NewGuid();
        _photoId = Guid.NewGuid();

        _currentUser = new TestCurrentUser(_ownerId);
        _careTaskRepo = new FakeCareTaskRepository();
        _orchardRepo = new FakeMemberOrchardRepository();
        _attachmentRepo = new FakeAttachmentRepository();
        _fileStorage = new FakeFileStorage();
        _logger = new TestLogger<GetCareTaskPhotoQueryHandler>();

        _orchard = MemberOrchard.Create("Orchard Test", "Ben Tre");
        _orchard.AssignOwner(_ownerId);
        _orchardRepo.Orchards.Add(_orchard);

        _task = CreateScheduledCareTask(_taskId, _orchard.Id);
        _careTaskRepo.Tasks.Add(_task);

        _validAttachment = Attachment.Create(
            entityType: "CareTask",
            entityId: _taskId,
            fileType: FileType.Photo,
            documentKind: DocumentKind.CompletionPhoto,
            fileUrl: $"care-tasks/{_taskId}/{_photoId}.jpg",
            fileName: "completion_photo.jpg",
            contentType: "image/jpeg",
            fileSize: 2048,
            uploadedBy: _ownerId,
            actorType: ActorType.User,
            uploadedAt: DateTimeOffset.UtcNow);

        // Reflect designated PhotoId onto the attachment instance
        typeof(Attachment).BaseType!
            .GetProperty(nameof(Attachment.Id))!
            .SetValue(_validAttachment, _photoId);

        _attachmentRepo.Attachments.Add(_validAttachment);
    }

    private GetCareTaskPhotoQueryHandler CreateHandler() =>
        new(
            _careTaskRepo,
            new FakeOrchardQueries { OwnershipOrchards = _orchardRepo.Orchards },
            _attachmentRepo,
            _fileStorage,
            _currentUser,
            _logger);

    #region UT-PHR-001: Query Validator Rejections & Success (ADR-016)

    [Test]
    public void UT_PHR_001_Validator_WhenTaskIdIsEmpty_ShouldFailWithTaskIdRequired()
    {
        var validator = new GetCareTaskPhotoQueryValidator();
        var query = new GetCareTaskPhotoQuery(Guid.Empty, Guid.NewGuid());

        var result = validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.TaskId)
            .WithErrorCode(CareTaskValidationCodes.TaskIdRequired);
    }

    [Test]
    public void UT_PHR_001_Validator_WhenPhotoIdIsEmpty_ShouldFailWithPhotoIdRequired()
    {
        var validator = new GetCareTaskPhotoQueryValidator();
        var query = new GetCareTaskPhotoQuery(Guid.NewGuid(), Guid.Empty);

        var result = validator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.PhotoId)
            .WithErrorCode(CareTaskValidationCodes.PhotoIdRequired);
    }

    [Test]
    public void UT_PHR_001_Validator_WhenIdentifiersAreValid_ShouldPassValidation()
    {
        var validator = new GetCareTaskPhotoQueryValidator();
        var query = new GetCareTaskPhotoQuery(Guid.NewGuid(), Guid.NewGuid());

        var result = validator.TestValidate(query);

        result.ShouldNotHaveAnyValidationErrors();
    }

    #endregion

    #region UT-PHR-002: Task Tenancy & Masked IDOR Rejections (SEC-02, SEC-03, ADR-014)

    [Test]
    public async Task UT_PHR_002_Handler_WhenTaskNotFound_ShouldReturn404MaskedAndZeroStorageReads()
    {
        var handler = CreateHandler();
        var missingTaskId = Guid.NewGuid();
        var query = new GetCareTaskPhotoQuery(missingTaskId, _photoId);

        var result = await handler.Handle(query, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.NotFoundCode));
            Assert.That(_fileStorage.OpenReadCallCount, Is.EqualTo(0), "Zero storage reads allowed on task lookup failure");
        });
    }

    [Test]
    public async Task UT_PHR_002_Handler_WhenTaskBelongsToForeignOwner_ShouldReturn404MaskedAndZeroStorageReads()
    {
        var foreignOwnerId = Guid.NewGuid();
        var foreignOrchard = MemberOrchard.Create("Foreign Orchard", "Tien Giang");
        foreignOrchard.AssignOwner(foreignOwnerId);
        _orchardRepo.Orchards.Clear();
        _orchardRepo.Orchards.Add(foreignOrchard);

        var foreignTask = CreateScheduledCareTask(_taskId, foreignOrchard.Id);
        _careTaskRepo.Tasks.Clear();
        _careTaskRepo.Tasks.Add(foreignTask);

        var handler = CreateHandler();
        var query = new GetCareTaskPhotoQuery(_taskId, _photoId);

        var result = await handler.Handle(query, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.NotFoundCode), "IDOR must be masked with 404 NotFound");
            Assert.That(_fileStorage.OpenReadCallCount, Is.EqualTo(0), "Zero storage reads allowed on foreign owner violation");
        });
    }

    #endregion

    #region UT-PHR-003: PhotoId Not Found in Task Scope (PHOTO-05, ERR-31)

    [Test]
    public async Task UT_PHR_003_Handler_WhenPhotoIdNotFoundInTaskScope_ShouldReturn404MaskedAndZeroStorageReads()
    {
        var handler = CreateHandler();
        var missingPhotoId = Guid.NewGuid();
        var query = new GetCareTaskPhotoQuery(_taskId, missingPhotoId);

        var result = await handler.Handle(query, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.NotFoundCode));
            Assert.That(_fileStorage.OpenReadCallCount, Is.EqualTo(0), "Zero storage reads allowed when photo does not exist in task scope");
        });
    }

    #endregion

    #region UT-PHR-004: Five Independent Metadata Invariants (PHOTO-05, ERR-31)

    [Test]
    public async Task UT_PHR_004_Handler_WhenEntityTypeIsNotCareTask_ShouldReturn404Masked()
    {
        var invalidAttachment = Attachment.Create(
            entityType: "CropSeason",
            entityId: _taskId,
            fileType: FileType.Photo,
            documentKind: DocumentKind.CompletionPhoto,
            fileUrl: $"crop-seasons/{_taskId}/{_photoId}.jpg",
            fileName: "photo.jpg",
            contentType: "image/jpeg",
            fileSize: 1024,
            uploadedBy: _ownerId,
            actorType: ActorType.User,
            uploadedAt: DateTimeOffset.UtcNow);

        typeof(Attachment).BaseType!.GetProperty(nameof(Attachment.Id))!.SetValue(invalidAttachment, _photoId);
        _attachmentRepo.Attachments.Clear();
        _attachmentRepo.Attachments.Add(invalidAttachment);

        var handler = CreateHandler();
        var query = new GetCareTaskPhotoQuery(_taskId, _photoId);

        var result = await handler.Handle(query, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.NotFoundCode));
            Assert.That(_fileStorage.OpenReadCallCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task UT_PHR_004_Handler_WhenEntityIdDoesNotMatchTaskId_ShouldReturn404Masked()
    {
        var differentTaskId = Guid.NewGuid();
        var invalidAttachment = Attachment.Create(
            entityType: "CareTask",
            entityId: differentTaskId,
            fileType: FileType.Photo,
            documentKind: DocumentKind.CompletionPhoto,
            fileUrl: $"care-tasks/{differentTaskId}/{_photoId}.jpg",
            fileName: "photo.jpg",
            contentType: "image/jpeg",
            fileSize: 1024,
            uploadedBy: _ownerId,
            actorType: ActorType.User,
            uploadedAt: DateTimeOffset.UtcNow);

        typeof(Attachment).BaseType!.GetProperty(nameof(Attachment.Id))!.SetValue(invalidAttachment, _photoId);
        _attachmentRepo.Attachments.Clear();
        _attachmentRepo.Attachments.Add(invalidAttachment);
        _attachmentRepo.BypassTaskIdFilter = true;

        var handler = CreateHandler();
        var query = new GetCareTaskPhotoQuery(_taskId, _photoId);

        var result = await handler.Handle(query, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.NotFoundCode));
            Assert.That(_fileStorage.OpenReadCallCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task UT_PHR_004_Handler_WhenFileTypeIsNotPhoto_ShouldReturn404Masked()
    {
        var invalidAttachment = Attachment.Create(
            entityType: "CareTask",
            entityId: _taskId,
            fileType: FileType.Document,
            documentKind: DocumentKind.CompletionPhoto,
            fileUrl: $"care-tasks/{_taskId}/{_photoId}.pdf",
            fileName: "document.pdf",
            contentType: "application/pdf",
            fileSize: 1024,
            uploadedBy: _ownerId,
            actorType: ActorType.User,
            uploadedAt: DateTimeOffset.UtcNow);

        typeof(Attachment).BaseType!.GetProperty(nameof(Attachment.Id))!.SetValue(invalidAttachment, _photoId);
        _attachmentRepo.Attachments.Clear();
        _attachmentRepo.Attachments.Add(invalidAttachment);

        var handler = CreateHandler();
        var query = new GetCareTaskPhotoQuery(_taskId, _photoId);

        var result = await handler.Handle(query, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.NotFoundCode));
            Assert.That(_fileStorage.OpenReadCallCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task UT_PHR_004_Handler_WhenDocumentKindIsNotCompletionPhoto_ShouldReturn404Masked()
    {
        var invalidAttachment = Attachment.Create(
            entityType: "CareTask",
            entityId: _taskId,
            fileType: FileType.Photo,
            documentKind: DocumentKind.FindingPhoto,
            fileUrl: $"care-tasks/{_taskId}/{_photoId}.jpg",
            fileName: "finding.jpg",
            contentType: "image/jpeg",
            fileSize: 1024,
            uploadedBy: _ownerId,
            actorType: ActorType.User,
            uploadedAt: DateTimeOffset.UtcNow);

        typeof(Attachment).BaseType!.GetProperty(nameof(Attachment.Id))!.SetValue(invalidAttachment, _photoId);
        _attachmentRepo.Attachments.Clear();
        _attachmentRepo.Attachments.Add(invalidAttachment);

        var handler = CreateHandler();
        var query = new GetCareTaskPhotoQuery(_taskId, _photoId);

        var result = await handler.Handle(query, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.NotFoundCode));
            Assert.That(_fileStorage.OpenReadCallCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task UT_PHR_004_Handler_WhenActorTypeIsNotUser_ShouldReturn404Masked()
    {
        var invalidAttachment = Attachment.Create(
            entityType: "CareTask",
            entityId: _taskId,
            fileType: FileType.Photo,
            documentKind: DocumentKind.CompletionPhoto,
            fileUrl: $"care-tasks/{_taskId}/{_photoId}.jpg",
            fileName: "photo.jpg",
            contentType: "image/jpeg",
            fileSize: 1024,
            uploadedBy: _ownerId,
            actorType: ActorType.BackgroundJob,
            uploadedAt: DateTimeOffset.UtcNow);

        typeof(Attachment).BaseType!.GetProperty(nameof(Attachment.Id))!.SetValue(invalidAttachment, _photoId);
        _attachmentRepo.Attachments.Clear();
        _attachmentRepo.Attachments.Add(invalidAttachment);

        var handler = CreateHandler();
        var query = new GetCareTaskPhotoQuery(_taskId, _photoId);

        var result = await handler.Handle(query, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.NotFoundCode));
            Assert.That(_fileStorage.OpenReadCallCount, Is.EqualTo(0));
        });
    }

    #endregion

    #region UT-PHR-005 & UT-PHR-006: Storage Exception Discrimination (ERR-26, ERR-31, R3)

    [Test]
    public async Task UT_PHR_005_Handler_WhenStorageThrowsFileNotFoundException_ShouldMapTo404NotFoundAndLogWarning()
    {
        const string missingPathSentinel = "/var/storage/internal/blobs/missing_sentinel.jpg";
        _fileStorage.OpenReadHandler = (_, _) =>
            throw new FileNotFoundException($"Physical blob missing from storage at {missingPathSentinel}", missingPathSentinel);

        var handler = CreateHandler();
        var query = new GetCareTaskPhotoQuery(_taskId, _photoId);

        var result = await handler.Handle(query, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.NotFoundCode));
            Assert.That(_fileStorage.OpenReadCallCount, Is.EqualTo(1));

            var warningEntry = _logger.Entries.FirstOrDefault(e => e.LogLevel == LogLevel.Warning);
            Assert.That(warningEntry, Is.Not.Null, "Missing blob must be logged as Warning");
            Assert.That(warningEntry!.Message, Does.Contain(_taskId.ToString()));
            Assert.That(warningEntry.Message, Does.Contain(_photoId.ToString()));

            // R5a: Verify structured identifiers in state properties
            Assert.That(warningEntry.StateProperties.Count, Is.GreaterThan(0), "Warning log must contain structured state properties");
            Assert.That(warningEntry.StateProperties.Values.Any(v => v?.ToString() == _taskId.ToString()), Is.True,
                "Warning structured state must contain TaskId");
            Assert.That(warningEntry.StateProperties.Values.Any(v => v?.ToString() == _photoId.ToString()), Is.True,
                "Warning structured state must contain PhotoId");

            // R5a & R5b: Safe log verification across message, exception, and structured state properties
            Assert.That(LogContainsSensitiveData(warningEntry, _validAttachment.FileUrl), Is.False,
                "Internal storage key must not leak in message, exception, or state of missing blob warning log");
            Assert.That(LogContainsSensitiveData(warningEntry, missingPathSentinel), Is.False,
                "Internal physical path sentinel must not leak in message, exception, or state of missing blob warning log");
        });
    }

    [Test]
    public async Task UT_PHR_006_Handler_WhenStorageThrowsIOException_ShouldMapToDomainStorageBlobUnavailableAndLogError()
    {
        const string physicalPathSentinel = "/var/storage/internal/sentinel_drive_path";
        _fileStorage.OpenReadHandler = (_, _) =>
            throw new IOException($"Storage disk controller hardware fault at {physicalPathSentinel}");

        var handler = CreateHandler();
        var query = new GetCareTaskPhotoQuery(_taskId, _photoId);

        var result = await handler.Handle(query, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(StorageErrors.BlobUnavailable.Code));
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.Failure), "Storage outage must be Domain Failure error type");
            Assert.That(_fileStorage.OpenReadCallCount, Is.EqualTo(1));

            var errorEntry = _logger.Entries.FirstOrDefault(e => e.LogLevel == LogLevel.Error);
            Assert.That(errorEntry, Is.Not.Null, "Storage infrastructure outage must be logged as Error");

            // R5a: Verify structured identifiers in state properties
            Assert.That(errorEntry!.StateProperties.Count, Is.GreaterThan(0), "Error log must contain structured state properties");
            Assert.That(errorEntry.StateProperties.Values.Any(v => v?.ToString() == _taskId.ToString()), Is.True,
                "Error structured state must contain TaskId");
            Assert.That(errorEntry.StateProperties.Values.Any(v => v?.ToString() == _photoId.ToString()), Is.True,
                "Error structured state must contain PhotoId");

            // Safe log verification across message, exception, and structured state properties
            Assert.That(LogContainsSensitiveData(errorEntry, _validAttachment.FileUrl), Is.False,
                "Internal storage key must never be logged in message, exception, or state");
            Assert.That(LogContainsSensitiveData(errorEntry, physicalPathSentinel), Is.False,
                "Internal physical storage path must not leak in error log message, exception, or state");
        });
    }

    #endregion

    #region UT-PHR-007: Stream Lifecycle & Multi-Tier Disposal Ownership (PHOTO-06, R1, Var A..C)

    [Test]
    public async Task UT_PHR_007_VarA_Handler_WhenStreamAcquired_ShouldTransferOwnershipKeepStreamOpenAndLogSafeAudit()
    {
        var trackingStream = new TrackDisposalStream([0x01, 0x02, 0x03, 0x04]);
        try
        {
            _fileStorage.OpenReadHandler = (_, _) => Task.FromResult<Stream>(trackingStream);

            var handler = CreateHandler();
            var query = new GetCareTaskPhotoQuery(_taskId, _photoId);

            var result = await handler.Handle(query, CancellationToken.None);

            Assert.Multiple(() =>
            {
                Assert.That(result.IsSuccess, Is.True);
                Assert.That(result.Value, Is.Not.Null);
                Assert.That(result.Value.ContentStream, Is.SameAs(trackingStream));
                Assert.That(trackingStream.IsDisposed, Is.False, "Stream must remain open on successful ownership transfer");
                Assert.That(trackingStream.DisposeCount, Is.EqualTo(0));
                Assert.That(result.Value.ContentType, Is.EqualTo("image/jpeg"));
                Assert.That(result.Value.FileName, Is.EqualTo("completion_photo.jpg"));
                Assert.That(result.Value.FileSize, Is.EqualTo(2048));

                var infoEntry = _logger.Entries.FirstOrDefault(e => e.LogLevel == LogLevel.Information);
                Assert.That(infoEntry, Is.Not.Null, "Safe audit grant log must be recorded");

                // R5c: Assert structured TaskId/PhotoId/currentUser in state properties
                Assert.That(infoEntry!.StateProperties.Count, Is.GreaterThan(0), "Audit log must contain structured state properties");
                Assert.That(infoEntry.StateProperties.Values.Any(v => v?.ToString() == _taskId.ToString()), Is.True,
                    "Audit structured state must contain TaskId");
                Assert.That(infoEntry.StateProperties.Values.Any(v => v?.ToString() == _photoId.ToString()), Is.True,
                    "Audit structured state must contain PhotoId");
                Assert.That(infoEntry.StateProperties.Values.Any(v => v?.ToString() == _ownerId.ToString()), Is.True,
                    "Audit structured state must contain current user / actor ID");

                // R5c: Assert server stream-grant semantics (must convey stream grant, must NOT claim delivery or cache view)
                Assert.That(
                    infoEntry.Message.Contains("grant", StringComparison.OrdinalIgnoreCase) ||
                    infoEntry.Message.Contains("stream", StringComparison.OrdinalIgnoreCase) ||
                    infoEntry.Message.Contains("access", StringComparison.OrdinalIgnoreCase) ||
                    infoEntry.Message.Contains("acquire", StringComparison.OrdinalIgnoreCase) ||
                    infoEntry.Message.Contains("open", StringComparison.OrdinalIgnoreCase),
                    Is.True,
                    "Audit log message must convey server stream grant / acquisition semantics");

                Assert.That(infoEntry.Message, Does.Not.Contain("delivered"), "Audit log must not claim client delivery completion");
                Assert.That(infoEntry.Message, Does.Not.Contain("completed transfer"), "Audit log must not claim completed transfer to client");
                Assert.That(infoEntry.Message, Does.Not.Contain("cache view"), "Audit log must not claim cache view");
                Assert.That(infoEntry.Message, Does.Not.Contain("from cache"), "Audit log must not claim cache hit/view");

                // Safe log verification across message, exception, and structured state properties
                Assert.That(infoEntry.Message, Does.Not.Contain(_validAttachment.FileUrl), "Storage key must not be exposed in audit log message");
                Assert.That(LogContainsSensitiveData(infoEntry, _validAttachment.FileUrl), Is.False,
                    "Storage key must not leak in audit log message, exception, or state properties");
            });
        }
        finally
        {
            await trackingStream.DisposeAsync();
        }
    }

    [Test]
    public void UT_PHR_007_VarB_Handler_WhenPostAcquisitionFailureOccurs_ShouldDisposeStreamAndPropagateException()
    {
        var trackingStream = new TrackDisposalStream([0x01, 0x02, 0x03, 0x04]);
        _fileStorage.OpenReadHandler = (_, _) => Task.FromResult<Stream>(trackingStream);

        _logger.ThrowOnLog = true;
        _logger.ExceptionToThrow = new InvalidOperationException("Simulated post-acquisition logger failure");

        var handler = CreateHandler();
        var query = new GetCareTaskPhotoQuery(_taskId, _photoId);

        var ex = Assert.ThrowsAsync<InvalidOperationException>(() => handler.Handle(query, CancellationToken.None));

        Assert.Multiple(() =>
        {
            Assert.That(ex!.Message, Is.EqualTo("Simulated post-acquisition logger failure"));
            Assert.That(trackingStream.IsDisposed, Is.True, "Finally block must dispose acquired stream when post-acquisition failure occurs");
            Assert.That(trackingStream.DisposeCount, Is.EqualTo(1));
        });
    }

    [Test]
    public void UT_PHR_007_VarC_Handler_WhenPostAcquisitionCancellationRequested_ShouldDisposeStreamAndPropagateOperationCanceledException()
    {
        using var cts = new CancellationTokenSource();
        var trackingStream = new TrackDisposalStream([0x01, 0x02, 0x03, 0x04]);

        _fileStorage.OpenReadHandler = async (_, _) =>
        {
            // Cancel token concurrently during acquisition callback
            await cts.CancelAsync();
            return trackingStream;
        };

        var handler = CreateHandler();
        var query = new GetCareTaskPhotoQuery(_taskId, _photoId);

        Assert.ThrowsAsync<OperationCanceledException>(() => handler.Handle(query, cts.Token));

        Assert.Multiple(() =>
        {
            Assert.That(trackingStream.IsDisposed, Is.True, "Stream must be disposed when cancellation is observed after acquisition");
            Assert.That(trackingStream.DisposeCount, Is.EqualTo(1));
        });
    }

    #endregion

    #region Helpers & Test Doubles

    private static readonly GeometryFactory _geometryFactory = new(new PrecisionModel(), 4326);

    private static CareTask CreateScheduledCareTask(Guid taskId, Guid memberOrchardId)
    {
        var polygon = _geometryFactory.CreatePolygon([
            new Coordinate(106.0, 10.0),
            new Coordinate(106.1, 10.0),
            new Coordinate(106.1, 10.1),
            new Coordinate(106.0, 10.1),
            new Coordinate(106.0, 10.0)
        ]);

        var zone = Zone.Create(memberOrchardId, "Zone 1", polygon);
        var varietyId = Guid.NewGuid();
        var today = new DateOnly(2026, 11, 20);

        var baselineResult = VarietyLifecycle.Create(memberOrchardId, varietyId, today, 1);
        if (baselineResult.IsFailure)
        {
            throw new InvalidOperationException($"Failed to create VarietyLifecycle: {baselineResult.Error.Description}");
        }
        var baseline = baselineResult.Value;

        var lStageResult = baseline.AddLifecycleStage(10, "Business Stage");
        if (lStageResult.IsFailure)
        {
            throw new InvalidOperationException($"Failed to add LifecycleStage: {lStageResult.Error.Description}");
        }
        var lStage = lStageResult.Value;

        var sStageResult = lStage.AddSeasonalStage(10, "Shooting Stage");
        if (sStageResult.IsFailure)
        {
            throw new InvalidOperationException($"Failed to add SeasonalStage: {sStageResult.Error.Description}");
        }
        var sStage = sStageResult.Value;

        var seasonResult = CropSeason.Create(
            zone.Id,
            varietyId,
            lStage.Id,
            baseline.Id,
            sStage.Id,
            "Season 2026",
            today,
            baselineLifecycle: baseline,
            zone: zone);

        if (seasonResult.IsFailure)
        {
            throw new InvalidOperationException($"Failed to create CropSeason: {seasonResult.Error.Description}");
        }
        var season = seasonResult.Value;

        var stageResult = season.AddStage(sStage.Id, 10, "Stage 1", today.AddDays(30));
        if (stageResult.IsFailure)
        {
            throw new InvalidOperationException($"Failed to add Stage: {stageResult.Error.Description}");
        }
        var stage = stageResult.Value;

        var taskResult = CareTask.CreateRoutine(
            memberOrchardId: memberOrchardId,
            cropSeasonId: season.Id,
            cropSeasonStageId: stage.Id,
            targetScope: CareTaskTargetScope.Zone,
            executionDate: today.AddDays(2),
            executionMethod: CareTaskExecutionMethod.Personal,
            cropSeason: season,
            cropSeasonStage: stage,
            targetZoneId: zone.Id,
            targetZone: zone,
            workInstructions: "Test care task instructions");

        if (taskResult.IsFailure)
        {
            throw new InvalidOperationException($"Failed to create CareTask: {taskResult.Error.Description}");
        }

        var task = taskResult.Value;
        typeof(CareTask).BaseType!.BaseType!
            .GetProperty(nameof(CareTask.Id))!
            .SetValue(task, taskId);

        return task;
    }

    public sealed class TrackDisposalStream : MemoryStream
    {
        private bool _isDisposed;
        public int DisposeCount { get; private set; }
        public bool IsDisposed => DisposeCount > 0;

        public TrackDisposalStream() : base() { }
        public TrackDisposalStream(byte[] buffer) : base(buffer) { }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !_isDisposed)
            {
                _isDisposed = true;
                DisposeCount++;
            }
            base.Dispose(disposing);
        }

        public override async ValueTask DisposeAsync()
        {
            if (!_isDisposed)
            {
                _isDisposed = true;
                DisposeCount++;
            }
            await base.DisposeAsync();
        }
    }

    private sealed class FakeFileStorage : IFileStorage
    {
        public Func<string, CancellationToken, Task<Stream>>? OpenReadHandler { get; set; }
        public int OpenReadCallCount { get; private set; }
        public string? LastOpenReadKey { get; private set; }

        public Task<Stream> OpenReadAsync(string storageKey, CancellationToken ct = default)
        {
            OpenReadCallCount++;
            LastOpenReadKey = storageKey;
            if (OpenReadHandler != null)
            {
                return OpenReadHandler(storageKey, ct);
            }
            return Task.FromResult<Stream>(new TrackDisposalStream([0xFF, 0xD8, 0xFF, 0xE0]));
        }

        public Task<string> UploadAsync(Stream content, string storageKey, string contentType, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<bool> ExistsAsync(string storageKey, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<bool> DeleteIfExistsAsync(string storageKey, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<StorageTerminationResult> TerminateAndFenceWriterAsync(string storageKey, Guid attemptKey, CancellationToken ct = default) =>
            throw new NotSupportedException();
    }

    private sealed class FakeCareTaskRepository : ICareTaskRepository
    {
        public List<CareTask> Tasks { get; } = [];

        public Task<CareTask?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult(Tasks.FirstOrDefault(t => t.Id == id));

        public Task<CareTask?> GetForUpdateAsync(Guid id, byte[] originalRowVersion, CancellationToken ct = default) =>
            Task.FromResult(Tasks.FirstOrDefault(t => t.Id == id));

        public Task<CareTask?> GetWithDetailsByIdAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult(Tasks.FirstOrDefault(t => t.Id == id));

        public Task<bool> HasActiveTasksByFindingIdAsync(Guid findingId, CancellationToken ct = default) =>
            Task.FromResult(false);

        public Task AddAsync(CareTask careTask, CancellationToken ct = default)
        {
            Tasks.Add(careTask);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeMemberOrchardRepository : IMemberOrchardRepository
    {
        public List<MemberOrchard> Orchards { get; } = [];

        public Task<MemberOrchard?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult(Orchards.FirstOrDefault(o => o.Id == id));

        public Task<MemberOrchard?> GetForUpdateAsync(Guid id, byte[] originalRowVersion, CancellationToken ct = default) =>
            Task.FromResult(Orchards.FirstOrDefault(o => o.Id == id));

        public Task<bool> HasConflictingBoundaryAsync(
            Guid excludedOrchardId, NetTopologySuite.Geometries.Polygon candidateBoundary, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public void SetOriginalRowVersion(MemberOrchard orchard, byte[] rowVersion) { }

        public Task<MemberOrchard?> GetByPlantIdAsync(Guid plantId, CancellationToken ct = default) =>
            Task.FromResult<MemberOrchard?>(null);

        public Task<MemberOrchard?> GetByPlantPositionIdAsync(Guid plantPositionId, CancellationToken ct = default) =>
            Task.FromResult<MemberOrchard?>(null);

        public Task<MemberOrchard?> GetByOwnerIdAsync(Guid ownerId, CancellationToken ct = default) =>
            Task.FromResult(Orchards.FirstOrDefault(o => o.OwnerId == ownerId));

        public Task AddAsync(MemberOrchard orchard, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            Orchards.Add(orchard);
            return Task.CompletedTask;
        }
    }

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

    private sealed class TestCurrentUser(Guid userId) : ICurrentUser
    {
        public Guid Id { get; } = userId;
        public Guid? IdOrNull => Id;
        public Guid SessionId { get; } = Guid.NewGuid();
        public bool IsInRole(string role) => role == Roles.OrchardOwner;
    }

    private sealed class TestLogger<T> : ILogger<T>
    {
        public List<TestLogEntry> Entries { get; } = [];
        public bool ThrowOnLog { get; set; }
        public Exception? ExceptionToThrow { get; set; }

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (ThrowOnLog)
            {
                throw ExceptionToThrow ?? new InvalidOperationException("Test logger fault injection");
            }

            var properties = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            if (state is IEnumerable<KeyValuePair<string, object?>> pairs)
            {
                foreach (var pair in pairs)
                {
                    if (pair.Key != "{OriginalFormat}")
                    {
                        properties[pair.Key] = pair.Value;
                    }
                }
            }

            var message = formatter != null ? formatter(state, exception) : state?.ToString() ?? string.Empty;
            Entries.Add(new TestLogEntry(logLevel, eventId, message, exception, state, properties));
        }
    }

    private sealed record TestLogEntry(
        LogLevel LogLevel,
        EventId EventId,
        string Message,
        Exception? Exception,
        object? State,
        IReadOnlyDictionary<string, object?> StateProperties);

    private static bool LogContainsSensitiveData(TestLogEntry? entry, string sensitiveValue)
    {
        if (entry == null || string.IsNullOrEmpty(sensitiveValue))
        {
            return false;
        }

        if (entry.Message.Contains(sensitiveValue, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (entry.Exception?.ToString().Contains(sensitiveValue, StringComparison.OrdinalIgnoreCase) == true)
        {
            return true;
        }

        if (entry.State?.ToString()?.Contains(sensitiveValue, StringComparison.OrdinalIgnoreCase) == true)
        {
            return true;
        }

        foreach (var value in entry.StateProperties.Values)
        {
            if (value?.ToString()?.Contains(sensitiveValue, StringComparison.OrdinalIgnoreCase) == true)
            {
                return true;
            }
        }
        return false;
    }

    #endregion
}
