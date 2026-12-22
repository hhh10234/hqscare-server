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

namespace HQSCare.Application.Features.OutputContracts.Commands.CloseShortOutputContract;

internal sealed class CloseShortOutputContractCommandHandler(IOutputContractRepository contracts, IOutputContractQueries reads,
    IContractUploadClaims claims, IOutputContractClosureStore store, IChangeHistoryRepository histories, ICurrentUser actor,
    IClientIpProvider ip, TimeProvider clock)
    : IRequestHandler<CloseShortOutputContractCommand, Result<OutputContractDetailResponse>>
{
    public async Task<Result<OutputContractDetailResponse>> Handle(CloseShortOutputContractCommand command, CancellationToken ct)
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

        // Checked before claiming so a blocked closure never stages upload claims.
        var state = await reads.GetCompletionStateAsync(contract.Id, ct);
        if (state.HasPendingLots)
        {
            return Result.Failure<OutputContractDetailResponse>(OutputContractErrors.DeliveryLotAwaitingInspection);
        }

        IReadOnlyList<ClaimedContractUpload> claimed = [];
        if (command.FinalUploadIds.Count > 0)
        {
            var claim = await claims.StageClaimsAsync(contract.Id, ContractDocumentPurpose.FinalDeliveryReceipt, command.FinalUploadIds,
                command.UploadRowVersions, ct);
            if (claim.IsFailure)
            {
                return Result.Failure<OutputContractDetailResponse>(claim.Error);
            }
            claimed = claim.Value;
        }
        Guid? primary = command.PrimaryFinalUploadId is { } upload ? claimed.Single(c => c.UploadId == upload).AttachmentId : null;

        var now = clock.GetUtcNow();
        var closed = contract.CloseShort(command.HandoverDate!.Value, command.Reason!,
            command.BuyerDeliveries.ToDictionary(line => line.ContractItemId, line => line.Quantity!.Value),
            state.AcceptedByItem.ToDictionary(), state.HasPendingLots, primary, now);
        if (closed.IsFailure)
        {
            return Result.Failure<OutputContractDetailResponse>(closed.Error);
        }

        var finalAttachmentIds = claimed.Select(c => c.AttachmentId).ToArray();
        await histories.AddAsync(ChangeHistory.Create("OutputContract", contract.Id, "Update",
            "Status,HandoverDate,FinalHandoverDocumentRef,PrimaryFinalAttachmentId,ClosureReason,ClosedAt",
            JsonSerializer.Serialize(new { Status = OutputContractStatus.Open }),
            JsonSerializer.Serialize(new { contract.Status, contract.HandoverDate, contract.FinalHandoverDocumentRef,
                contract.PrimaryFinalAttachmentId, contract.ClosureReason, contract.ClosedAt, FinalAttachmentIds = finalAttachmentIds }),
            contract.ClosureReason, actor.Id, ActorType.User, now, clientIp: ip.ClientIp), ct);
        foreach (var item in contract.ContractItems)
        {
            await histories.AddAsync(ChangeHistory.Create("ContractItem", item.Id, "Update", "QuantityDeliveredToBuyer",
                JsonSerializer.Serialize(new { QuantityDeliveredToBuyer = 0m }),
                JsonSerializer.Serialize(new { item.QuantityDeliveredToBuyer }), contract.ClosureReason, actor.Id, ActorType.User, now,
                clientIp: ip.ClientIp), ct);
        }

        await OutputContractClosure.CloseDependentsAsync(contract, store, histories, actor.Id, ip.ClientIp, now, ct);
        return Result.Success(OutputContractClosure.ToDetail(contract, finalAttachmentIds));
    }
}
