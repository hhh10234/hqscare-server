namespace HQSCare.Api.Controllers;

public sealed record UpdateInputProductStatusRequest(bool? IsActive, byte[] RowVersion);
