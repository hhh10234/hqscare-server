using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal static class CropSeasonSetupQueries
{
    public static IQueryable<CropSeason> WithoutLinkedRecords(this ApplicationDbContext context) =>
        context.CropSeasons.Where(season => season.Status == CropSeasonStatus.Active
            && season.CarePlan == null
            && !season.Stages.Any()
            && !context.CareTasks.Any(task => task.CropSeasonId == season.Id)
            && !context.OperationalExpenses.IgnoreQueryFilters().Any(expense => expense.RelatedCropSeasonId == season.Id)
            && !context.HarvestRecords.Any(record => record.CropSeasonId == season.Id)
            && !context.RevenueTransactions.Any(revenue => revenue.CropSeasonId == season.Id)
            && !context.DeliveryLots.Any(lot => lot.CropSeasonId == season.Id)
            && !context.OrchardLayoutVersions.Any(version => version.CropSeasonId == season.Id)
            && !context.ProtocolAdoptions.Any(adoption => adoption.FirstAppliedCropSeasonId == season.Id)
            && !context.Set<SeasonProductionSummary>().Any(summary => summary.CropSeasonId == season.Id)
            && !context.Set<PhiEvidenceDocument>().Any(document => document.CropSeasonId == season.Id));
}
