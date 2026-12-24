using HQSCare.Application.Features.Commitments.Commands.SubmitCommitments;

namespace HQSCare.Application.Features.Commitments.Contracts;

public sealed record ReviseCommitmentRequest(decimal? Quantity, string? Notes, string? Reason, byte[] RowVersion, int? TermsVersion = null);

public sealed record ReconfirmCommitmentRequest(int? TermsVersion, decimal? Quantity, byte[] RowVersion);

public sealed record SubmitCommitmentsRequest(IReadOnlyList<SubmitCommitmentItem> Items);

public sealed record WithdrawCommitmentRequest(string? Reason, byte[] RowVersion);
