namespace HQSCare.Application.Features.Units.Contracts;

public sealed record CreateUnitRequest(string Code, string Name, string? Description);

public sealed record CreateUnitByNameRequest(string Name, string? Description);

public sealed record UpdateUnitRequest(string Name, string? Description, byte[] RowVersion);

public sealed record UpdateUnitStatusRequest(bool? IsActive, byte[] RowVersion);
