using System.Text;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.WorkerPortal.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.ValueObjects;
using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Persistence.Services;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Infrastructure.UnitTests.Services;

/// <summary>
/// Infrastructure unit tests for completion projection read model invariants, E3.L Rune chunking,
/// E4 raw backfill validation and semantic equivalence, ordinal-range BETWEEN guards,
/// two-phase RetiredDeleting dataset lifecycle, forced scalar touch on ProgressUpdate,
/// and EF Core pre-DML CompletionRevision sync guards.
/// Covers UT-WPT-054..058 per SPEC §4, §5.2-5.4, §6.
/// </summary>
[TestFixture]
public sealed class WorkerCompletionProjectionTests
{
    private const long _maxSafeInt = 9_007_199_254_740_991L;

    private static readonly GeometryFactory _geometryFactory = new(new PrecisionModel(), 4326);
    private static readonly DateOnly _today = new(2026, 11, 25);
    private static readonly DateTimeOffset _now = new(2026, 11, 25, 15, 0, 0, TimeSpan.Zero);
    private static readonly byte[] _rowVersionV0 = [1, 2, 3, 4, 5, 6, 7, 8];
    private static readonly byte[] _rowVersionV1 = [2, 2, 3, 4, 5, 6, 7, 8];

    private static ApplicationDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(
                "Server=localhost;Database=HQSCareUnitTestPlaceholder;Trusted_Connection=True;TrustServerCertificate=True",
                x => x.UseNetTopologySuite())
            .Options;
        return new ApplicationDbContext(options);
    }

    private static Polygon CreatePolygon(double x1, double y1, double x2, double y2) =>
        _geometryFactory.CreatePolygon([
            new Coordinate(x1, y1),
            new Coordinate(x2, y1),
            new Coordinate(x2, y2),
            new Coordinate(x1, y2),
            new Coordinate(x1, y1)
        ]);

    private static CareTask CreateWorkerTask(Guid orchardId)
    {
        var zone = Zone.Create(orchardId, "Zone 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));
        var varietyId = Guid.NewGuid();
        var lifecycle = VarietyLifecycle.Create(orchardId, varietyId, _today, 1).Value;
        var lStage = lifecycle.AddLifecycleStage(10, "Productive").Value;
        var sStage = lStage.AddSeasonalStage(10, "Flowering").Value;
        var season = CropSeason.Create(zone.Id, varietyId, lStage.Id, lifecycle.Id, sStage.Id,
            "Season 2026", _today, baselineLifecycle: lifecycle, zone: zone).Value;
        var stage = season.AddStage(sStage.Id, 10, "Stage 1", _today.AddDays(30)).Value;

        return CareTask.CreateRoutine(
            orchardId,
            season.Id,
            stage.Id,
            CareTaskTargetScope.Zone,
            _today.AddDays(1),
            CareTaskExecutionMethod.Worker,
            cropSeason: season,
            cropSeasonStage: stage,
            targetZoneId: zone.Id,
            targetZone: zone).Value;
    }

    [Test]
    public void UT_WPT_054_RuneChunkingAndRawBackfillValidator_PreserveSurrogatePairsAndCatchRawDefectsRestoreStrips()
    {
        // E3.L: Surrogate pair spanning scalar boundary 2047..2048 must never split UTF-16 code units
        var boundaryEmojiText = new string('K', 2047) + "\U0001F331" + new string('Z', 100);
        var chunkResult = WorkerCompletionTextChunker.Chunk(boundaryEmojiText);

        var nullResult = WorkerCompletionTextChunker.Chunk(null);
        var emptyResult = WorkerCompletionTextChunker.Chunk(string.Empty);
        var unpairedResult = WorkerCompletionTextChunker.Chunk("invalid-\uD83D-unit");

        // E4: TaskCompletionRecord.Restore strips Guid.Empty and duplicates, so raw JSON backfill validator must reject them directly
        var photo1 = Guid.NewGuid();
        var photo2 = Guid.NewGuid();
        var duplicatePhotoRawJson = $$"""
            {
              "Current": {
                "CompletedAt": "2026-11-25T15:00:00+00:00",
                "CompletedByWorkerId": null,
                "CompletionNotes": "Duplicate raw photo test",
                "PhotoAttachmentIds": ["{{photo1}}", "{{photo1}}"],
                "ReworkReason": null,
                "ReworkRequestedAt": null,
                "ReworkRequestedByUserId": null
              },
              "History": []
            }
            """;
        var restored = TaskCompletionRecord.Restore(_now, null, "Duplicate raw photo test", [photo1, photo1]);
        var rawDuplicateReport = RawCompletionPayloadValidator.ValidateRawJson(duplicatePhotoRawJson);

        var duplicateJsonKeyRaw = $$"""
            {
              "Current": {
                "CompletedAt": "2026-11-25T15:00:00+00:00",
                "CompletedByWorkerId": null,
                "CompletionNotes": "One",
                "completionNotes": "Two",
                "PhotoAttachmentIds": ["{{photo2}}"]
              },
              "History": []
            }
            """;
        var dupKeyReport = RawCompletionPayloadValidator.ValidateRawJson(duplicateJsonKeyRaw);

        var rawPhotoValidation = RawCompletionPhotoValidator.ValidateRawPhotoEntries(
        [
            new RawCompletionPhotoEntry(0, photo1),
            new RawCompletionPhotoEntry(1, photo1),
        ]);
        var rawGapValidation = RawCompletionPhotoValidator.ValidateRawPhotoEntries(
        [
            new RawCompletionPhotoEntry(0, photo1),
            new RawCompletionPhotoEntry(2, photo2),
        ]);

        Assert.Multiple(() =>
        {
            Assert.That(chunkResult.IsSuccess, Is.True);
            Assert.That(chunkResult.Value.Chunks, Has.Count.EqualTo(2));
            Assert.That(chunkResult.Value.Chunks[0].Text.EnumerateRunes().Count(), Is.EqualTo(2047));
            Assert.That(chunkResult.Value.Chunks[1].Text, Is.EqualTo("\U0001F331" + new string('Z', 100)));
            Assert.That(chunkResult.Value.Chunks.All(c => IsValidUtf16(c.Text)), Is.True);
            Assert.That(string.Concat(chunkResult.Value.Chunks.Select(c => c.Text)), Is.EqualTo(boundaryEmojiText));

            Assert.That(nullResult.Value.IsNull, Is.True);
            Assert.That(nullResult.Value.ChunkCount, Is.EqualTo(0));
            Assert.That(emptyResult.Value.IsNull, Is.False);
            Assert.That(emptyResult.Value.ChunkCount, Is.EqualTo(0));
            Assert.That(unpairedResult.IsFailure, Is.True);

            Assert.That(restored.PhotoAttachmentIds, Has.Count.EqualTo(1), "Restore silently deduplicates.");
            Assert.That(rawDuplicateReport.IsValid, Is.False);
            Assert.That(rawDuplicateReport.Defects, Does.Contain(RawCompletionValidationDefectKind.DuplicatePhotoGuid));
            Assert.That(dupKeyReport.IsValid, Is.False);
            Assert.That(dupKeyReport.Defects, Does.Contain(RawCompletionValidationDefectKind.DuplicateJsonProperty));
            Assert.That(rawPhotoValidation.IsFailure && rawPhotoValidation.Error.Code == WorkerPortalErrors.ProjectionUnavailable.Code, Is.True);
            Assert.That(rawGapValidation.IsFailure && rawGapValidation.Error.Code == WorkerPortalErrors.ProjectionUnavailable.Code, Is.True);
        });
    }

    [Test]
    public void UT_WPT_055_SemanticEquivalenceAndProvenance_RejectsAlteredValuePermutedOrderAndMissingProvenance()
    {
        var datasetId = Guid.NewGuid();
        var workerId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var ownerUserId = Guid.NewGuid();
        var p1 = Guid.NewGuid();
        var p2 = Guid.NewGuid();

        var sourceCurrent = TaskCompletionRecord.Restore(_now, workerId, "Harvested crate A", [p1, p2]);
        var sourcePayload = new TaskCompletionPayload(sourceCurrent, []);

        var validRecord = CareTaskCompletionProjectionRecord.CreateCurrent(
            datasetId, _now, workerId, 2,
            completionNotesIsNull: false, completionNotesChunkCount: 1,
            reworkReasonIsNull: true, reworkReasonChunkCount: 0);

        var validPhotos = new[]
        {
            CareTaskCompletionProjectionPhoto.CreateWorkerPhoto(datasetId, -1, 0, p1, sessionId),
            CareTaskCompletionProjectionPhoto.CreateOwnerPhoto(datasetId, -1, 1, p2, ownerUserId),
        };
        var validChunks = new[]
        {
            CareTaskCompletionProjectionTextChunk.Create(datasetId, -1, "completionNotes", 0, "Harvested crate A"),
        };

        var validEquiv = WorkerCompletionSemanticEquivalenceValidator.Verify(
            sourcePayload,
            [validRecord],
            validPhotos,
            validChunks);

        // Permuted photo order with identical PhotoCount = 2 -> semantic mismatch
        var swappedPhotos = new[]
        {
            CareTaskCompletionProjectionPhoto.CreateWorkerPhoto(datasetId, -1, 0, p2, sessionId),
            CareTaskCompletionProjectionPhoto.CreateOwnerPhoto(datasetId, -1, 1, p1, ownerUserId),
        };
        var swappedEquiv = WorkerCompletionSemanticEquivalenceValidator.Verify(
            sourcePayload,
            [validRecord],
            swappedPhotos,
            validChunks);

        // Altered text value with identical chunk count -> semantic mismatch
        var alteredChunks = new[]
        {
            CareTaskCompletionProjectionTextChunk.Create(datasetId, -1, "completionNotes", 0, "Harvested crate B"),
        };
        var alteredEquiv = WorkerCompletionSemanticEquivalenceValidator.Verify(
            sourcePayload,
            [validRecord],
            validPhotos,
            alteredChunks);

        // Unproven photo (WorkerSession missing SourceWorkerSessionId or OwnerOrigin missing SourceOwnerUserId)
        var missingWorkerProof = CareTaskCompletionProjectionPhoto.CreateWorkerPhoto(datasetId, -1, 0, p1, Guid.Empty);
        var missingOwnerProof = CareTaskCompletionProjectionPhoto.CreateOwnerPhoto(datasetId, -1, 1, p2, Guid.Empty);

        var unprovenWorker = WorkerCompletionSemanticEquivalenceValidator.Verify(
            sourcePayload,
            [validRecord],
            [missingWorkerProof, validPhotos[1]],
            validChunks);
        var unprovenOwner = WorkerCompletionSemanticEquivalenceValidator.Verify(
            sourcePayload,
            [validRecord],
            [validPhotos[0], missingOwnerProof],
            validChunks);

        Assert.Multiple(() =>
        {
            Assert.That(validEquiv.IsSuccess, Is.True);
            Assert.That(validEquiv.Value, Is.Not.Null.And.Not.Empty);

            Assert.That(swappedEquiv.IsFailure && swappedEquiv.Error.Code == WorkerPortalErrors.ProjectionUnavailable.Code, Is.True);
            Assert.That(alteredEquiv.IsFailure && alteredEquiv.Error.Code == WorkerPortalErrors.ProjectionUnavailable.Code, Is.True);
            Assert.That(unprovenWorker.IsFailure && unprovenWorker.Error.Code == WorkerPortalErrors.ProjectionUnavailable.Code, Is.True);
            Assert.That(unprovenOwner.IsFailure && unprovenOwner.Error.Code == WorkerPortalErrors.ProjectionUnavailable.Code, Is.True);
        });
    }

    [Test]
    public void P0_SemanticDigest_WhenSourceIdsChange_OnlyDistinguishesTheProvenanceKind()
    {
        var datasetId = Guid.NewGuid();
        var photoId = Guid.NewGuid();
        var workerA = Guid.NewGuid();
        var workerB = Guid.NewGuid();
        var ownerA = Guid.NewGuid();
        var ownerB = Guid.NewGuid();
        var payload = new TaskCompletionPayload(TaskCompletionRecord.Restore(_now, null, null, [photoId]), []);
        var record = CareTaskCompletionProjectionRecord.CreateCurrent(
            datasetId, _now, null, 1, completionNotesIsNull: true, completionNotesChunkCount: 0,
            reworkReasonIsNull: true, reworkReasonChunkCount: 0);
        var sources = new[]
        {
            CareTaskCompletionProjectionPhoto.CreateWorkerPhoto(datasetId, -1, 0, photoId, workerA),
            CareTaskCompletionProjectionPhoto.CreateWorkerPhoto(datasetId, -1, 0, photoId, workerB),
            CareTaskCompletionProjectionPhoto.CreateOwnerPhoto(datasetId, -1, 0, photoId, ownerA),
            CareTaskCompletionProjectionPhoto.CreateOwnerPhoto(datasetId, -1, 0, photoId, ownerB)
        };
        var results = sources.Select(photo => WorkerCompletionSemanticEquivalenceValidator.Verify(payload, [record], [photo], [])).ToArray();
        Assert.That(results.Select(result => result.IsSuccess), Is.All.True);

        Assert.Multiple(() =>
        {
            Assert.That(sources.Select(photo => photo.SourceWorkerSessionId), Is.EqualTo((Guid?[])[workerA, workerB, null, null]));
            Assert.That(sources.Select(photo => photo.SourceOwnerUserId), Is.EqualTo((Guid?[])[null, null, ownerA, ownerB]));
            Assert.That(results[0].Value, Is.EqualTo(results[1].Value));
            Assert.That(results[2].Value, Is.EqualTo(results[3].Value));
            Assert.That(results[0].Value, Is.Not.EqualTo(results[2].Value));
        });
        TestContext.Out.WriteLine($"P0 digest worker={results[0].Value} owner={results[2].Value}");
    }

    [Test]
    public void UT_WPT_056_OrdinalRangeBetweenAndReadPinGuards_DistinguishNotFound404FromProjectionUnavailable503()
    {
        var taskId = Guid.NewGuid();
        var datasetId = Guid.NewGuid();

        var notReadyHead = CareTaskCompletionProjectionHead.CreateNotReady(taskId, _now);
        var readyHead = CareTaskCompletionProjectionHead.CreateNotReady(taskId, _now);
        readyHead.PublishDataset(datasetId, coveredCompletionRevision: 3, historyCount: 25, hasCurrent: true, _now);

        var resNotReady = WorkerCompletionProjectionReadValidator.ValidateHead(
            taskCompletionRevision: 3,
            actualTaskRowVersion: _rowVersionV0,
            head: notReadyHead,
            requestedHistoryRowVersion: null);

        var resMissingHead = WorkerCompletionProjectionReadValidator.ValidateHead(
            taskCompletionRevision: 3,
            actualTaskRowVersion: _rowVersionV0,
            head: null,
            requestedHistoryRowVersion: null);

        var resRevisionMismatch = WorkerCompletionProjectionReadValidator.ValidateHead(
            taskCompletionRevision: 4,
            actualTaskRowVersion: _rowVersionV0,
            head: readyHead,
            requestedHistoryRowVersion: null);

        var resRowVersionMismatch = WorkerCompletionProjectionReadValidator.ValidateHead(
            taskCompletionRevision: 3,
            actualTaskRowVersion: _rowVersionV1,
            head: readyHead,
            requestedHistoryRowVersion: RowVersionHelper.ToBase64(_rowVersionV0));

        var resValidHead = WorkerCompletionProjectionReadValidator.ValidateHead(
            taskCompletionRevision: 3,
            actualTaskRowVersion: _rowVersionV0,
            head: readyHead,
            requestedHistoryRowVersion: RowVersionHelper.ToBase64(_rowVersionV0));

        var resUnsafeBound = WorkerCompletionProjectionReadValidator.ValidateRowCountIntegrity(
            expectedRowCount: 5,
            actualRowCount: 5,
            totalDeclaredCount: _maxSafeInt + 1);

        var resMissingRowInRange = WorkerCompletionProjectionReadValidator.ValidateRowCountIntegrity(
            expectedRowCount: 10,
            actualRowCount: 9,
            totalDeclaredCount: 25);

        var resOutOfRangeOrdinal = WorkerCompletionProjectionReadValidator.ResolveHistoryOrdinalAvailability(
            readyHead,
            requestedHistoryOrdinal: 25);

        Assert.Multiple(() =>
        {
            Assert.That(resNotReady.IsFailure && resNotReady.Error.Code == WorkerPortalErrors.ProjectionUnavailable.Code, Is.True);
            Assert.That(resMissingHead.IsFailure && resMissingHead.Error.Code == WorkerPortalErrors.ProjectionUnavailable.Code, Is.True);
            Assert.That(resRevisionMismatch.IsFailure && resRevisionMismatch.Error.Code == WorkerPortalErrors.ProjectionUnavailable.Code, Is.True);
            Assert.That(resRowVersionMismatch.IsFailure && resRowVersionMismatch.Error.Code == CommonErrors.ConcurrencyConflict.Code, Is.True);
            Assert.That(resValidHead.IsSuccess, Is.True);

            Assert.That(resUnsafeBound.IsFailure && resUnsafeBound.Error.Code == WorkerPortalErrors.ProjectionUnavailable.Code, Is.True);
            Assert.That(resMissingRowInRange.IsFailure && resMissingRowInRange.Error.Code == WorkerPortalErrors.ProjectionUnavailable.Code, Is.True);
            Assert.That(resOutOfRangeOrdinal.IsFailure && resOutOfRangeOrdinal.Error.Code == WorkerPortalErrors.CompletionRecordNotFound.Code, Is.True);
        });
    }

    [Test]
    public void UT_WPT_057_TwoPhaseCleanupAndDbContextModel_EnforceRetiredDeletingAndSchemaEntities()
    {
        var taskId = Guid.NewGuid();
        var activeDataset = CareTaskCompletionDataset.CreateBuilding(taskId, 1, _now);
        activeDataset.Seal();
        activeDataset.ValidateAndMarkValidated("digest-active", "v1", 0, true);
        activeDataset.Publish(taskId, "digest-active", _now);

        var head = CareTaskCompletionProjectionHead.CreateNotReady(taskId, _now);
        head.PublishDataset(activeDataset.Id, 1, 0, true, _now);

        var supersededDataset = CareTaskCompletionDataset.CreateBuilding(taskId, 0, _now.AddMinutes(-5));
        supersededDataset.Seal();
        supersededDataset.ValidateAndMarkValidated("digest-old", "v1", 0, false);
        supersededDataset.Publish(taskId, "digest-old", _now.AddMinutes(-4));

        // Cannot transition active head dataset to RetiredDeleting
        var detachActive = CareTaskCompletionCleanupPolicy.TryBeginDetach(head, activeDataset, _now);
        var detachSuperseded = CareTaskCompletionCleanupPolicy.TryBeginDetach(head, supersededDataset, _now);

        using var db = CreateDbContext();
        var datasetEntity = db.Model.FindEntityType(typeof(CareTaskCompletionDataset));
        var headEntity = db.Model.FindEntityType(typeof(CareTaskCompletionProjectionHead));
        var recordEntity = db.Model.FindEntityType(typeof(CareTaskCompletionProjectionRecord));
        var photoEntity = db.Model.FindEntityType(typeof(CareTaskCompletionProjectionPhoto));
        var chunkEntity = db.Model.FindEntityType(typeof(CareTaskCompletionProjectionTextChunk));

        Assert.Multiple(() =>
        {
            Assert.That(detachActive.IsFailure, Is.True);
            Assert.That(detachActive.Error.Code, Is.EqualTo(WorkerPortalErrors.ProjectionUnavailable.Code));
            Assert.That(activeDataset.State, Is.EqualTo(CompletionDatasetState.Published));

            Assert.That(detachSuperseded.IsSuccess, Is.True);
            Assert.That(supersededDataset.State, Is.EqualTo(CompletionDatasetState.RetiredDeleting));
            Assert.That(supersededDataset.CanPublish(taskId, "digest-old").IsFailure, Is.True);

            Assert.That(datasetEntity, Is.Not.Null);
            Assert.That(headEntity, Is.Not.Null);
            Assert.That(recordEntity, Is.Not.Null);
            Assert.That(photoEntity, Is.Not.Null);
            Assert.That(chunkEntity, Is.Not.Null);
        });
    }

    [Test]
    public void UT_WPT_058_WriteGuard_ForcesParentStatusModifiedOnProgressUpdateAndBlocksUnsyncedCompletionPayloadMutation()
    {
        var orchardId = Guid.NewGuid();
        var workerId = Guid.NewGuid();

        // 1) Forced scalar touch on InProgress CareTask when adding ProgressUpdate (UT-WPT-048/058)
        using (var db = CreateDbContext())
        {
            var task = CreateWorkerTask(orchardId);
            task.Start(_now);
            typeof(CareTask).GetProperty(nameof(CareTask.RowVersion))!.SetValue(task, _rowVersionV0);

            db.CareTasks.Attach(task);
            db.Entry(task).State = EntityState.Unchanged;
            db.Entry(task).Property(t => t.RowVersion).OriginalValue = _rowVersionV0;

            var progress = task.AddProgress(workerId, _now.AddMinutes(5), "Halfway", ProgressIssue.None).Value;
            db.ChangeTracker.DetectChanges();

            CareTaskCompletionWriteGuard.PrepareAndValidate(db);

            var taskEntry = db.Entry(task);
            var progressEntry = db.Entry(progress);
            Assert.Multiple(() =>
            {
                Assert.That(task.Status, Is.EqualTo(CareTaskStatus.InProgress));
                Assert.That(taskEntry.State, Is.EqualTo(EntityState.Modified));
                Assert.That(taskEntry.Property(t => t.Status).IsModified, Is.True);
                Assert.That(taskEntry.Property(t => t.RowVersion).OriginalValue, Is.EqualTo(_rowVersionV0));
                Assert.That(progressEntry.State, Is.EqualTo(EntityState.Added));
            });
        }

        // 2) Ready head with mutated CompletionPayload without synced Head update fails pre-DML guard
        using (var db = CreateDbContext())
        {
            var task = CreateWorkerTask(orchardId);
            task.Start(_now);
            var readyHead = CareTaskCompletionProjectionHead.CreateNotReady(task.Id, _now);
            readyHead.PublishDataset(Guid.NewGuid(), 0, 0, false, _now);

            db.CareTasks.Attach(task);
            db.Entry(task).State = EntityState.Unchanged;
            db.Set<CareTaskCompletionProjectionHead>().Attach(readyHead);
            db.Entry(readyHead).State = EntityState.Unchanged;

            task.ReportCompletion(_now.AddMinutes(5), [Guid.NewGuid()], "Completed", workerId);
            db.ChangeTracker.DetectChanges();

            Assert.Throws<InvalidOperationException>(() => CareTaskCompletionWriteGuard.PrepareAndValidate(db));
        }

        // 3) Ready head with synced Head delta passes pre-DML guard
        using (var db = CreateDbContext())
        {
            var task = CreateWorkerTask(orchardId);
            task.Start(_now);
            var readyHead = CareTaskCompletionProjectionHead.CreateNotReady(task.Id, _now);
            readyHead.PublishDataset(Guid.NewGuid(), 0, 0, false, _now);

            db.CareTasks.Attach(task);
            db.Entry(task).State = EntityState.Unchanged;
            db.Set<CareTaskCompletionProjectionHead>().Attach(readyHead);
            db.Entry(readyHead).State = EntityState.Unchanged;

            task.ReportCompletion(_now.AddMinutes(5), [Guid.NewGuid()], "Completed", workerId);
            readyHead.PublishDataset(Guid.NewGuid(), task.CompletionRevision, 0, true, _now.AddMinutes(5));
            db.ChangeTracker.DetectChanges();

            Assert.DoesNotThrow(() => CareTaskCompletionWriteGuard.PrepareAndValidate(db));
        }

        // 4) NotReady head with CompletionPayload mutation keeps NotReady status without faking Ready
        using (var db = CreateDbContext())
        {
            var task = CreateWorkerTask(orchardId);
            task.Start(_now);
            var notReadyHead = CareTaskCompletionProjectionHead.CreateNotReady(task.Id, _now);

            db.CareTasks.Attach(task);
            db.Entry(task).State = EntityState.Unchanged;
            db.Set<CareTaskCompletionProjectionHead>().Attach(notReadyHead);
            db.Entry(notReadyHead).State = EntityState.Unchanged;

            task.ReportCompletion(_now.AddMinutes(5), [Guid.NewGuid()], "Completed", workerId);
            db.ChangeTracker.DetectChanges();

            CareTaskCompletionWriteGuard.PrepareAndValidate(db);
            Assert.That(notReadyHead.Status, Is.EqualTo(ProjectionHeadStatus.NotReady));
        }
    }

    private static bool IsValidUtf16(string text)
    {
        var remaining = text.AsSpan();
        while (!remaining.IsEmpty)
        {
            if (Rune.DecodeFromUtf16(remaining, out _, out var consumed) != System.Buffers.OperationStatus.Done || consumed <= 0)
            {
                return false;
            }

            remaining = remaining[consumed..];
        }

        return true;
    }
}
