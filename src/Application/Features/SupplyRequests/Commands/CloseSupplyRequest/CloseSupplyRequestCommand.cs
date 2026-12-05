using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.SupplyRequests.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.SupplyRequests.Commands.CloseSupplyRequest;

// UC-024 6.3: close a published supply request early; commitments and allocations stay.
public sealed record CloseSupplyRequestCommand(Guid SupplyRequestId, byte[] RowVersion, string? Reason)
    : ICommand<Result<SupplyRequestMutationDto>>, ISupplyRequestMutationCommand
{
    public Guid OutputContractId => Guid.Empty;
}
