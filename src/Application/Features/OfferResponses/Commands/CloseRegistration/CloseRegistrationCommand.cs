using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.SupplyRequests.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.OfferResponses.Commands.CloseRegistration;

// AMENDMENT-v0.8 B1 (GBR-140): the cooperative stops taking commitments so it can allocate.
public sealed record CloseRegistrationCommand(Guid SupplyRequestId, byte[] RowVersion)
    : ICommand<Result<SupplyRequestMutationResponse>>, ISupplyRequestMutationCommand
{
    public Guid OutputContractId => Guid.Empty;
}
