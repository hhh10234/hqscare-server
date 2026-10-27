namespace HQSCare.Api.Controllers;

public sealed record UpdateMemberOrchardInformationRequest(
    string OrchardName,
    string Address,
    decimal? ApproximateArea,
    string? ContactInformation,
    byte[] RowVersion);
