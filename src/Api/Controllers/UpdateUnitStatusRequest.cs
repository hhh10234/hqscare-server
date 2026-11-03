namespace HQSCare.Api.Controllers;

public sealed record UpdateUnitStatusRequest(bool? IsActive, byte[] RowVersion);
