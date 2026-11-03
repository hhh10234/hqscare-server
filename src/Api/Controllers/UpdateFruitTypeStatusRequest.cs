namespace HQSCare.Api.Controllers;

public sealed record UpdateFruitTypeStatusRequest(bool? IsActive, byte[] RowVersion);
