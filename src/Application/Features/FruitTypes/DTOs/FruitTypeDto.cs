using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.FruitTypes.DTOs;

public sealed record FruitTypeDto(
    Guid Id,
    string Code,
    string Name,
    string? Description,
    MasterDataStatus Status,
    byte[] RowVersion);
