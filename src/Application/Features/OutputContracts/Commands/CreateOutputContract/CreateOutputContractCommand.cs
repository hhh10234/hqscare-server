using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.OutputContracts.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.OutputContracts.Commands.CreateOutputContract;

public sealed record CreateOutputContractCommand : ICommand<Result<OutputContractDetailResponse>>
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

public sealed record CreateOutputContractItem(Guid? FruitTypeId, Guid? VarietyId, Guid? UnitId,
    string QualityCriteria, string? Grade, decimal? RequiredQuantity, decimal? AgreedUnitPrice, DateOnly? DeliveryDeadline, decimal TolerancePercent = 0m);
