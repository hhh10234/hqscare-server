using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.NameKeys;

internal static class NameKeyReleaseSchema
{
    internal const string Contract = "NameKeyV1";
    internal const string TableHash = "98FE99C3F13B59319A018BC98EC5B84E10D7043198F8F92884480BA73D10AFDB";
    internal const string Expand = "20261204185103_ExpandNormalizedNameKeys";

    internal static async Task<bool> IsEnforcedAsync(ApplicationDbContext db, CancellationToken ct)
    {
        await VerifyMigrationsAsync(db, ct);
        if (await HasReceiptTableAsync(db, ct))
        {
            await VerifyShapeAsync(db, enforce: true, ct);
            var validReceipt = await db.Database.SqlQuery<int>($"""
                SELECT CASE WHEN COUNT_BIG(*) = 1 AND COUNT_BIG(CASE WHEN ReleaseId = 1
                    AND CONVERT(varbinary(32), Contract) = {System.Text.Encoding.ASCII.GetBytes(Contract)} AND TableHash = {Convert.FromHexString(TableHash)}
                    THEN 1 END) = 1 THEN 1 ELSE 0 END AS [Value] FROM dbo.NameKeyReleaseReceipt
                """).SingleAsync(ct);
            if (validReceipt == 1) { return true; }
            throw new InvalidOperationException("NameKeyV1 release receipt does not match this artifact.");
        }

        await VerifyShapeAsync(db, enforce: false, ct);
        return false;
    }

    internal const string DropContract = "CatalogCodeDropV1";

    internal static async Task VerifyDroppedAsync(ApplicationDbContext db, CancellationToken ct)
    {
        await VerifyMigrationsAsync(db, ct);
        if (!await HasReceiptTableAsync(db, ct) || !await HasDropReceiptTableAsync(db, ct))
        {
            throw new InvalidOperationException("The Drop API requires the applied catalog code Drop release.");
        }

        await VerifyShapeAsync(db, enforce: true, ct, dropped: true);
        await PhiEvidenceReleaseSchema.VerifyStorageAsync(db, ct);
        var valid = await db.Database.SqlQuery<int>($"""
            SELECT CASE WHEN (SELECT COUNT_BIG(*) FROM dbo.NameKeyReleaseReceipt) = 1
                AND (SELECT COUNT_BIG(*) FROM dbo.CatalogCodeDropReceipt) = 1
                AND EXISTS (
                    SELECT 1 FROM dbo.NameKeyReleaseReceipt e CROSS JOIN dbo.CatalogCodeDropReceipt d
                    WHERE e.ReleaseId = 1 AND d.ReleaseId = 1
                        AND CONVERT(varbinary(32), e.Contract) = {System.Text.Encoding.ASCII.GetBytes(Contract)}
                        AND CONVERT(varbinary(32), d.Contract) = {System.Text.Encoding.ASCII.GetBytes(DropContract)}
                        AND e.TableHash = {Convert.FromHexString(TableHash)} AND d.TableHash = e.TableHash)
                THEN 1 ELSE 0 END AS [Value]
            """).SingleAsync(ct);
        if (valid != 1)
        {
            throw new InvalidOperationException("Catalog code Drop release receipts do not match this artifact.");
        }
    }

    internal static async Task<bool> HasDropReceiptTableAsync(ApplicationDbContext db, CancellationToken ct) =>
        await db.Database.SqlQueryRaw<int>("SELECT CASE WHEN OBJECT_ID(N'dbo.CatalogCodeDropReceipt', N'U') IS NULL THEN 0 ELSE 1 END AS [Value]").SingleAsync(ct) == 1;

    private static async Task VerifyMigrationsAsync(ApplicationDbContext db, CancellationToken ct)
    {
        var built = db.Database.GetMigrations().ToArray();
        var applied = await db.Database.GetAppliedMigrationsAsync(ct);
        // Feature migrations may follow Expand; the applied history must still match this artifact (including PHI evidence release).
        if (!built.Contains(Expand, StringComparer.Ordinal)
            || !built.Contains(PhiEvidenceReleaseSchema.MigrationId, StringComparer.Ordinal)
            || !built.SequenceEqual(applied, StringComparer.Ordinal))
        {
            throw new InvalidOperationException("NameKeyV1 release requires the exact qualified Expand migration history.");
        }
    }

    private static async Task<bool> HasReceiptTableAsync(ApplicationDbContext db, CancellationToken ct) =>
        await db.Database.SqlQueryRaw<int>("SELECT CASE WHEN OBJECT_ID(N'dbo.NameKeyReleaseReceipt', N'U') IS NULL THEN 0 ELSE 1 END AS [Value]").SingleAsync(ct) == 1;

