using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.Commitments.Contracts;

public sealed record CommitmentBatchResultResponse(IReadOnlyList<CommitmentMutationResponse> Items);

public sealed record CommitmentMutationResponse
{
    private readonly Func<byte[]> _version;
    public Guid Id { get; }
    public Guid SupplyRequestItemId { get; }
    public decimal CommittedQuantity { get; }
    public DateTimeOffset? DeletedAt { get; }
    public int AcceptedTermsVersion { get; }
    public byte[] RowVersion => _version();

    public CommitmentMutationResponse(Guid id, Guid supplyRequestItemId, decimal committedQuantity, DateTimeOffset? deletedAt,
        int acceptedTermsVersion, Func<byte[]> version)
    {
        Id = id;
        SupplyRequestItemId = supplyRequestItemId;
        CommittedQuantity = committedQuantity;
        DeletedAt = deletedAt;
        AcceptedTermsVersion = acceptedTermsVersion;
        _version = version;
    }

    // The row version is read after the unit of work saves, so the response carries the new token.
    public static CommitmentMutationResponse From(OutputCommitment commitment) => new(commitment.Id, commitment.SupplyRequestItemId,
        commitment.CommittedQuantity, commitment.DeletedAt, commitment.AcceptedTermsVersion, () => commitment.RowVersion);
}

public sealed record ContractCommitmentSummaryResponse(Guid ContractId, IReadOnlyList<ContractCommitmentItemSummaryResponse> Items);

// AwaitingReconfirmationQuantity is the part of TotalCommitted whose terms changed after the orchard committed (UC-026 Step 3.2).
public sealed record ContractCommitmentItemSummaryResponse(Guid ContractItemId, Guid UnitId, decimal RequiredQuantity,
    decimal TotalCommitted, decimal Shortage, decimal Surplus, bool IsProvisional, decimal AwaitingReconfirmationQuantity,
    int ParticipatingOrchards);

public sealed record OrchardCommitmentDetailResponse(Guid Id, Guid MemberOrchardId, Guid SupplyRequestItemId,
    Guid ContractItemId, decimal CommittedQuantity, DateOnly CommitmentDate, DateTimeOffset CommittedAt,
    string? Notes, byte[] RowVersion, int AcceptedTermsVersion, bool NeedsReconfirmation);

// Accepted* are the terms the orchard agreed to (NULL snapshot only for commitments withdrawn before AMENDMENT-v0.6);
// CurrentTermsVersion is the item's version now, so the owner sees what changed (UC-090).
public sealed record OutputCommitmentDetailResponse(Guid Id, Guid MemberOrchardId, Guid SupplyRequestItemId,
    decimal CommittedQuantity, DateOnly CommitmentDate, DateTimeOffset CommittedAt, string? Notes,
    DateTimeOffset? DeletedAt, byte[] RowVersion, int AcceptedTermsVersion, int CurrentTermsVersion, bool NeedsReconfirmation,
    string? AcceptedQualityCriteria, decimal? AcceptedMemberPurchasePrice, decimal AcceptedServiceFeePerUnit);
