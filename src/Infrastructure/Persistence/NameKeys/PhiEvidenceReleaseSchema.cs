using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.NameKeys;

internal static class PhiEvidenceReleaseSchema
{
    internal const string MigrationId = "20261205122720_AddVietGapPhiEvidence";

    internal static async Task VerifyStorageAsync(ApplicationDbContext context, CancellationToken ct)
    {
        var exists = await context.Database.SqlQueryRaw<int>("""
            SELECT CASE WHEN OBJECT_ID(N'dbo.PhiEvidenceDocuments', N'U') IS NOT NULL
                AND OBJECT_ID(N'dbo.PhiEvidenceRevisions', N'U') IS NOT NULL
                AND OBJECT_ID(N'dbo.VerifiedCareOccurrences', N'U') IS NOT NULL
                THEN 1 ELSE 0 END AS [Value]
            """).SingleAsync(ct);
        if (exists != 1)
        {
            throw new InvalidOperationException("The applied migration history requires the PHI evidence storage tables.");
        }
    }
}
