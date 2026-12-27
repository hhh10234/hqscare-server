-- Grant evidence only. Use Invoke-OperationsManifest.ps1 for full restore verification.
-- Read-only rehearsal on a restored copy or isolated integration database.
-- Supply the approved database name and original reviewed grant manifest explicitly.
SET NOCOUNT ON;
DECLARE @ExpectedDatabase sysname = NULL;
DECLARE @ReviewedGrants nvarchar(max) = N'[]';

IF @ExpectedDatabase IS NULL OR @ExpectedDatabase <> DB_NAME()
    THROW 50027, 'The database must match the reviewed restore target.', 1;
IF ISJSON(@ReviewedGrants) <> 1 OR LEFT(LTRIM(@ReviewedGrants), 1) <> '[' OR NOT EXISTS (SELECT 1 FROM OPENJSON(@ReviewedGrants))
    THROW 50028, 'A nonempty reviewed manifest is required.', 1;
IF OBJECT_ID(N'dbo.SeasonOperations', N'U') IS NULL OR NOT EXISTS
    (SELECT 1 FROM dbo.__EFMigrationsHistory WHERE MigrationId = '20261223153240_CreateSeasonOperations')
    THROW 50029, 'Missing season operations migration.', 1;
IF NOT EXISTS (SELECT 1 FROM sys.databases WHERE database_id = DB_ID() AND snapshot_isolation_state = 1)
    THROW 50030, 'Consistent reads unavailable. Check ALLOW_SNAPSHOT_ISOLATION before cutover.', 1;

DECLARE @Missing bigint;
WITH Expected AS (
    SELECT *, COUNT_BIG(*) OVER (PARTITION BY id) AS occurrences
    FROM OPENJSON(@ReviewedGrants) WITH (
        id uniqueidentifier, varietyLifecycleId uniqueidentifier, memberOrchardId uniqueidentifier,
        validFrom date, validTo date, sourceHistoryId uniqueidentifier, reviewReason nvarchar(max)
    )
)
SELECT @Missing = COUNT_BIG(*) FROM Expected g
WHERE g.occurrences <> 1 OR NOT EXISTS (
    SELECT 1 FROM dbo.ProtocolOrchardScopes s
    JOIN dbo.VarietyLifecycles v ON v.Id = s.VarietyLifecycleId AND v.VarietyId = s.VarietyId
    JOIN dbo.ChangeHistories a ON a.Id = g.sourceHistoryId AND a.EntityId = v.Id
        AND a.EntityType = 'VarietyLifecycle' AND a.ActorType = 'User' AND a.ChangedBy IS NOT NULL
    WHERE s.Id = g.id AND s.VarietyLifecycleId = g.varietyLifecycleId AND s.MemberOrchardId = g.memberOrchardId
        AND s.ValidFrom = g.validFrom AND (s.ValidTo = g.validTo OR (s.ValidTo IS NULL AND g.validTo IS NULL))
        AND s.State = 'Granted' AND LEN(TRIM(g.reviewReason)) BETWEEN 1 AND 500
        AND s.Reason = TRIM(g.reviewReason)
        AND NOT EXISTS (
            SELECT 1 FROM dbo.ProtocolOrchardScopes other
            WHERE other.Id <> s.Id AND other.MemberOrchardId = s.MemberOrchardId
                AND other.VarietyId = s.VarietyId AND other.State = 'Granted'
                AND (other.ValidTo IS NULL OR other.ValidTo >= s.ValidFrom)
                AND (s.ValidTo IS NULL OR s.ValidTo >= other.ValidFrom)
        )
        AND (SELECT COUNT_BIG(*) FROM dbo.ChangeHistories h WHERE h.EntityId = s.Id
             AND h.EntityType = 'ProtocolOrchardScope' AND h.Action = 'Create'
             AND TRY_CONVERT(uniqueidentifier, JSON_VALUE(CASE WHEN ISJSON(h.NewValues) = 1 THEN h.NewValues END, '$.sourceHistoryId')) = g.sourceHistoryId) = 1
);
IF @Missing <> 0
    THROW 50031, 'Restore mismatch in reviewed grant, validity or source evidence.', 1;
SELECT COUNT_BIG(*) AS MatchedGrants, CAST(0 AS bit) AS GrantsAloneAuthorizeReopening FROM OPENJSON(@ReviewedGrants);
