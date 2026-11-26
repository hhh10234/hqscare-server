using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.ValueObjects;

namespace HQSCare.Application.Features.WorkerPortal.Projection;

public static class WorkerCompletionSemanticEquivalenceValidator
{
    public static Result<string> Verify(
        TaskCompletionPayload? sourcePayload,
        IReadOnlyList<CareTaskCompletionProjectionRecord> records,
        IReadOnlyList<CareTaskCompletionProjectionPhoto> photos,
        IReadOnlyList<CareTaskCompletionProjectionTextChunk> textChunks)
    {
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(photos);
        ArgumentNullException.ThrowIfNull(textChunks);

        if (sourcePayload is null || sourcePayload.IsEmpty)
        {
            if (records.Count != 0 || photos.Count != 0 || textChunks.Count != 0)
            {
                return Result.Failure<string>(WorkerPortalErrors.ProjectionUnavailable);
            }

            return Result.Success(ComputeSha256Hex("EMPTY"));
        }

        var recordMap = new Dictionary<long, CareTaskCompletionProjectionRecord>();
        foreach (var record in records)
        {
            if (!recordMap.TryAdd(record.RecordOrdinal, record))
            {
                return Result.Failure<string>(WorkerPortalErrors.ProjectionUnavailable);
            }
        }

        var expectedRecordCount = sourcePayload.History.Count + (sourcePayload.Current is null ? 0 : 1);
        if (recordMap.Count != expectedRecordCount)
        {
            return Result.Failure<string>(WorkerPortalErrors.ProjectionUnavailable);
        }

        var photoGroups = photos
            .GroupBy(p => p.RecordOrdinal)
            .ToDictionary(g => g.Key, g => g.OrderBy(p => p.PhotoOrdinal).ToList());

        var chunkGroups = textChunks
            .GroupBy(c => (c.RecordOrdinal, c.TextField))
            .ToDictionary(g => g.Key, g => g.OrderBy(c => c.ChunkOrdinal).ToList());

        foreach (var ordinal in photoGroups.Keys)
        {
            if (!recordMap.ContainsKey(ordinal))
            {
                return Result.Failure<string>(WorkerPortalErrors.ProjectionUnavailable);
            }
        }

        foreach (var key in chunkGroups.Keys)
        {
            if (!recordMap.ContainsKey(key.RecordOrdinal)
                || (!string.Equals(key.TextField, "completionNotes", StringComparison.Ordinal)
                    && !string.Equals(key.TextField, "reworkReason", StringComparison.Ordinal)))
            {
                return Result.Failure<string>(WorkerPortalErrors.ProjectionUnavailable);
            }
        }

        var canonical = new StringBuilder();

        if (sourcePayload.Current is not null)
        {
            if (!recordMap.TryGetValue(CareTaskCompletionProjectionRecord.CurrentRecordOrdinal, out var curRec)
                || curRec.RecordKind != CompletionRecordKind.Current)
            {
                return Result.Failure<string>(WorkerPortalErrors.ProjectionUnavailable);
            }

            var check = VerifySingleRecord(
                sourcePayload.Current,
                curRec,
                photoGroups,
                chunkGroups,
                canonical);
            if (check.IsFailure)
            {
                return Result.Failure<string>(check.Error);
            }
        }

        for (var i = 0; i < sourcePayload.History.Count; i++)
        {
            if (!recordMap.TryGetValue(i, out var histRec) || histRec.RecordKind != CompletionRecordKind.History)
            {
                return Result.Failure<string>(WorkerPortalErrors.ProjectionUnavailable);
            }

            var check = VerifySingleRecord(
                sourcePayload.History[i],
                histRec,
                photoGroups,
                chunkGroups,
                canonical);
            if (check.IsFailure)
            {
                return Result.Failure<string>(check.Error);
            }
        }

        return Result.Success(ComputeSha256Hex(canonical.ToString()));
    }

