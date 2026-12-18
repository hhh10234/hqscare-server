namespace HQSCare.Application.Features.FruitTypes.Contracts;

public sealed record CreateFruitTypeRequest(string Name, string? Description);

public sealed record CreateFruitTypeByNameRequest(string Name, string? Description);

public sealed record UpdateFruitTypeRequest(string Name, string? Description, byte[] RowVersion);

public sealed record UpdateFruitTypeStatusRequest(bool? IsActive, byte[] RowVersion);
