namespace HQSCare.Api.Controllers;

public sealed record WithdrawCommitmentBody(string? Reason, byte[] RowVersion);
