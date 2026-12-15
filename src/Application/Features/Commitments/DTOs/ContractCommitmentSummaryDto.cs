namespace HQSCare.Application.Features.Commitments.DTOs;

public sealed record ContractCommitmentSummaryDto(Guid ContractId, IReadOnlyList<ContractCommitmentItemSummaryDto> Items);
// AwaitingReconfirmationQuantity is the part of TotalCommitted whose terms changed after the orchard committed (UC-026 Step 3.2).
public sealed record ContractCommitmentItemSummaryDto(Guid ContractItemId, Guid UnitId, decimal RequiredQuantity,
    decimal TotalCommitted, decimal Shortage, decimal Surplus, bool IsProvisional, decimal AwaitingReconfirmationQuantity);
public sealed record OrchardCommitmentDetailDto(Guid Id, Guid MemberOrchardId, Guid SupplyRequestItemId,
    Guid ContractItemId, decimal CommittedQuantity, DateOnly CommitmentDate, DateTimeOffset CommittedAt,
    string? Notes, byte[] RowVersion, int AcceptedTermsVersion, bool NeedsReconfirmation);
