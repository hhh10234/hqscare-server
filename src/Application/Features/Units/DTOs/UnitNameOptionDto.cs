using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.Units.DTOs;

public sealed record UnitNameOptionDto(
    Guid Id,
    string Name,
    string? Description,
    MasterDataStatus Status,
    byte[] RowVersion);
