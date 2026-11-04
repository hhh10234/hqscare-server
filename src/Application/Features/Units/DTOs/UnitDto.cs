using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.Units.DTOs;

public sealed record UnitDto(
    Guid Id,
    string Code,
    string Name,
    string? Description,
    MasterDataStatus Status,
    byte[] RowVersion);
