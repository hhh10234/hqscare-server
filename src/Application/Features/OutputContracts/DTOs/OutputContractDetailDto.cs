using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.OutputContracts.DTOs;

public sealed record OutputContractDetailDto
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
    public IReadOnlyList<OutputContractItemDto> Items { get; init; } = [];
    public string RowVersion
    {
        get => _rowVersionProvider is null ? _rowVersion : _rowVersionProvider();
        init => _rowVersion = value;
    }

    public OutputContractDetailDto() { }

    public OutputContractDetailDto(Func<string> rowVersionProvider) => _rowVersionProvider = rowVersionProvider;
}

public sealed record OutputContractItemDto(Guid Id, Guid FruitTypeId, Guid? VarietyId, Guid UnitId,
    string QualityCriteria, string? Grade, decimal RequiredQuantity, decimal AgreedUnitPrice,
    DateOnly DeliveryDeadline, decimal QuantityDeliveredToBuyer);
