using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.SupplyRequests.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.SupplyRequests.Commands.PublishSupplyRequest;

public sealed record PublishSupplyRequestCommand(Guid SupplyRequestId, byte[] RowVersion)
    : ICommand<Result<SupplyRequestMutationDto>>, ISupplyRequestMutationCommand
{
    public Guid OutputContractId => Guid.Empty;
}
