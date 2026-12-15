using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.Commitments.DTOs;

public sealed record CommitmentBatchResultDto(IReadOnlyList<CommitmentMutationDto> Items);

public sealed record CommitmentMutationDto
{
    private readonly Func<byte[]> _version;
    public Guid Id { get; }
    public Guid SupplyRequestItemId { get; }
    public decimal CommittedQuantity { get; }
    public DateTimeOffset? DeletedAt { get; }
    public int AcceptedTermsVersion { get; }
    public byte[] RowVersion => _version();

    public CommitmentMutationDto(Guid id, Guid supplyRequestItemId, decimal committedQuantity, DateTimeOffset? deletedAt,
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
    public static CommitmentMutationDto From(OutputCommitment commitment) => new(commitment.Id, commitment.SupplyRequestItemId,
        commitment.CommittedQuantity, commitment.DeletedAt, commitment.AcceptedTermsVersion, () => commitment.RowVersion);
}
