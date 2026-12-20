using HQSCare.Domain.Common;
using HQSCare.Application.Features.Allocations.Contracts;
using HQSCare.Application.Features.Allocations.Common;

namespace HQSCare.Application.Features.Allocations;

public interface IAllocationPreviewService
{
    Task<Result<AllocationPatchResult>> ValidateSnapshotAsync(Guid contractId, IReadOnlyList<AllocationPair> pairs,
        string snapshotToken, byte[] rowVersion, CancellationToken ct);
    Task<Result<AllocationPreviewResponse>> PreviewAsync(Guid contractId, IReadOnlyList<AllocationPair> pairs, CancellationToken ct);
}
