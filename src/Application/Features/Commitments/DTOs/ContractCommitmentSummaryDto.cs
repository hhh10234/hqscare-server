namespace HQSCare.Application.Features.Commitments.DTOs;

public sealed record ContractCommitmentSummaryDto(Guid ContractId, IReadOnlyList<ContractCommitmentItemSummaryDto> Items);
public sealed record ContractCommitmentItemSummaryDto(Guid ContractItemId, Guid UnitId, decimal RequiredQuantity,
    decimal TotalCommitted, decimal Shortage, decimal Surplus, bool IsProvisional);
public sealed record OrchardCommitmentDetailDto(Guid Id, Guid MemberOrchardId, Guid SupplyRequestItemId,
    Guid ContractItemId, decimal CommittedQuantity, DateOnly CommitmentDate, DateTimeOffset CommittedAt,
    string? Notes, byte[] RowVersion);
