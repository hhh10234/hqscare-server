namespace HQSCare.Application.Features.Users.Contracts;

public sealed record CreateOrchardOwnerRequest(
    string Username,
    string Email,
    string FullName,
    string PhoneNumber,
    string InitialPassword);

public sealed record RequestOrchardOwnerEmailChangeRequest(string Email, string? Reason, byte[]? RowVersion);

public sealed record ResetOrchardOwnerAccessRequest(bool? IdentityVerified, string Reason, byte[]? RowVersion);

public sealed record ToggleOrchardOwnerStatusRequest(
    bool? IsActive,
    string? Reason,
    byte[]? RowVersion);

public sealed record UnlockOrchardOwnerRequest(string Reason);

// Email is not part of this request: it changes only through POST /api/orchard-owners/{id}/email-change.
public sealed record UpdateOrchardOwnerRequest(
    string FullName,
    string PhoneNumber,
    byte[]? RowVersion = null);

public sealed record UpdateUserStatusRequest(bool? IsActive);
