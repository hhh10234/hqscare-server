#if !NAME_KEY_DROP
using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Persistence.NameKeys;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HQSCare.Infrastructure.Services;

public static class NameKeyBridgeStartup
{
    public static async Task VerifyAsync(IServiceProvider services, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(services);

        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await VerifyBeforeMigrateAsync(db, ct);
    }

    public static async Task VerifyBeforeMigrateAsync(ApplicationDbContext db, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);

        if (!db.Database.IsSqlServer() || !await db.Database.CanConnectAsync(ct))
        {
            return;
        }

        await EnsureCompatibleAsync(db, requireAllTables: false, ct);
    }

    public static async Task VerifyAfterMigrateAsync(ApplicationDbContext db, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);

        if (!db.Database.IsSqlServer())
        {
            return;
        }

        await EnsureCompatibleAsync(db, requireAllTables: true, ct);
        await PhiEvidenceReleaseSchema.VerifyStorageAsync(db, ct);
    }

    private static async Task EnsureCompatibleAsync(
        ApplicationDbContext db,
        bool requireAllTables,
        CancellationToken ct)
    {
        var valid = await db.Database.SqlQuery<int>($"""
            SELECT CASE WHEN
                OBJECT_ID(N'dbo.CatalogCodeDropReceipt', N'U') IS NULL
                AND NOT EXISTS (
                    SELECT 1
                    FROM (VALUES
                        (N'dbo.MemberOrchards', N'OrchardCode'),
                        (N'dbo.Zones', N'ZoneCode'),
                        (N'dbo.PlantingRows', N'RowCode'),
                        (N'dbo.FruitTypes', N'Code'),
                        (N'dbo.Varieties', N'Code')
                    ) e(ObjectName, ColumnName)
                    WHERE ({requireAllTables} = 1 OR OBJECT_ID(e.ObjectName, N'U') IS NOT NULL)
                      AND NOT EXISTS (
                          SELECT 1
                          FROM sys.columns c
                          WHERE c.object_id = OBJECT_ID(e.ObjectName, N'U')
                            AND c.name = e.ColumnName))
                THEN 1 ELSE 0 END AS [Value]
            """).SingleAsync(ct);

        if (valid != 1)
        {
            throw new InvalidOperationException(
                "The Bridge API requires legacy catalog code columns and cannot start against a catalog code Drop database.");
        }
    }
}
#endif
