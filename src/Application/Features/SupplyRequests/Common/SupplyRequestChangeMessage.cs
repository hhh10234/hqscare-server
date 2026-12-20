using System.Globalization;
using HQSCare.Domain.Entities;
using HQSCare.Application.Features.SupplyRequests.Contracts;

namespace HQSCare.Application.Features.SupplyRequests.Common;

// MSG-81 text for owners ("Supply request {code} has been updated: {change}."). Stored in English like other FE-02 notifications;
// the change reason is internal to the cooperative and never part of it.
public static class SupplyRequestChangeMessage
{
    private const int MaxLength = 1000;

    public static string ForRevisions(string requestCode, IReadOnlyList<SupplyRequestItemRevision> revisions,
        IReadOnlyDictionary<Guid, SupplyRequestItemCatalogResponse> catalog) =>
        Compose(requestCode, string.Join("; ", revisions.Select(r => Describe(r, catalog[r.ContractItemId]))));

    public static string ForClosure(string requestCode) =>
        Compose(requestCode, "the request has been closed and no longer accepts commitments");

    private static string Compose(string requestCode, string change)
    {
        var message = $"Supply request {requestCode} has been updated: {change}.";
        return message.Length <= MaxLength ? message : string.Concat(message.AsSpan(0, MaxLength - 3), "...");
    }

    private static string Describe(SupplyRequestItemRevision revision, SupplyRequestItemCatalogResponse item)
    {
        var (before, after) = (revision.Before, revision.After);
        var parts = new List<string>();
        if (after.ResponseDeadline != before.ResponseDeadline)
        {
            parts.Add($"response deadline extended to {after.ResponseDeadline.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}");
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
        var name = item.VarietyName is null ? item.FruitTypeName : $"{item.FruitTypeName} {item.VarietyName}";
        return $"{name}: {string.Join(", ", parts)}";
    }

    private static string Number(decimal value) => value.ToString("0.####", CultureInfo.InvariantCulture);
}
