using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.OutputContracts.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.OutputContracts.Commands.CompleteOutputContract;

internal sealed class CompleteOutputContractCommandHandler(IOutputContractRepository contracts, IOutputContractCompletionReads reads,
    IContractUploadClaims claims, IChangeHistoryRepository histories, ICurrentUser actor, IClientIpProvider ip, TimeProvider clock)
    : IRequestHandler<CompleteOutputContractCommand, Result<OutputContractDetailDto>>
{
    public async Task<Result<OutputContractDetailDto>> Handle(CompleteOutputContractCommand command, CancellationToken ct)
    {
        // Runs inside the contract-scoped lock (ContractTransactionBehaviour); state is re-checked after the lock.
        var contract = await contracts.GetWithDetailsByIdAsync(command.Id, ct);
        if (contract is null)
        {
            return Result.Failure<OutputContractDetailDto>(OutputContractErrors.NotFound(command.Id));
        }
        if (contract.Status != OutputContractStatus.Open)
        {
            return Result.Failure<OutputContractDetailDto>(OutputContractErrors.ContractAlreadyCompleted);
        }
        if (!contract.RowVersion.SequenceEqual(command.RowVersion))
        {
            return Result.Failure<OutputContractDetailDto>(CommonErrors.ConcurrencyConflict);
        }

        var claimed = await claims.StageClaimsAsync(contract.Id, ContractDocumentPurpose.FinalDeliveryReceipt, command.FinalUploadIds,
            command.UploadRowVersions, ct);
        if (claimed.IsFailure)
        {
            return Result.Failure<OutputContractDetailDto>(claimed.Error);
        }
        var primary = claimed.Value.Single(c => c.UploadId == command.PrimaryFinalUploadId!.Value).AttachmentId;

        var state = await reads.GetStateAsync(contract.Id, ct);
        var now = clock.GetUtcNow();
        var completed = contract.Complete(command.HandoverDate!.Value, primary.ToString("D"),
            command.BuyerDeliveries.ToDictionary(line => line.ContractItemId, line => line.Quantity!.Value),
            state.AcceptedByItem.ToDictionary(), state.HasPendingLots, primary, now);
        if (completed.IsFailure)
        {
            return Result.Failure<OutputContractDetailDto>(completed.Error);
        }

        await histories.AddAsync(ChangeHistory.Create("OutputContract", contract.Id, "Update",
            "Status,HandoverDate,FinalHandoverDocumentRef,PrimaryFinalAttachmentId,CompletedAt",
            JsonSerializer.Serialize(new { Status = OutputContractStatus.Open }),
            JsonSerializer.Serialize(new { contract.Status, contract.HandoverDate, contract.FinalHandoverDocumentRef,
                contract.PrimaryFinalAttachmentId, contract.CompletedAt, FinalAttachmentIds = claimed.Value.Select(c => c.AttachmentId) }),
            null, actor.Id, ActorType.User, now, clientIp: ip.ClientIp), ct);
        foreach (var item in contract.ContractItems)
        {
            await histories.AddAsync(ChangeHistory.Create("ContractItem", item.Id, "Update", "QuantityDeliveredToBuyer",
                JsonSerializer.Serialize(new { QuantityDeliveredToBuyer = 0m }),
                JsonSerializer.Serialize(new { item.QuantityDeliveredToBuyer }), null, actor.Id, ActorType.User, now, clientIp: ip.ClientIp), ct);
        }

        return Result.Success(new OutputContractDetailDto(() => Convert.ToBase64String(contract.RowVersion))
        {
            Id = contract.Id, ContractCode = contract.ContractCode, BuyerName = contract.BuyerName, SigningDate = contract.SigningDate,
            ExpiryDate = contract.ExpiryDate, Status = contract.Status, HandoverDate = contract.HandoverDate,
            FinalHandoverDocumentRef = contract.FinalHandoverDocumentRef, Notes = contract.Notes, CompletedAt = contract.CompletedAt,
            PrimaryAttachmentId = contract.PrimaryFinalAttachmentId, FinalAttachmentIds = claimed.Value.Select(c => c.AttachmentId).ToArray(),
            Items = contract.ContractItems.OrderBy(i => i.Id).Select(i => new OutputContractItemDto(i.Id, i.FruitTypeId, i.VarietyId, i.UnitId,
                i.QualityCriteria, i.Grade, i.RequiredQuantity, i.AgreedUnitPrice, i.DeliveryDeadline, i.QuantityDeliveredToBuyer)).ToArray()
        });
    }
}
