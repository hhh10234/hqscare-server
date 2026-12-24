using System.Globalization;

namespace HQSCare.Application.Features.OfferResponses;

// MSG-110 to MSG-114: fixed English templates; text the owner or cooperative typed is never copied in (GBR-135).
internal static class OfferResponseMessage
{
    public static string AllocationAccepted(string orchard, decimal quantity) =>
        string.Create(CultureInfo.InvariantCulture, $"Orchard {orchard} has accepted its allocation of {quantity:0.####}.");

    public static string AllocationDeclined(string orchard) => $"Orchard {orchard} has declined its allocation; please reallocate.";

    public static string SupplementaryAccepted(string orchard) => $"Orchard {orchard} has accepted the supplementary request.";

    public static string SupplementaryDeclined(string orchard) => $"Orchard {orchard} has declined the supplementary request.";

    public static string AdjustmentRequested(string orchard, decimal from, decimal to) =>
        string.Create(CultureInfo.InvariantCulture, $"Orchard {orchard} asks to lower its commitment from {from:0.####} to {to:0.####}.");

    public static string AdjustmentApproved(decimal quantity) =>
        string.Create(CultureInfo.InvariantCulture, $"Your commitment adjustment request has been approved; the new quantity is {quantity:0.####}.");

    public const string AdjustmentRejected = "Your commitment adjustment request has been rejected.";

    public const string RegistrationClosed = "the request has closed registration and no longer accepts new commitments or quantity changes";
}
