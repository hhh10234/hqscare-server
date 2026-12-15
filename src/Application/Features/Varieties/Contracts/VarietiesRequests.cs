namespace HQSCare.Application.Features.Varieties.Contracts;

public sealed record CreateVarietyRequest(Guid FruitTypeId, string Name, string? Description);

public sealed record CreateVarietyByNameRequest(Guid FruitTypeId, string Name, string? Description);

public sealed record UpdateVarietyRequest(string Name, string? Description, byte[] RowVersion);

public sealed record UpdateVarietyStatusRequest(bool? IsActive, byte[] RowVersion);
