using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.WorkerPortal;
using HQSCare.Application.Features.WorkerPortal.Contracts;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.ValueObjects;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

public sealed partial class WorkerPortalPhotoAndCompleteIntegrationTests
{
    private static readonly string[] _p0PhotoProperties =
        ["photoOrdinal", "id", "fileName", "contentType", "fileSize", "uploadedAt", "downloadUrl"];

    [TestCase(false)]
    [TestCase(true)]
    public async Task P0_ChunkedExport_AbortsBeforeNormalizationOfInvalidRawPhotoIds(bool duplicate)
    {
        var (_, _, _, taskId, _) = await SeedOpenTaskAsync(startTask: true);
        var (token, _, _) = await JoinWorkerAsync(taskId, "Raw Payload Worker", "0901001331");
        var photo = await UploadWorkerPhotoSuccessfullyAsync(taskId, token,
            CreateValidStaticPngBytes(32, 32), "raw.png", "image/png");
        await CompleteP0Async(taskId, token, photo.Id);
        var original = await ReadP0ProjectionAsync(taskId);
        var extraId = duplicate ? photo.Id : Guid.Empty;

        using (var arrange = _factory.Services.CreateScope())
        {
            var db = arrange.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var changed = await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE CareTasks
                SET CompletionPayload = JSON_MODIFY(CompletionPayload, 'append $.Current.PhotoAttachmentIds', {extraId.ToString()})
                WHERE Id = {taskId}
                """);
            Assert.That(changed, Is.EqualTo(1));
        }

        using (var act = _factory.Services.CreateScope())
        {
            var coordinator = act.ServiceProvider.GetRequiredService<IWorkerCompletionStagingCoordinator>();
            var result = await coordinator.StageChunkedExportAsync(taskId, maxChunksPerRead: 1);
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(WorkerPortalErrors.ProjectionUnavailable.Code));
        }

        using var verify = _factory.Services.CreateScope();
        var read = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var head = await read.CareTaskCompletionProjectionHeads.AsNoTracking().SingleAsync(row => row.CareTaskId == taskId);
        var aborted = await read.CareTaskCompletionDatasets.AsNoTracking()
            .SingleAsync(row => row.CareTaskId == taskId && row.State == CompletionDatasetState.Aborted);
        Assert.Multiple(() =>
        {
            Assert.That(head.ActiveDatasetId, Is.EqualTo(original.Dataset.Id));
            Assert.That(aborted.AbortedAt, Is.Not.Null);
        });
        Assert.That(await read.CareTaskCompletionProjectionPhotos.AnyAsync(row => row.DatasetId == aborted.Id), Is.False);
    }

    [Test]
    public async Task P0_ReadyProjection_LosesPhotoProofDuringStaging_RejectsPublicationAndPinnedReads()
    {
        var (_, _, ownerToken, taskId, _) = await SeedOpenTaskAsync(startTask: true);
        var (token, _, workerId) = await JoinWorkerAsync(taskId, "Fence Worker", "0901001332");
        var photo = await UploadWorkerPhotoSuccessfullyAsync(taskId, token,
            CreateValidStaticPngBytes(32, 32), "fence.png", "image/png");
        await CompleteP0Async(taskId, token, photo.Id);
        _timeProvider.SetUtcNow(_baseUtc.AddMinutes(2));
        await ReworkP0Async(taskId, ownerToken);
        var (readerToken, _) = await RejoinP0Async(taskId, ownerToken, workerId, "Fence Worker", "0901001332");
        await PublishP0Async(taskId);
        var ready = await ReadP0ProjectionAsync(taskId);
        var version = await GetLatestTaskRowVersionAsync(taskId);
        var bindingDeleted = false;

        using (var scope = _factory.Services.CreateScope())
        {
            var coordinator = scope.ServiceProvider.GetRequiredService<IWorkerCompletionStagingCoordinator>();
            var staged = await coordinator.StageChunkedExportAsync(taskId, maxChunksPerRead: 1,
                betweenChunksHook: async (_, ct) =>
                {
                    if (!bindingDeleted)
                    {
                        using var mutation = _factory.Services.CreateScope();
                        var db = mutation.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                        var deleted = await db.WorkerPhotoBindings.Where(row => row.AttachmentId == photo.Id).ExecuteDeleteAsync(ct);
                        Assert.That(deleted, Is.EqualTo(1));
                        bindingDeleted = true;
                    }
                });
            Assert.That(staged.IsFailure, Is.True);
            Assert.That(staged.Error.Code, Is.EqualTo(WorkerPortalErrors.ProjectionUnavailable.Code));
        }

        Assert.That((await ReadP0ProjectionAsync(taskId)).Dataset.Id, Is.EqualTo(ready.Dataset.Id));
        Assert.That(await GetLatestTaskRowVersionAsync(taskId), Is.EqualTo(version));
        await AssertP0PinnedReadsRejectedAsync(taskId, version, readerToken);
        await AssertP0BinaryHiddenAsync(taskId, photo.Id, readerToken);
    }

    [TestCase("missing photo")]
    [TestCase("photo ordinal")]
    [TestCase("unpublished dataset")]
    public async Task P0_ReadyProjection_WithBrokenPhotoIntegrity_RejectsPinnedReadsAndHidesBinary(string fault)
    {
        const string name = "Projection Integrity Worker";
        const string phone = "0901001333";
        var (_, _, ownerToken, taskId, _) = await SeedOpenTaskAsync(startTask: true);
        var (token, _, workerId) = await JoinWorkerAsync(taskId, name, phone);
        var photo = await UploadWorkerPhotoSuccessfullyAsync(taskId, token,
            CreateValidStaticPngBytes(32, 32), "integrity.png", "image/png");
        await CompleteP0Async(taskId, token, photo.Id);
        _timeProvider.SetUtcNow(_baseUtc.AddMinutes(2));
        await ReworkP0Async(taskId, ownerToken);
        var (readerToken, _) = await RejoinP0Async(taskId, ownerToken, workerId, name, phone);
        await PublishP0Async(taskId);
        var ready = await ReadP0ProjectionAsync(taskId);
        var datasetId = ready.Dataset.Id;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var rows = db.CareTaskCompletionProjectionPhotos.Where(row => row.DatasetId == datasetId);
            var changed = fault switch
            {
                "missing photo" => await rows.ExecuteDeleteAsync(),
                "photo ordinal" => await db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE CareTaskCompletionProjectionPhotos SET PhotoOrdinal = 1 WHERE DatasetId = {datasetId}
                    """),
                "unpublished dataset" => await db.CareTaskCompletionDatasets.Where(row => row.Id == datasetId)
                    .ExecuteUpdateAsync(update => update.SetProperty(row => row.State, CompletionDatasetState.Validated)),
                _ => throw new InvalidOperationException("Unknown projection fault.")
            };
            Assert.That(changed, Is.EqualTo(1));
        }

        var version = await GetLatestTaskRowVersionAsync(taskId);
        await AssertP0PinnedReadsRejectedAsync(taskId, version, readerToken);
        await AssertP0BinaryHiddenAsync(taskId, photo.Id, readerToken);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task P0_HeadMetadata_WhenReadyHeadDisagreesWithPublishedDataset_RejectsPinnedReadsWithoutWrites(bool reduceHistoryCount)
    {
        const string workerName = "Head Metadata Worker";
        const string phone = "0901001334";
        const string currentNotes = "Current head metadata evidence";
        var (_, _, ownerToken, taskId, _) = await SeedOpenTaskAsync(startTask: true);
        var (token, historySid, workerId) = await JoinWorkerAsync(taskId, workerName, phone);
        var historyPhoto = await UploadWorkerPhotoSuccessfullyAsync(taskId, token,
            CreateValidStaticPngBytes(32, 32), "head-history.png", "image/png");
        await CompleteP0Async(taskId, token, historyPhoto.Id);
        _timeProvider.SetUtcNow(_baseUtc.AddMinutes(2));
        await ReworkP0Async(taskId, ownerToken);
        var (readerToken, currentSid) = await RejoinP0Async(taskId, ownerToken, workerId, workerName, phone);
        var currentPhoto = await UploadWorkerPhotoSuccessfullyAsync(taskId, readerToken,
            CreateValidStaticPngBytes(48, 48), "head-current.png", "image/png");

        // The worker must stay authorized to read, so seed Current without completing and closing the new session.
        Guid[] currentPhotoIds = [currentPhoto.Id];
        var currentPayload = JsonSerializer.Serialize(new
        {
            CompletedAt = _timeProvider.GetUtcNow(),
            CompletedByWorkerId = workerId,
            CompletionNotes = currentNotes,
            PhotoAttachmentIds = currentPhotoIds,
            ReworkReason = (string?)null,
            ReworkRequestedAt = (DateTimeOffset?)null,
            ReworkRequestedByUserId = (Guid?)null
        });
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var changed = await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE CareTasks
                SET CompletionPayload = JSON_MODIFY(CompletionPayload, '$.Current', JSON_QUERY({currentPayload})),
                    CompletionRevision = CompletionRevision + 1
                WHERE Id = {taskId}
                """);
            Assert.That(changed, Is.EqualTo(1));
        }

        await PublishP0Async(taskId);
        var ready = await ReadP0ProjectionAsync(taskId);
        Assert.Multiple(() =>
        {
            Assert.That(ready.Dataset.HistoryCount, Is.EqualTo(1L));
            Assert.That(ready.Dataset.HasCurrent, Is.True);
            Assert.That(ready.Photos, Has.Count.EqualTo(2));
        });
        AssertP0Photo(ready.Photos.Single(photo => photo.RecordOrdinal == 0), 0, historyPhoto.Id, historySid);
        AssertP0Photo(ready.Photos.Single(photo => photo.RecordOrdinal == -1), -1, currentPhoto.Id, currentSid);

        var version = await GetLatestTaskRowVersionAsync(taskId);
        var prefix = $"/api/worker-portal/tasks/{taskId}";
        var page = $"historyRowVersion={Uri.EscapeDataString(version)}&pageNumber=1&pageSize=10";
        (string Path, string Property, string ExpectedValue)[] routes =
        [
            ($"completion-history?{page}", "historyOrdinal", "0"),
            ("current-completion", "photoCount", "1"),
            ($"current-completion/photos?{page}", "id", currentPhoto.Id.ToString()),
            ($"current-completion/text-chunks?{page}&field=completionNotes", "text", currentNotes),
            ($"completion-history/0/photos?{page}", "id", historyPhoto.Id.ToString()),
            ($"completion-history/0/text-chunks?{page}&field=completionNotes", "text", "Completion provenance")
        ];

        foreach (var route in routes)
        {
            using var response = await SendP0Async(HttpMethod.Get, $"{prefix}/{route.Path}", readerToken);
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), route.Path);
            Assert.That(response.Headers.GetValues("X-History-RowVersion").Single(), Is.EqualTo(version), route.Path);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var payload = document.RootElement;
            if (payload.TryGetProperty("items", out var items))
            {
                Assert.That(payload.GetProperty("metadata").GetProperty("totalCount").GetInt64(), Is.EqualTo(1L), route.Path);
                payload = items.EnumerateArray().Single();
            }

            Assert.That(payload.GetProperty(route.Property).ToString(), Is.EqualTo(route.ExpectedValue), route.Path);
        }

        CareTaskCompletionProjectionHead faultedHead;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var heads = db.CareTaskCompletionProjectionHeads.AsNoTracking().Where(row => row.CareTaskId == taskId);
            var before = await heads.SingleAsync();
            Assert.Multiple(() =>
            {
                Assert.That(before.HistoryCount, Is.EqualTo(ready.Dataset.HistoryCount));
                Assert.That(before.HasCurrent, Is.EqualTo(ready.Dataset.HasCurrent));
            });

            var changed = reduceHistoryCount
                ? await heads.ExecuteUpdateAsync(update => update.SetProperty(row => row.HistoryCount, 0L))
                : await heads.ExecuteUpdateAsync(update => update.SetProperty(row => row.HasCurrent, false));
            Assert.That(changed, Is.EqualTo(1));
            faultedHead = await heads.SingleAsync();
        }

        var faultedHistoryCount = reduceHistoryCount ? 0L : ready.Dataset.HistoryCount;
        var faultedHasCurrent = reduceHistoryCount && ready.Dataset.HasCurrent;
        Assert.Multiple(() =>
        {
            Assert.That(faultedHead.Status, Is.EqualTo(ProjectionHeadStatus.Ready));
            Assert.That(faultedHead.ActiveDatasetId, Is.EqualTo(ready.Dataset.Id));
            Assert.That(faultedHead.CoveredCompletionRevision, Is.EqualTo(ready.Dataset.SourceCompletionRevision));
            Assert.That(faultedHead.HistoryCount, Is.EqualTo(faultedHistoryCount));
            Assert.That(faultedHead.HasCurrent, Is.EqualTo(faultedHasCurrent));
        });
        Assert.That(await GetLatestTaskRowVersionAsync(taskId), Is.EqualTo(version));

        using (Assert.EnterMultipleScope())
        {
            foreach (var route in routes)
            {
                using var response = await SendP0Async(HttpMethod.Get, $"{prefix}/{route.Path}", readerToken);
                if (response.StatusCode == HttpStatusCode.ServiceUnavailable)
                {
                    await AssertProblemErrorAsync(response, HttpStatusCode.ServiceUnavailable, WorkerPortalErrors.ProjectionUnavailable.Code);
                }
                else
                {
                    var body = await response.Content.ReadAsStringAsync();
                    Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable), $"{route.Path}: {body}");
                }
            }

            Assert.That(await GetLatestTaskRowVersionAsync(taskId), Is.EqualTo(version));
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var head = await db.CareTaskCompletionProjectionHeads.AsNoTracking().SingleAsync(row => row.CareTaskId == taskId);
            var dataset = await db.CareTaskCompletionDatasets.AsNoTracking().SingleAsync(row => row.Id == ready.Dataset.Id);
            var photos = db.CareTaskCompletionProjectionPhotos.AsNoTracking().Where(row => row.DatasetId == dataset.Id);
            var records = db.CareTaskCompletionProjectionRecords.AsNoTracking().Where(row => row.DatasetId == dataset.Id);
            var chunks = db.CareTaskCompletionProjectionTextChunks.AsNoTracking().Where(row => row.DatasetId == dataset.Id);
            Assert.That(head.RowVersion, Is.EqualTo(faultedHead.RowVersion));
            Assert.That(head.ActiveDatasetId, Is.EqualTo(ready.Dataset.Id));
            Assert.That(head.HistoryCount, Is.EqualTo(faultedHistoryCount));
            Assert.That(head.HasCurrent, Is.EqualTo(faultedHasCurrent));
            Assert.That(dataset.RowVersion, Is.EqualTo(ready.Dataset.RowVersion));
            Guid[] expectedPhotoIds = [currentPhoto.Id, historyPhoto.Id];
            long[] expectedRecordOrdinals = [-1, 0];
            Assert.That(await photos.Select(row => row.AttachmentId).ToListAsync(), Is.EquivalentTo(expectedPhotoIds));
            Assert.That(await records.Select(row => row.RecordOrdinal).ToListAsync(), Is.EquivalentTo(expectedRecordOrdinals));
            Assert.That(await chunks.LongCountAsync(), Is.EqualTo(3L));
        }
    }

    private async Task AssertP0PinnedReadsRejectedAsync(Guid taskId, string version, string readerToken)
    {
        var prefix = $"/api/worker-portal/tasks/{taskId}";
        var page = $"historyRowVersion={Uri.EscapeDataString(version)}&pageNumber=1&pageSize=10";
        string[] pinnedPaths =
        [
            $"completion-history?{page}", "current-completion",
            $"current-completion/photos?{page}", $"current-completion/text-chunks?{page}&field=completionNotes",
            $"completion-history/0/photos?{page}", $"completion-history/0/text-chunks?{page}&field=completionNotes"
        ];
        foreach (var path in pinnedPaths)
        {
            await AssertP0PinnedReadRejectedAsync($"{prefix}/{path}", readerToken);
        }
    }

    private async Task AssertP0BinaryHiddenAsync(Guid taskId, Guid attachmentId, string readerToken)
    {
        using var binary = await SendP0Async(HttpMethod.Get, $"/api/worker-portal/tasks/{taskId}/photos/{attachmentId}", readerToken);
        await AssertProblemErrorAsync(binary, HttpStatusCode.NotFound, CareTaskErrors.NotFoundCode);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task P0_ValidatedCandidate_WithMissingHistoryOrPhotoRows_AbortsInsteadOfPublishing(bool missingRecord)
    {
        var (_, _, _, taskId, _) = await SeedOpenTaskAsync(startTask: true);
        await PublishP0Async(taskId);
        var prior = await ReadP0ProjectionAsync(taskId);
        const string digest = "fixture-missing-projected-rows";
        Guid candidateId;
        byte[] sourceVersion;
        long sourceRevision;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var pin = await db.CareTasks.AsNoTracking().Where(task => task.Id == taskId)
                .Select(task => new { task.RowVersion, task.CompletionRevision }).SingleAsync();
            sourceVersion = pin.RowVersion;
            sourceRevision = pin.CompletionRevision;
            var candidate = CareTaskCompletionDataset.CreateBuilding(taskId, sourceRevision, _baseUtc);
            Assert.That(candidate.Seal().IsSuccess, Is.True);
            Assert.That(candidate.ValidateAndMarkValidated(digest, "v1", historyCount: 1, hasCurrent: false).IsSuccess, Is.True);
            candidateId = candidate.Id;
            db.CareTaskCompletionDatasets.Add(candidate);
            if (!missingRecord)
            {
                db.CareTaskCompletionProjectionRecords.Add(CareTaskCompletionProjectionRecord.CreateHistory(
                    candidateId, 0, _baseUtc, completedByWorkerId: null, photoCount: 1,
                    completionNotesIsNull: true, completionNotesChunkCount: 0, reworkReasonIsNull: true,
                    reworkReasonChunkCount: 0, reworkRequestedAt: null, reworkRequestedByUserId: null));
            }

            await db.SaveChangesAsync();
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var coordinator = scope.ServiceProvider.GetRequiredService<IWorkerCompletionPublicationCoordinator>();
            var result = await coordinator.PublishValidatedCandidateAsync(taskId, candidateId, sourceVersion, sourceRevision, digest);
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(WorkerPortalErrors.ProjectionUnavailable.Code));
        }

        using var verify = _factory.Services.CreateScope();
        var read = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var rejected = await read.CareTaskCompletionDatasets.AsNoTracking().SingleAsync(row => row.Id == candidateId);
        var head = await read.CareTaskCompletionProjectionHeads.AsNoTracking().SingleAsync(row => row.CareTaskId == taskId);
        Assert.Multiple(() =>
        {
            Assert.That(rejected.State, Is.EqualTo(CompletionDatasetState.Aborted));
            Assert.That(head.ActiveDatasetId, Is.EqualTo(prior.Dataset.Id));
        });
    }

    [Test]
    public async Task P0_WorkerCompleteAndStagedExport_WhenWorkerReturns_PreserveOriginalHistorySource()
    {
        const string workerName = "Worker Provenance";
        const string phone = "0901001321";
        var (_, _, ownerToken, taskId, _) = await SeedOpenTaskAsync(startTask: true);
        var (tokenA, sidA, workerId) = await JoinWorkerAsync(taskId, workerName, phone);
        var bytesA = CreateValidStaticPngBytes(64, 64);
        var photoA = await UploadWorkerPhotoSuccessfullyAsync(taskId, tokenA, bytesA, "round-a.png", "image/png");
        var extraA = await UploadWorkerPhotoSuccessfullyAsync(taskId, tokenA, bytesA, "unused-a.png", "image/png");

        await CompleteP0Async(taskId, tokenA, photoA.Id);
        var roundA = await ReadP0ProjectionAsync(taskId);
        AssertP0Photo(roundA.Photos.Single(), -1, photoA.Id, sidA);

        _timeProvider.SetUtcNow(_baseUtc.AddMinutes(2));
        await ReworkP0Async(taskId, ownerToken);
        var (tokenB, sidB) = await RejoinP0Async(taskId, ownerToken, workerId, workerName, phone);
        Assert.That(sidB, Is.Not.EqualTo(sidA));

        using (var historic = await SendP0Async(HttpMethod.Post, $"/api/worker-portal/tasks/{taskId}/complete", tokenB,
                   new CompleteWorkerTaskRequest([photoA.Id], null, await GetLatestTaskRowVersionAsync(taskId))))
        {
            await AssertProblemErrorAsync(historic, HttpStatusCode.BadRequest, CareTaskErrors.PhotoAttachment.ReusedHistoricPhoto.Code);
        }

        using (var staged = await SendP0Async(HttpMethod.Post, $"/api/worker-portal/tasks/{taskId}/complete", tokenB,
                   new CompleteWorkerTaskRequest([extraA.Id], null, await GetLatestTaskRowVersionAsync(taskId))))
        {
            await AssertProblemErrorAsync(staged, HttpStatusCode.BadRequest, CareTaskErrors.PhotoAttachment.InvalidAttachment.Code);
        }

        using (var deniedBinary = await SendP0Async(HttpMethod.Get, $"/api/worker-portal/tasks/{taskId}/photos/{extraA.Id}", tokenB))
        {
            await AssertProblemErrorAsync(deniedBinary, HttpStatusCode.NotFound, CareTaskErrors.NotFoundCode);
        }

        await PublishP0Async(taskId);
        var openProjection = await ReadP0ProjectionAsync(taskId);
        AssertP0Photo(openProjection.Photos.Single(), 0, photoA.Id, sidA);
        var openVersion = await GetLatestTaskRowVersionAsync(taskId);
        var prefix = $"/api/worker-portal/tasks/{taskId}";
        var page = $"historyRowVersion={Uri.EscapeDataString(openVersion)}&pageNumber=1&pageSize=10";

        using (var historyResponse = await SendP0Async(HttpMethod.Get, $"{prefix}/completion-history/0/photos?{page}", tokenB))
        {
            Assert.That(historyResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(historyResponse.Headers.GetValues("X-History-RowVersion").Single(), Is.EqualTo(openVersion));
            using var document = JsonDocument.Parse(await historyResponse.Content.ReadAsStringAsync());
            var photo = document.RootElement.GetProperty("items").EnumerateArray().Single();
            Assert.Multiple(() =>
            {
                Assert.That(photo.GetProperty("id").GetGuid(), Is.EqualTo(photoA.Id));
                Assert.That(photo.GetProperty("photoOrdinal").GetInt64(), Is.Zero);
                Assert.That(photo.EnumerateObject().Select(property => property.Name), Is.EquivalentTo(
                    _p0PhotoProperties));
            });
        }

        using (var binary = await SendP0Async(HttpMethod.Get, $"{prefix}/photos/{photoA.Id}", tokenB))
        {
            Assert.That(binary.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(await binary.Content.ReadAsByteArrayAsync(), Is.EqualTo(bytesA));
        }

        await AssertP0ExportFenceAsync(taskId, tokenB, openProjection.Dataset.Id, openVersion);
        var bytesB = CreateValidStaticPngBytes(48, 48);
        var photoB = await UploadWorkerPhotoSuccessfullyAsync(taskId, tokenB, bytesB, "round-b.png", "image/png");
        await CompleteP0Async(taskId, tokenB, photoB.Id);
        var inline = await ReadP0ProjectionAsync(taskId);

        Assert.That(inline.Photos, Has.Count.EqualTo(2));
        AssertP0Photo(inline.Photos.Single(photo => photo.RecordOrdinal == -1), -1, photoB.Id, sidB);
        AssertP0Photo(inline.Photos.Single(photo => photo.RecordOrdinal == 0), 0, photoA.Id, sidA);
        await AssertP0BindingsAsync(taskId, workerId, photoA.Id, sidA, photoB.Id, sidB);

        await PublishP0Async(taskId);
        var exported = await ReadP0ProjectionAsync(taskId);
        Assert.That(exported.Photos, Has.Count.EqualTo(2));
        AssertP0Photo(exported.Photos.Single(photo => photo.RecordOrdinal == -1), -1, photoB.Id, sidB);
        AssertP0Photo(exported.Photos.Single(photo => photo.RecordOrdinal == 0), 0, photoA.Id, sidA);
        Assert.Multiple(() =>
        {
            Assert.That(exported.Dataset.Id, Is.Not.EqualTo(inline.Dataset.Id));
            Assert.That(exported.Dataset.SourceCompletionRevision, Is.EqualTo(inline.Dataset.SourceCompletionRevision));
            Assert.That(exported.Dataset.ManifestDigest, Is.EqualTo(inline.Dataset.ManifestDigest));
            Assert.That(exported.Dataset.HistoryCount, Is.EqualTo(1));
            Assert.That(exported.Dataset.HasCurrent, Is.True);
        });

        await TestContext.Out.WriteLineAsync(
            $"P0 A/B task={taskId} historyAttachment={photoA.Id} bindingA={sidA} stagingHistorySource={exported.Photos.Single(photo => photo.RecordOrdinal == 0).SourceWorkerSessionId} " +
            $"inlineDataset={inline.Dataset.Id} stagedDataset={exported.Dataset.Id} revision={exported.Dataset.SourceCompletionRevision} " +
            $"digest={exported.Dataset.ManifestDigest} historyBytes={bytesA.Length} historySHA256={Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytesA))}");
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task P0_LegacyHistory_WhenWorkerBindingIsMissing_RejectsExportAndRollsBackComplete(bool hasCompletionWorker)
    {
        const string workerName = "Legacy Worker";
        const string phone = "0901001322";
        var (_, _, ownerToken, taskId, _) = await SeedOpenTaskAsync(startTask: true);
        var (tokenA, sidA, workerId) = await JoinWorkerAsync(taskId, workerName, phone);
        var original = await UploadWorkerPhotoSuccessfullyAsync(taskId, tokenA, CreateValidStaticPngBytes(48, 48), "legacy.png", "image/png");
        await CompleteP0Async(taskId, tokenA, original.Id);
        _timeProvider.SetUtcNow(_baseUtc.AddMinutes(2));
        await ReworkP0Async(taskId, ownerToken);
        await PublishP0Async(taskId);
        var previous = await ReadP0ProjectionAsync(taskId);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var binding = await db.WorkerPhotoBindings.SingleAsync(row => row.AttachmentId == original.Id);
            Assert.That(binding.WorkerSessionId, Is.EqualTo(sidA));
            db.WorkerPhotoBindings.Remove(binding);
            if (!hasCompletionWorker)
            {
                var task = await db.CareTasks.SingleAsync(row => row.Id == taskId);
                var prior = task.CompletionHistory.Single();
                var restored = TaskCompletionRecord.Restore(
                    prior.CompletedAt, null, prior.CompletionNotes, prior.PhotoAttachmentIds,
                    prior.ReworkReason, prior.ReworkRequestedAt, prior.ReworkRequestedByUserId);
                var payload = new TaskCompletionPayload(null, [restored]);
                db.Entry(task).Property(row => row.CompletionPayload).CurrentValue = payload;
                db.Entry(task).Property(row => row.CompletionRevision).CurrentValue = task.CompletionRevision + 1;
            }

            await db.SaveChangesAsync();
        }

        var (tokenB, sidB) = await RejoinP0Async(taskId, ownerToken, workerId, workerName, phone);
        await AssertP0ExportRejectedAsync(taskId, previous.Dataset.Id);
        await AssertP0BadHistoryAsync(taskId, original.Id, tokenB);
        var current = await UploadWorkerPhotoSuccessfullyAsync(taskId, tokenB, CreateValidStaticPngBytes(64, 64), "new.png", "image/png");
        var version = await GetLatestTaskRowVersionAsync(taskId);
        using (var complete = await SendP0Async(HttpMethod.Post, $"/api/worker-portal/tasks/{taskId}/complete", tokenB,
            new CompleteWorkerTaskRequest([current.Id], null, version)))
        {
            await AssertProblemErrorAsync(complete, HttpStatusCode.ServiceUnavailable, WorkerPortalErrors.ProjectionUnavailable.Code);
        }
        using var verify = _factory.Services.CreateScope();
        var read = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var taskAfter = await read.CareTasks.AsNoTracking().SingleAsync(row => row.Id == taskId);
        var session = await read.WorkerPortalSessions.AsNoTracking().SingleAsync(row => row.Id == sidB);
        var reservation = await read.TaskPhotoUploadReservations.AsNoTracking().SingleAsync(row => row.AttachmentId == current.Id);
        var head = await read.CareTaskCompletionProjectionHeads.AsNoTracking().SingleAsync(row => row.CareTaskId == taskId);
        Assert.Multiple(() =>
        {
            Assert.That(taskAfter.Status, Is.EqualTo(CareTaskStatus.InProgress));
            Assert.That(taskAfter.CurrentCompletion, Is.Null);
            Assert.That(RowVersionHelper.ToBase64(taskAfter.RowVersion), Is.EqualTo(version));
            Assert.That(session.State, Is.EqualTo(WorkerSessionState.Active));
            Assert.That(reservation.Status, Is.EqualTo(UploadReservationStatus.Committed));
            Assert.That(head.ActiveDatasetId, Is.EqualTo(previous.Dataset.Id));
        });
    }

    [Test]
    public async Task P0_LegacyHistory_WhenCompletionWorkerHasNoLookup_RejectsExportAndInlineComplete()
    {
        var (orchardId, _, ownerToken, taskId, _) = await SeedOpenTaskAsync(startTask: true);
        var (tokenA, sidA, originalWorkerId) = await JoinWorkerAsync(taskId, "Original Worker", "0901001328");
        var original = await UploadWorkerPhotoSuccessfullyAsync(taskId, tokenA, CreateValidStaticPngBytes(48, 48), "lookup-miss.png", "image/png");
        await CompleteP0Async(taskId, tokenA, original.Id);
        _timeProvider.SetUtcNow(_baseUtc.AddMinutes(2));
        await ReworkP0Async(taskId, ownerToken);
        await PublishP0Async(taskId);
        var authorized = await ReadP0ProjectionAsync(taskId);

        Guid completionWorkerId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var worker = Worker.Create(orchardId, "Legacy Worker Without Session", "0901001329", _timeProvider.GetUtcNow());
            Assert.That(worker.IsSuccess, Is.True);
            await db.Workers.AddAsync(worker.Value);
            completionWorkerId = worker.Value.Id;

            var binding = await db.WorkerPhotoBindings.SingleAsync(row => row.AttachmentId == original.Id);
            Assert.That(binding.WorkerSessionId, Is.EqualTo(sidA));
            db.WorkerPhotoBindings.Remove(binding);
            var task = await db.CareTasks.SingleAsync(row => row.Id == taskId);
            var prior = task.CompletionHistory.Single();
            var restored = TaskCompletionRecord.Restore(
                prior.CompletedAt, completionWorkerId, prior.CompletionNotes, prior.PhotoAttachmentIds,
                prior.ReworkReason, prior.ReworkRequestedAt, prior.ReworkRequestedByUserId);
            db.Entry(task).Property(row => row.CompletionPayload).CurrentValue = new TaskCompletionPayload(null, [restored]);
            db.Entry(task).Property(row => row.CompletionRevision).CurrentValue = task.CompletionRevision + 1;
            await db.SaveChangesAsync();
        }

        var (tokenB, sidB) = await RejoinP0Async(taskId, ownerToken, originalWorkerId, "Original Worker", "0901001328");
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var task = await db.CareTasks.AsNoTracking().SingleAsync(row => row.Id == taskId);
            var attachment = await db.Attachments.AsNoTracking().SingleAsync(row => row.Id == original.Id);
            var hasBinding = await db.WorkerPhotoBindings.AnyAsync(row => row.AttachmentId == original.Id);
            var hasLookup = await db.WorkerPortalSessions.AnyAsync(row =>
                row.CareTaskId == taskId && row.WorkerId == completionWorkerId && row.Purpose == WorkerPortalPurpose.WorkerTask);
            var hasWorker = await db.Workers.AnyAsync(row => row.Id == completionWorkerId && row.MemberOrchardId == orchardId);
            Assert.Multiple(() =>
            {
                Assert.That(task.CompletionHistory.Single().CompletedByWorkerId, Is.EqualTo(completionWorkerId));
                Assert.That(completionWorkerId, Is.Not.EqualTo(originalWorkerId));
                Assert.That(attachment.ActorType, Is.EqualTo(ActorType.WorkerToken));
                Assert.That(hasBinding, Is.False);
                Assert.That(hasLookup, Is.False);
                Assert.That(hasWorker, Is.True);
            });
        }

        await AssertP0ExportRejectedAsync(taskId, authorized.Dataset.Id);
        await AssertP0BadHistoryAsync(taskId, original.Id, tokenB);
        var prefix = $"/api/worker-portal/tasks/{taskId}";

        var current = await UploadWorkerPhotoSuccessfullyAsync(taskId, tokenB, CreateValidStaticPngBytes(64, 64), "lookup-current.png", "image/png");
        var version = await GetLatestTaskRowVersionAsync(taskId);
        using (var complete = await SendP0Async(HttpMethod.Post, $"{prefix}/complete", tokenB,
                   new CompleteWorkerTaskRequest([current.Id], null, version)))
        {
            await AssertProblemErrorAsync(complete, HttpStatusCode.ServiceUnavailable, WorkerPortalErrors.ProjectionUnavailable.Code);
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var task = await db.CareTasks.AsNoTracking().SingleAsync(row => row.Id == taskId);
            var session = await db.WorkerPortalSessions.AsNoTracking().SingleAsync(row => row.Id == sidB);
            var reservation = await db.TaskPhotoUploadReservations.AsNoTracking().SingleAsync(row => row.AttachmentId == current.Id);
            var head = await db.CareTaskCompletionProjectionHeads.AsNoTracking().SingleAsync(row => row.CareTaskId == taskId);
            Assert.Multiple(() =>
            {
                Assert.That(task.Status, Is.EqualTo(CareTaskStatus.InProgress));
                Assert.That(task.CurrentCompletion, Is.Null);
                Assert.That(RowVersionHelper.ToBase64(task.RowVersion), Is.EqualTo(version));
                Assert.That(task.CompletionRevision, Is.EqualTo(authorized.Dataset.SourceCompletionRevision + 1));
                Assert.That(task.CompletionHistory.Single().CompletedByWorkerId, Is.EqualTo(completionWorkerId));
                Assert.That(session.State, Is.EqualTo(WorkerSessionState.Active));
                Assert.That(reservation.Status, Is.EqualTo(UploadReservationStatus.Committed));
                Assert.That(head.ActiveDatasetId, Is.EqualTo(authorized.Dataset.Id));
            });
        }
    }

    [Test]
    public async Task P0_OwnerHistory_WhenUploaderProofIsMissing_RejectsExportListAndBinary()
    {
        var (_, ownerId, ownerToken, taskId, _) = await SeedOpenTaskAsync(startTask: true);
        var bytes = CreateValidStaticPngBytes(64, 64);

        var ownerPhoto = await CompleteOwnerPhotoP0Async(taskId, ownerToken, bytes);

        _timeProvider.SetUtcNow(_baseUtc.AddMinutes(2));
        await ReworkP0Async(taskId, ownerToken);
        var worker = await JoinP0WithOwnerInvitationAsync(taskId, ownerToken, "Owner Photo Reader", "0901001323");
        await PublishP0Async(taskId);
        var valid = await ReadP0ProjectionAsync(taskId);
        var row = valid.Photos.Single();
        Assert.Multiple(() =>
        {
            Assert.That(row.RecordOrdinal, Is.Zero);
            Assert.That(row.PhotoOrdinal, Is.Zero);
            Assert.That(row.AttachmentId, Is.EqualTo(ownerPhoto));
            Assert.That(row.ProvenanceKind, Is.EqualTo(CompletionPhotoProvenanceKind.OwnerOrigin));
            Assert.That(row.SourceOwnerUserId, Is.EqualTo(ownerId));
            Assert.That(row.SourceWorkerSessionId, Is.Null);
        });

        var prefix = $"/api/worker-portal/tasks/{taskId}";
        using (var binary = await SendP0Async(HttpMethod.Get, $"{prefix}/photos/{ownerPhoto}", worker))
        {
            Assert.That(binary.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(await binary.Content.ReadAsByteArrayAsync(), Is.EqualTo(bytes));
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var attachment = await db.Attachments.SingleAsync(photo => photo.Id == ownerPhoto);
            Assert.That(attachment.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(attachment.UploadedBy, Is.EqualTo(ownerId));
            db.Entry(attachment).Property(photo => photo.UploadedBy).CurrentValue = null;
            await db.SaveChangesAsync();
        }

        await AssertP0ExportRejectedAsync(taskId, valid.Dataset.Id);
        await AssertP0BadHistoryAsync(taskId, ownerPhoto, worker);
        var version = await GetLatestTaskRowVersionAsync(taskId);
        var historyPath = $"{prefix}/completion-history/0/photos?historyRowVersion={Uri.EscapeDataString(version)}&pageNumber=1&pageSize=10";

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var projectedPhoto = await db.CareTaskCompletionProjectionPhotos.SingleAsync(photo => photo.DatasetId == valid.Dataset.Id);
            db.CareTaskCompletionProjectionPhotos.Remove(projectedPhoto);
            await db.SaveChangesAsync();
        }

        using (var list = await SendP0Async(HttpMethod.Get, historyPath, worker))
        {
            await AssertProblemErrorAsync(list, HttpStatusCode.ServiceUnavailable, WorkerPortalErrors.ProjectionUnavailable.Code);
        }

    }

    [Test]
    public async Task P0_OwnerHistory_WhenUploaderIsExistingNonOwner_RejectsProjectionAndInlineComplete()
    {
        var (_, ownerId, ownerToken, taskId, _) = await SeedOpenTaskAsync(startTask: true);
        var (_, _, _, _, otherUploaderId) = await _client.CreateAndLoginUserAsync(_baseFactory, Roles.OrchardOwner);
        Assert.That(otherUploaderId, Is.Not.EqualTo(ownerId));
        var photoId = await CompleteOwnerPhotoP0Async(taskId, ownerToken, CreateValidStaticPngBytes(64, 64));

        _timeProvider.SetUtcNow(_baseUtc.AddMinutes(2));
        await ReworkP0Async(taskId, ownerToken);
        var worker = await JoinP0WithOwnerInvitationAsync(taskId, ownerToken, "Mismatched Uploader Reader", "0901001330");
        await PublishP0Async(taskId);
        var original = await ReadP0ProjectionAsync(taskId);
        AssertOwnerPhotoP0(original.Photos.Single(), photoId, ownerId);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var attachment = await db.Attachments.SingleAsync(photo => photo.Id == photoId);
            Assert.That(attachment.UploadedBy, Is.EqualTo(ownerId));
            db.Entry(attachment).Property(photo => photo.UploadedBy).CurrentValue = otherUploaderId;
            await db.SaveChangesAsync();
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var attachment = await db.Attachments.AsNoTracking().SingleAsync(photo => photo.Id == photoId);
            var uploaderExists = await db.Users.AnyAsync(user => user.Id == otherUploaderId);
            Assert.Multiple(() =>
            {
                Assert.That(attachment.ActorType, Is.EqualTo(ActorType.User));
                Assert.That(attachment.UploadedBy, Is.EqualTo(otherUploaderId));
                Assert.That(uploaderExists, Is.True);
            });
        }

        await AssertP0ExportRejectedAsync(taskId, original.Dataset.Id);
        await AssertP0BadHistoryAsync(taskId, photoId, worker);
        var prefix = $"/api/worker-portal/tasks/{taskId}";
        var version = await GetLatestTaskRowVersionAsync(taskId);
        var current = await UploadWorkerPhotoSuccessfullyAsync(taskId, worker, CreateValidStaticPngBytes(48, 48), "owner-proof-current.png", "image/png");
        using var complete = await SendP0Async(HttpMethod.Post, $"{prefix}/complete", worker,
            new CompleteWorkerTaskRequest([current.Id], null, version));
        await AssertProblemErrorAsync(complete, HttpStatusCode.ServiceUnavailable, WorkerPortalErrors.ProjectionUnavailable.Code);
        Assert.That((await ReadP0ProjectionAsync(taskId)).Dataset.Id, Is.EqualTo(original.Dataset.Id));
    }

    private static void AssertOwnerPhotoP0(CareTaskCompletionProjectionPhoto photo, Guid attachmentId, Guid ownerId)
    {
        Assert.Multiple(() =>
        {
            Assert.That(photo.RecordOrdinal, Is.Zero);
            Assert.That(photo.PhotoOrdinal, Is.Zero);
            Assert.That(photo.AttachmentId, Is.EqualTo(attachmentId));
            Assert.That(photo.ProvenanceKind, Is.EqualTo(CompletionPhotoProvenanceKind.OwnerOrigin));
            Assert.That(photo.SourceOwnerUserId, Is.EqualTo(ownerId));
            Assert.That(photo.SourceWorkerSessionId, Is.Null);
        });
    }

    private async Task<Guid> CompleteOwnerPhotoP0Async(Guid taskId, string ownerToken, byte[] bytes)
    {
        // Model a historical owner report without permitting owner uploads on hired tasks.
        await SetFixtureMethodAsync(CareTaskExecutionMethod.Personal);
        using var form = new MultipartFormDataContent();
        using var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        form.Add(file, "file", "owner-history.png");
        using var upload = new HttpRequestMessage(HttpMethod.Post, $"/api/care-tasks/{taskId}/photos");
        upload.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);
        upload.Headers.TryAddWithoutValidation("Idempotency-Key", Guid.NewGuid().ToString("N"));
        upload.Content = form;
        using var uploaded = await _client.SendAsync(upload);
        Assert.That(uploaded.StatusCode, Is.EqualTo(HttpStatusCode.Created), await uploaded.Content.ReadAsStringAsync());
        using var uploadedData = JsonDocument.Parse(await uploaded.Content.ReadAsStringAsync());
        var ownerPhoto = uploadedData.RootElement.GetProperty("id").GetGuid();

        using (var completion = await SendP0Async(HttpMethod.Post, $"/api/care-tasks/{taskId}/complete", ownerToken,
                   new { photoAttachmentIds = (Guid[])[ownerPhoto], completionNotes = "Owner photo", rowVersion = await GetLatestTaskRowVersionAsync(taskId) }))
        {
            Assert.That(completion.StatusCode, Is.EqualTo(HttpStatusCode.OK), await completion.Content.ReadAsStringAsync());
        }

        await SetFixtureMethodAsync(CareTaskExecutionMethod.Worker);
        return ownerPhoto;

        async Task SetFixtureMethodAsync(CareTaskExecutionMethod method)
        {
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var task = await db.CareTasks.SingleAsync(row => row.Id == taskId);
            db.Entry(task).Property(row => row.ExecutionMethod).CurrentValue = method;
            await db.SaveChangesAsync();
        }
    }

    private async Task<string> JoinP0WithOwnerInvitationAsync(Guid taskId, string ownerToken, string name, string phone)
    {
        var bootstrap = await BootstrapP0Async(taskId, ownerToken);
        using var join = await SendP0Async(HttpMethod.Post, $"/api/worker-portal/tasks/{taskId}/join", bootstrap.AccessToken,
            new { name, phoneNumber = phone });
        Assert.That(join.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var session = (await join.Content.ReadFromJsonAsync<WorkerJoinSessionResponse>(TestJsonOptions.CaseInsensitive))!;
        return session.AccessToken;
    }

    [Test]
    public async Task P0_PhotoReads_WhenProjectionTagsConflictOrContainEmptySource_RejectPinnedReadsAndHideBinary()
    {
        var (_, ownerId, ownerToken, taskId, _) = await SeedOpenTaskAsync(startTask: true);
        var (tokenA, sidA, workerId) = await JoinWorkerAsync(taskId, "Photo Origin", "0901001324");
        var bytes = CreateValidStaticPngBytes(48, 48);
        var photo = await UploadWorkerPhotoSuccessfullyAsync(taskId, tokenA, bytes, "tag-proof.png", "image/png");
        await CompleteP0Async(taskId, tokenA, photo.Id);
        _timeProvider.SetUtcNow(_baseUtc.AddMinutes(2));
        await ReworkP0Async(taskId, ownerToken);
        var (tokenB, _) = await RejoinP0Async(taskId, ownerToken, workerId, "Photo Origin", "0901001324");
        await PublishP0Async(taskId);
        var exported = await ReadP0ProjectionAsync(taskId);
        AssertP0Photo(exported.Photos.Single(), 0, photo.Id, sidA);

        var prefix = $"/api/worker-portal/tasks/{taskId}";
        var binaryPath = $"{prefix}/photos/{photo.Id}";
        using (var binary = await SendP0Async(HttpMethod.Get, binaryPath, tokenB))
        {
            Assert.That(binary.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(await binary.Content.ReadAsByteArrayAsync(), Is.EqualTo(bytes));
        }

        // Keep the fresh reader and original history proof. Insert a contradictory Current occurrence in the isolated read model.
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var datasetId = exported.Dataset.Id;
            var head = await db.CareTaskCompletionProjectionHeads.SingleAsync(row => row.CareTaskId == taskId);
            var dataset = await db.CareTaskCompletionDatasets.SingleAsync(row => row.Id == datasetId);
            db.Entry(dataset).Property(row => row.HasCurrent).CurrentValue = true;
            var current = CareTaskCompletionProjectionRecord.CreateCurrent(datasetId, _baseUtc, workerId, 1,
                completionNotesIsNull: true, completionNotesChunkCount: 0, reworkReasonIsNull: true, reworkReasonChunkCount: 0);
            db.CareTaskCompletionProjectionRecords.Add(current);
            db.CareTaskCompletionProjectionPhotos.Add(CareTaskCompletionProjectionPhoto.CreateOwnerPhoto(datasetId, -1, 0, photo.Id, ownerId));
            Assert.That(head.PublishDataset(datasetId, head.CoveredCompletionRevision, historyCount: 1, hasCurrent: true, _baseUtc).IsSuccess, Is.True);
            await db.SaveChangesAsync();
        }

        var version = await GetLatestTaskRowVersionAsync(taskId);
        var page = $"historyRowVersion={Uri.EscapeDataString(version)}&pageNumber=1&pageSize=10";
        var currentPath = $"{prefix}/current-completion/photos?{page}";
        var historyPath = $"{prefix}/completion-history/0/photos?{page}";
        await AssertP0PinnedReadRejectedAsync(currentPath, tokenB);
        await AssertP0PinnedReadRejectedAsync(historyPath, tokenB);
        using (var conflicting = await SendP0Async(HttpMethod.Get, binaryPath, tokenB))
        {
            await AssertProblemErrorAsync(conflicting, HttpStatusCode.NotFound, CareTaskErrors.NotFoundCode);
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var current = await db.CareTaskCompletionProjectionPhotos
                .SingleAsync(row => row.DatasetId == exported.Dataset.Id && row.RecordOrdinal == -1);
            db.Entry(current).Property(row => row.SourceOwnerUserId).CurrentValue = Guid.Empty;
            await db.SaveChangesAsync();
        }

        await AssertP0PinnedReadRejectedAsync(currentPath, tokenB);
        await AssertP0PinnedReadRejectedAsync(historyPath, tokenB);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task P0_StagedHistory_WhenAttachmentMetadataIsDirty_RejectsExportAndInlineComplete(bool wrongActor)
    {
        const string workerName = "Dirty Provenance";
        const string phone = "0901001326";
        var (_, _, ownerToken, taskId, _) = await SeedOpenTaskAsync(startTask: true);
        var (tokenA, _, workerId) = await JoinWorkerAsync(taskId, workerName, phone);
        var photo = await UploadWorkerPhotoSuccessfullyAsync(taskId, tokenA, CreateValidStaticPngBytes(48, 48), "dirty-meta.png", "image/png");
        await CompleteP0Async(taskId, tokenA, photo.Id);
        _timeProvider.SetUtcNow(_baseUtc.AddMinutes(2));
        await ReworkP0Async(taskId, ownerToken);
        var (tokenB, _) = await RejoinP0Async(taskId, ownerToken, workerId, workerName, phone);
        await PublishP0Async(taskId);
        var original = await ReadP0ProjectionAsync(taskId);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var attachment = await db.Attachments.SingleAsync(row => row.Id == photo.Id);
            if (wrongActor)
            {
                db.Entry(attachment).Property(row => row.ActorType).CurrentValue = ActorType.BackgroundJob;
            }
            else
            {
                db.Entry(attachment).Property(row => row.DocumentKind).CurrentValue = DocumentKind.FindingPhoto;
            }

            await db.SaveChangesAsync();
        }

        await AssertP0ExportRejectedAsync(taskId, original.Dataset.Id);
        await AssertP0BadHistoryAsync(taskId, photo.Id, tokenB);
        var prefix = $"/api/worker-portal/tasks/{taskId}";
        var version = await GetLatestTaskRowVersionAsync(taskId);
        var current = await UploadWorkerPhotoSuccessfullyAsync(taskId, tokenB, CreateValidStaticPngBytes(64, 64), "new-meta.png", "image/png");
        using var complete = await SendP0Async(HttpMethod.Post, $"{prefix}/complete", tokenB,
            new CompleteWorkerTaskRequest([current.Id], null, version));
        await AssertProblemErrorAsync(complete, HttpStatusCode.ServiceUnavailable, WorkerPortalErrors.ProjectionUnavailable.Code);
        Assert.That((await ReadP0ProjectionAsync(taskId)).Dataset.Id, Is.EqualTo(original.Dataset.Id));
    }

    private async Task AssertP0BadHistoryAsync(Guid taskId, Guid photoId, string workerToken)
    {
        var version = await GetLatestTaskRowVersionAsync(taskId);
        var prefix = $"/api/worker-portal/tasks/{taskId}";
        await AssertP0PinnedReadRejectedAsync(
            $"{prefix}/completion-history/0/photos?historyRowVersion={Uri.EscapeDataString(version)}&pageNumber=1&pageSize=10", workerToken);
        await AssertP0BinaryHiddenAsync(taskId, photoId, workerToken);
    }

    private async Task AssertP0PinnedReadRejectedAsync(string path, string token)
    {
        using var response = await SendP0Async(HttpMethod.Get, path, token);
        await AssertProblemErrorAsync(response, HttpStatusCode.ServiceUnavailable, WorkerPortalErrors.ProjectionUnavailable.Code);
    }

    private async Task AssertP0ExportRejectedAsync(Guid taskId, Guid previousDatasetId)
    {
        using (var act = _factory.Services.CreateScope())
        {
            var coordinator = act.ServiceProvider.GetRequiredService<IWorkerCompletionStagingCoordinator>();
            var result = await coordinator.StageChunkedExportAsync(taskId, maxChunksPerRead: 1);
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(WorkerPortalErrors.ProjectionUnavailable.Code));
        }

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var head = await db.CareTaskCompletionProjectionHeads.AsNoTracking().SingleAsync(row => row.CareTaskId == taskId);
        var aborted = await db.CareTaskCompletionDatasets.AsNoTracking()
            .AnyAsync(row => row.CareTaskId == taskId && row.State == CompletionDatasetState.Aborted);
        Assert.Multiple(() =>
        {
            Assert.That(head.ActiveDatasetId, Is.EqualTo(previousDatasetId));
            Assert.That(aborted, Is.True);
        });
    }

    private async Task<(CareTaskCompletionDataset Dataset, List<CareTaskCompletionProjectionPhoto> Photos)> ReadP0ProjectionAsync(Guid taskId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var head = await db.CareTaskCompletionProjectionHeads.AsNoTracking().SingleAsync(row => row.CareTaskId == taskId);
        var task = await db.CareTasks.AsNoTracking().SingleAsync(row => row.Id == taskId);
        var dataset = await db.CareTaskCompletionDatasets.AsNoTracking().SingleAsync(row => row.Id == head.ActiveDatasetId);
        var photos = await db.CareTaskCompletionProjectionPhotos.AsNoTracking().Where(row => row.DatasetId == dataset.Id).ToListAsync();
        var records = await db.CareTaskCompletionProjectionRecords.AsNoTracking().Where(row => row.DatasetId == dataset.Id).ToListAsync();
        Assert.Multiple(() =>
        {
            Assert.That(head.Status, Is.EqualTo(ProjectionHeadStatus.Ready));
            Assert.That(head.CoveredCompletionRevision, Is.EqualTo(task.CompletionRevision));
            Assert.That(dataset.State, Is.EqualTo(CompletionDatasetState.Published));
            Assert.That(dataset.SourceCompletionRevision, Is.EqualTo(task.CompletionRevision));
            Assert.That(records.Select(row => (row.RecordOrdinal, row.RecordKind)),
                Is.EquivalentTo(records.Select(row => (row.RecordOrdinal, row.RecordOrdinal == -1 ? CompletionRecordKind.Current : CompletionRecordKind.History))));
        });
        return (dataset, photos);
    }

    private static void AssertP0Photo(CareTaskCompletionProjectionPhoto photo, long recordOrdinal, Guid attachmentId, Guid sid)
    {
        Assert.Multiple(() =>
        {
            Assert.That(photo.RecordOrdinal, Is.EqualTo(recordOrdinal));
            Assert.That(photo.PhotoOrdinal, Is.Zero);
            Assert.That(photo.AttachmentId, Is.EqualTo(attachmentId));
            Assert.That(photo.ProvenanceKind, Is.EqualTo(CompletionPhotoProvenanceKind.WorkerSession));
            Assert.That(photo.SourceWorkerSessionId, Is.EqualTo(sid));
            Assert.That(photo.SourceOwnerUserId, Is.Null);
        });
    }

    private async Task AssertP0BindingsAsync(Guid taskId, Guid workerId, Guid photoA, Guid sidA, Guid photoB, Guid sidB)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var bindings = await db.WorkerPhotoBindings.AsNoTracking()
            .Where(row => row.AttachmentId == photoA || row.AttachmentId == photoB).ToDictionaryAsync(row => row.AttachmentId);
        var sessions = await db.WorkerPortalSessions.AsNoTracking()
            .Where(row => row.Id == sidA || row.Id == sidB).ToDictionaryAsync(row => row.Id);
        Assert.Multiple(() =>
        {
            Assert.That(bindings[photoA].WorkerSessionId, Is.EqualTo(sidA));
            Assert.That(bindings[photoB].WorkerSessionId, Is.EqualTo(sidB));
            Assert.That(bindings.Values.Select(row => row.CareTaskId), Is.All.EqualTo(taskId));
            Assert.That(bindings.Values.Select(row => row.WorkerId), Is.All.EqualTo(workerId));
            Assert.That(bindings[photoA].InvitationGeneration, Is.EqualTo(sessions[sidA].InvitationGeneration));
            Assert.That(bindings[photoB].InvitationGeneration, Is.EqualTo(sessions[sidB].InvitationGeneration));
            Assert.That(sessions[sidB].InvitationGeneration, Is.GreaterThan(sessions[sidA].InvitationGeneration));
            Assert.That(sessions[sidB].IssuedAt, Is.GreaterThan(sessions[sidA].IssuedAt));
        });
    }

    private async Task PublishP0Async(Guid taskId)
    {
        using var scope = _factory.Services.CreateScope();
        var coordinator = scope.ServiceProvider.GetRequiredService<IWorkerCompletionStagingCoordinator>();
        var result = await coordinator.StageChunkedExportAsync(taskId, maxChunksPerRead: 1);
        Assert.That(result.IsSuccess, Is.True, result.IsFailure ? result.Error.Code : null);
        var published = await ReadP0ProjectionAsync(taskId);
        Assert.That(published.Dataset.Id, Is.EqualTo(result.Value));
    }

    private async Task AssertP0ExportFenceAsync(Guid taskId, string token, Guid previousDatasetId, string rowVersion)
    {
        using var scope = _factory.Services.CreateScope();
        var coordinator = scope.ServiceProvider.GetRequiredService<IWorkerCompletionStagingCoordinator>();
        var result = await coordinator.StageChunkedExportAsync(taskId, maxChunksPerRead: 1,
            betweenChunksHook: async (_, _) =>
            {
                await PostProgressToInProgressAsync(taskId, token, rowVersion);
            });
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(CommonErrors.ConcurrencyConflict.Code));

        using var verify = _factory.Services.CreateScope();
        var db = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var head = await db.CareTaskCompletionProjectionHeads.AsNoTracking().SingleAsync(row => row.CareTaskId == taskId);
        var aborted = await db.CareTaskCompletionDatasets.AsNoTracking()
            .SingleAsync(row => row.CareTaskId == taskId && row.State == CompletionDatasetState.Aborted);
        Assert.Multiple(() =>
        {
            Assert.That(head.ActiveDatasetId, Is.EqualTo(previousDatasetId));
            Assert.That(aborted.AbortedAt, Is.Not.Null);
            Assert.That(aborted.SourceCompletionRevision, Is.EqualTo(head.CoveredCompletionRevision));
        });
    }

    private async Task CompleteP0Async(Guid taskId, string token, Guid photo)
    {
        var payload = new CompleteWorkerTaskRequest([photo], "Completion provenance", await GetLatestTaskRowVersionAsync(taskId));
        using var response = await SendP0Async(HttpMethod.Post, $"/api/worker-portal/tasks/{taskId}/complete", token, payload);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync());
    }

    private async Task ReworkP0Async(Guid taskId, string ownerToken)
    {
        var payload = new { reworkReason = "Retake completion evidence", rowVersion = await GetLatestTaskRowVersionAsync(taskId) };
        using var response = await SendP0Async(HttpMethod.Post, $"/api/care-tasks/{taskId}/rework", ownerToken, payload);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync());
    }

    private async Task<(string Token, Guid Sid)> RejoinP0Async(Guid taskId, string ownerToken, Guid workerId, string name, string phone)
    {
        var ownerPath = $"/api/care-tasks/{taskId}";
        var workerPath = $"/api/worker-portal/tasks/{taskId}";
        var bootstrapData = await BootstrapP0Async(taskId, ownerToken);
        using var request = await SendP0Async(HttpMethod.Post, $"{workerPath}/rejoin-requests", bootstrapData.AccessToken,
            new { name, phoneNumber = phone });
        Assert.That(request.StatusCode, Is.EqualTo(HttpStatusCode.Accepted));
        var receipt = (await request.Content.ReadFromJsonAsync<WorkerRecoveryReceiptResponse>(TestJsonOptions.CaseInsensitive))!;

        using var queue = await SendP0Async(HttpMethod.Get, $"{ownerPath}/worker-rejoin-requests?pageNumber=1&pageSize=20", ownerToken);
        Assert.That(queue.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var queueData = (await queue.Content.ReadFromJsonAsync<PaginatedList<WorkerRejoinRequestItemResponse>>(TestJsonOptions.CaseInsensitive))!;
        var item = queueData.Items.Single(row => row.RequestId == receipt.RequestId);

        using var approval = await SendP0Async(HttpMethod.Post, $"{ownerPath}/worker-rejoin-requests/{receipt.RequestId}/approve", ownerToken,
            new { requestRowVersion = item.RequestRowVersion, taskRowVersion = item.TaskRowVersion, selectedWorkerId = workerId });
        Assert.That(approval.StatusCode, Is.EqualTo(HttpStatusCode.OK), await approval.Content.ReadAsStringAsync());

        using var redeem = await SendP0Async(HttpMethod.Post, $"{workerPath}/rejoin-requests/{receipt.RequestId}/redeem", receipt.AccessToken);
        Assert.That(redeem.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var redeemed = (await redeem.Content.ReadFromJsonAsync<WorkerJoinSessionResponse>(TestJsonOptions.CaseInsensitive))!;
        Assert.That(redeemed.WorkerId, Is.EqualTo(workerId));
        var sid = Guid.Parse(new JwtSecurityTokenHandler { MapInboundClaims = false }
            .ReadJwtToken(redeemed.AccessToken).Claims.Single(claim => claim.Type == "sid").Value);
        return (redeemed.AccessToken, sid);
    }

    private async Task<WorkerBootstrapResponse> BootstrapP0Async(Guid taskId, string ownerToken)
    {
        var ownerPath = $"/api/care-tasks/{taskId}";
        using var invitation = await SendP0Async(HttpMethod.Post, $"{ownerPath}/worker-invitation", ownerToken,
            new { rowVersion = await GetLatestTaskRowVersionAsync(taskId) });
        Assert.That(invitation.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var invitationData = (await invitation.Content.ReadFromJsonAsync<WorkerInvitationResponse>(TestJsonOptions.CaseInsensitive))!;
        var queryParts = invitationData.InvitationUrl.Split("token=", 2, StringSplitOptions.None);
        Assert.That(queryParts, Has.Length.EqualTo(2));
        var rawToken = Uri.UnescapeDataString(queryParts[1].Split('&', 2)[0]);

        using var bootstrap = await SendP0Async(HttpMethod.Post, "/api/worker-portal/bootstrap", null, new { invitationToken = rawToken });
        Assert.That(bootstrap.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        return (await bootstrap.Content.ReadFromJsonAsync<WorkerBootstrapResponse>(TestJsonOptions.CaseInsensitive))!;
    }

    private async Task<HttpResponseMessage> SendP0Async(HttpMethod method, string path, string? token, object? payload = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        if (payload is not null)
        {
            request.Content = JsonContent.Create(payload);
        }

        return await _client.SendAsync(request);
    }
}
