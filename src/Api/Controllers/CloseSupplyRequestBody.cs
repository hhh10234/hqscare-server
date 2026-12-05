namespace HQSCare.Api.Controllers;

public sealed record CloseSupplyRequestBody(byte[] RowVersion, string? Reason);
