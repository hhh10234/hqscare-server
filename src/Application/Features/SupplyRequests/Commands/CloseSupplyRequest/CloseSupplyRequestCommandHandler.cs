using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.SupplyRequests.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Repositories;
using MediatR;
using HQSCare.Application.Features.SupplyRequests.Common;

namespace HQSCare.Application.Features.SupplyRequests.Commands.CloseSupplyRequest;

internal sealed class CloseSupplyRequestCommandHandler(IOrchardSupplyRequestRepository requests,
    IOutputContractRepository contracts, ISupplyRequestMutationStore store, IChangeHistoryRepository histories,
    ICurrentUser actor, IClientIpProvider ip, TimeProvider clock, ISupplyRequestQueries queries)
    : IRequestHandler<CloseSupplyRequestCommand, Result<SupplyRequestMutationResponse>>
{
    public async Task<Result<SupplyRequestMutationResponse>> Handle(CloseSupplyRequestCommand command, CancellationToken ct)
    {
        var loaded = await SupplyRequestPublishedGuard.LoadAsync(requests, contracts, command.SupplyRequestId, command.RowVersion, ct);
        if (loaded.IsFailure)
        {
            return Result.Failure<SupplyRequestMutationResponse>(loaded.Error);
        }
        var request = loaded.Value;
        var now = clock.GetUtcNow();
        var closed = request.ClosePublished(command.Reason!, now);
        if (closed.IsFailure)
        {
            return Result.Failure<SupplyRequestMutationResponse>(closed.Error);
        }
        requests.MarkUpdated(request);
        await histories.AddAsync(ChangeHistory.Create("OrchardSupplyRequest", request.Id, "StatusChange", "Status,ClosureReason,ClosedAt",
            JsonSerializer.Serialize(new { Status = SupplyRequestStatus.Published }),
            JsonSerializer.Serialize(new { request.Status, request.ClosureReason, request.ClosedAt }), request.ClosureReason,
            actor.Id, ActorType.User, now, clientIp: ip.ClientIp), ct);
        await store.StageChangedRecipientsAsync(request.Id, actor.Id, now, SupplyRequestChangeMessage.ForClosure(request.RequestCode), ct);
        return Result.Success(new SupplyRequestMutationResponse(request.Id, request.OutputContractId, request.RequestCode, request.Status,
            request.PublishedDate, request.Notes, await SupplyRequestItemMapping.ToDtosAsync(request, queries, ct), () => request.RowVersion));
    }
}
