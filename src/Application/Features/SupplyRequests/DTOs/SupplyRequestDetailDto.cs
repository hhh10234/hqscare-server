using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.SupplyRequests.DTOs;

public sealed record SupplyRequestDetailDto(Guid Id, Guid OutputContractId, string RequestCode,
    SupplyRequestStatus Status, DateOnly? PublishedDate, string? Notes, byte[] RowVersion,
    IReadOnlyList<SupplyRequestItemDto> Items);

// Catalog fields name what the owner commits to (current catalog names, AMENDMENT-v0.4 §1); commercial terms stay out (A40).
public sealed record SupplyRequestItemDto(Guid Id, Guid ContractItemId, decimal QuantityNeeded,
    string QualityCriteria, DateOnly ResponseDeadline, DateOnly DeliveryDeadline,
    Guid FruitTypeId, string FruitTypeName, Guid? VarietyId, string? VarietyName,
    Guid UnitId, string UnitName, string UnitCode, string? Grade);
