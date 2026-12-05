using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.OutputContracts.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.OutputContracts.Commands.CancelOutputContract;

public sealed record CancelOutputContractCommand(Guid Id, byte[] RowVersion, string? Reason)
    : ICommand<Result<OutputContractDetailDto>>, IContractMutationCommand
{
    public Guid OutputContractId => Id;
}
