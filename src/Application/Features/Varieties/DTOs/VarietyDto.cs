using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.Varieties.DTOs;

public sealed record VarietyDto(
    Guid Id,
    Guid FruitTypeId,
    string FruitTypeName,
    string Code,
    string Name,
    string? Description,
    MasterDataStatus Status,
    byte[] RowVersion);
