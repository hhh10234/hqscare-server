using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.OutputContracts.Common;
using HQSCare.Application.Features.OutputContracts.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;
using HQSCare.Application.Common.Time;

namespace HQSCare.Application.Features.OutputContracts.Commands.SetDeliverySchedule;

internal sealed class SetDeliveryScheduleCommandHandler(IOutputContractRepository contracts, IChangeHistoryRepository histories,
    ICurrentUser actor, IClientIpProvider ip, TimeProvider clock)
    : IRequestHandler<SetDeliveryScheduleCommand, Result<OutputContractDetailResponse>>
{
    public async Task<Result<OutputContractDetailResponse>> Handle(SetDeliveryScheduleCommand command, CancellationToken ct)
    {
        // Runs inside the contract-scoped lock (ContractTransactionBehaviour).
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
        var item = contract.ContractItems.SingleOrDefault(i => i.Id == command.ContractItemId);
        if (item is null)
        {
            return Result.Failure<OutputContractDetailResponse>(ContractItemErrors.NotFound(command.ContractItemId));
        }

        var before = Snapshot(item);
        var replaced = item.ReplaceSchedule(command.Tranches.Select(t => new DeliveryTrancheInput(t.Quantity!.Value, t.Deadline!.Value)).ToArray(),
            clock.GetVietnamToday());
        if (replaced.IsFailure)
        {
            return Result.Failure<OutputContractDetailResponse>(replaced.Error);
        }
        await histories.AddAsync(ChangeHistory.Create("ContractItem", item.Id, "Update", "DeliveryTranches", before, Snapshot(item), null,
            actor.Id, ActorType.User, clock.GetUtcNow(), clientIp: ip.ClientIp), ct);
        return Result.Success(OutputContractClosure.ToDetail(contract, []));
    }

    private static string Snapshot(ContractItem item) =>
        JsonSerializer.Serialize(item.DeliveryTranches.OrderBy(t => t.Sequence).Select(t => new { t.Sequence, t.Quantity, t.Deadline }));
}
