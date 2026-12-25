using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.OutputContracts.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.OutputContracts.Commands.UpdateOutputContract;

// UC-088, GBR-122: amend an open contract with a reason and an optional appendix.
public sealed record UpdateOutputContractCommand : ICommand<Result<OutputContractDetailResponse>>, IContractMutationCommand
{
    public Guid Id { get; init; }
    public byte[] RowVersion { get; init; } = [];
    public string? Reason { get; init; }
    public string BuyerName { get; init; } = string.Empty;
    public DateOnly? SigningDate { get; init; }
    public DateOnly? ExpiryDate { get; init; }
    public string? Notes { get; init; }
    public string? PenaltyTerms { get; init; }
    public IReadOnlyList<UpdateOutputContractItem> Items { get; init; } = [];
    public IReadOnlyList<Guid> RemovedItemIds { get; init; } = [];
    public Guid? AppendixUploadId { get; init; }
    public IReadOnlyDictionary<string, string> UploadRowVersions { get; init; } = new Dictionary<string, string>();
    public Guid OutputContractId => Id;
}

public sealed record UpdateOutputContractItem(Guid? Id, Guid? FruitTypeId, Guid? VarietyId, Guid? UnitId,
    string QualityCriteria, string? Grade, decimal? RequiredQuantity, decimal? AgreedUnitPrice, DateOnly? DeliveryDeadline,
    decimal TolerancePercent = 0m);
