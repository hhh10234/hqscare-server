using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.SupplyRequests.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.SupplyRequests.Commands.CloseSupplyRequest;

// UC-024 6.3: close a published supply request early; commitments and allocations stay.
public sealed record CloseSupplyRequestCommand(Guid SupplyRequestId, byte[] RowVersion, string? Reason)
    : ICommand<Result<SupplyRequestMutationResponse>>, ISupplyRequestMutationCommand
{
    public Guid OutputContractId => Guid.Empty;
}
