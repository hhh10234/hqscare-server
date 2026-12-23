using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.BuyerShipments.Contracts;
using HQSCare.Application.Features.OutputContracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.BuyerShipments.Commands.RecordShipment;

internal sealed class RecordShipmentCommandHandler(IBuyerShipmentContext context, IOutputContractRepository contracts,
    IContractUploadClaims claims, IChangeHistoryRepository histories, ICurrentUser actor, IClientIpProvider ip, TimeProvider clock)
    : IRequestHandler<RecordShipmentCommand, Result<ShipmentMutationResponse>>
{
    public async Task<Result<ShipmentMutationResponse>> Handle(RecordShipmentCommand command, CancellationToken ct)
    {
        // Runs inside the contract-scoped lock, so two shipments can never use the same accepted quantity.
        var contract = await contracts.GetWithDetailsByIdAsync(command.OutputContractId, ct);
        if (contract is null)
        {
            return Result.Failure<ShipmentMutationResponse>(OutputContractErrors.NotFound(command.OutputContractId));
        }
        if (contract.Status != OutputContractStatus.Open)
        {
            return Result.Failure<ShipmentMutationResponse>(OutputContract.NotOpenError(contract.Status));
        }
        if (await context.CodeExistsAsync(contract.Id, command.ShipmentCode.Trim(), ct))
        {
            return Result.Failure<ShipmentMutationResponse>(BuyerShipmentErrors.CodeAlreadyExists);
        }

        var lots = (await context.GetLotsAsync(contract.Id, command.Lines.Select(l => l.DeliveryLotId).Distinct().ToArray(), ct)).ToDictionary(l => l.LotId);
        if (command.Lines.Any(l => !lots.ContainsKey(l.DeliveryLotId)))
        {
            return Result.Failure<ShipmentMutationResponse>(BuyerShipmentErrors.LinesInvalid);
        }
        var created = BuyerShipment.Create(contract.Id, command.ShipmentCode, command.ShipmentDate!.Value, command.Note,
            command.Lines.Select(l => new BuyerShipmentLot(l.DeliveryLotId, lots[l.DeliveryLotId].LotCode, l.Quantity!.Value,
                lots[l.DeliveryLotId].Accepted - lots[l.DeliveryLotId].Shipped,
                LotArrival.On(lots[l.DeliveryLotId].DeliveryDate, lots[l.DeliveryLotId].ReceivedAt))).ToArray(), clock.GetVietnamToday());
        if (created.IsFailure)
        {
            return Result.Failure<ShipmentMutationResponse>(created.Error);
        }
        var shipment = created.Value;

        var items = contract.ContractItems.ToDictionary(i => i.Id);
        foreach (var added in shipment.Lines.GroupBy(l => lots[l.DeliveryLotId].ContractItemId))
        {
            var item = items[added.Key];
            item.RecordShipment(added.Sum(l => l.Quantity));
            if (item.QuantityDeliveredToBuyer > item.MaximumWithoutConfirmation && !command.ConfirmAboveTolerance)
            {
                return Result.Failure<ShipmentMutationResponse>(BuyerShipmentErrors.AboveTolerance);
            }
        }

        var claimed = await claims.StageClaimsAsync(contract.Id, ContractDocumentPurpose.BuyerShipment, command.UploadIds, command.UploadRowVersions,
            ct, new AttachmentOwner(nameof(BuyerShipment), shipment.Id));
        if (claimed.IsFailure)
        {
            return Result.Failure<ShipmentMutationResponse>(claimed.Error);
        }
        await context.AddAsync(shipment, ct);
        await histories.AddAsync(ChangeHistory.Create(nameof(BuyerShipment), shipment.Id, "Create", "ShipmentCode,ShipmentDate,Note,Lines", null,
            JsonSerializer.Serialize(new { shipment.OutputContractId, shipment.ShipmentCode, shipment.ShipmentDate, shipment.Note,
                Lines = shipment.Lines.Select(l => new { l.DeliveryLotId, l.Quantity }), command.ConfirmAboveTolerance }), null,
            actor.Id, ActorType.User, clock.GetUtcNow(), clientIp: ip.ClientIp), ct);
        return Result.Success(new ShipmentMutationResponse(shipment.Id));
    }
}
