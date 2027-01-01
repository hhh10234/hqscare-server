using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.OutputContracts.Contracts;
using HQSCare.Application.Features.OutputContracts.Queries.GetOutputContracts;

namespace HQSCare.Application.Features.OutputContracts;

public interface IOutputContractQueries
{
    Task<PaginatedList<OutputContractSummaryResponse>> GetPagedAsync(GetOutputContractsQuery query, CancellationToken ct);
    Task<OutputContractDetailResponse?> GetDetailAsync(Guid id, CancellationToken ct);
    Task<OutputContractReferences> GetReferencesAsync(IReadOnlyList<Guid> fruitIds,
        IReadOnlyList<Guid> unitIds, IReadOnlyList<Guid> varietyIds, CancellationToken ct);

    // Reads QC-accepted totals per contract item and whether any delivery lot still awaits inspection, under the contract lock.
    Task<OutputContractCompletionState> GetCompletionStateAsync(Guid contractId, CancellationToken ct);

    Task<bool> ContractExistsAsync(Guid contractId, CancellationToken ct);
    Task<PaginatedList<ContractAmendmentResponse>> GetAmendmentsPagedAsync(Guid contractId, int pageNumber, int pageSize, CancellationToken ct);
    Task<PaginatedList<AttachmentMetadataResponse>> GetAttachmentsPagedAsync(Guid contractId, int pageNumber, int pageSize, CancellationToken ct);
    Task<ContractAttachmentFile?> FindAttachmentFileAsync(Guid contractId, Guid attachmentId, CancellationToken ct);
}

public sealed record OutputContractReferences(IReadOnlyList<Guid> FruitIds, IReadOnlyList<Guid> UnitIds,
    IReadOnlyDictionary<Guid, Guid> VarietyFruitIds, IReadOnlyDictionary<Guid, string>? UnitCodes = null);

// HasDeliveryLots counts every lot of the contract except cancelled ones (GBR-121); it decides whether the contract can be cancelled.
public sealed record OutputContractCompletionState(IReadOnlyDictionary<Guid, decimal> AcceptedByItem, bool HasPendingLots,
    bool HasDeliveryLots = false);

public sealed record ContractAttachmentFile(string ObjectKey, string FileName);

public sealed class AttachmentContent(Stream content, long length, string fileName) : IAsyncDisposable
{
    public Stream Content { get; } = content;
    public long Length { get; } = length;
    public string FileName { get; } = fileName;

    public ValueTask DisposeAsync() => Content.DisposeAsync();
}
