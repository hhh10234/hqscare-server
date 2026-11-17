using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.InventoryItems.DTOs;

public sealed record InventoryMovementDto(
    Guid Id,
    MovementType MovementType,
    DateTimeOffset MovementDate,
    decimal Quantity,
    decimal? PackageQuantity,
    decimal? UnitPrice,
    decimal? Amount,
    MovementSourceType SourceType,
    Guid? SourceReferenceId,
    ToolStatus? FromToolStatus,
    ToolStatus? ToToolStatus,
    string? Reason,
    string? Note);
