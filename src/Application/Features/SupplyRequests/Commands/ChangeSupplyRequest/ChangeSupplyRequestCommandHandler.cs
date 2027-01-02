using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.SupplyRequests.Contracts;
using HQSCare.Application.Features.SupplyRequests.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;
using HQSCare.Application.Features.SupplyRequests.Common;

namespace HQSCare.Application.Features.SupplyRequests.Commands.ChangeSupplyRequest;

internal sealed class ChangeSupplyRequestCommandHandler(IOrchardSupplyRequestRepository requests,
    IOutputContractRepository contracts, ISupplyRequestMutationStore store, IChangeHistoryRepository histories,
    ICurrentUser actor, IClientIpProvider ip, TimeProvider clock, ISupplyRequestQueries queries)
    : IRequestHandler<ChangeSupplyRequestCommand, Result<SupplyRequestMutationResponse>>
{
    public async Task<Result<SupplyRequestMutationResponse>> Handle(ChangeSupplyRequestCommand command, CancellationToken ct)
    {
        var loaded = await SupplyRequestPublishedGuard.LoadAsync(requests, contracts, command.SupplyRequestId, command.RowVersion, ct);
        if (loaded.IsFailure)
        {
            return Result.Failure<SupplyRequestMutationResponse>(loaded.Error);
        }
        var request = loaded.Value;
        // Lines of another request are refused by ApplyChanges below.
        var contractItems = request.SupplyRequestItems.ToDictionary(i => i.Id, i => i.ContractItemId);
        if (await SupplyRequestQuantityRule.CheckAsync(command.Items.Where(i => contractItems.ContainsKey(i.Id!.Value))
                .Select(i => (contractItems[i.Id!.Value], i.QuantityNeeded)).ToArray(), queries, ct) is { } invalidQuantity)
        {
            return Result.Failure<SupplyRequestMutationResponse>(invalidQuantity);
        }
        // GBR-122: an unchanged deadline is not checked again.
        if (command.Items.Any(change => request.SupplyRequestItems.SingleOrDefault(i => i.Id == change.Id) is { } item &&
                change.DeliveryDeadline != item.DeliveryDeadline && change.DeliveryDeadline > item.ContractItem?.DeliveryDeadline))
        {
            return Result.Failure<SupplyRequestMutationResponse>(SupplyRequestItemErrors.DeliveryDeadlineExceedsContract);
        }
        var changed = request.ApplyChanges(command.Items.Select(i => new SupplyRequestItemChange(i.Id!.Value, i.ResponseDeadline,
            i.QuantityNeeded, i.QualityCriteria, i.MemberPurchasePrice, i.DowngradedMemberPrice, i.ServiceFeePerUnit,
            i.DeliveryDeadline)).ToArray(), clock.GetVietnamToday());
        if (changed.IsFailure)
        {
            return Result.Failure<SupplyRequestMutationResponse>(changed.Error);
        }
        requests.MarkUpdated(request);
        var now = clock.GetUtcNow();
        var reason = command.Reason!.Trim();
        await histories.AddRangeAsync(changed.Value.Select(r => ChangeHistory.Create("SupplyRequestItem", r.ItemId, "Update",
            ChangedFields(r), Snapshot(r.Before, r.TermsVersionBefore), Snapshot(r.After, r.TermsVersionAfter), reason, actor.Id,
            ActorType.User, now, clientIp: ip.ClientIp)), ct);
        var items = await queries.GetItemCatalogAsync(request.SupplyRequestItems.Select(i => i.ContractItemId).Distinct().ToArray(), ct);
        await store.StageChangedRecipientsAsync(request.Id, actor.Id, now,
            SupplyRequestChangeMessage.ForRevisions(request.RequestCode, changed.Value, items), ct);
        return Result.Success(new SupplyRequestMutationResponse(request.Id, request.OutputContractId, request.RequestCode, request.Status,
            request.PublishedDate, request.Notes, await SupplyRequestItemMapping.ToDtosAsync(request, queries, ct), () => request.RowVersion));
    }

    private static string ChangedFields(SupplyRequestItemRevision revision)
    {
        var (before, after) = (revision.Before, revision.After);
        return string.Join(',', new[]
        {
            after.ResponseDeadline != before.ResponseDeadline ? nameof(SupplyRequestItem.ResponseDeadline) : null,
            after.DeliveryDeadline != before.DeliveryDeadline ? nameof(SupplyRequestItem.DeliveryDeadline) : null,
            after.QuantityNeeded != before.QuantityNeeded ? nameof(SupplyRequestItem.QuantityNeeded) : null,
            after.QualityCriteria != before.QualityCriteria ? nameof(SupplyRequestItem.QualityCriteria) : null,
            after.MemberPurchasePrice != before.MemberPurchasePrice ? nameof(SupplyRequestItem.MemberPurchasePrice) : null,
            after.DowngradedMemberPrice != before.DowngradedMemberPrice ? nameof(SupplyRequestItem.DowngradedMemberPrice) : null,
            after.ServiceFeePerUnit != before.ServiceFeePerUnit ? nameof(SupplyRequestItem.ServiceFeePerUnit) : null,
            revision.ReconfirmationRequired ? nameof(SupplyRequestItem.TermsVersion) : null
        }.OfType<string>());
    }

    private static string Snapshot(SupplyRequestItemTerms terms, int termsVersion) => JsonSerializer.Serialize(new
    {
        terms.ResponseDeadline, terms.DeliveryDeadline, terms.QuantityNeeded, terms.QualityCriteria, terms.MemberPurchasePrice,
        terms.DowngradedMemberPrice, terms.ServiceFeePerUnit, TermsVersion = termsVersion
    });
}
