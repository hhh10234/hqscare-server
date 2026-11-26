using HQSCare.Application.Features.Commitments.Commands.SubmitCommitments;

namespace HQSCare.Api.Controllers;

public sealed record SubmitCommitmentsBody(IReadOnlyList<SubmitCommitmentItem> Items);
