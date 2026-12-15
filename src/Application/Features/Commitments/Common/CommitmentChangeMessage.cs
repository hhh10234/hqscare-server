using System.Globalization;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.Commitments.Common;

// MSG-84 text for cooperative representatives; English per ADR-015, the frontend localizes by event type.
internal static class CommitmentChangeMessage
{
    public static string Revised(CommitmentAllocationInfo allocation, decimal previous, decimal current, string? reason) =>
        Limit(string.Create(CultureInfo.InvariantCulture,
            $"Orchard {allocation.OrchardName} has revised its commitment from {Format(previous)} to {Format(current)} while holding an allocation of {Format(allocation.AllocatedQuantity)}.{Reason(reason)}"));

    public static string Withdrawn(CommitmentAllocationInfo allocation, decimal quantity, string? reason) =>
        Limit(string.Create(CultureInfo.InvariantCulture,
            $"Orchard {allocation.OrchardName} has withdrawn its commitment of {Format(quantity)} while holding an allocation of {Format(allocation.AllocatedQuantity)}.{Reason(reason)}"));

    // Database decimals carry their column scale (10.0000); show the significant digits only.
    private static string Format(decimal value) => value.ToString("0.####", CultureInfo.InvariantCulture);

    private static string Reason(string? reason) => string.IsNullOrWhiteSpace(reason) ? string.Empty : $" Reason: {reason.Trim()}";

    private static string Limit(string text) => text.Length <= Notification.MaxContentLength ? text : text[..Notification.MaxContentLength];
}
