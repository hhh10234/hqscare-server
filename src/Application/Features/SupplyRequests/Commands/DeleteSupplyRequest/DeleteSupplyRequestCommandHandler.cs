using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.SupplyRequests.Commands.DeleteSupplyRequest;

internal sealed class DeleteSupplyRequestCommandHandler(IOrchardSupplyRequestRepository requests, IChangeHistoryRepository histories,
    ICurrentUser actor, IClientIpProvider ip, TimeProvider clock) : IRequestHandler<DeleteSupplyRequestCommand, Result>
{
    public async Task<Result> Handle(DeleteSupplyRequestCommand command, CancellationToken ct)
    {
        // Runs inside the contract-scoped lock. Ending a contract closes its drafts, so a draft always belongs to an open contract.
        var request = await requests.GetWithDetailsByIdAsync(command.SupplyRequestId, ct);
        if (request is null)
        {
            return Result.Failure(OrchardSupplyRequestErrors.NotFound(command.SupplyRequestId));
        }
        if (!RowVersionHelper.TryParse(command.RowVersion, out var version) || !request.RowVersion.AsSpan().SequenceEqual(version))
        {
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }
        if (request.Status != SupplyRequestStatus.Draft)
        {
            return Result.Failure(OrchardSupplyRequestErrors.InvalidStatusTransition);
        }
        await histories.AddAsync(ChangeHistory.Create("OrchardSupplyRequest", request.Id, "Delete", "RequestCode,Notes,Items",
            JsonSerializer.Serialize(new { request.RequestCode, request.Notes, Items = request.SupplyRequestItems.Select(i => new { i.Id, i.ContractItemId,
                i.QuantityNeeded, i.QualityCriteria, i.ResponseDeadline, i.DeliveryDeadline, i.MemberPurchasePrice, i.DowngradedMemberPrice, i.ServiceFeePerUnit }) }),
            null, null, actor.Id, ActorType.User, clock.GetUtcNow(), clientIp: ip.ClientIp), ct);
        requests.Remove(request);
        return Result.Success();
    }
}
