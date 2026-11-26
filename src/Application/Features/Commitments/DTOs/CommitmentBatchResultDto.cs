namespace HQSCare.Application.Features.Commitments.DTOs;

public sealed record CommitmentBatchResultDto(IReadOnlyList<CommitmentMutationDto> Items);

public sealed record CommitmentMutationDto
{
    private readonly Func<byte[]> _version;
    public Guid Id { get; }
    public Guid SupplyRequestItemId { get; }
    public decimal CommittedQuantity { get; }
    public DateTimeOffset? DeletedAt { get; }
    public byte[] RowVersion => _version();

    public CommitmentMutationDto(Guid id, Guid supplyRequestItemId, decimal committedQuantity, DateTimeOffset? deletedAt, Func<byte[]> version)
    {
        Id = id;
        SupplyRequestItemId = supplyRequestItemId;
        CommittedQuantity = committedQuantity;
        DeletedAt = deletedAt;
        _version = version;
    }
}