    private static Result VerifySingleRecord(
        TaskCompletionRecord source,
        CareTaskCompletionProjectionRecord record,
        Dictionary<long, List<CareTaskCompletionProjectionPhoto>> photoGroups,
        Dictionary<(long RecordOrdinal, string TextField), List<CareTaskCompletionProjectionTextChunk>> chunkGroups,
        StringBuilder canonical)
    {
        if (record.CompletedAt != source.CompletedAt
            || record.CompletedByWorkerId != source.CompletedByWorkerId
            || record.ReworkRequestedAt != source.ReworkRequestedAt
            || record.ReworkRequestedByUserId != source.ReworkRequestedByUserId
            || record.PhotoCount != source.PhotoAttachmentIds.Count)
        {
            return Result.Failure(WorkerPortalErrors.ProjectionUnavailable);
        }

        photoGroups.TryGetValue(record.RecordOrdinal, out var recordPhotos);
        var actualPhotos = recordPhotos ?? [];
        if (actualPhotos.Count != source.PhotoAttachmentIds.Count)
        {
            return Result.Failure(WorkerPortalErrors.ProjectionUnavailable);
        }

        for (var p = 0; p < actualPhotos.Count; p++)
        {
            var photo = actualPhotos[p];
            if (photo.PhotoOrdinal != p || photo.AttachmentId != source.PhotoAttachmentIds[p])
            {
                return Result.Failure(WorkerPortalErrors.ProjectionUnavailable);
            }

            var hasValidProvenance = photo.ProvenanceKind switch
            {
                CompletionPhotoProvenanceKind.WorkerSession =>
                    photo.SourceWorkerSessionId is not null
                    && photo.SourceWorkerSessionId != Guid.Empty
                    && photo.SourceOwnerUserId is null,
                CompletionPhotoProvenanceKind.OwnerOrigin =>
                    photo.SourceOwnerUserId is not null
                    && photo.SourceOwnerUserId != Guid.Empty
                    && photo.SourceWorkerSessionId is null,
                _ => false
            };

            if (!hasValidProvenance)
            {
                return Result.Failure(WorkerPortalErrors.ProjectionUnavailable);
            }
        }

        var notesVerify = VerifyTextField(
            record.RecordOrdinal,
            "completionNotes",
            source.CompletionNotes,
            record.CompletionNotesIsNull,
            record.CompletionNotesChunkCount,
            chunkGroups);
        if (notesVerify.IsFailure)
        {
            return notesVerify;
        }

        var reworkVerify = VerifyTextField(
            record.RecordOrdinal,
            "reworkReason",
            source.ReworkReason,
            record.ReworkReasonIsNull,
            record.ReworkReasonChunkCount,
            chunkGroups);
        if (reworkVerify.IsFailure)
        {
            return reworkVerify;
        }

        canonical
            .Append(record.RecordOrdinal.ToString(CultureInfo.InvariantCulture)).Append('|')
            .Append(record.CompletedAt.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture)).Append('|')
            .Append(record.CompletedByWorkerId?.ToString("N") ?? "-").Append('|')
            .Append(record.ReworkRequestedAt?.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture) ?? "-").Append('|')
            .Append(record.ReworkRequestedByUserId?.ToString("N") ?? "-").Append('|')
            .Append(string.Join(',', actualPhotos.Select(p => $"{p.PhotoOrdinal}:{p.AttachmentId:N}:{p.ProvenanceKind}"))).Append('|')
            .Append(source.CompletionNotes is null ? "NULL" : source.CompletionNotes.Length.ToString(CultureInfo.InvariantCulture)).Append('|')
            .Append(source.CompletionNotes ?? string.Empty).Append('|')
            .Append(source.ReworkReason is null ? "NULL" : source.ReworkReason.Length.ToString(CultureInfo.InvariantCulture)).Append('|')
            .Append(source.ReworkReason ?? string.Empty).AppendLine();

        return Result.Success();
    }

    private static Result VerifyTextField(
        long recordOrdinal,
        string fieldName,
        string? expectedText,
        bool isNullFlag,
        int expectedChunkCount,
        Dictionary<(long RecordOrdinal, string TextField), List<CareTaskCompletionProjectionTextChunk>> chunkGroups)
    {
        var chunked = WorkerCompletionTextChunker.Chunk(expectedText);
        if (chunked.IsFailure)
        {
            return Result.Failure(WorkerPortalErrors.ProjectionUnavailable);
        }

        if (chunked.Value.IsNull != isNullFlag || chunked.Value.ChunkCount != expectedChunkCount)
        {
            return Result.Failure(WorkerPortalErrors.ProjectionUnavailable);
        }

        chunkGroups.TryGetValue((recordOrdinal, fieldName), out var storedChunks);
        var actualChunks = storedChunks ?? [];
        if (actualChunks.Count != expectedChunkCount)
        {
            return Result.Failure(WorkerPortalErrors.ProjectionUnavailable);
        }

        for (var i = 0; i < actualChunks.Count; i++)
        {
            if (actualChunks[i].ChunkOrdinal != i
                || !string.Equals(actualChunks[i].Text, chunked.Value.Chunks[i].Text, StringComparison.Ordinal))
            {
                return Result.Failure(WorkerPortalErrors.ProjectionUnavailable);
            }
        }

        return Result.Success();
    }

    private static string ComputeSha256Hex(string input)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexStringLower(hash);
    }
}
