using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Domain.ValueObjects;

namespace HQSCare.Domain.Entities;

// The supply terms an orchard agrees to (GBR-131): the item's terms version and the values shown as "previous terms" later.
public sealed record CommitmentTerms(int Version, string QualityCriteria, decimal? MemberPurchasePrice, decimal ServiceFeePerUnit = 0m);

public sealed class OutputCommitment : BaseAuditableEntity
{
    private OutputCommitment()
    {
    }

    private OutputCommitment(
        Guid id,
        Guid memberOrchardId,
        Guid supplyRequestItemId,
        decimal committedQuantity,
        DateOnly commitmentDate,
        DateTimeOffset committedAt,
        string? notes)
        : base(id)
    {
        MemberOrchardId = memberOrchardId;
        SupplyRequestItemId = supplyRequestItemId;
        CommittedQuantity = committedQuantity;
        CommitmentDate = commitmentDate;
        CommittedAt = committedAt;
        Notes = notes;
    }

    public byte[] RowVersion { get; private set; } = [];

    public DateTimeOffset? DeletedAt { get; private set; }

    public Guid MemberOrchardId { get; private set; }

    public Guid SupplyRequestItemId { get; private set; }

    public decimal CommittedQuantity { get; private set; }

    public DateOnly CommitmentDate { get; private set; }

    public DateTimeOffset CommittedAt { get; private set; }

    public string? Notes { get; private set; }

    // AMENDMENT-v0.6 §2: version and snapshot of the terms accepted; NULL snapshot only for rows withdrawn before v0.6.
    public int AcceptedTermsVersion { get; private set; } = 1;

    public string? AcceptedQualityCriteria { get; private set; }

    public decimal? AcceptedMemberPurchasePrice { get; private set; }

    // AMENDMENT-v0.9 D2: shown as the previous terms when the item changes; each lot keeps its own prices (AMENDMENT-v0.10 §1).
    public decimal AcceptedServiceFeePerUnit { get; private set; }

    // B7: reminders sent while the commitment awaits reconfirmation (JOB-06, at most 3 until the orchard answers).
    public int ReconfirmationReminderCount { get; private set; }

    public void MarkReconfirmationReminded() => ReconfirmationReminderCount++;

    public MemberOrchard? MemberOrchard { get; private set; }

    public SupplyRequestItem? SupplyRequestItem { get; private set; }

    public static Result<OutputCommitment> Create(
        Guid memberOrchardId,
        Guid supplyRequestItemId,
        decimal committedQuantity,
        DateOnly commitmentDate,
        DateTimeOffset committedAt,
        DateOnly responseDeadline,
        string? notes = null,
        Guid? id = null,
        CommitmentTerms? terms = null)
    {
        if (committedQuantity <= 0)
        {
            return Result.Failure<OutputCommitment>(OutputCommitmentErrors.QuantityMustBePositive);
        }

        if (committedQuantity > 99_999_999_999_999.9999m || !SupplyQuantity.HasValidScale(committedQuantity))
        {
            return Result.Failure<OutputCommitment>(OutputCommitmentErrors.QuantityPrecisionInvalid);
        }

        if (commitmentDate > responseDeadline)
        {
            return Result.Failure<OutputCommitment>(OutputCommitmentErrors.ResponseDeadlineExpired);
        }

        var commitment = new OutputCommitment(
            id ?? Guid.NewGuid(),
            memberOrchardId,
            supplyRequestItemId,
            committedQuantity,
            commitmentDate,
            committedAt,
            string.IsNullOrWhiteSpace(notes) ? null : notes.Trim());
        if (terms is not null)
        {
            commitment.Accept(terms);
        }

        return Result.Success(commitment);
    }

    // GBR-132: an active commitment whose accepted version is older than the item's current version awaits reconfirmation.
    public bool NeedsReconfirmation(int currentTermsVersion) => !DeletedAt.HasValue && AcceptedTermsVersion < currentTermsVersion;

    // GBR-132 / UC-090 3.1: a commitment awaiting reconfirmation may be withdrawn after the deadline or on a Closed request
    // while the orchard has no non-cancelled lot for the item; otherwise the usual rules apply.
    public Result Withdraw(DateOnly currentDate, DateTimeOffset currentUtc, DateOnly responseDeadline, int? currentTermsVersion = null,
        bool requestClosed = false, bool hasActiveLots = false)
    {
        if (DeletedAt.HasValue)
        {
            return Result.Failure(OutputCommitmentErrors.AlreadyWithdrawn);
        }
        var freed = currentTermsVersion is { } version && NeedsReconfirmation(version) && !hasActiveLots;
        if (!freed && requestClosed)
        {
            return Result.Failure(OutputCommitmentErrors.SupplyRequestClosed);
        }
        if (!freed && currentDate > responseDeadline)
        {
            return Result.Failure(OutputCommitmentErrors.ResponseDeadlineExpired);
        }
        DeletedAt = currentUtc;
        return Result.Success();
    }

