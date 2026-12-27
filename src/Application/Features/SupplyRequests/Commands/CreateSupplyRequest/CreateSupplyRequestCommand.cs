using HQSCare.Application.Common.Messaging;
using HQSCare.Domain.Common;
using HQSCare.Application.Features.SupplyRequests.Contracts;

namespace HQSCare.Application.Features.SupplyRequests.Commands.CreateSupplyRequest;

public sealed record CreateSupplyRequestCommand(Guid OutputContractId, string RequestCode, string? Notes,
    IReadOnlyList<CreateSupplyRequestItem> Items) : ICommand<Result<SupplyRequestMutationResponse>>, IContractMutationCommand;

public sealed record CreateSupplyRequestItem(Guid? ContractItemId, decimal? QuantityNeeded, string QualityCriteria,
    DateOnly? ResponseDeadline, DateOnly? DeliveryDeadline,
    decimal? MemberPurchasePrice = null, decimal? DowngradedMemberPrice = null, decimal ServiceFeePerUnit = 0m);
