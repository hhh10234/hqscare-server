using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.FruitTypes.Contracts;

public sealed record CreateFruitTypeResponse(Guid Id);

public sealed record FruitTypeResponse(
    Guid Id,
    string Name,
    string? Description,
    MasterDataStatus Status,
    byte[] RowVersion);

public sealed record FruitTypeNameOptionResponse(Guid Id, string Name, string? Description, MasterDataStatus Status, byte[] RowVersion);
