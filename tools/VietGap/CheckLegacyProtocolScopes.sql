-- Run against an isolated integration database or an approved restored copy.
-- The delivery timestamp is a legacy signal for review. It cannot establish a grant.
SET NOCOUNT ON;

IF OBJECT_ID(N'dbo.__EFMigrationsHistory', N'U') IS NULL
    THROW 50000, 'The database does not contain EF migration history.', 1;

IF NOT EXISTS (
    SELECT 1
    FROM dbo.__EFMigrationsHistory
    WHERE MigrationId = N'20261220192129_AddInputProductUnitsAndPublicationSnapshot'
)
    THROW 50001, 'The database does not contain the expected VietGAP 1A baseline migration.', 1;

DECLARE @Today date = CONVERT(date, SYSDATETIMEOFFSET() AT TIME ZONE 'SE Asia Standard Time');

SELECT
    DB_NAME() AS DatabaseName,
    @Today AS VietnamDate,
    MAX(MigrationId) AS LatestMigration,
    CASE WHEN COL_LENGTH(N'dbo.VarietyLifecycles', N'EffectiveTo') IS NULL THEN 0 ELSE 1 END AS HasEffectiveTo,
    CASE WHEN OBJECT_ID(N'dbo.ProtocolOrchardScopes', N'U') IS NULL THEN 0 ELSE 1 END AS HasOrchardScopes
FROM dbo.__EFMigrationsHistory;

SELECT Status, COUNT_BIG(*) AS VersionCount
FROM dbo.VarietyLifecycles
GROUP BY Status
ORDER BY Status;

;WITH Published AS (
    SELECT Id, VarietyId, ScopeType, EffectiveDate, ApprovedAt
    FROM dbo.VarietyLifecycles
    WHERE Status = 'Published'
),
DeliverySignals AS (
    SELECT p.Id AS LifecycleId, p.VarietyId, p.EffectiveDate, a.MemberOrchardId
    FROM Published AS p
    INNER JOIN dbo.ProtocolAdoptions AS a
        ON a.VarietyLifecycleId = p.Id AND a.AssignedAt = p.ApprovedAt
),
StartedPublications AS (
    SELECT Id, VarietyId, ScopeType, EffectiveDate
    FROM Published
    WHERE EffectiveDate <= @Today
),
ConflictedVarieties AS (
    SELECT DISTINCT p.VarietyId
    FROM StartedPublications AS p
    INNER JOIN StartedPublications AS other
        ON other.VarietyId = p.VarietyId AND other.Id <> p.Id
    WHERE other.EffectiveDate = p.EffectiveDate
        OR other.ScopeType <> p.ScopeType
        OR EXISTS (
            SELECT d.MemberOrchardId FROM DeliverySignals AS d WHERE d.LifecycleId = p.Id
            EXCEPT
            SELECT d.MemberOrchardId FROM DeliverySignals AS d WHERE d.LifecycleId = other.Id
        )
),
SeasonEvidence AS (
    SELECT
        s.Id,
        CASE WHEN v.Status IN ('Retired', 'Superseded') THEN 1 ELSE 0 END AS HasHistoricalPin,
        CASE WHEN EXISTS (
            SELECT 1 FROM dbo.SeasonalCarePlans AS p WHERE p.CropSeasonId = s.Id
        ) THEN 1 ELSE 0 END AS HasPlan,
        CASE WHEN EXISTS (
            SELECT 1 FROM dbo.OperationalExpenses AS e WHERE e.RelatedCropSeasonId = s.Id
        ) THEN 1 ELSE 0 END AS HasExpense
    FROM dbo.CropSeasons AS s
    LEFT JOIN dbo.VarietyLifecycles AS v ON v.Id = s.BaselineLifecycleId
),
Metrics AS (
    SELECT 'PublishedWithoutLegacyDeliverySignal' AS Metric, COUNT_BIG(*) AS Total
    FROM Published AS p
    WHERE NOT EXISTS (SELECT 1 FROM DeliverySignals AS d WHERE d.LifecycleId = p.Id)

    UNION ALL
    SELECT 'FuturePublished', COUNT_BIG(*) FROM Published WHERE EffectiveDate > @Today

    UNION ALL
    SELECT 'VarietiesMatching1AConflictPredicate', COUNT_BIG(*) FROM ConflictedVarieties

    UNION ALL
    SELECT 'SameOrchardSameDayPublishedGroups', COUNT_BIG(*)
    FROM (
        SELECT VarietyId, MemberOrchardId, EffectiveDate
        FROM DeliverySignals
        GROUP BY VarietyId, MemberOrchardId, EffectiveDate
        HAVING COUNT_BIG(*) > 1
    ) AS duplicateGroups

    UNION ALL
    SELECT 'HistoricalSeasonPins', COUNT_BIG(*) FROM SeasonEvidence WHERE HasHistoricalPin = 1

    UNION ALL
    SELECT 'ExpenseLinkedSeasons', COUNT_BIG(*) FROM SeasonEvidence WHERE HasExpense = 1

    UNION ALL
    SELECT 'SeasonsWithExpenseButWithoutPlan', COUNT_BIG(*)
    FROM SeasonEvidence
    WHERE HasExpense = 1 AND HasPlan = 0

    UNION ALL
    SELECT 'AdoptionsWithFirstSeasonWithoutPlan', COUNT_BIG(*)
    FROM dbo.ProtocolAdoptions AS a
    WHERE a.FirstAppliedCropSeasonId IS NOT NULL
        AND NOT EXISTS (
            SELECT 1 FROM SeasonEvidence AS s WHERE s.Id = a.FirstAppliedCropSeasonId AND s.HasPlan = 1
        )

    UNION ALL
    SELECT 'AdoptionsForInactiveOrchards', COUNT_BIG(*)
    FROM dbo.ProtocolAdoptions AS a
    INNER JOIN dbo.MemberOrchards AS o ON o.Id = a.MemberOrchardId
    WHERE o.Status = 'Inactive'

    UNION ALL
    SELECT 'DuplicateOrchardOwnerGroups', COUNT_BIG(*)
    FROM (
        SELECT OwnerId
        FROM dbo.MemberOrchards
        WHERE OwnerId IS NOT NULL
        GROUP BY OwnerId
        HAVING COUNT_BIG(*) > 1
    ) AS ownerGroups
)
SELECT Metric, Total
FROM Metrics
ORDER BY Metric;
