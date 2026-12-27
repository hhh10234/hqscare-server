using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Services;

namespace HQSCare.Domain.Entities;

public sealed class DeliveryHold : BaseEntity
{
    private DeliveryHold()
    {
    }

    public Guid CropSeasonId { get; private set; }
    public Guid RequestId { get; private set; }
    public string Reason { get; private set; } = string.Empty;
    public Guid HandlerId { get; private set; }
    public Guid AssignedVerifierId { get; private set; }
    public DateTimeOffset HeldAt { get; private set; }
    public DateTimeOffset? ReleasedAt { get; private set; }
    public string? ReleaseReference { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public static Result<DeliveryHold> Place(Guid seasonId, Guid requestId, string? reason,
        Guid handlerId, Guid assignedVerifierId, DateTimeOffset now)
    {
        if (seasonId == Guid.Empty || requestId == Guid.Empty || handlerId == Guid.Empty
            || assignedVerifierId == Guid.Empty || handlerId == assignedVerifierId
            || string.IsNullOrWhiteSpace(reason) || reason.Length > 500 || now == default)
        {
            return Result.Failure<DeliveryHold>(DeliveryHoldErrors.Conflict);
        }

        return Result.Success(new DeliveryHold
        {
            Id = Guid.NewGuid(),
            RequestId = requestId,
            CropSeasonId = seasonId,
            HandlerId = handlerId,
            AssignedVerifierId = assignedVerifierId,
            Reason = reason.Trim(),
            HeldAt = now.ToUniversalTime()
        });
    }

    public Result<bool> Release(Guid verifier, string? reference, DateTimeOffset now)
    {
        if (verifier != AssignedVerifierId)
        {
            return Result.Failure<bool>(DeliveryHoldErrors.NotFound);
        }

        var review = new IndependentReview(Id, AssignedVerifierId, verifier, HandlerId, reference?.Trim() ?? string.Empty, now.ToUniversalTime());
        if (!review.IsValidFor(Id, HandlerId) || review.EvidenceReference.Length > 500 || now < HeldAt)
        {
            return Result.Failure<bool>(DeliveryHoldErrors.Conflict);
        }

        if (ReleasedAt.HasValue)
        {
            return ReleaseReference == review.EvidenceReference
                ? Result.Success(false)
                : Result.Failure<bool>(DeliveryHoldErrors.Conflict);
        }

        ReleasedAt = review.VerifiedAt;
        ReleaseReference = review.EvidenceReference;
        return Result.Success(true);
    }
}
