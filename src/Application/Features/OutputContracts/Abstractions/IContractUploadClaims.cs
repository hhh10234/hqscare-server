using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.OutputContracts;

public sealed record ClaimedContractUpload(Guid UploadId, Guid AttachmentId);

public interface IContractUploadClaims
{
    // Stages tracked claims for staged uploads of the given purpose; the command unit of work saves them atomically.
    // Commercial uploads must be unbound; final delivery receipts must target <paramref name="contractId"/>.
    Task<Result<IReadOnlyList<ClaimedContractUpload>>> StageClaimsAsync(Guid contractId, ContractDocumentPurpose purpose,
        IReadOnlyList<Guid> uploadIds, IReadOnlyDictionary<string, string> rowVersions, CancellationToken ct);
}
