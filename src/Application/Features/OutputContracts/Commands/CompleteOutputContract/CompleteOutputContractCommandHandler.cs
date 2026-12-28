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
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.OutputContracts.Validation;

namespace HQSCare.Application.Features.OutputContracts.Commands.CompleteOutputContract;

internal sealed class CompleteOutputContractCommandHandler(IOutputContractRepository contracts, IOutputContractQueries reads,
    IContractUploadClaims claims, IOutputContractClosureStore store, IChangeHistoryRepository histories, ICurrentUser actor, IClientIpProvider ip, TimeProvider clock)
    : IRequestHandler<CompleteOutputContractCommand, Result<OutputContractDetailResponse>>
{
    public async Task<Result<OutputContractDetailResponse>> Handle(CompleteOutputContractCommand command, CancellationToken ct)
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
        if (command.HandoverDate < contract.SigningDate)
        {
            return Result.Failure<OutputContractDetailResponse>(ValidationError.FromItems([new ValidationErrorItem(
                "handoverDate", OutputContractValidationCodes.HandoverDateBeforeSigning, "Handover date must not be before the contract was signed.")]));
        }

        var claimed = await claims.StageClaimsAsync(contract.Id, ContractDocumentPurpose.FinalDeliveryReceipt, command.FinalUploadIds,
            command.UploadRowVersions, ct);
        if (claimed.IsFailure)
        {
            return Result.Failure<OutputContractDetailResponse>(claimed.Error);
        }
        var primary = claimed.Value.Single(c => c.UploadId == command.PrimaryFinalUploadId!.Value).AttachmentId;

        var state = await reads.GetCompletionStateAsync(contract.Id, ct);
        var now = clock.GetUtcNow();
        var completed = contract.Complete(command.HandoverDate!.Value, primary.ToString("D"),
            state.HasPendingLots, primary, now);
        if (completed.IsFailure)
        {
            return Result.Failure<OutputContractDetailResponse>(completed.Error);
        }

        await histories.AddAsync(ChangeHistory.Create("OutputContract", contract.Id, "Update",
            "Status,HandoverDate,FinalHandoverDocumentRef,PrimaryFinalAttachmentId,CompletedAt",
            JsonSerializer.Serialize(new { Status = OutputContractStatus.Open }),
            JsonSerializer.Serialize(new { contract.Status, contract.HandoverDate, contract.FinalHandoverDocumentRef,
                contract.PrimaryFinalAttachmentId, contract.CompletedAt, FinalAttachmentIds = claimed.Value.Select(c => c.AttachmentId) }),
            null, actor.Id, ActorType.User, now, clientIp: ip.ClientIp), ct);
        await OutputContractClosure.CloseDependentsAsync(contract, store, histories, actor.Id, ip.ClientIp, now, ct);
        return Result.Success(OutputContractClosure.ToDetail(contract, claimed.Value.Select(c => c.AttachmentId).ToArray()));
    }
}
