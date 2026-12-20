using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.SupplyRequests.DTOs;

public sealed record SupplyRequestDetailDto(Guid Id, Guid OutputContractId, string RequestCode,
    SupplyRequestStatus Status, DateOnly? PublishedDate, string? Notes, byte[] RowVersion,
    IReadOnlyList<SupplyRequestItemDto> Items)
{
    // AMENDMENT-v0.8 B1: set once the cooperative closed registration.
    public DateTimeOffset? RegistrationClosedAt { get; init; }
}

// Catalog fields name what the owner commits to (current catalog names, AMENDMENT-v0.4 §1); the buyer price stays out (A40);
// MemberPurchasePrice is what the cooperative pays its members (GBR-124) and is shown to owners too.
public sealed record SupplyRequestItemDto(Guid Id, Guid ContractItemId, decimal QuantityNeeded,
    string QualityCriteria, DateOnly ResponseDeadline, DateOnly DeliveryDeadline, decimal? MemberPurchasePrice,
    Guid FruitTypeId, string FruitTypeName, Guid? VarietyId, string? VarietyName,
    Guid UnitId, string UnitName, string UnitCode, string? Grade, int TermsVersion)
{
    // AMENDMENT-v0.7 §A4: optional substandard purchase price, shown to owners like the member purchase price.
    public decimal? DowngradedMemberPrice { get; init; }
}
