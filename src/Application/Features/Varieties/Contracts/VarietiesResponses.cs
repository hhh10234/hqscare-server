using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.Varieties.Contracts;

public sealed record CreateVarietyResponse(Guid Id);

public sealed record VarietyResponse(
    Guid Id,
    Guid FruitTypeId,
    string FruitTypeName,
    string Name,
    string? Description,
    MasterDataStatus Status,
    byte[] RowVersion);

public sealed record VarietyNameOptionResponse(
    Guid Id, Guid FruitTypeId, string Name, string? Description, MasterDataStatus Status, byte[] RowVersion);
