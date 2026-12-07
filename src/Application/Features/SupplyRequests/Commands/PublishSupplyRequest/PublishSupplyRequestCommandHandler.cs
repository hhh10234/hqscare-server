using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.SupplyRequests.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.SupplyRequests.Commands.PublishSupplyRequest;

internal sealed class PublishSupplyRequestCommandHandler(IOrchardSupplyRequestRepository requests,
    IOutputContractRepository contracts, ISupplyRequestMutationStore store, IChangeHistoryRepository histories,
    ICurrentUser actor, IClientIpProvider ip, TimeProvider clock, ISupplyRequestItemCatalog catalog)
    : IRequestHandler<PublishSupplyRequestCommand, Result<SupplyRequestMutationDto>>
{
    public async Task<Result<SupplyRequestMutationDto>> Handle(PublishSupplyRequestCommand command, CancellationToken ct)
    {
        var request = await requests.GetWithDetailsByIdAsync(command.SupplyRequestId, ct);
        if (request is null)
        {
            return Result.Failure<SupplyRequestMutationDto>(OrchardSupplyRequestErrors.NotFound(command.SupplyRequestId));
        }
        var contract = await contracts.GetByIdAsync(request.OutputContractId, ct);
        if (contract is null)
        {
            return Result.Failure<SupplyRequestMutationDto>(OrchardSupplyRequestErrors.NotFound(command.SupplyRequestId));
        }
        if (contract.Status != OutputContractStatus.Open)
        {
            return Result.Failure<SupplyRequestMutationDto>(OutputContract.NotOpenError(contract.Status));
        }
        if (!request.RowVersion.SequenceEqual(command.RowVersion))
        {
            return Result.Failure<SupplyRequestMutationDto>(CommonErrors.ConcurrencyConflict);
        }
        if (request.Status != SupplyRequestStatus.Draft || request.SupplyRequestItems.Count == 0)
        {
            return Result.Failure<SupplyRequestMutationDto>(OrchardSupplyRequestErrors.InvalidStatusTransition);
        }
        var today = clock.GetVietnamToday();
        if (request.SupplyRequestItems.Any(i => i.ResponseDeadline < today))
        {
            return Result.Failure<SupplyRequestMutationDto>(OrchardSupplyRequestErrors.ResponseDeadlineExpired);
        }
        if (request.SupplyRequestItems.Any(i => i.MemberPurchasePrice is null))
        {
            return Result.Failure<SupplyRequestMutationDto>(SupplyRequestItemErrors.MemberPurchasePriceRequired);
        }
        var result = request.Publish(today);
        if (result.IsFailure)
        {
            return Result.Failure<SupplyRequestMutationDto>(result.Error);
        }
        var now = clock.GetUtcNow();
        await store.StagePublishedRecipientsAsync(request.Id, actor.Id, now, ct);
        await histories.AddAsync(ChangeHistory.Create("OrchardSupplyRequest", request.Id, "StatusChange", "Status,PublishedDate",
            JsonSerializer.Serialize(new { Status = SupplyRequestStatus.Draft }),
            JsonSerializer.Serialize(new { request.Status, request.PublishedDate }), null, actor.Id, ActorType.User, now, clientIp: ip.ClientIp), ct);
        return Result.Success(new SupplyRequestMutationDto(request.Id, request.OutputContractId, request.RequestCode,
            request.Status, request.PublishedDate, request.Notes, await SupplyRequestItemMapping.ToDtosAsync(request, catalog, ct), () => request.RowVersion));
    }
}
