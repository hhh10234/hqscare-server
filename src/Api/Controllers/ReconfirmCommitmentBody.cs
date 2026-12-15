namespace HQSCare.Api.Controllers;

public sealed record ReconfirmCommitmentBody(int? TermsVersion, decimal? Quantity, byte[] RowVersion);
