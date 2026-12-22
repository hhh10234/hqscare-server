using HQSCare.Application.Features.Commitments.Commands.SubmitCommitments;

namespace HQSCare.Application.Features.Commitments.Contracts;

public sealed record ReviseCommitmentRequest(decimal? Quantity, string? Notes, string? Reason, byte[] RowVersion, int? TermsVersion = null,
    bool ConfirmAboveExpectedYield = false);

public sealed record ReconfirmCommitmentRequest(int? TermsVersion, decimal? Quantity, byte[] RowVersion, bool ConfirmAboveExpectedYield = false);

public sealed record SubmitCommitmentsRequest(IReadOnlyList<SubmitCommitmentItem> Items, bool ConfirmAboveExpectedYield = false);

public sealed record WithdrawCommitmentRequest(string? Reason, byte[] RowVersion);
