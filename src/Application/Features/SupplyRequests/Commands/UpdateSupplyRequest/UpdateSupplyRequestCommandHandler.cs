using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.SupplyRequests.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.SupplyRequests.Commands.UpdateSupplyRequest;

internal sealed class UpdateSupplyRequestCommandHandler(IOrchardSupplyRequestRepository requests,
    IOutputContractRepository contracts, IChangeHistoryRepository histories, ICurrentUser actor, IClientIpProvider ip,
    TimeProvider clock, ISupplyRequestItemCatalog catalog) : IRequestHandler<UpdateSupplyRequestCommand, Result<SupplyRequestMutationDto>>
{
    public async Task<Result<SupplyRequestMutationDto>> Handle(UpdateSupplyRequestCommand command, CancellationToken ct)
    {
        var request = await requests.GetWithDetailsByIdAsync(command.SupplyRequestId, ct);
        if (request is null)
        {
            return Result.Failure<SupplyRequestMutationDto>(OrchardSupplyRequestErrors.NotFound(command.SupplyRequestId));
        }
        var contract = await contracts.GetWithDetailsByIdAsync(request.OutputContractId, ct);
        if (contract is null || command.Items.Any(i => !contract.ContractItems.Any(c => c.Id == i.ContractItemId)))
        {
            return Result.Failure<SupplyRequestMutationDto>(OrchardSupplyRequestErrors.NotFound(request.Id));
        }
        if (contract.Status != OutputContractStatus.Open)
        {
            return Result.Failure<SupplyRequestMutationDto>(OutputContract.NotOpenError(contract.Status));
        }
        if (!request.RowVersion.SequenceEqual(command.RowVersion))
        {
            return Result.Failure<SupplyRequestMutationDto>(CommonErrors.ConcurrencyConflict);
        }
        var previous = JsonSerializer.Serialize(new { request.Notes, Items = request.SupplyRequestItems.Select(i => new { i.Id, i.ContractItemId,
            i.QuantityNeeded, i.QualityCriteria, i.ResponseDeadline, i.DeliveryDeadline, i.MemberPurchasePrice, i.DowngradedMemberPrice }) });
        var result = request.UpdateDraft(command.Notes, command.Items.Select(i => new SupplyRequestDraftItem(i.Id,
            i.ContractItemId!.Value, i.QuantityNeeded!.Value, i.QualityCriteria, i.ResponseDeadline!.Value, i.DeliveryDeadline!.Value,
            i.MemberPurchasePrice, i.DowngradedMemberPrice)).ToArray());
        if (result.IsFailure)
        {
            return Result.Failure<SupplyRequestMutationDto>(result.Error);
        }
        requests.MarkUpdated(request);
        await histories.AddAsync(ChangeHistory.Create("OrchardSupplyRequest", request.Id, "Update", "Notes,Items",
            previous, JsonSerializer.Serialize(new { request.Notes, Items = request.SupplyRequestItems.Select(i => new { i.Id, i.ContractItemId,
                i.QuantityNeeded, i.QualityCriteria, i.ResponseDeadline, i.DeliveryDeadline, i.MemberPurchasePrice, i.DowngradedMemberPrice }) }), null,
            actor.Id, ActorType.User, clock.GetUtcNow(), clientIp: ip.ClientIp), ct);
        return Result.Success(new SupplyRequestMutationDto(request.Id, request.OutputContractId, request.RequestCode, request.Status,
            request.PublishedDate, request.Notes, await SupplyRequestItemMapping.ToDtosAsync(request, catalog, ct), () => request.RowVersion));
    }
}
