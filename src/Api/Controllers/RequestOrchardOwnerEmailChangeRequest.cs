namespace HQSCare.Api.Controllers;

public sealed record RequestOrchardOwnerEmailChangeRequest(string Email, string? Reason, byte[]? RowVersion);
