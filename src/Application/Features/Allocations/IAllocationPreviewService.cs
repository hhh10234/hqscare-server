using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Allocations;

public sealed record AllocationPreviewDto(Guid ContractId, byte[] RowVersion, string SnapshotToken,
    IReadOnlyList<AllocationPair> Pairs, IReadOnlyList<AllocationWarning> Warnings);

public interface IAllocationPreviewService
{
    Task<Result<AllocationPatchResult>> ValidateSnapshotAsync(Guid contractId, IReadOnlyList<AllocationPair> pairs,
        string snapshotToken, byte[] rowVersion, CancellationToken ct);
    Task<Result<AllocationPreviewDto>> PreviewAsync(Guid contractId, IReadOnlyList<AllocationPair> pairs, CancellationToken ct);
}
