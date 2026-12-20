using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.SupplyRequests.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.SupplyRequests.Commands.CreateSupplyRequest;

internal sealed class CreateSupplyRequestCommandHandler(IOutputContractRepository contracts,
    IOrchardSupplyRequestRepository requests, IChangeHistoryRepository histories, ICurrentUser actor,
    IClientIpProvider ip, TimeProvider clock, ISupplyRequestItemCatalog catalog) : IRequestHandler<CreateSupplyRequestCommand, Result<SupplyRequestMutationDto>>
{
    public async Task<Result<SupplyRequestMutationDto>> Handle(CreateSupplyRequestCommand command, CancellationToken ct)
    {
        var contract = await contracts.GetWithDetailsByIdAsync(command.OutputContractId, ct);
        if (contract is null)
        {
            return Result.Failure<SupplyRequestMutationDto>(OutputContractErrors.NotFound(command.OutputContractId));
        }
        if (contract.Status != OutputContractStatus.Open)
        {
            return Result.Failure<SupplyRequestMutationDto>(OutputContract.NotOpenError(contract.Status));
        }
        if (command.Items.Any(i => !contract.ContractItems.Any(c => c.Id == i.ContractItemId)))
        {
            return Result.Failure<SupplyRequestMutationDto>(OutputContractErrors.NotFound(contract.Id));
        }
        var created = OrchardSupplyRequest.Create(contract.Id, command.RequestCode, command.Notes);
        if (created.IsFailure)
        {
            return Result.Failure<SupplyRequestMutationDto>(created.Error);
        }
        var request = created.Value;
        foreach (var input in command.Items)
        {
            var added = request.AddItem(input.ContractItemId!.Value, input.QuantityNeeded!.Value, input.QualityCriteria,
                input.ResponseDeadline!.Value, input.DeliveryDeadline!.Value, input.MemberPurchasePrice, input.DowngradedMemberPrice);
            if (added.IsFailure)
            {
                return Result.Failure<SupplyRequestMutationDto>(added.Error);
            }
        }
        await requests.AddAsync(request, ct);
        await histories.AddAsync(ChangeHistory.Create("OrchardSupplyRequest", request.Id, "Create", "RequestCode,Notes,Items,Status",
            null, JsonSerializer.Serialize(new { request.RequestCode, request.Notes, request.Status }), null,
            actor.Id, ActorType.User, clock.GetUtcNow(), clientIp: ip.ClientIp), ct);
        return Result.Success(new SupplyRequestMutationDto(request.Id, request.OutputContractId, request.RequestCode,
            request.Status, request.PublishedDate, request.Notes, await SupplyRequestItemMapping.ToDtosAsync(request, catalog, ct), () => request.RowVersion));
    }
}
