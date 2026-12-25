using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.BuyerShipments.Contracts;

// UC-095 step 2: what is still to be shipped per contract item and the proposed quantity of every lot that can be shipped.
public sealed record ShipmentProposalResponse(IReadOnlyList<ShipmentProposalItemResponse> Items);

public sealed record ShipmentProposalItemResponse(Guid ContractItemId, decimal RequiredQuantity, decimal TolerancePercent, decimal NetShippedQuantity,
    decimal RemainingQuantity, IReadOnlyList<ShipmentProposalLineResponse> Lines);

public sealed record ShipmentProposalLineResponse(Guid DeliveryLotId, string LotCode, string OrchardName, string? Grade, DateOnly DeliveryDate,
    decimal UnshippedQuantity, decimal ProposedQuantity)
{
    // The shipment date cannot be before this day: the earlier of the declared delivery and the weighing.
    public DateOnly ArrivedOn { get; init; }
}

public sealed record BuyerShipmentResponse(Guid Id, string ShipmentCode, DateOnly ShipmentDate, string? Note, DateTimeOffset CreatedAt,
    IReadOnlyList<BuyerShipmentLineResponse> Lines, IReadOnlyList<BuyerReturnResponse> Returns, IReadOnlyList<ShipmentDocumentResponse> Documents);

public sealed record BuyerShipmentLineResponse(Guid Id, Guid DeliveryLotId, string LotCode, Guid ContractItemId, Guid MemberOrchardId, string OrchardName,
    string? Grade, decimal Quantity, decimal ReturnedQuantity);

public sealed record BuyerReturnResponse(Guid Id, DateOnly ReturnDate, BuyerReturnReason ReasonGroup, string? Note, DateTimeOffset CreatedAt,
    IReadOnlyList<BuyerReturnLineResponse> Lines);

public sealed record BuyerReturnLineResponse(Guid ShipmentLineId, decimal Quantity);

public sealed record ShipmentDocumentResponse(Guid AttachmentId, string FileName, string ContentType)
{
    // GBR-156: a removed delivery note is still named here with its reason but can no longer be read.
    public DateTimeOffset? RemovedAt { get; init; }
    public string? RemovalReason { get; init; }
}

public sealed record ShipmentMutationResponse(Guid Id);
