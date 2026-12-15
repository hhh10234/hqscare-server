namespace HQSCare.Application.Features.Commitments.Contracts;

public sealed record CommitmentBatchResultResponse(IReadOnlyList<CommitmentMutationResponse> Items);

public sealed record CommitmentMutationResponse
{
    private readonly Func<byte[]> _version;
    public Guid Id { get; }
    public Guid SupplyRequestItemId { get; }
    public decimal CommittedQuantity { get; }
    public DateTimeOffset? DeletedAt { get; }
    public byte[] RowVersion => _version();

    public CommitmentMutationResponse(Guid id, Guid supplyRequestItemId, decimal committedQuantity, DateTimeOffset? deletedAt, Func<byte[]> version)
    {
        Id = id;
        SupplyRequestItemId = supplyRequestItemId;
        CommittedQuantity = committedQuantity;
        DeletedAt = deletedAt;
        _version = version;
    }
}

public sealed record ContractCommitmentSummaryResponse(Guid ContractId, IReadOnlyList<ContractCommitmentItemSummaryResponse> Items);

public sealed record ContractCommitmentItemSummaryResponse(Guid ContractItemId, Guid UnitId, decimal RequiredQuantity,
    decimal TotalCommitted, decimal Shortage, decimal Surplus, bool IsProvisional);

public sealed record OrchardCommitmentDetailResponse(Guid Id, Guid MemberOrchardId, Guid SupplyRequestItemId,
    Guid ContractItemId, decimal CommittedQuantity, DateOnly CommitmentDate, DateTimeOffset CommittedAt,
    string? Notes, byte[] RowVersion);

public sealed record OutputCommitmentDetailResponse(Guid Id, Guid MemberOrchardId, Guid SupplyRequestItemId,
    decimal CommittedQuantity, DateOnly CommitmentDate, DateTimeOffset CommittedAt, string? Notes,
    DateTimeOffset? DeletedAt, byte[] RowVersion);
