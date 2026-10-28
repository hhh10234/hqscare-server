namespace HQSCare.Api.Controllers;

public sealed record UpdateUnitRequest(string Name, string? Description, byte[] RowVersion);
