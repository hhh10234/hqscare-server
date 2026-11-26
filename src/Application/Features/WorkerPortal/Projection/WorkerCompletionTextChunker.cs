using System.Buffers;
using System.Text;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;

namespace HQSCare.Application.Features.WorkerPortal.Projection;

public sealed record WorkerCompletionTextChunkSlice(long ChunkOrdinal, string Text);

public sealed record WorkerCompletionTextChunkResult(
    bool IsNull,
    int ChunkCount,
    IReadOnlyList<WorkerCompletionTextChunkSlice> Chunks);

public static class WorkerCompletionTextChunker
{
    public const int MaxScalarsPerChunk = 2048;

    public static Result<WorkerCompletionTextChunkResult> Chunk(string? text)
    {
        if (text is null)
        {
            return Result.Success(new WorkerCompletionTextChunkResult(
                IsNull: true,
                ChunkCount: 0,
                Chunks: []));
        }

        if (text.Length == 0)
        {
            return Result.Success(new WorkerCompletionTextChunkResult(
                IsNull: false,
                ChunkCount: 0,
                Chunks: []));
        }

        var chunks = new List<WorkerCompletionTextChunkSlice>();
        var span = text.AsSpan();
        var index = 0;
        var chunkStart = 0;
        var chunkRunes = 0;
        var chunkUtf16Units = 0;
        long chunkOrdinal = 0;

        while (index < span.Length)
        {
            var status = Rune.DecodeFromUtf16(span[index..], out _, out var charsConsumed);
            if (status != OperationStatus.Done || charsConsumed <= 0)
            {
                return Result.Failure<WorkerCompletionTextChunkResult>(WorkerPortalErrors.ProjectionUnavailable);
            }

            if (chunkRunes + 1 > MaxScalarsPerChunk || chunkUtf16Units + charsConsumed > MaxScalarsPerChunk)
            {
                chunks.Add(new WorkerCompletionTextChunkSlice(
                    chunkOrdinal,
                    text.Substring(chunkStart, index - chunkStart)));
                chunkOrdinal++;
                chunkStart = index;
                chunkRunes = 0;
                chunkUtf16Units = 0;
            }

            chunkRunes++;
            chunkUtf16Units += charsConsumed;
            index += charsConsumed;
        }

        if (index > chunkStart)
        {
            chunks.Add(new WorkerCompletionTextChunkSlice(
                chunkOrdinal,
                text.Substring(chunkStart, index - chunkStart)));
        }

        return Result.Success(new WorkerCompletionTextChunkResult(
            IsNull: false,
            ChunkCount: chunks.Count,
            Chunks: chunks));
    }
}
