using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.SupplyRequests.Common;
using HQSCare.Application.Features.SupplyRequests.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.SupplyRequests.Commands.PublishSupplyRequest;

internal sealed class PublishSupplyRequestCommandHandler(IOrchardSupplyRequestRepository requests,
    IOutputContractRepository contracts, ISupplyRequestMutationStore store, IChangeHistoryRepository histories,
    ICurrentUser actor, IClientIpProvider ip, TimeProvider clock, ISupplyRequestQueries queries)
    : IRequestHandler<PublishSupplyRequestCommand, Result<SupplyRequestMutationResponse>>
{
    public async Task<Result<SupplyRequestMutationResponse>> Handle(PublishSupplyRequestCommand command, CancellationToken ct)
    {
        var request = await requests.GetWithDetailsByIdAsync(command.SupplyRequestId, ct);
        if (request is null)
        {
            return Result.Failure<SupplyRequestMutationResponse>(OrchardSupplyRequestErrors.NotFound(command.SupplyRequestId));
        }
        var contract = await contracts.GetByIdAsync(request.OutputContractId, ct);
        if (contract is null)
        {
            return Result.Failure<SupplyRequestMutationResponse>(OrchardSupplyRequestErrors.NotFound(command.SupplyRequestId));
        }
        if (contract.Status != OutputContractStatus.Open)
        {
            return Result.Failure<SupplyRequestMutationResponse>(OutputContract.NotOpenError(contract.Status));
        }
        if (!request.RowVersion.SequenceEqual(command.RowVersion))
        {
            return Result.Failure<SupplyRequestMutationResponse>(CommonErrors.ConcurrencyConflict);
        }
        if (request.Status != SupplyRequestStatus.Draft || request.SupplyRequestItems.Count == 0)
        {
            return Result.Failure<SupplyRequestMutationResponse>(OrchardSupplyRequestErrors.InvalidStatusTransition);
        }
        var today = clock.GetVietnamToday();
        if (request.SupplyRequestItems.Any(i => i.ResponseDeadline < today))
        {
            return Result.Failure<SupplyRequestMutationResponse>(OrchardSupplyRequestErrors.ResponseDeadlineExpired);
        }
        if (request.SupplyRequestItems.Any(i => i.DeliveryDeadline > i.ContractItem?.DeliveryDeadline))
        {
            return Result.Failure<SupplyRequestMutationResponse>(SupplyRequestItemErrors.DeliveryDeadlineExceedsContract);
        }
        if (request.SupplyRequestItems.Any(i => i.MemberPurchasePrice is null))
        {
            return Result.Failure<SupplyRequestMutationResponse>(SupplyRequestItemErrors.MemberPurchasePriceRequired);
        }
        var result = request.Publish(today);
        if (result.IsFailure)
        {
            return Result.Failure<SupplyRequestMutationResponse>(result.Error);
        }
        var now = clock.GetUtcNow();
        await store.StagePublishedRecipientsAsync(request.Id, actor.Id, now, ct);
        await histories.AddAsync(ChangeHistory.Create("OrchardSupplyRequest", request.Id, "StatusChange", "Status,PublishedDate",
            JsonSerializer.Serialize(new { Status = SupplyRequestStatus.Draft }),
            JsonSerializer.Serialize(new { request.Status, request.PublishedDate }), null, actor.Id, ActorType.User, now, clientIp: ip.ClientIp), ct);
        return Result.Success(new SupplyRequestMutationResponse(request.Id, request.OutputContractId, request.RequestCode,
            request.Status, request.PublishedDate, request.Notes, await SupplyRequestItemMapping.ToDtosAsync(request, queries, ct), () => request.RowVersion));
    }
}
