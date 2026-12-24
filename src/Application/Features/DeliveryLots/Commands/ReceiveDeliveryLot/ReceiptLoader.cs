using System.Globalization;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;

namespace HQSCare.Application.Features.DeliveryLots.Commands.ReceiveDeliveryLot;

// Shared checks of the cooperative's receipt commands: the lot exists, its contract is open and the caller saw the current version.
internal static class ReceiptLoader
{
    public static async Task<Result<DeliveryLot>> LoadAsync(IDeliveryLotRepository lots, IOutputContractRepository contracts,
        Guid deliveryLotId, byte[] rowVersion, CancellationToken ct)
    {
        var lot = await lots.GetWithDetailsByIdAsync(deliveryLotId, ct);
        if (lot?.SupplyRequestItem?.ContractItem is null)
        {
            return Result.Failure<DeliveryLot>(DeliveryLotErrors.NotFound(deliveryLotId));
        }
        var contract = await contracts.GetByIdAsync(lot.SupplyRequestItem.ContractItem.OutputContractId, ct);
        if (contract is null)
        {
            return Result.Failure<DeliveryLot>(DeliveryLotErrors.NotFound(deliveryLotId));
        }
        if (contract.Status != OutputContractStatus.Open)
        {
            return Result.Failure<DeliveryLot>(OutputContract.NotOpenError(contract.Status));
        }
        return lot.RowVersion.SequenceEqual(rowVersion)
            ? Result.Success(lot)
            : Result.Failure<DeliveryLot>(CommonErrors.ConcurrencyConflict);
    }

    // MSG-104: template text only; the weighing note stays on the lot (GBR-135).
    public static async Task NotifyOwnerAsync(IInspectionMutationContext context, INotificationRepository notifications, DeliveryLot lot,
        DateTimeOffset now, CancellationToken ct)
    {
        var ownerId = await context.GetOwnerAsync(lot.MemberOrchardId, ct);
        if (!ownerId.HasValue)
        {
            return;
        }
        var message = string.Create(CultureInfo.InvariantCulture,
            $"Delivery lot {lot.LotCode} was received with {lot.ReceivedQuantity:0.####} (declared {lot.DeliveredQuantity:0.####}).");
        await notifications.AddAsync(Notification.Create(ownerId.Value, "DeliveryLotReceived", message, now, "DeliveryLot", lot.Id), ct);
    }
}