    // UC-090: accept the current terms, optionally changing the quantity. Before the deadline on a Published request any positive
    // quantity is allowed; afterwards, or on a Closed request, only a decrease without non-cancelled lots (AMENDMENT-v0.6 F3).
    public Result Reconfirm(int presentedTermsVersion, CommitmentTerms current, decimal? quantity, DateOnly currentDate,
        DateTimeOffset currentUtc, DateOnly responseDeadline, bool requestClosed, bool hasActiveLots)
    {
        ArgumentNullException.ThrowIfNull(current);
        if (DeletedAt.HasValue)
        {
            return Result.Failure(OutputCommitmentErrors.AlreadyWithdrawn);
        }
        if (presentedTermsVersion != current.Version)
        {
            return Result.Failure(OutputCommitmentErrors.TermsChanged);
        }
        if (!NeedsReconfirmation(current.Version))
        {
            return Result.Failure(OutputCommitmentErrors.NoReconfirmationNeeded);
        }
        if (quantity is { } newQuantity && newQuantity != CommittedQuantity)
        {
            var valid = ValidateQuantity(newQuantity);
            if (valid.IsFailure)
            {
                return valid;
            }
            var open = !requestClosed && currentDate <= responseDeadline;
            if (!open && (newQuantity > CommittedQuantity || hasActiveLots))
            {
                return Result.Failure(requestClosed ? OutputCommitmentErrors.SupplyRequestClosed : OutputCommitmentErrors.ResponseDeadlineExpired);
            }
            CommittedQuantity = newQuantity;
            CommitmentDate = currentDate;
            CommittedAt = currentUtc;
        }
        Accept(current);
        return Result.Success();
    }

    // GBR-131: terms that only become better for the orchard keep their version and apply without asking again.
    public void TakeBetterTerms(CommitmentTerms current)
    {
        if (!DeletedAt.HasValue && AcceptedTermsVersion == current.Version)
        {
            Accept(current);
        }
    }

    private void Accept(CommitmentTerms terms)
    {
        AcceptedTermsVersion = terms.Version;
        AcceptedQualityCriteria = terms.QualityCriteria;
        AcceptedMemberPurchasePrice = terms.MemberPurchasePrice;
        AcceptedServiceFeePerUnit = terms.ServiceFeePerUnit;
        ReconfirmationReminderCount = 0;
    }

    private static Result ValidateQuantity(decimal quantity)
    {
        if (quantity <= 0)
        {
            return Result.Failure(OutputCommitmentErrors.QuantityMustBePositive);
        }
        return quantity > 99_999_999_999_999.9999m || !SupplyQuantity.HasValidScale(quantity)
            ? Result.Failure(OutputCommitmentErrors.QuantityPrecisionInvalid)
            : Result.Success();
    }

    // AMENDMENT-v0.8 B4: an approved adjustment request lowers the committed quantity.
    public void ApplyAdjustment(decimal quantity) => CommittedQuantity = Math.Min(CommittedQuantity, quantity);

    public Result Revise(
        decimal newQuantity,
        DateOnly currentDate,
        DateTimeOffset currentUtc,
        DateOnly responseDeadline,
        string? notes = null,
        CommitmentTerms? currentTerms = null,
        int? presentedTermsVersion = null)
    {
        if (DeletedAt.HasValue)
        {
            return Result.Failure(OutputCommitmentErrors.AlreadyWithdrawn);
        }
        if (currentTerms is not null && presentedTermsVersion is { } presented && presented != currentTerms.Version)
        {
            return Result.Failure(OutputCommitmentErrors.TermsChanged);
        }
        if (currentDate > responseDeadline)
        {
            return Result.Failure(OutputCommitmentErrors.ResponseDeadlineExpired);
        }

        var valid = ValidateQuantity(newQuantity);
        if (valid.IsFailure)
        {
            return valid;
        }

        // A revision agrees to the terms in force (AMENDMENT-v0.6 §2).
        if (currentTerms is not null)
        {
            Accept(currentTerms);
        }
        CommittedQuantity = newQuantity;
        CommitmentDate = currentDate;
        CommittedAt = currentUtc;

        if (notes != null)
        {
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        }

        return Result.Success();
    }
}
