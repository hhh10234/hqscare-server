using HQSCare.Application.Common.Messaging;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.SupplyRequests.Commands.DeleteSupplyRequest;

// UC-024 Step 4.2: a draft that is no longer needed is removed; orchards never saw it.
public sealed record DeleteSupplyRequestCommand(Guid SupplyRequestId, string? RowVersion) : ICommand<Result>, ISupplyRequestMutationCommand
{
    public Guid OutputContractId => Guid.Empty;
}
