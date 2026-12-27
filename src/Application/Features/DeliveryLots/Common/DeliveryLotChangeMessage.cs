using System.Globalization;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.DeliveryLots.Common;

// MSG-89 text for cooperative representatives; English per ADR-015, the frontend localizes by event type.
internal static class DeliveryLotChangeMessage
{
    public static string Updated(DeliveryLot lot, IReadOnlyList<string> changedFields, string reason) =>
        Limit($"Delivery lot {lot.LotCode} has been updated by the orchard owner ({string.Join(", ", changedFields.Select(Describe))}). Reason: {reason}");

    public static string Cancelled(DeliveryLot lot, string reason) =>
        Limit($"Delivery lot {lot.LotCode} has been cancelled by the orchard owner. Reason: {reason}");

    // MSG-106 (AMENDMENT-v0.7 §A2).
    public static string ReceiptDisputed(DeliveryLot lot) =>
        Limit($"The orchard owner disputes the weighing of delivery lot {lot.LotCode}: {lot.ReceiptDisputeReason}");

    private static string Describe(string field) => field switch
    {
        nameof(DeliveryLot.DeliveredQuantity) => "delivered quantity",
        nameof(DeliveryLot.DeliveryDate) => "delivery date",
        nameof(DeliveryLot.DeliveryInformation) => "delivery information",
        nameof(DeliveryLot.DeliveryTripReference) => "trip reference",
        _ => field.ToLower(CultureInfo.InvariantCulture)
    };

    private static string Limit(string text) => text.Length <= Notification.MaxContentLength ? text : text[..Notification.MaxContentLength];
}
