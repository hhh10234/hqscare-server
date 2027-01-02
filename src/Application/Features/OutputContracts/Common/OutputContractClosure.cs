using System.Text.Json;
using HQSCare.Application.Features.OutputContracts.Contracts;
using HQSCare.Application.Features.OutputContracts.Mapping;
using HQSCare.Application.Features.OfferResponses;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Repositories;


namespace HQSCare.Application.Features.OutputContracts.Common;

// Shared by complete, close short and cancel (GBR-121, B1): the steps after the contract itself has been ended by the domain.
internal static class OutputContractClosure
{
    public static async Task CloseDependentsAsync(OutputContract contract, IOutputContractClosureStore store, IChangeHistoryRepository histories,
        Guid actorId, string? clientIp, DateTimeOffset now, CancellationToken ct)
    {
        // A completed contract has no closure reason of its own.
        var reason = contract.ClosureReason ?? "The output contract has been completed.";
        foreach (var request in contract.OrchardSupplyRequests.Where(r => r.Status != SupplyRequestStatus.Closed).ToArray())
        {
            var previous = request.Status;
            if (request.Close(reason, now).IsSuccess)
            {
                await histories.AddAsync(ChangeHistory.Create("OrchardSupplyRequest", request.Id, "Update", "Status,ClosureReason,ClosedAt",
                    JsonSerializer.Serialize(new { Status = previous }),
                    JsonSerializer.Serialize(new { request.Status, request.ClosureReason, request.ClosedAt }),
                    reason, actorId, ActorType.User, now, clientIp: clientIp), ct);
            }
        }

        foreach (var supplementary in await store.GetOpenSupplementaryRequestsAsync(contract.Id, ct))
        {
            if (supplementary.Close(now).IsSuccess)
            {
                await histories.AddAsync(ChangeHistory.Create("SupplementaryRequest", supplementary.Id, "Update", "Status,ClosedAt",
                    JsonSerializer.Serialize(new { Status = SupplementaryRequestStatus.Open }),
                    JsonSerializer.Serialize(new { supplementary.Status, supplementary.ClosedAt }),
                    reason, actorId, ActorType.User, now, clientIp: clientIp), ct);
            }
        }

        foreach (var adjustment in await store.GetPendingAdjustmentsAsync(contract.Id, ct))
        {
            if (adjustment.Cancel(actorId, now).IsSuccess)
            {
                await histories.AddAsync(CommitmentAdjustmentHistory.Cancelled(adjustment, reason, actorId, clientIp, now), ct);
            }
        }
        await store.StageContractEndedRecipientsAsync(contract.Id, actorId, now, ct);
    }

    public static OutputContractDetailResponse ToDetail(OutputContract contract, IReadOnlyList<Guid> finalAttachmentIds) =>
        new(() => Convert.ToBase64String(contract.RowVersion))
        {
            Id = contract.Id, ContractCode = contract.ContractCode, BuyerName = contract.BuyerName, SigningDate = contract.SigningDate,
            ExpiryDate = contract.ExpiryDate, Status = contract.Status, HandoverDate = contract.HandoverDate,
            FinalHandoverDocumentRef = contract.FinalHandoverDocumentRef, Notes = contract.Notes, PenaltyTerms = contract.PenaltyTerms, CompletedAt = contract.CompletedAt,
            ClosureReason = contract.ClosureReason, ClosedAt = contract.ClosedAt,
            PrimaryAttachmentId = contract.PrimaryFinalAttachmentId, FinalAttachmentIds = finalAttachmentIds,
            Items = contract.ContractItems.OrderBy(i => i.Id).Select(OutputContractItemMapping.ToResponse).ToArray()
        };
}
