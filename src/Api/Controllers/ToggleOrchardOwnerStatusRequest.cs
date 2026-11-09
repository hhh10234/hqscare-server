namespace HQSCare.Api.Controllers;

public sealed record ToggleOrchardOwnerStatusRequest(
    bool? IsActive,
    string? Reason,
    byte[]? RowVersion);
