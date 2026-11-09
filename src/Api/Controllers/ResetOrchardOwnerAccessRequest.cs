namespace HQSCare.Api.Controllers;

public sealed record ResetOrchardOwnerAccessRequest(bool? IdentityVerified, string Reason, byte[]? RowVersion);
