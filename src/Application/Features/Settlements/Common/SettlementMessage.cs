using System.Globalization;

namespace HQSCare.Application.Features.Settlements.Common;

// MSG-127, MSG-129, MSG-130: fixed English templates; the dispute and cancellation reasons are never copied in (GBR-135).
internal static class SettlementMessage
{
    public const string EntityType = "SettlementStatement";

    public static string Issued(string number, decimal payable) =>
        string.Create(CultureInfo.InvariantCulture, $"Settlement statement {number} has been issued: {payable:0} VND to receive. Please review and answer it.");

    public static string Cancelled(string number) => $"Settlement statement {number} has been cancelled; a new one will be sent.";

    public static string Confirmed(string orchard, string number) => $"Orchard {orchard} has confirmed settlement statement {number}.";

    public static string Disputed(string orchard, string number) => $"Orchard {orchard} disputes settlement statement {number}.";

    public static string Paid(string number, decimal payable) =>
        string.Create(CultureInfo.InvariantCulture, $"The payment of {payable:0} VND for settlement statement {number} has been recorded.");
}
