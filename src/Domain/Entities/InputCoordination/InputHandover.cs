using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.Entities;

public sealed class InputHandover : BaseAuditableEntity
{
    private readonly List<InputHandoverLine> _handoverLines = [];

    private InputHandover()
    {
    }

    private InputHandover(
        Guid id,
        Guid inputCampaignId,
        Guid memberOrchardId,
        string handoverCode,
        DateOnly handoverDate,
        HandoverStatus status,
        DateTimeOffset? confirmedAt,
        Guid? confirmedBy,
        string? notes)
        : base(id)
    {
        InputCampaignId = inputCampaignId;
        MemberOrchardId = memberOrchardId;
        HandoverCode = handoverCode;
        HandoverDate = handoverDate;
        Status = status;
        ConfirmedAt = confirmedAt;
        ConfirmedBy = confirmedBy;
        Notes = notes;
    }

    public Guid InputCampaignId { get; private set; }

    public Guid MemberOrchardId { get; private set; }

    public string HandoverCode { get; private set; } = string.Empty;

    public DateOnly HandoverDate { get; private set; }

    public HandoverStatus Status { get; private set; }

    public DateTimeOffset? ConfirmedAt { get; private set; }

    public Guid? ConfirmedBy { get; private set; }

    public string? Notes { get; private set; }

    public InputCampaign? InputCampaign { get; private set; }

    public MemberOrchard? MemberOrchard { get; private set; }

    public IReadOnlyCollection<InputHandoverLine> InputHandoverLines => _handoverLines.AsReadOnly();

    public static Result<InputHandover> Create(
        Guid inputCampaignId,
        Guid memberOrchardId,
        string handoverCode,
        DateOnly handoverDate,
        string? notes = null,
        Guid? id = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(handoverCode);

        var handover = new InputHandover(
            id ?? Guid.NewGuid(),
            inputCampaignId,
            memberOrchardId,
            handoverCode.Trim(),
            handoverDate,
            HandoverStatus.WaitingForConfirmation,
            null,
            null,
            string.IsNullOrWhiteSpace(notes) ? null : notes.Trim());

        return Result.Success(handover);
    }

    public Result<InputHandoverLine> AddLine(
        Guid campaignItemId,
        decimal handoverQuantity,
        decimal remainingAllocation,
        decimal availableStock)
    {
        if (Status != HandoverStatus.WaitingForConfirmation)
        {
            return Result.Failure<InputHandoverLine>(InputHandoverErrors.InvalidHandoverStatus);
        }

        if (handoverQuantity <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(handoverQuantity), "Handover quantity must be greater than zero.");
        }

        if (handoverQuantity > remainingAllocation)
        {
            return Result.Failure<InputHandoverLine>(InputHandoverErrors.HandoverExceedsAllocation);
        }

        if (handoverQuantity > availableStock)
        {
            return Result.Failure<InputHandoverLine>(InputHandoverErrors.HandoverExceedsAvailableStock);
        }

        var lineResult = InputHandoverLine.Create(
            Id,
            campaignItemId,
            handoverQuantity);

        if (lineResult.IsFailure)
        {
            return lineResult;
        }

        _handoverLines.Add(lineResult.Value);
        return lineResult;
    }

    public Result Confirm(
        Guid confirmedBy,
        DateTimeOffset confirmedAt,
        IDictionary<Guid, (decimal ReceivedQuantity, string? DiscrepancyReason)> lineConfirmations)
    {
        if (Status != HandoverStatus.WaitingForConfirmation)
        {
            return Result.Failure(InputHandoverErrors.InvalidHandoverStatus);
        }

        foreach (var line in _handoverLines)
        {
            if (!lineConfirmations.TryGetValue(line.Id, out var conf))
            {
                return Result.Failure(InputHandoverErrors.ReceivedQuantityRequired);
            }

            if (conf.ReceivedQuantity < 0)
            {
                return Result.Failure(InputHandoverErrors.ReceivedQuantityRequired);
            }

            if (conf.ReceivedQuantity != line.HandoverQuantity && string.IsNullOrWhiteSpace(conf.DiscrepancyReason))
            {
                return Result.Failure(InputHandoverErrors.DiscrepancyReasonRequired);
            }
        }

        foreach (var line in _handoverLines)
        {
            var conf = lineConfirmations[line.Id];
            line.ApplyConfirmation(conf.ReceivedQuantity, conf.DiscrepancyReason);
        }

        Status = HandoverStatus.Confirmed;
        ConfirmedBy = confirmedBy;
        ConfirmedAt = confirmedAt;

        return Result.Success();
    }
}
