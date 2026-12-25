using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.BuyerShipments.Common;
using HQSCare.Application.Features.BuyerShipments.Contracts;
using HQSCare.Application.Features.OfferResponses;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.BuyerShipments.Commands.RecordBuyerReturn;

internal sealed class RecordBuyerReturnCommandHandler(IBuyerShipmentContext context, IOutputContractRepository contracts, OfferNotifier notifier,
    IChangeHistoryRepository histories, ICurrentUser actor, IClientIpProvider ip, TimeProvider clock)
    : IRequestHandler<RecordBuyerReturnCommand, Result<ShipmentMutationResponse>>
{
    public async Task<Result<ShipmentMutationResponse>> Handle(RecordBuyerReturnCommand command, CancellationToken ct)
    {
        var contract = await contracts.GetWithDetailsByIdAsync(command.OutputContractId, ct);
        if (contract is null)
        {
            return Result.Failure<ShipmentMutationResponse>(OutputContractErrors.NotFound(command.OutputContractId));
        }
        var shipment = await context.GetAsync(contract.Id, command.ShipmentId, ct);
        if (shipment is null)
        {
            return Result.Failure<ShipmentMutationResponse>(BuyerShipmentErrors.NotFound(command.ShipmentId));
        }
        var recorded = shipment.RecordReturn(command.ReturnDate!.Value, command.ReasonGroup!.Value, command.Note,
            command.Lines.Select(l => new BuyerReturnInput(l.ShipmentLineId, l.Quantity!.Value)).ToArray(), clock.GetVietnamToday(),
            contract.DeliveryEndedAt?.ToVietnamDate());
        if (recorded.IsFailure)
        {
            return Result.Failure<ShipmentMutationResponse>(recorded.Error);
        }

        var now = clock.GetUtcNow();
        var owners = (await context.GetLineOwnersAsync(shipment.Id, ct)).ToDictionary(o => o.ShipmentLineId);
        var items = contract.ContractItems.ToDictionary(i => i.Id);
        foreach (var line in recorded.Value.Lines)
        {
            var lot = owners[line.BuyerShipmentLineId];
            items[lot.ContractItemId].RecordReturn(line.Quantity);
            // MSG-124: the owner learns lot, quantity and reason group, never the buyer or the cooperative's note.
            await notifier.ToOwnerAsync(lot.OwnerId, "BuyerReturnRecorded",
                BuyerReturnMessage.Create(lot.LotCode, line.Quantity, lot.UnitCode, recorded.Value.ReasonGroup), nameof(DeliveryLot), lot.LotId, now, ct);
        }
        await histories.AddAsync(ChangeHistory.Create(nameof(BuyerShipment), shipment.Id, "Update", "Returns", null,
            JsonSerializer.Serialize(new { recorded.Value.Id, recorded.Value.ReturnDate, recorded.Value.ReasonGroup, recorded.Value.Note,
                Lines = recorded.Value.Lines.Select(l => new { l.BuyerShipmentLineId, l.Quantity }) }), null,
            actor.Id, ActorType.User, now, clientIp: ip.ClientIp), ct);
        return Result.Success(new ShipmentMutationResponse(recorded.Value.Id));
    }
}
