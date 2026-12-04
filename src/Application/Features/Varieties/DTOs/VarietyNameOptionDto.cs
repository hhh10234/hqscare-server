using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.Varieties.DTOs;

public sealed record VarietyNameOptionDto(
    Guid Id, Guid FruitTypeId, string Name, string? Description, MasterDataStatus Status, byte[] RowVersion);
