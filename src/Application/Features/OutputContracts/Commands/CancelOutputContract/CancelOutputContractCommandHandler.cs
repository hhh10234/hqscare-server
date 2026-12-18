using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.OutputContracts.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;
using HQSCare.Application.Features.OutputContracts.Common;

namespace HQSCare.Application.Features.OutputContracts.Commands.CancelOutputContract;

internal sealed class CancelOutputContractCommandHandler(IOutputContractRepository contracts, IOutputContractQueries reads,
    IOutputContractClosureStore store, IChangeHistoryRepository histories, ICurrentUser actor, IClientIpProvider ip, TimeProvider clock)
    : IRequestHandler<CancelOutputContractCommand, Result<OutputContractDetailResponse>>
{
    public async Task<Result<OutputContractDetailResponse>> Handle(CancelOutputContractCommand command, CancellationToken ct)
    {
        // Runs inside the contract-scoped lock (ContractTransactionBehaviour); state is re-checked after the lock.
        var contract = await contracts.GetWithDetailsByIdAsync(command.Id, ct);
        if (contract is null)
        {
            return Result.Failure<OutputContractDetailResponse>(OutputContractErrors.NotFound(command.Id));
        }
        if (contract.Status != OutputContractStatus.Open)
        {
            return Result.Failure<OutputContractDetailResponse>(OutputContract.NotOpenError(contract.Status));
        }
        if (!contract.RowVersion.SequenceEqual(command.RowVersion))
        {
            return Result.Failure<OutputContractDetailResponse>(CommonErrors.ConcurrencyConflict);
        }

        var state = await reads.GetCompletionStateAsync(contract.Id, ct);
        var now = clock.GetUtcNow();
        var cancelled = contract.Cancel(command.Reason!, state.HasDeliveryLots, now);
        if (cancelled.IsFailure)
        {
            return Result.Failure<OutputContractDetailResponse>(cancelled.Error);
        }

        await histories.AddAsync(ChangeHistory.Create("OutputContract", contract.Id, "Update", "Status,ClosureReason,ClosedAt",
            JsonSerializer.Serialize(new { Status = OutputContractStatus.Open }),
            JsonSerializer.Serialize(new { contract.Status, contract.ClosureReason, contract.ClosedAt }),
            contract.ClosureReason, actor.Id, ActorType.User, now, clientIp: ip.ClientIp), ct);
        await OutputContractClosure.CloseDependentsAsync(contract, store, histories, actor.Id, ip.ClientIp, now, ct);
        return Result.Success(OutputContractClosure.ToDetail(contract, []));
    }
}
