using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.OutputContracts.Commands.RemoveContractDocument;

internal sealed class RemoveContractDocumentCommandHandler(IOutputContractRepository contracts, IContractDocumentStore documents,
    IContractUploadClaims claims, IChangeHistoryRepository histories, ICurrentUser actor, IClientIpProvider ip, TimeProvider clock)
    : IRequestHandler<RemoveContractDocumentCommand, Result>
{
    public async Task<Result> Handle(RemoveContractDocumentCommand command, CancellationToken ct)
    {
        // Runs inside the contract-scoped lock (ContractTransactionBehaviour), so two requests cannot remove the same document.
        var contract = await contracts.GetByIdAsync(command.OutputContractId, ct);
        if (contract is null)
        {
            return Result.Failure(OutputContractErrors.NotFound(command.OutputContractId));
        }
        var document = await documents.FindAsync(contract.Id, command.AttachmentId, ct);
        if (document is null)
        {
            return Result.Failure(AttachmentErrors.NotFound);
        }
        if (document.Removed)
        {
            return Result.Failure(AttachmentErrors.AlreadyRemoved);
        }
        var attachment = document.Attachment;
        var now = clock.GetUtcNow();
        var created = ContractDocumentRemoval.Create(contract, attachment, actor.Id, now, command.Reason!);
        if (created.IsFailure)
        {
            return Result.Failure(created.Error);
        }
        var removal = created.Value;
        if (command.ReplacementUploadId is { } uploadId)
        {
            // The right file takes the same place: same kind, same contract or shipment.
            var claimed = await claims.StageClaimsAsync(contract.Id, PurposeOf(attachment.DocumentKind), [uploadId],
                new Dictionary<string, string> { [uploadId.ToString("D")] = command.ReplacementUploadRowVersion! }, ct,
                new AttachmentOwner(attachment.EntityType, attachment.EntityId));
            if (claimed.IsFailure)
            {
                return Result.Failure(claimed.Error);
            }
            removal.ReplaceWith(claimed.Value.Single().AttachmentId);
        }
        await documents.AddRemovalAsync(removal, ct);
        await histories.AddAsync(ChangeHistory.Create(nameof(Attachment), attachment.Id, "Delete", "FileName,DocumentKind,ReplacementAttachmentId",
            JsonSerializer.Serialize(new { attachment.FileName, attachment.DocumentKind }),
            JsonSerializer.Serialize(new { removal.ReplacementAttachmentId }), removal.Reason, actor.Id, ActorType.User, now, clientIp: ip.ClientIp), ct);
        return Result.Success();
    }

    private static ContractDocumentPurpose PurposeOf(DocumentKind kind) => kind switch
    {
        DocumentKind.ContractAmendment => ContractDocumentPurpose.Amendment,
        DocumentKind.BuyerShipmentDocument => ContractDocumentPurpose.BuyerShipment,
        _ => ContractDocumentPurpose.Commercial
    };
}
