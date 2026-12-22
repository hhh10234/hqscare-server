using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.SupplyRequests.Contracts;

public sealed record SupplyRequestItemCatalogResponse(Guid FruitTypeId, string FruitTypeName, Guid? VarietyId, string? VarietyName,
    Guid UnitId, string UnitName, string UnitCode, string? Grade);

public sealed record SupplyRequestDetailResponse(Guid Id, Guid OutputContractId, string RequestCode,
    SupplyRequestStatus Status, DateOnly? PublishedDate, string? Notes, byte[] RowVersion,
    IReadOnlyList<SupplyRequestItemResponse> Items)
{
    // AMENDMENT-v0.8 B1: set once the cooperative closed registration.
    public DateTimeOffset? RegistrationClosedAt { get; init; }
}

// Catalog fields name what the owner commits to (current catalog names, AMENDMENT-v0.4 §1); the buyer price stays out (A40);
// MemberPurchasePrice is what the cooperative pays its members (GBR-124) and is shown to owners too.
public sealed record SupplyRequestItemResponse(Guid Id, Guid ContractItemId, decimal QuantityNeeded,
    string QualityCriteria, DateOnly ResponseDeadline, DateOnly DeliveryDeadline, decimal? MemberPurchasePrice,
    Guid FruitTypeId, string FruitTypeName, Guid? VarietyId, string? VarietyName,
    Guid UnitId, string UnitName, string UnitCode, string? Grade, int TermsVersion)
{
    // AMENDMENT-v0.7 §A4: optional substandard purchase price, shown to owners like the member purchase price.
    public decimal? DowngradedMemberPrice { get; init; }

    // AMENDMENT-v0.9 §1: deducted per sold unit when the cooperative pays the orchard; zero means no fee.
    public decimal ServiceFeePerUnit { get; init; }
}

public sealed record SupplyRequestMutationResponse
{
    private readonly Func<byte[]> _rowVersion;
    public Guid Id { get; }
    public Guid OutputContractId { get; }
    public string RequestCode { get; }
    public SupplyRequestStatus Status { get; }
    public DateOnly? PublishedDate { get; }
    public string? Notes { get; }
    public byte[] RowVersion => _rowVersion();
    public IReadOnlyList<SupplyRequestItemResponse> Items { get; }

    // AMENDMENT-v0.8 B1: set once the cooperative closed registration.
    public DateTimeOffset? RegistrationClosedAt { get; init; }

    public SupplyRequestMutationResponse(Guid id, Guid outputContractId, string requestCode, SupplyRequestStatus status,
        DateOnly? publishedDate, string? notes, IReadOnlyList<SupplyRequestItemResponse> items, Func<byte[]> rowVersion)
    {
        Id = id;
        OutputContractId = outputContractId;
        RequestCode = requestCode;
        Status = status;
        PublishedDate = publishedDate;
        Notes = notes;
        Items = items;
        _rowVersion = rowVersion;
    }
}
