using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.SupplyRequests.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.SupplyRequests.Commands.UpdateSupplyRequest;

public sealed record UpdateSupplyRequestCommand(Guid SupplyRequestId, byte[] RowVersion, string? Notes,
    IReadOnlyList<UpdateSupplyRequestItem> Items, IReadOnlyList<Guid>? RemovedItemIds = null) : ICommand<Result<SupplyRequestMutationResponse>>, ISupplyRequestMutationCommand
{
    public Guid OutputContractId => Guid.Empty;
}

public sealed record UpdateSupplyRequestItem(Guid? Id, Guid? ContractItemId, decimal? QuantityNeeded,
    string QualityCriteria, DateOnly? ResponseDeadline, DateOnly? DeliveryDeadline,
    decimal? MemberPurchasePrice = null, decimal? DowngradedMemberPrice = null, decimal ServiceFeePerUnit = 0m);
