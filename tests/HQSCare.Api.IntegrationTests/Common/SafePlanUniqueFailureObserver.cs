using HQSCare.Domain.Entities;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace HQSCare.Api.IntegrationTests.Common;

public sealed class SafePlanUniqueFailureObserver : SaveChangesInterceptor
{
    public bool Failed { get; private set; }
    public bool IsDbUpdateException { get; private set; }
    public int? SqlNumber { get; private set; }
    public bool MessageContainsPlanUniqueConstraint { get; private set; }
    public bool HasFailingAddedPlanEntry { get; private set; }
    public Guid? FailingPlanCropSeasonId { get; private set; }
    public Func<Task>? OnSaveChangesFailedAsync { get; set; }

    public void Reset()
    {
        Failed = false;
        IsDbUpdateException = false;
        SqlNumber = null;
        MessageContainsPlanUniqueConstraint = false;
        HasFailingAddedPlanEntry = false;
        FailingPlanCropSeasonId = null;
        OnSaveChangesFailedAsync = null;
    }

    public override async Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        Failed = true;
        if (eventData.Exception is DbUpdateException dbUpdateEx)
        {
            IsDbUpdateException = true;
            if (dbUpdateEx.InnerException is SqlException sqlEx)
            {
                SqlNumber = sqlEx.Number;
                MessageContainsPlanUniqueConstraint = sqlEx.Message.Contains("'UQ_SeasonalCarePlan_CropSeason'", StringComparison.Ordinal);
            }

            var planEntry = dbUpdateEx.Entries.FirstOrDefault(e => e.State == EntityState.Added && e.Entity is SeasonalCarePlan);
            if (planEntry?.Entity is SeasonalCarePlan plan)
            {
                HasFailingAddedPlanEntry = true;
                FailingPlanCropSeasonId = plan.CropSeasonId;
            }
        }

        if (OnSaveChangesFailedAsync is not null)
        {
            var hook = OnSaveChangesFailedAsync;
            OnSaveChangesFailedAsync = null;
            await hook();
        }

        await base.SaveChangesFailedAsync(eventData, cancellationToken);
    }
}
