namespace HQSCare.Api.Controllers;

public sealed record UpdateVarietyRequest(string Name, string? Description, byte[] RowVersion);
