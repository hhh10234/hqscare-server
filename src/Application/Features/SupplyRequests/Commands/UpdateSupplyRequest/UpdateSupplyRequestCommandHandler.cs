using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.SupplyRequests.Common;
using HQSCare.Application.Features.SupplyRequests.Contracts;
using HQSCare.Application.Features.SupplyRequests.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.SupplyRequests.Commands.UpdateSupplyRequest;

internal sealed class UpdateSupplyRequestCommandHandler(IOrchardSupplyRequestRepository requests,
    IOutputContractRepository contracts, IChangeHistoryRepository histories, ICurrentUser actor, IClientIpProvider ip,
    TimeProvider clock, ISupplyRequestQueries queries) : IRequestHandler<UpdateSupplyRequestCommand, Result<SupplyRequestMutationResponse>>
{
    public async Task<Result<SupplyRequestMutationResponse>> Handle(UpdateSupplyRequestCommand command, CancellationToken ct)
    {
        var request = await requests.GetWithDetailsByIdAsync(command.SupplyRequestId, ct);
        if (request is null)
        {
            return Result.Failure<SupplyRequestMutationResponse>(OrchardSupplyRequestErrors.NotFound(command.SupplyRequestId));
        }
        var contract = await contracts.GetWithDetailsByIdAsync(request.OutputContractId, ct);
        if (contract is null || command.Items.Any(i => !contract.ContractItems.Any(c => c.Id == i.ContractItemId)))
        {
            return Result.Failure<SupplyRequestMutationResponse>(OrchardSupplyRequestErrors.NotFound(request.Id));
        }
        if (contract.Status != OutputContractStatus.Open)
        {
            return Result.Failure<SupplyRequestMutationResponse>(OutputContract.NotOpenError(contract.Status));
        }
        if (!request.RowVersion.SequenceEqual(command.RowVersion))
        {
            return Result.Failure<SupplyRequestMutationResponse>(CommonErrors.ConcurrencyConflict);
        }
        if (command.Items.Any(i => i.DeliveryDeadline > contract.ContractItems.Single(c => c.Id == i.ContractItemId).DeliveryDeadline))
        {
            return Result.Failure<SupplyRequestMutationResponse>(SupplyRequestItemErrors.DeliveryDeadlineExceedsContract);
        }
        if (await SupplyRequestQuantityRule.CheckAsync(command.Items.Select(i => (i.ContractItemId!.Value, i.QuantityNeeded)).ToArray(), queries, ct) is { } invalidQuantity)
        {
            return Result.Failure<SupplyRequestMutationResponse>(invalidQuantity);
        }
        var previous = JsonSerializer.Serialize(new { request.Notes, Items = request.SupplyRequestItems.Select(i => new { i.Id, i.ContractItemId,
            i.QuantityNeeded, i.QualityCriteria, i.ResponseDeadline, i.DeliveryDeadline, i.MemberPurchasePrice, i.DowngradedMemberPrice,
                i.ServiceFeePerUnit }) });
        var result = request.UpdateDraft(command.Notes, command.Items.Select(i => new SupplyRequestDraftItem(i.Id,
            i.ContractItemId!.Value, i.QuantityNeeded!.Value, i.QualityCriteria, i.ResponseDeadline!.Value, i.DeliveryDeadline!.Value,
            i.MemberPurchasePrice, i.DowngradedMemberPrice, i.ServiceFeePerUnit)).ToArray(), command.RemovedItemIds);
        if (result.IsFailure)
        {
            return Result.Failure<SupplyRequestMutationResponse>(result.Error);
        }
        requests.MarkUpdated(request);
        await histories.AddAsync(ChangeHistory.Create("OrchardSupplyRequest", request.Id, "Update", "Notes,Items",
            previous, JsonSerializer.Serialize(new { request.Notes, Items = request.SupplyRequestItems.Select(i => new { i.Id, i.ContractItemId,
                i.QuantityNeeded, i.QualityCriteria, i.ResponseDeadline, i.DeliveryDeadline, i.MemberPurchasePrice, i.DowngradedMemberPrice,
                i.ServiceFeePerUnit }) }), null,
            actor.Id, ActorType.User, clock.GetUtcNow(), clientIp: ip.ClientIp), ct);
        return Result.Success(new SupplyRequestMutationResponse(request.Id, request.OutputContractId, request.RequestCode, request.Status,
            request.PublishedDate, request.Notes, await SupplyRequestItemMapping.ToDtosAsync(request, queries, ct), () => request.RowVersion));
    }
}
