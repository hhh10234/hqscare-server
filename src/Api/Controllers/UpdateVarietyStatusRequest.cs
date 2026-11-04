namespace HQSCare.Api.Controllers;

public sealed record UpdateVarietyStatusRequest(bool? IsActive, byte[] RowVersion);
