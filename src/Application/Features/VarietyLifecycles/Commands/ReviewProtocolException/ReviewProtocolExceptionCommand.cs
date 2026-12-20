using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.VarietyLifecycles.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.VarietyLifecycles.Commands.ReviewProtocolException;

public sealed record ReviewProtocolExceptionCommand(
    Guid AdjustmentId,
    string? Decision,
    string? ReviewDecisionNote,
    string? ReviewerCredentialRef,
    string? RowVersion = null) : ICommand<Result<ProtocolExceptionReviewResponse>>, IPhiExceptionMutationCommand;
