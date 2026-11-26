using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.Entities;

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
        Guid? id = null)
    {
        if (committedQuantity <= 0)
        {
            return Result.Failure<OutputCommitment>(OutputCommitmentErrors.QuantityMustBePositive);
        }

        if (committedQuantity > 99_999_999_999_999.9999m || decimal.Round(committedQuantity, 4) != committedQuantity)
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

        return Result.Success(commitment);
    }

    public Result Withdraw(DateOnly currentDate, DateTimeOffset currentUtc, DateOnly responseDeadline)
    {
        if (DeletedAt.HasValue)
        {
            return Result.Failure(OutputCommitmentErrors.AlreadyWithdrawn);
        }
        if (currentDate > responseDeadline)
        {
            return Result.Failure(OutputCommitmentErrors.ResponseDeadlineExpired);
        }
        DeletedAt = currentUtc;
        return Result.Success();
    }

    public Result Revise(
        decimal newQuantity,
        DateOnly currentDate,
        DateTimeOffset currentUtc,
        DateOnly responseDeadline,
        string? notes = null)
    {
        if (DeletedAt.HasValue)
        {
            return Result.Failure(OutputCommitmentErrors.AlreadyWithdrawn);
        }
        if (currentDate > responseDeadline)
        {
            return Result.Failure(OutputCommitmentErrors.ResponseDeadlineExpired);
        }

        if (newQuantity <= 0)
        {
            return Result.Failure(OutputCommitmentErrors.QuantityMustBePositive);
        }

        if (newQuantity > 99_999_999_999_999.9999m || decimal.Round(newQuantity, 4) != newQuantity)
        {
            return Result.Failure(OutputCommitmentErrors.QuantityPrecisionInvalid);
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
