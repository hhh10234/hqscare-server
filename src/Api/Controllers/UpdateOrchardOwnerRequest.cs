namespace HQSCare.Api.Controllers;

// Email is not part of this request: it changes only through POST /api/orchard-owners/{id}/email-change.
public sealed record UpdateOrchardOwnerRequest(
    string FullName,
    string PhoneNumber,
    byte[]? RowVersion = null);
