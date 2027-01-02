using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.OutputContracts.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;
using HQSCare.Application.Features.OutputContracts.Common;
using HQSCare.Application.Features.OutputContracts.Validation;

namespace HQSCare.Application.Features.OutputContracts.Commands.UpdateOutputContract;

internal sealed class UpdateOutputContractCommandHandler(IOutputContractRepository contracts, IOutputContractQueries queries,
    IContractAmendmentStore amendments, IContractUploadClaims claims, IChangeHistoryRepository histories, ICurrentUser actor,
    IClientIpProvider ip, TimeProvider clock)
    : IRequestHandler<UpdateOutputContractCommand, Result<OutputContractDetailResponse>>
{
    public async Task<Result<OutputContractDetailResponse>> Handle(UpdateOutputContractCommand command, CancellationToken ct)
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
        var references = await queries.GetReferencesAsync(command.Items.Select(i => i.FruitTypeId!.Value).Distinct().ToArray(),
            command.Items.Select(i => i.UnitId!.Value).Distinct().ToArray(),
            command.Items.Where(i => i.VarietyId.HasValue).Select(i => i.VarietyId!.Value).Distinct().ToArray(), ct);
        var today = clock.GetVietnamToday();
        if (command.SigningDate != contract.SigningDate && command.SigningDate > today)
        {
            return Result.Failure<OutputContractDetailResponse>(ValidationError.FromItems([new ValidationErrorItem(
                "signingDate", OutputContractValidationCodes.SigningDateInFuture, "Signing date must not be after today in Vietnam.")]));
        }
        var expiry = command.ExpiryDate!.Value;
        var expiryChanged = expiry != contract.ExpiryDate;
        var sent = command.Items.Select(i => i.Id).ToHashSet();
        if (expiryChanged && contract.ContractItems.Any(i => !sent.Contains(i.Id) && !command.RemovedItemIds.Contains(i.Id) && i.DeliveryDeadline > expiry))
        {
            return Result.Failure<OutputContractDetailResponse>(ValidationError.FromItems([new ValidationErrorItem(
                "expiryDate", OutputContractValidationCodes.DeliveryDeadlineExceedsExpiry, "Delivery deadline must not be after the contract expires.")]));
        }
        var current = contract.ContractItems.ToDictionary(i => i.Id);
        for (var index = 0; index < command.Items.Count; index++)
        {
            var item = command.Items[index];
            if (!references.FruitIds.Contains(item.FruitTypeId!.Value))
            {
                return Result.Failure<OutputContractDetailResponse>(FruitTypeErrors.NotFound(item.FruitTypeId.Value));
            }
            if (!references.UnitIds.Contains(item.UnitId!.Value))
            {
                return Result.Failure<OutputContractDetailResponse>(UnitErrors.NotFound(item.UnitId.Value));
            }
            if (item.VarietyId.HasValue && (!references.VarietyFruitIds.TryGetValue(item.VarietyId.Value, out var fruitId) || fruitId != item.FruitTypeId))
            {
                return Result.Failure<OutputContractDetailResponse>(VarietyErrors.NotFound(item.VarietyId.Value));
            }
            var existing = item.Id is { } id ? current.GetValueOrDefault(id) : null;
            if (OutputContractItemRules.CheckUnitAndExpiry(index, existing?.UnitId == item.UnitId ? null : item.UnitId,
                    expiryChanged || existing?.DeliveryDeadline != item.DeliveryDeadline ? item.DeliveryDeadline : null, expiry, references) is { } invalid)
            {
                return Result.Failure<OutputContractDetailResponse>(invalid);
            }
            if ((existing?.UnitId != item.UnitId || existing?.RequiredQuantity != item.RequiredQuantity)
                && OutputContractItemRules.CheckQuantity(index, item.UnitId.Value, item.RequiredQuantity!.Value, references) is { } invalidQuantity)
            {
                return Result.Failure<OutputContractDetailResponse>(invalidQuantity);
            }
            if (existing is not null && existing.DeliveryDeadline != item.DeliveryDeadline && item.DeliveryDeadline < today)
            {
                return Result.Failure<OutputContractDetailResponse>(ValidationError.FromItems([new ValidationErrorItem(
                    $"items[{index}].deliveryDeadline", OutputContractValidationCodes.DeliveryDeadlineInPast, "Delivery deadline must not be in the past.")]));
            }
        }

        var previous = Snapshot(contract);
        var usage = await amendments.GetItemUsageAsync(contract.Id, ct);
        var amended = contract.Amend(command.BuyerName, command.SigningDate!.Value, command.ExpiryDate!.Value, command.Notes,
            command.Items.Select(i => new ContractItemAmendment(i.Id, i.FruitTypeId!.Value, i.VarietyId, i.UnitId!.Value, i.QualityCriteria,
                i.RequiredQuantity!.Value, i.AgreedUnitPrice!.Value, i.DeliveryDeadline!.Value, i.TolerancePercent)).ToArray(),
            command.RemovedItemIds, usage, command.AppendixUploadId.HasValue, command.PenaltyTerms);
        if (amended.IsFailure)
        {
            return Result.Failure<OutputContractDetailResponse>(amended.Error);
        }

        Guid? appendixId = null;
        if (command.AppendixUploadId is { } uploadId)
        {
            var claimed = await claims.StageClaimsAsync(contract.Id, ContractDocumentPurpose.Amendment, [uploadId], command.UploadRowVersions, ct);
            if (claimed.IsFailure)
            {
                return Result.Failure<OutputContractDetailResponse>(claimed.Error);
            }
            appendixId = claimed.Value.Single().AttachmentId;
        }

        var reason = command.Reason!.Trim();
        var now = clock.GetUtcNow();
        var next = Snapshot(contract);
        await amendments.AddAsync(ContractAmendment.Create(contract.Id, actor.Id, now, reason, previous, next, appendixId), ct);
        await histories.AddAsync(ChangeHistory.Create("OutputContract", contract.Id, "Update", "BuyerName,SigningDate,ExpiryDate,Notes,PenaltyTerms,Items",
            previous, next, reason, actor.Id, ActorType.User, now, clientIp: ip.ClientIp), ct);
        var changes = amended.Value;
        if (changes.ChangedItemIds.Count > 0)
        {
            var requestCodes = await amendments.GetVisibleRequestCodesAsync(changes.ChangedItemIds, ct);
            await amendments.StageAmendedRecipientsAsync(contract.Id, changes.ChangedItemIds, actor.Id, now,
                ContractAmendedMessage.Create(changes.ChangedItemIds.Count, requestCodes), ct);
        }
        return Result.Success(OutputContractClosure.ToDetail(contract, []));
    }

    private static string Snapshot(OutputContract contract) => JsonSerializer.Serialize(new
    {
        contract.BuyerName, contract.SigningDate, contract.ExpiryDate, contract.Notes, contract.PenaltyTerms,
        Items = contract.ContractItems.OrderBy(i => i.Id).Select(i => new { i.Id, i.FruitTypeId, i.VarietyId, i.UnitId, i.QualityCriteria,
            i.RequiredQuantity, i.AgreedUnitPrice, i.DeliveryDeadline, i.TolerancePercent,
            DeliveryTranches = i.DeliveryTranches.OrderBy(t => t.Sequence).Select(t => new { t.Sequence, t.Quantity, t.Deadline }) })
    });
}
