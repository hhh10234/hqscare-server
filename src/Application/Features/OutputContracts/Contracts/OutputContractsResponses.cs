using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.OutputContracts.Contracts;

// One row of the contract list; prices and items stay in the detail.
public sealed record OutputContractSummaryResponse(Guid Id, string ContractCode, string BuyerName, OutputContractStatus Status,
    DateOnly SigningDate, DateOnly ExpiryDate);

public sealed record AttachmentMetadataResponse(Guid Id, string DocumentKind, string FileName, string ContentType, long FileSize,
    DateTimeOffset UploadedAt, bool IsPrimary)
{
    // GBR-156: a removed document stays in the list with its reason but can no longer be read.
    public DateTimeOffset? RemovedAt { get; init; }
    public string? RemovedByName { get; init; }
    public string? RemovalReason { get; init; }
}

// PreviousValues/NewValues are JSON snapshots of the contract header and items.
public sealed record ContractAmendmentResponse(Guid Id, Guid ActorId, string? ActorName, DateTimeOffset OccurredAt, string Reason,
    string PreviousValues, string NewValues, Guid? AppendixAttachmentId)
{
    // GBR-156: the appendix was removed and nothing replaced it. A replaced appendix is reported through AppendixAttachmentId.
    public bool AppendixRemoved { get; init; }
}

public sealed record OutputContractDetailResponse
{
    private readonly Func<string>? _rowVersionProvider;
    private readonly string _rowVersion = string.Empty;

    public Guid Id { get; init; }
    public string ContractCode { get; init; } = string.Empty;
    public string BuyerName { get; init; } = string.Empty;
    public DateOnly SigningDate { get; init; }
    public DateOnly ExpiryDate { get; init; }
    public OutputContractStatus Status { get; init; }
    public DateOnly? HandoverDate { get; init; }
    public string? FinalHandoverDocumentRef { get; init; }
    public DateTimeOffset? CompletedAt { get; init; }
    public string? ClosureReason { get; init; }
    public DateTimeOffset? ClosedAt { get; init; }
    public Guid? PrimaryAttachmentId { get; init; }
    public IReadOnlyList<Guid> FinalAttachmentIds { get; init; } = [];
    public string? Notes { get; init; }
    public string? PenaltyTerms { get; init; }
    public IReadOnlyList<OutputContractItemResponse> Items { get; init; } = [];
    public string RowVersion
    {
        get => _rowVersionProvider is null ? _rowVersion : _rowVersionProvider();
        init => _rowVersion = value;
    }

    public OutputContractDetailResponse() { }

    public OutputContractDetailResponse(Func<string> rowVersionProvider) => _rowVersionProvider = rowVersionProvider;
}

public sealed record OutputContractItemResponse(Guid Id, Guid FruitTypeId, Guid? VarietyId, Guid UnitId,
    string QualityCriteria, decimal RequiredQuantity, decimal AgreedUnitPrice,
    DateOnly DeliveryDeadline, decimal QuantityDeliveredToBuyer, decimal TolerancePercent,
    IReadOnlyList<DeliveryTrancheResponse> DeliveryTranches);

// UC-101: ShippedQuantity is the part of the net shipped quantity that falls into this tranche, filled from the first one.
public sealed record DeliveryTrancheResponse(int Sequence, decimal Quantity, DateOnly Deadline, decimal ShippedQuantity);
