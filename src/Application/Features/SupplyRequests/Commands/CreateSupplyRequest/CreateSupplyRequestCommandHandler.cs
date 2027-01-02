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

namespace HQSCare.Application.Features.SupplyRequests.Commands.CreateSupplyRequest;

internal sealed class CreateSupplyRequestCommandHandler(IOutputContractRepository contracts,
    IOrchardSupplyRequestRepository requests, IChangeHistoryRepository histories, ICurrentUser actor,
    IClientIpProvider ip, TimeProvider clock, ISupplyRequestQueries queries) : IRequestHandler<CreateSupplyRequestCommand, Result<SupplyRequestMutationResponse>>
{
    public async Task<Result<SupplyRequestMutationResponse>> Handle(CreateSupplyRequestCommand command, CancellationToken ct)
    {
        var contract = await contracts.GetWithDetailsByIdAsync(command.OutputContractId, ct);
        if (contract is null)
        {
            return Result.Failure<SupplyRequestMutationResponse>(OutputContractErrors.NotFound(command.OutputContractId));
        }
        if (contract.Status != OutputContractStatus.Open)
        {
            return Result.Failure<SupplyRequestMutationResponse>(OutputContract.NotOpenError(contract.Status));
        }
        if (command.Items.Any(i => !contract.ContractItems.Any(c => c.Id == i.ContractItemId)))
        {
            return Result.Failure<SupplyRequestMutationResponse>(OutputContractErrors.NotFound(contract.Id));
        }
        if (command.Items.Any(i => i.DeliveryDeadline > contract.ContractItems.Single(c => c.Id == i.ContractItemId).DeliveryDeadline))
        {
            return Result.Failure<SupplyRequestMutationResponse>(SupplyRequestItemErrors.DeliveryDeadlineExceedsContract);
        }
        if (await SupplyRequestQuantityRule.CheckAsync(command.Items.Select(i => (i.ContractItemId!.Value, i.QuantityNeeded)).ToArray(), queries, ct) is { } invalidQuantity)
        {
            return Result.Failure<SupplyRequestMutationResponse>(invalidQuantity);
        }
        var created = OrchardSupplyRequest.Create(contract.Id, command.RequestCode, command.Notes);
        if (created.IsFailure)
        {
            return Result.Failure<SupplyRequestMutationResponse>(created.Error);
        }
        var request = created.Value;
        foreach (var input in command.Items)
        {
            var added = request.AddItem(input.ContractItemId!.Value, input.QuantityNeeded!.Value, input.QualityCriteria,
                input.ResponseDeadline!.Value, input.DeliveryDeadline!.Value, input.MemberPurchasePrice, input.DowngradedMemberPrice,
                input.ServiceFeePerUnit);
            if (added.IsFailure)
            {
                return Result.Failure<SupplyRequestMutationResponse>(added.Error);
            }
        }
        await requests.AddAsync(request, ct);
        await histories.AddAsync(ChangeHistory.Create("OrchardSupplyRequest", request.Id, "Create", "RequestCode,Notes,Items,Status",
            null, JsonSerializer.Serialize(new { request.RequestCode, request.Notes, request.Status }), null,
            actor.Id, ActorType.User, clock.GetUtcNow(), clientIp: ip.ClientIp), ct);
        return Result.Success(new SupplyRequestMutationResponse(request.Id, request.OutputContractId, request.RequestCode,
            request.Status, request.PublishedDate, request.Notes, await SupplyRequestItemMapping.ToDtosAsync(request, queries, ct), () => request.RowVersion));
    }
}
