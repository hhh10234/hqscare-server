namespace HQSCare.Application.Features.Commitments.DTOs;

public sealed record OutputCommitmentDetailDto(Guid Id, Guid MemberOrchardId, Guid SupplyRequestItemId,
    decimal CommittedQuantity, DateOnly CommitmentDate, DateTimeOffset CommittedAt, string? Notes,
    DateTimeOffset? DeletedAt, byte[] RowVersion);
