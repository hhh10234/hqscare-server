using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.ValueObjects;

namespace HQSCare.Domain.Entities;

// AMENDMENT-v0.8 B4 (GBR-142, UC-094): once an allocation is accepted the orchard asks the cooperative to lower its commitment.
public sealed class CommitmentAdjustmentRequest : BaseAuditableEntity
{
    private const int MaxText = 500;

    private CommitmentAdjustmentRequest()
    {
    }

    private CommitmentAdjustmentRequest(Guid id, Guid outputCommitmentId, decimal previousQuantity, decimal requestedQuantity, string reason)
        : base(id)
    {
        OutputCommitmentId = outputCommitmentId;
        PreviousQuantity = previousQuantity;
        RequestedQuantity = requestedQuantity;
        Reason = reason;
        Status = CommitmentAdjustmentStatus.Pending;
    }

    public byte[] RowVersion { get; private set; } = [];

    public Guid OutputCommitmentId { get; private set; }

    public decimal PreviousQuantity { get; private set; }

    public decimal RequestedQuantity { get; private set; }

    public string Reason { get; private set; } = string.Empty;

    public CommitmentAdjustmentStatus Status { get; private set; }

    public Guid? DecidedBy { get; private set; }

    public DateTimeOffset? DecidedAt { get; private set; }

    public string? DecisionNote { get; private set; }

    public OutputCommitment? OutputCommitment { get; private set; }

    public static Result<CommitmentAdjustmentRequest> Create(Guid outputCommitmentId, decimal committedQuantity, decimal requestedQuantity,
        decimal deliveredQuantity, string? reason, Guid? id = null)
    {
        if (requestedQuantity < 0 || requestedQuantity >= committedQuantity || !SupplyQuantity.HasValidScale(requestedQuantity))
        {
            return Result.Failure<CommitmentAdjustmentRequest>(CommitmentAdjustmentErrors.InvalidQuantity);
        }
        if (requestedQuantity < deliveredQuantity)
        {
            return Result.Failure<CommitmentAdjustmentRequest>(CommitmentAdjustmentErrors.BelowDelivered);
        }
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > MaxText)
        {
            return Result.Failure<CommitmentAdjustmentRequest>(CommitmentAdjustmentErrors.TextRequired);
        }
        return Result.Success(new CommitmentAdjustmentRequest(id ?? Guid.NewGuid(), outputCommitmentId, committedQuantity, requestedQuantity,
            reason.Trim()));
    }

    public Result Approve(Guid decidedBy, DateTimeOffset now, decimal deliveredQuantity, string? note)
    {
        if (Status != CommitmentAdjustmentStatus.Pending)
        {
            return Result.Failure(CommitmentAdjustmentErrors.NotPending);
        }
        if (RequestedQuantity < deliveredQuantity)
        {
            return Result.Failure(CommitmentAdjustmentErrors.BelowDelivered);
        }
        if (note is not null && note.Trim().Length > MaxText)
        {
            return Result.Failure(CommitmentAdjustmentErrors.TextRequired);
        }
        Decide(CommitmentAdjustmentStatus.Approved, decidedBy, now, string.IsNullOrWhiteSpace(note) ? null : note.Trim());
        return Result.Success();
    }

    public Result Reject(Guid decidedBy, DateTimeOffset now, string? note)
    {
        if (Status != CommitmentAdjustmentStatus.Pending)
        {
            return Result.Failure(CommitmentAdjustmentErrors.NotPending);
        }
        if (string.IsNullOrWhiteSpace(note) || note.Trim().Length > MaxText)
        {
            return Result.Failure(CommitmentAdjustmentErrors.TextRequired);
        }
        Decide(CommitmentAdjustmentStatus.Rejected, decidedBy, now, note.Trim());
        return Result.Success();
    }

    // GBR-142: an open request ends with its contract or its commitment, so nobody is left with a decision that means nothing.
    public Result Cancel(Guid cancelledBy, DateTimeOffset now)
    {
        if (Status != CommitmentAdjustmentStatus.Pending)
        {
            return Result.Failure(CommitmentAdjustmentErrors.NotPending);
        }
        Decide(CommitmentAdjustmentStatus.Cancelled, cancelledBy, now, null);
        return Result.Success();
    }

    private void Decide(CommitmentAdjustmentStatus status, Guid decidedBy, DateTimeOffset now, string? note)
    {
        Status = status;
        DecidedBy = decidedBy;
        DecidedAt = now;
        DecisionNote = note;
    }
}
