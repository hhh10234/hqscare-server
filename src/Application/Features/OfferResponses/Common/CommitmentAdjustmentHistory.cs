using System.Text.Json;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.OfferResponses;

// The history row of an adjustment request that ended without a decision, written by the action that ended it.
internal static class CommitmentAdjustmentHistory
{
    public static ChangeHistory Cancelled(CommitmentAdjustmentRequest request, string? reason, Guid actorId, string? clientIp, DateTimeOffset now) =>
        ChangeHistory.Create("CommitmentAdjustmentRequest", request.Id, "StatusChange", "Status,DecidedBy,DecidedAt",
            JsonSerializer.Serialize(new { Status = CommitmentAdjustmentStatus.Pending }),
            JsonSerializer.Serialize(new { request.Status, request.DecidedBy, request.DecidedAt }), reason, actorId, ActorType.User, now, clientIp: clientIp);
}
