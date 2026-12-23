using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.OutputContracts;

// A document of the contract or of one of its shipments and payments, with whether it was already taken out.
public sealed record ContractDocument(Attachment Attachment, bool Removed);

public interface IContractDocumentStore
{
    // Null for an unknown document and for a document of another contract.
    Task<ContractDocument?> FindAsync(Guid contractId, Guid attachmentId, CancellationToken ct);
    Task AddRemovalAsync(ContractDocumentRemoval removal, CancellationToken ct);
}
