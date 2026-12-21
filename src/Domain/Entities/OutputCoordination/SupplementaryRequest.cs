using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.Entities;

public sealed class SupplementaryRequest : BaseAuditableEntity
{
    private readonly List<DeliveryLot> _deliveryLots = [];

    private SupplementaryRequest()
    {
    }

    private SupplementaryRequest(
        Guid id,
        Guid contractItemId,
        Guid memberOrchardId,
        decimal additionalQuantity,
        DateOnly requestDate,
        DateOnly deliveryDeadline,
        SupplementaryRequestStatus status,
        string responseInformation,
        string? notes)
        : base(id)
    {
        ContractItemId = contractItemId;
        MemberOrchardId = memberOrchardId;
        AdditionalQuantity = additionalQuantity;
        RequestDate = requestDate;
        DeliveryDeadline = deliveryDeadline;
        Status = status;
        ResponseInformation = responseInformation;
        Notes = notes;
    }

    public Guid ContractItemId { get; private set; }

    public Guid MemberOrchardId { get; private set; }

    public decimal AdditionalQuantity { get; private set; }

    public DateOnly RequestDate { get; private set; }

    public DateOnly DeliveryDeadline { get; private set; }

    public SupplementaryRequestStatus Status { get; private set; }

    public string ResponseInformation { get; private set; } = string.Empty;

    public string? Notes { get; private set; }

    public DateTimeOffset? ClosedAt { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public ContractItem? ContractItem { get; private set; }

    public MemberOrchard? MemberOrchard { get; private set; }

    public IReadOnlyCollection<DeliveryLot> DeliveryLots => _deliveryLots.AsReadOnly();

    public Result Correct(decimal additionalQuantity, DateOnly deliveryDeadline, string responseInformation, string? notes)
    {
        if (Status != SupplementaryRequestStatus.Open)
        {
            return Result.Failure(SupplementaryRequestErrors.AlreadyClosed);
        }

        if (_deliveryLots.Count != 0)
        {
            return Result.Failure(SupplementaryRequestErrors.EditHasDeliveries);
        }

        AdditionalQuantity = additionalQuantity;
        DeliveryDeadline = deliveryDeadline;
        ResponseInformation = responseInformation.Trim();
        Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        return Result.Success();
    }

    public static Result<SupplementaryRequest> Create(
        Guid contractItemId,
        Guid memberOrchardId,
        decimal additionalQuantity,
        DateOnly requestDate,
        DateOnly deliveryDeadline,
        decimal acceptedQuantitySoFar,
        decimal requiredQuantity,
        string responseInformation,
        string? notes = null,
        Guid? id = null)
    {
        if (string.IsNullOrWhiteSpace(responseInformation))
        {
            return Result.Failure<SupplementaryRequest>(SupplementaryRequestErrors.ResponseInformationRequired);
        }

        if (responseInformation.Length > 500)
        {
            return Result.Failure<SupplementaryRequest>(SupplementaryRequestErrors.ResponseInformationTooLong);
        }

        if (additionalQuantity <= 0)
        {
            return Result.Failure<SupplementaryRequest>(SupplementaryRequestErrors.AdditionalQuantityMustBePositive);
        }

        if (acceptedQuantitySoFar >= requiredQuantity)
        {
            return Result.Failure<SupplementaryRequest>(SupplementaryRequestErrors.ShortageConditionNotMet);
        }

        var request = new SupplementaryRequest(
            id ?? Guid.NewGuid(),
            contractItemId,
            memberOrchardId,
            additionalQuantity,
            requestDate,
            deliveryDeadline,
            SupplementaryRequestStatus.Open,
            responseInformation.Trim(),
            string.IsNullOrWhiteSpace(notes) ? null : notes.Trim());

        return Result.Success(request);
    }

    // GBR-121: ending the output contract closes every open supplementary request; delivered lots stay as history.
    public Result Close(DateTimeOffset closedAt)
    {
        if (Status != SupplementaryRequestStatus.Open)
        {
            return Result.Failure(SupplementaryRequestErrors.AlreadyClosed);
        }

        Status = SupplementaryRequestStatus.Closed;
        ClosedAt = closedAt;
        return Result.Success();
    }
}
