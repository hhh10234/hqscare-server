namespace HQSCare.Api.Controllers;

public sealed record ReviseCommitmentBody(decimal? Quantity, string? Notes, string? Reason, byte[] RowVersion, int? TermsVersion = null);
