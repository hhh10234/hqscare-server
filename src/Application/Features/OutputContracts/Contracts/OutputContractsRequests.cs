using HQSCare.Application.Features.OutputContracts.Commands.CreateOutputContract;
using HQSCare.Application.Features.OutputContracts.Commands.UpdateOutputContract;

namespace HQSCare.Application.Features.OutputContracts.Contracts;

public sealed record CreateOutputContractRequest
{
    public string ContractCode { get; init; } = string.Empty;
    public string BuyerName { get; init; } = string.Empty;
    public DateOnly? SigningDate { get; init; }
    public DateOnly? ExpiryDate { get; init; }
    public string? Notes { get; init; }
    public string? PenaltyTerms { get; init; }
    public IReadOnlyList<CreateOutputContractItem> Items { get; init; } = [];
    public IReadOnlyList<Guid> CommercialUploadIds { get; init; } = [];
    public IReadOnlyDictionary<string, string> UploadRowVersions { get; init; } = new Dictionary<string, string>();
}

public sealed record CompleteOutputContractRequest(byte[] RowVersion, DateOnly? HandoverDate,
    IReadOnlyList<Guid> FinalUploadIds, Guid? PrimaryFinalUploadId, IReadOnlyDictionary<string, string> UploadRowVersions);

public sealed record CloseShortOutputContractRequest(byte[] RowVersion, string? Reason, DateOnly? HandoverDate,
    IReadOnlyList<Guid> FinalUploadIds, Guid? PrimaryFinalUploadId,
    IReadOnlyDictionary<string, string> UploadRowVersions);

public sealed record CancelOutputContractRequest(byte[] RowVersion, string? Reason);

public sealed record UpdateOutputContractRequest(byte[] RowVersion, string? Reason, string BuyerName, DateOnly? SigningDate, DateOnly? ExpiryDate,
    string? Notes, IReadOnlyList<UpdateOutputContractItem> Items, IReadOnlyList<Guid> RemovedItemIds, Guid? AppendixUploadId,
    IReadOnlyDictionary<string, string> UploadRowVersions, string? PenaltyTerms = null);

// UC-101: an empty list removes the schedule, so the item is delivered in one go.
// GBR-156: the replacement is an upload staged with the purpose of the removed document.
public sealed record RemoveContractDocumentRequest(string? Reason, Guid? ReplacementUploadId = null, string? ReplacementUploadRowVersion = null);

public sealed record DeliveryScheduleRequest(byte[] RowVersion, IReadOnlyList<DeliveryTrancheBody> Tranches);

public sealed record DeliveryTrancheBody(decimal? Quantity, DateOnly? Deadline);
