using HQSCare.Application.Features.HarvestRecords;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Services;

namespace HQSCare.Application.Features.CropSeasons.Common;

public sealed class PhiScheduleEvidence(IPhiComplianceQueries queries)
{
    public async Task<PhiScheduleBasis?> ReadAsync(
        CropSeason season, CareAction action, IEnumerable<DateOnly> proposedDates, CancellationToken ct)
    {
        if (!PhiScheduleRules.RequiresReview(action))
        {
            return null;
        }

        var dates = proposedDates.Distinct().ToArray();
        if (dates.Length == 0)
        {
            return null;
        }

        var plannedHarvest = await queries.GetVerifiedEarliestHarvestDateAsync(season.Id, season.ZoneId, ct);
        var cutoffs = new Dictionary<DateOnly, int>();
        if (!plannedHarvest.HasValue)
        {
            return new PhiScheduleBasis(null, cutoffs);
        }

        if (action.DefaultInputProductId is not { } productId)
        {
            if (action.ProtocolProductBasis is null && action.PreHarvestCutoffDays is { } protocolCutoff)
            {
                return new PhiScheduleBasis(plannedHarvest, dates.ToDictionary(date => date, _ => protocolCutoff));
            }

            return new PhiScheduleBasis(plannedHarvest, cutoffs);
        }

        if (action.DefaultQuantity is not { } quantity)
        {
            return new PhiScheduleBasis(plannedHarvest, cutoffs);
        }

        var contexts = await queries.GetVerifiedScheduleApplicationContextsAsync(
            season.Id, season.ZoneId, season.VarietyId, action.Id, productId, quantity, ct);
        if (contexts.Count != 1)
        {
            return new PhiScheduleBasis(plannedHarvest, cutoffs);
        }

        var context = contexts[0];
        foreach (var date in dates)
        {
            var labels = await queries.GetVerifiedLabelBasisAsync(season.Id, season.ZoneId, productId, date, ct);
            var applicable = labels.Where(label => label.InputProductId == productId
                && label.VarietyId == season.VarietyId
                && label.EffectiveFrom <= date && (label.EffectiveThrough is null || label.EffectiveThrough >= date)
                && (action.ProtocolProductRegistrationCode is null || SameValue(label.RegistrationCode, action.ProtocolProductRegistrationCode))
                && SameValue(label.ApplicationUse, context.ApplicationUse)
                && SameValue(label.ApplicationMethod, context.ApplicationMethod)
                && SameValue(label.DoseUnit, context.DoseUnit)
                && quantity >= label.MinimumDose && quantity <= label.MaximumDose).ToArray();
            if (applicable.Length == 1)
            {
                cutoffs.Add(date, applicable[0].PreHarvestIntervalDays);
            }
        }

        return new PhiScheduleBasis(plannedHarvest, cutoffs);
    }

    private static bool SameValue(string left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    public static CareAction? FindAction(CropSeason season, Guid careActionId) => season.BaselineLifecycle?.Stages
        .SelectMany(stage => stage.SeasonalStages)
        .SelectMany(stage => stage.CareActions)
        .FirstOrDefault(action => action.Id == careActionId);
}
