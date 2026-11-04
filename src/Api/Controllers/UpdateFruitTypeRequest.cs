namespace HQSCare.Api.Controllers;

public sealed record UpdateFruitTypeRequest(string Name, string? Description, byte[] RowVersion);
