using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.Units.Contracts;

public sealed record CreateUnitResponse(Guid Id);

public sealed record UnitResponse(
    Guid Id,
    string Code,
    string Name,
    string? Description,
    MasterDataStatus Status,
    byte[] RowVersion);

public sealed record UnitNameOptionResponse(
    Guid Id,
    string Name,
    string? Description,
    MasterDataStatus Status,
    byte[] RowVersion);
