namespace HQSCare.Application.Features.Commitments.DTOs;

// Accepted* are the terms the orchard agreed to (NULL snapshot only for commitments withdrawn before AMENDMENT-v0.6);
// CurrentTermsVersion is the item's version now, so the owner sees what changed (UC-090).
public sealed record OutputCommitmentDetailDto(Guid Id, Guid MemberOrchardId, Guid SupplyRequestItemId,
    decimal CommittedQuantity, DateOnly CommitmentDate, DateTimeOffset CommittedAt, string? Notes,
    DateTimeOffset? DeletedAt, byte[] RowVersion, int AcceptedTermsVersion, int CurrentTermsVersion, bool NeedsReconfirmation,
    string? AcceptedQualityCriteria, decimal? AcceptedMemberPurchasePrice);
