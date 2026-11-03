namespace HQSCare.Api.Controllers;

public sealed record UpdateMemberOrchardStatusRequest(bool? IsActive, byte[] RowVersion, string? Reason = null);
