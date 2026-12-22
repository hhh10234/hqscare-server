using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.SupplyRequests;
using HQSCare.Application.Features.SupplyRequests.Common;
using HQSCare.Application.Features.SupplyRequests.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.OfferResponses.Commands.CloseRegistration;

internal sealed class CloseRegistrationCommandHandler(IOrchardSupplyRequestRepository requests,
    IOutputContractRepository contracts, ISupplyRequestMutationStore store, IChangeHistoryRepository histories,
    ICurrentUser actor, IClientIpProvider ip, TimeProvider clock, ISupplyRequestQueries queries)
    : IRequestHandler<CloseRegistrationCommand, Result<SupplyRequestMutationResponse>>
{
    public async Task<Result<SupplyRequestMutationResponse>> Handle(CloseRegistrationCommand command, CancellationToken ct)
    {
        var loaded = await SupplyRequestPublishedGuard.LoadAsync(requests, contracts, command.SupplyRequestId, command.RowVersion, ct);
        if (loaded.IsFailure)
        {
            return Result.Failure<SupplyRequestMutationResponse>(loaded.Error);
        }
        var request = loaded.Value;
        var now = clock.GetUtcNow();
        var closed = request.CloseRegistration(actor.Id, now);
        if (closed.IsFailure)
        {
            return Result.Failure<SupplyRequestMutationResponse>(closed.Error);
        }
        requests.MarkUpdated(request);
        await histories.AddAsync(ChangeHistory.Create("OrchardSupplyRequest", request.Id, "Update", "RegistrationClosedAt,RegistrationClosedBy",
            JsonSerializer.Serialize(new { RegistrationClosedAt = (DateTimeOffset?)null }),
            JsonSerializer.Serialize(new { request.RegistrationClosedAt, request.RegistrationClosedBy }), null,
            actor.Id, ActorType.User, now, clientIp: ip.ClientIp), ct);
        await store.StageChangedRecipientsAsync(request.Id, actor.Id, now,
            $"Supply request {request.RequestCode} has been updated: {OfferResponseMessage.RegistrationClosed}.", ct);
        return Result.Success(new SupplyRequestMutationResponse(request.Id, request.OutputContractId, request.RequestCode, request.Status,
            request.PublishedDate, request.Notes, await SupplyRequestItemMapping.ToDtosAsync(request, queries, ct), () => request.RowVersion)
        {
            RegistrationClosedAt = request.RegistrationClosedAt
        });
    }
}
