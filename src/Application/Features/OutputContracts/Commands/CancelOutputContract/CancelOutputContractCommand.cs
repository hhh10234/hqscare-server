using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.OutputContracts.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.OutputContracts.Commands.CancelOutputContract;

public sealed record CancelOutputContractCommand(Guid Id, byte[] RowVersion, string? Reason)
    : ICommand<Result<OutputContractDetailResponse>>, IContractMutationCommand
{
    public Guid OutputContractId => Id;
}
