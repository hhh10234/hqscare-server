using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.SupplyRequests.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.SupplyRequests.Commands.ChangeSupplyRequest;

// UC-024 6.1/6.2 (GBR-123): change items of a published supply request; null fields stay unchanged.
public sealed record ChangeSupplyRequestCommand(Guid SupplyRequestId, byte[] RowVersion, string? Reason,
    IReadOnlyList<ChangeSupplyRequestItem> Items) : ICommand<Result<SupplyRequestMutationResponse>>, ISupplyRequestMutationCommand
{
    public Guid OutputContractId => Guid.Empty;
}

public sealed record ChangeSupplyRequestItem(Guid? Id, DateOnly? ResponseDeadline, decimal? QuantityNeeded,
    string? QualityCriteria, decimal? MemberPurchasePrice, decimal? DowngradedMemberPrice = null,
    decimal? ServiceFeePerUnit = null, DateOnly? DeliveryDeadline = null);
