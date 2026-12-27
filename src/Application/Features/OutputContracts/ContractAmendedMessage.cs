using System.Globalization;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.OutputContracts;

// OutputContractAmended text for orchard owners (GBR-135, AMENDMENT-v0.6 §6 F6). English per ADR-015; the frontend localizes by event
// type. The contract code and the amendment reason are typed by the cooperative and may name the buyer, so neither is included;
// owners are pointed to the supply requests that carry the current terms.
public static class ContractAmendedMessage
{
    public static string Create(int changedItemCount, IEnumerable<string> requestCodes)
    {
        var codes = requestCodes.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        var text = string.Create(CultureInfo.InvariantCulture,
            $"The cooperative has amended an output contract: {changedItemCount} item(s) you supply changed in supply request(s) {string.Join(", ", codes)}. Check the supply request for the current terms.");
        return text.Length <= Notification.MaxContentLength ? text : string.Concat(text.AsSpan(0, Notification.MaxContentLength - 3), "...");
    }
}
