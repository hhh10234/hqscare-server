using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.OfferResponses;

// UC-092: what the owner sees for each allocation of their orchard; quantities are in the contract item's unit.
public sealed record OrchardAllocationResponse(Guid Id, Guid SupplyRequestItemId, Guid OutputContractId, string ContractCode, string RequestCode,
    string FruitTypeName, string? VarietyName, string? Grade, string UnitCode, decimal AllocatedQuantity, decimal AcceptedQuantity,
    OfferResponseStatus ResponseStatus, DateOnly? ResponseDeadline, string? DeclineReason, DateOnly DeliveryDeadline,
    Guid? CommitmentId, decimal? CommittedQuantity, decimal? PendingAdjustmentQuantity, byte[] RowVersion)
{
    // B6 (AMENDMENT-v0.9 §8): what the cooperative pays for the quantity the orchard is asked to accept.
    public decimal? MemberPurchasePrice { get; init; }
    public decimal? DowngradedMemberPrice { get; init; }
    public decimal ServiceFeePerUnit { get; init; }
}

public sealed record OfferResultResponse(Guid Id, OfferResponseStatus ResponseStatus, decimal OfferedQuantity, decimal AcceptedQuantity);

// UC-094: adjustment requests of one contract for the cooperative.
public sealed record CommitmentAdjustmentResponse(Guid Id, Guid OutputCommitmentId, Guid MemberOrchardId, string OrchardName,
    Guid SupplyRequestItemId, string UnitCode, decimal PreviousQuantity, decimal RequestedQuantity, string Reason,
    CommitmentAdjustmentStatus Status, DateTimeOffset CreatedAt, DateTimeOffset? DecidedAt, string? DecisionNote, byte[] RowVersion);

public sealed record CommitmentAdjustmentResultResponse(Guid Id, CommitmentAdjustmentStatus Status, decimal RequestedQuantity);
