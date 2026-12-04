using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.FruitTypes.DTOs;

public sealed record FruitTypeNameOptionDto(Guid Id, string Name, string? Description, MasterDataStatus Status, byte[] RowVersion);
