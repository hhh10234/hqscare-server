namespace HQSCare.Api.Controllers;

public sealed record UpdateOrchardOwnerRequest(
    string FullName,
    string PhoneNumber,
    string Email,
    byte[]? RowVersion = null);
