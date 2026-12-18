using HQSCare.Application.Features.Commitments.Commands.SubmitCommitments;

namespace HQSCare.Application.Features.Commitments.Contracts;

public sealed record ReviseCommitmentRequest(decimal? Quantity, string? Notes, string? Reason, byte[] RowVersion);

public sealed record SubmitCommitmentsRequest(IReadOnlyList<SubmitCommitmentItem> Items);

public sealed record WithdrawCommitmentRequest(string? Reason, byte[] RowVersion);
