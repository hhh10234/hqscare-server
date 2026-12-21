namespace HQSCare.Application.Features.SupplementaryRequests.Common;

internal sealed record SupplementaryReservationSnapshot(
    decimal AdditionalQuantity,
    decimal DeliveredQuantity,
    decimal PendingInspectionQuantity,
    DateOnly DeliveryDeadline,
    bool IsOpen = true);

internal sealed record SupplementaryReservationTotals(decimal ReservedQuantity, decimal AvailableQuantity);

internal static class SupplementaryReservationCalculator
{
    public static SupplementaryReservationTotals Calculate(
        decimal requiredQuantity,
        decimal acceptedQuantity,
        IReadOnlyList<SupplementaryReservationSnapshot> requests,
        DateOnly currentDateVietnam)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(requiredQuantity);
        ArgumentOutOfRangeException.ThrowIfNegative(acceptedQuantity);
        ArgumentNullException.ThrowIfNull(requests);

        decimal reserved = 0;
        foreach (var request in requests)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(request.AdditionalQuantity);
            ArgumentOutOfRangeException.ThrowIfNegative(request.DeliveredQuantity);
            ArgumentOutOfRangeException.ThrowIfNegative(request.PendingInspectionQuantity);
            if (request.PendingInspectionQuantity > request.DeliveredQuantity)
            {
                throw new ArgumentOutOfRangeException(nameof(requests), "Pending inspection quantity cannot exceed delivered quantity.");
            }

            var undelivered = request.IsOpen && currentDateVietnam <= request.DeliveryDeadline
                ? Math.Max(request.AdditionalQuantity - request.DeliveredQuantity, 0m)
                : 0m;
            // Expiry releases only undelivered obligations, never goods still awaiting QC.
            reserved += request.PendingInspectionQuantity + undelivered;
        }

        return new SupplementaryReservationTotals(reserved, Math.Max(requiredQuantity - acceptedQuantity - reserved, 0m));
    }
}
