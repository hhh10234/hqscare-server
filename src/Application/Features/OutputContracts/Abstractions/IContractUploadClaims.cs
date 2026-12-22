using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.OutputContracts;

public sealed record ClaimedContractUpload(Guid UploadId, Guid AttachmentId);

// GBR-24: a shipment document or payment receipt belongs to that record, not to the contract in general.
public sealed record AttachmentOwner(string EntityType, Guid EntityId);

public interface IContractUploadClaims
{
    // Stages tracked claims for staged uploads of the given purpose; the command unit of work saves them atomically.
    // Commercial uploads must be unbound; final delivery receipts must target <paramref name="contractId"/>.
    Task<Result<IReadOnlyList<ClaimedContractUpload>>> StageClaimsAsync(Guid contractId, ContractDocumentPurpose purpose,
        IReadOnlyList<Guid> uploadIds, IReadOnlyDictionary<string, string> rowVersions, CancellationToken ct,
        AttachmentOwner? owner = null);
}