    private static async Task VerifyShapeAsync(ApplicationDbContext db, bool enforce, CancellationToken ct, bool dropped = false)
    {
        var valid = await db.Database.SqlQuery<int>($"""
            SELECT CASE WHEN
                (SELECT COUNT_BIG(*) FROM sys.columns c WHERE c.name = N'NormalizedNameKey'
                    AND c.object_id IN (OBJECT_ID(N'dbo.MemberOrchards', N'U'), OBJECT_ID(N'dbo.Zones', N'U'),
                        OBJECT_ID(N'dbo.PlantingRows', N'U'), OBJECT_ID(N'dbo.FruitTypes', N'U'), OBJECT_ID(N'dbo.Varieties', N'U'))
                    AND c.system_type_id = TYPE_ID(N'varbinary') AND c.user_type_id = c.system_type_id AND c.max_length = 1683
                    AND c.is_nullable = {!enforce} AND c.default_object_id = 0 AND c.is_computed = 0) = 5
                AND NOT EXISTS (
                    SELECT 1 FROM (VALUES
                        (N'dbo.MemberOrchards', N'OrchardCode'), (N'dbo.Zones', N'ZoneCode'),
                        (N'dbo.PlantingRows', N'RowCode'), (N'dbo.FruitTypes', N'Code'), (N'dbo.Varieties', N'Code')
                    ) e(ObjectName, ColumnName)
                    JOIN sys.columns c ON c.object_id = OBJECT_ID(e.ObjectName, N'U') AND c.name = e.ColumnName
                    WHERE {dropped} = 1)
                AND NOT EXISTS (
                    SELECT e.ObjectName, e.IndexName FROM (VALUES
                        (N'dbo.MemberOrchards', N'IX_MemberOrchards_OrchardCode', N'OrchardCode', 1, 1),
                        (N'dbo.Zones', N'IX_Zones_MemberOrchardId_ZoneCode', N'MemberOrchardId,ZoneCode', 1, 1),
                        (N'dbo.PlantingRows', N'IX_PlantingRows_ZoneId_RowCode', N'ZoneId,RowCode', 1, 1),
                        (N'dbo.FruitTypes', N'IX_FruitTypes_Code', N'Code', 1, 1),
                        (N'dbo.Varieties', N'UQ_Varieties_FruitType_Code', N'FruitTypeId,Code', 1, 1),
                        (N'dbo.FruitTypes', N'IX_FruitTypes_Name', N'Name', {!enforce}, 0)
                    ) e(ObjectName, IndexName, KeyColumns, IsUnique, IsLegacy)
                    WHERE ({dropped} = 1 AND e.IsLegacy = 1 AND EXISTS (
                        SELECT 1 FROM sys.indexes i WHERE i.object_id = OBJECT_ID(e.ObjectName, N'U') AND i.name = e.IndexName))
                    OR (({dropped} = 0 OR e.IsLegacy = 0) AND NOT EXISTS (
                        SELECT 1 FROM sys.indexes i CROSS APPLY (
                            SELECT STRING_AGG(c.name, N',') WITHIN GROUP (ORDER BY ic.key_ordinal) AS KeyColumns
                            FROM sys.index_columns ic JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
                            WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.key_ordinal > 0
                        ) keys
                        WHERE i.object_id = OBJECT_ID(e.ObjectName, N'U') AND i.name = e.IndexName AND keys.KeyColumns = e.KeyColumns
                            AND i.type = 2 AND i.is_unique = e.IsUnique AND i.is_disabled = 0 AND i.has_filter = 0
                            AND i.is_hypothetical = 0 AND i.ignore_dup_key = 0)))
                AND NOT EXISTS (
                    SELECT e.ObjectName, e.IndexName FROM (VALUES
                        (N'dbo.MemberOrchards', N'UX_MemberOrchards_NormalizedNameKey', N'NormalizedNameKey'),
                        (N'dbo.Zones', N'UX_Zones_MemberOrchardId_NormalizedNameKey', N'MemberOrchardId,NormalizedNameKey'),
                        (N'dbo.PlantingRows', N'UX_PlantingRows_ZoneId_NormalizedNameKey', N'ZoneId,NormalizedNameKey'),
                        (N'dbo.FruitTypes', N'UX_FruitTypes_NormalizedNameKey', N'NormalizedNameKey'),
                        (N'dbo.Varieties', N'UX_Varieties_FruitTypeId_NormalizedNameKey', N'FruitTypeId,NormalizedNameKey')
                    ) e(ObjectName, IndexName, KeyColumns)
                    OUTER APPLY (SELECT i.index_id, i.type, i.is_unique, i.is_disabled, i.has_filter, i.is_hypothetical, i.ignore_dup_key,
                        (SELECT STRING_AGG(c.name, N',') WITHIN GROUP (ORDER BY ic.key_ordinal)
                            FROM sys.index_columns ic JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
                            WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.key_ordinal > 0) AS KeyColumns
                        FROM sys.indexes i WHERE i.object_id = OBJECT_ID(e.ObjectName, N'U') AND i.name = e.IndexName) actual
                    WHERE ({enforce} = 0 AND actual.index_id IS NOT NULL)
                        OR ({enforce} = 1 AND (actual.index_id IS NULL OR actual.type <> 2 OR actual.is_unique <> 1
                            OR actual.is_disabled <> 0 OR actual.has_filter <> 0 OR actual.is_hypothetical <> 0 OR actual.ignore_dup_key <> 0
                            OR actual.KeyColumns IS NULL OR actual.KeyColumns <> e.KeyColumns)))
                THEN 1 ELSE 0 END AS [Value]
            """).SingleAsync(ct);
        if (valid != 1) { throw new InvalidOperationException("NameKeyV1 release schema is incomplete or incompatible."); }
    }
}
