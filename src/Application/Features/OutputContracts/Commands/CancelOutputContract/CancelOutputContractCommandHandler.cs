using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.OutputContracts.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.OutputContracts.Commands.CancelOutputContract;

internal sealed class CancelOutputContractCommandHandler(IOutputContractRepository contracts, IOutputContractCompletionReads reads,
    IOutputContractClosureStore store, IChangeHistoryRepository histories, ICurrentUser actor, IClientIpProvider ip, TimeProvider clock)
    : IRequestHandler<CancelOutputContractCommand, Result<OutputContractDetailDto>>
{
    public async Task<Result<OutputContractDetailDto>> Handle(CancelOutputContractCommand command, CancellationToken ct)
    {
        // Runs inside the contract-scoped lock (ContractTransactionBehaviour); state is re-checked after the lock.
        var contract = await contracts.GetWithDetailsByIdAsync(command.Id, ct);
        if (contract is null)
        {
            return Result.Failure<OutputContractDetailDto>(OutputContractErrors.NotFound(command.Id));
        }
        if (contract.Status != OutputContractStatus.Open)
        {
            return Result.Failure<OutputContractDetailDto>(OutputContract.NotOpenError(contract.Status));
        }
        if (!contract.RowVersion.SequenceEqual(command.RowVersion))
        {
            return Result.Failure<OutputContractDetailDto>(CommonErrors.ConcurrencyConflict);
        }

        var state = await reads.GetStateAsync(contract.Id, ct);
        var now = clock.GetUtcNow();
        var cancelled = contract.Cancel(command.Reason!, state.HasDeliveryLots, now);
        if (cancelled.IsFailure)
        {
            return Result.Failure<OutputContractDetailDto>(cancelled.Error);
        }

        await histories.AddAsync(ChangeHistory.Create("OutputContract", contract.Id, "Update", "Status,ClosureReason,ClosedAt",
            JsonSerializer.Serialize(new { Status = OutputContractStatus.Open }),
            JsonSerializer.Serialize(new { contract.Status, contract.ClosureReason, contract.ClosedAt }),
            contract.ClosureReason, actor.Id, ActorType.User, now, clientIp: ip.ClientIp), ct);
        await OutputContractClosure.CloseDependentsAsync(contract, store, histories, actor.Id, ip.ClientIp, now, ct);
        return Result.Success(OutputContractClosure.ToDetail(contract, []));
    }
}
