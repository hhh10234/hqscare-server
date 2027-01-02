using System.Globalization;
using HQSCare.Domain.Entities;
using HQSCare.Application.Features.SupplyRequests.Contracts;

namespace HQSCare.Application.Features.SupplyRequests.Common;

// MSG-81 text for owners ("Supply request {code} has been updated: {change}."). Stored in English like other FE-02 notifications;
// the change reason is internal to the cooperative and never part of it (GBR-135). When an item's terms version rises
// (GBR-131) the request to reconfirm comes before the item list so truncation never removes it (AMENDMENT-v0.6 §1).
public static class SupplyRequestChangeMessage
{
    private const int MaxLength = 1000;

    public static string ForRevisions(string requestCode, IReadOnlyList<SupplyRequestItemRevision> revisions,
        IReadOnlyDictionary<Guid, SupplyRequestItemCatalogResponse> catalog) =>
        Compose(revisions.Any(r => r.ReconfirmationRequired)
                ? $"Supply request {requestCode} has been updated; orchards that committed to an item marked \"reconfirm\" must reconfirm their commitment"
                : $"Supply request {requestCode} has been updated",
            string.Join("; ", revisions.Select(r => Describe(r, catalog[r.ContractItemId]))));

    public static string ForClosure(string requestCode) =>
        Compose($"Supply request {requestCode} has been updated", "the request has been closed and no longer accepts commitments");

    private static string Compose(string lead, string change)
    {
        var message = $"{lead}: {change}.";
        return message.Length <= MaxLength ? message : string.Concat(message.AsSpan(0, MaxLength - 3), "...");
    }

    private static string Describe(SupplyRequestItemRevision revision, SupplyRequestItemCatalogResponse item)
    {
        var (before, after) = (revision.Before, revision.After);
        var parts = new List<string>();
        if (after.ResponseDeadline != before.ResponseDeadline)
        {
            parts.Add($"response deadline extended to {Day(after.ResponseDeadline)}");
        }
        if (after.DeliveryDeadline != before.DeliveryDeadline)
        {
            parts.Add($"delivery deadline moved from {Day(before.DeliveryDeadline)} to {Day(after.DeliveryDeadline)}");
        }
        if (after.QuantityNeeded != before.QuantityNeeded)
        {
            parts.Add($"quantity {(after.QuantityNeeded > before.QuantityNeeded ? "increased" : "reduced")} from " +
                $"{Number(before.QuantityNeeded)} {item.UnitCode} to {Number(after.QuantityNeeded)} {item.UnitCode}");
        }
        if (after.QualityCriteria != before.QualityCriteria)
        {
            parts.Add("quality criteria changed");
        }
        if (after.MemberPurchasePrice != before.MemberPurchasePrice)
        {
            parts.Add(before.MemberPurchasePrice is { } old
                ? $"member purchase price changed from {Number(old)} to {Number(after.MemberPurchasePrice!.Value)}"
                : $"member purchase price set to {Number(after.MemberPurchasePrice!.Value)}");
        }
        if (after.DowngradedMemberPrice != before.DowngradedMemberPrice)
        {
            parts.Add(before.DowngradedMemberPrice is { } oldDowngraded
                ? $"substandard purchase price changed from {Number(oldDowngraded)} to {Number(after.DowngradedMemberPrice!.Value)}"
                : $"substandard purchase price set to {Number(after.DowngradedMemberPrice!.Value)}");
        }
        if (after.ServiceFeePerUnit != before.ServiceFeePerUnit)
        {
            parts.Add($"service fee changed from {Number(before.ServiceFeePerUnit)} to {Number(after.ServiceFeePerUnit)}");
        }
        var name = item.VarietyName is null ? item.FruitTypeName : $"{item.FruitTypeName} {item.VarietyName}";
        return revision.ReconfirmationRequired ? $"{name} (reconfirm): {string.Join(", ", parts)}" : $"{name}: {string.Join(", ", parts)}";
    }

    private static string Day(DateOnly value) => value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string Number(decimal value) => value.ToString("0.####", CultureInfo.InvariantCulture);
}
