-- Supply only orchard-level grants reviewed against source evidence on a restored copy.
-- Dry run is the default. No grants are inferred from plants, season pins or adoption status.
SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @Apply bit = 0;
DECLARE @ExpectedDatabase sysname = NULL;
DECLARE @ReviewedGrants nvarchar(max) = N'[]';

IF OBJECT_ID(N'dbo.ProtocolOrchardScopes', N'U') IS NULL
    THROW 50020, 'Apply the orchard scope expand migration before reviewing grants.', 1;

IF @Apply = 1 AND (@ExpectedDatabase IS NULL OR @ExpectedDatabase <> DB_NAME())
    THROW 50021, 'The selected database does not match the reviewed backfill target.', 1;

IF ISJSON(@ReviewedGrants, ARRAY) <> 1
    THROW 50022, 'The reviewed grants must be supplied as an array.', 1;

DECLARE @Grants table (
    Id uniqueidentifier PRIMARY KEY,
    VarietyLifecycleId uniqueidentifier NOT NULL,
    MemberOrchardId uniqueidentifier NOT NULL,
    ValidFrom date NOT NULL,
    ValidTo date NULL,
    SourceHistoryId uniqueidentifier NOT NULL,
    ReviewReason nvarchar(500) NOT NULL
);

INSERT @Grants (Id, VarietyLifecycleId, MemberOrchardId, ValidFrom, ValidTo, SourceHistoryId, ReviewReason)
SELECT Id, VarietyLifecycleId, MemberOrchardId, ValidFrom, ValidTo, SourceHistoryId, TRIM(ReviewReason)
FROM OPENJSON(@ReviewedGrants) WITH (
    Id uniqueidentifier '$.id',
    VarietyLifecycleId uniqueidentifier '$.varietyLifecycleId',
    MemberOrchardId uniqueidentifier '$.memberOrchardId',
    ValidFrom date '$.validFrom',
    ValidTo date '$.validTo',
    SourceHistoryId uniqueidentifier '$.sourceHistoryId',
    ReviewReason nvarchar(500) '$.reviewReason'
);

DECLARE @Review table (
    Id uniqueidentifier PRIMARY KEY,
    VarietyId uniqueidentifier NULL,
    Outcome varchar(40) NOT NULL
);

SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
BEGIN TRANSACTION;

INSERT @Review (Id, VarietyId, Outcome)
SELECT g.Id, p.VarietyId,
    CASE
        WHEN p.Status IS NULL OR p.Status <> 'Published' OR o.Status IS NULL OR o.Status <> 'Active'
            THEN 'UnavailableProtocolOrOrchard'
        WHEN g.ReviewReason = N'' OR audit.Id IS NULL
            THEN 'MissingReviewedEvidence'
        WHEN g.ValidFrom < p.EffectiveDate OR g.ValidTo < g.ValidFrom
            OR (p.EffectiveTo IS NOT NULL AND (g.ValidTo IS NULL OR g.ValidTo > p.EffectiveTo))
            THEN 'OutsideVersionValidity'
        WHEN NOT EXISTS (
            SELECT 1 FROM dbo.ProtocolAdoptions a
            WHERE a.VarietyLifecycleId = g.VarietyLifecycleId AND a.MemberOrchardId = g.MemberOrchardId
                AND a.AssignedAt = p.ApprovedAt AND a.AdoptionStatus <> 'Superseded'
        ) THEN 'MissingLegacyDelivery'
        WHEN previous.Id IS NOT NULL
            THEN CASE WHEN previous.VarietyLifecycleId = g.VarietyLifecycleId
                    AND previous.MemberOrchardId = g.MemberOrchardId AND previous.ValidFrom = g.ValidFrom
                    AND (previous.ValidTo = g.ValidTo OR previous.ValidTo IS NULL AND g.ValidTo IS NULL)
                    AND previous.State = 'Granted' AND previous.Reason = g.ReviewReason
                    AND EXISTS (
                        SELECT 1 FROM dbo.ChangeHistories h
                        WHERE h.EntityType = 'ProtocolOrchardScope' AND h.EntityId = g.Id
                            AND TRY_CONVERT(uniqueidentifier,
                                JSON_VALUE(CASE WHEN ISJSON(h.NewValues) = 1 THEN h.NewValues END, '$.sourceHistoryId'))
                                = g.SourceHistoryId
                    )
                THEN 'AlreadyApplied' ELSE 'ScopeIdConflict' END
        WHEN EXISTS (SELECT 1 FROM dbo.ProtocolOrchardScopes old
            WHERE old.MemberOrchardId = g.MemberOrchardId AND old.VarietyLifecycleId = g.VarietyLifecycleId
                AND old.State <> 'Proposed') THEN 'PreviouslyDecided'
        WHEN EXISTS (
            SELECT 1 FROM @Grants other
            JOIN dbo.VarietyLifecycles otherProtocol ON otherProtocol.Id = other.VarietyLifecycleId
            WHERE other.Id <> g.Id AND other.MemberOrchardId = g.MemberOrchardId AND otherProtocol.VarietyId = p.VarietyId
                AND (other.ValidTo IS NULL OR other.ValidTo >= g.ValidFrom)
                AND (g.ValidTo IS NULL OR g.ValidTo >= other.ValidFrom)
        ) OR EXISTS (
            SELECT 1 FROM dbo.ProtocolOrchardScopes other
            WHERE other.MemberOrchardId = g.MemberOrchardId AND other.VarietyId = p.VarietyId
                AND other.State IN ('Granted', 'Excluded', 'Suspended')
                AND (other.ValidTo IS NULL OR other.ValidTo >= g.ValidFrom)
                AND (g.ValidTo IS NULL OR g.ValidTo >= other.ValidFrom)
        ) THEN 'OverlappingRange'
        ELSE 'Ready'
    END
FROM @Grants g
LEFT JOIN dbo.VarietyLifecycles p ON p.Id = g.VarietyLifecycleId
LEFT JOIN dbo.MemberOrchards o ON o.Id = g.MemberOrchardId
LEFT JOIN dbo.ChangeHistories audit ON audit.Id = g.SourceHistoryId
    AND audit.EntityType = 'VarietyLifecycle' AND audit.EntityId = g.VarietyLifecycleId
    AND audit.ActorType = 'User' AND audit.ChangedBy IS NOT NULL
LEFT JOIN dbo.ProtocolOrchardScopes previous ON previous.Id = g.Id;

-- The first final grant switches the entire variety to scoped reads.
DECLARE @Today date = CONVERT(date, DATEADD(hour, 7, SYSUTCDATETIME()));
UPDATE r SET Outcome = 'IncompleteVariety'
FROM @Review r
WHERE r.Outcome = 'Ready' AND EXISTS (
    SELECT 1 FROM dbo.VarietyLifecycles p
    JOIN dbo.ProtocolAdoptions a ON a.VarietyLifecycleId = p.Id AND a.AssignedAt = p.ApprovedAt
    WHERE p.VarietyId = r.VarietyId AND p.Status = 'Published' AND a.AdoptionStatus <> 'Superseded'
      AND (p.EffectiveTo IS NULL OR p.EffectiveTo >= @Today)
      AND NOT EXISTS (SELECT 1 FROM dbo.ProtocolOrchardScopes s
          WHERE s.VarietyLifecycleId = p.Id AND s.MemberOrchardId = a.MemberOrchardId AND s.State <> 'Proposed')
      AND NOT EXISTS (SELECT 1 FROM @Grants g WHERE g.VarietyLifecycleId = p.Id AND g.MemberOrchardId = a.MemberOrchardId
          AND g.ValidFrom <= CASE WHEN p.EffectiveDate > @Today THEN p.EffectiveDate ELSE @Today END
          AND (g.ValidTo = p.EffectiveTo OR g.ValidTo IS NULL AND p.EffectiveTo IS NULL))
);

SELECT @Apply AS ApplyRequested, Outcome, COUNT_BIG(*) AS GrantCount
FROM @Review
GROUP BY Outcome
ORDER BY Outcome;

IF @Apply = 1
BEGIN
    IF NOT EXISTS (SELECT 1 FROM @Grants) OR EXISTS (SELECT 1 FROM @Review WHERE Outcome NOT IN ('Ready', 'AlreadyApplied'))
        THROW 50023, 'The reviewed grants contain errors or the reviewed list is empty.', 1;

    INSERT dbo.ProtocolOrchardScopes (Id, VarietyLifecycleId, VarietyId, MemberOrchardId, ValidFrom, ValidTo, State, Reason)
    SELECT g.Id, g.VarietyLifecycleId, r.VarietyId, g.MemberOrchardId, g.ValidFrom, g.ValidTo, 'Granted', g.ReviewReason
    FROM @Grants g JOIN @Review r ON r.Id = g.Id
    WHERE r.Outcome = 'Ready';

    INSERT dbo.ChangeHistories (Id, EntityType, EntityId, Action, NewValues, Reason, ActorType, ChangedAt)
    SELECT NEWID(), 'ProtocolOrchardScope', g.Id, 'Create',
        (SELECT g.SourceHistoryId AS sourceHistoryId, g.VarietyLifecycleId AS varietyLifecycleId,
            g.MemberOrchardId AS memberOrchardId, g.ValidFrom AS validFrom, g.ValidTo AS validTo
            FOR JSON PATH, WITHOUT_ARRAY_WRAPPER),
        g.ReviewReason, 'BackgroundJob', SYSUTCDATETIME()
    FROM @Grants g JOIN @Review r ON r.Id = g.Id
    WHERE r.Outcome = 'Ready';
END;

SELECT COUNT_BIG(*) AS LegacyDeliverySignalsWithoutGrant
FROM dbo.ProtocolAdoptions a
JOIN dbo.VarietyLifecycles p ON p.Id = a.VarietyLifecycleId AND p.ApprovedAt = a.AssignedAt
JOIN dbo.MemberOrchards o ON o.Id = a.MemberOrchardId
WHERE p.Status = 'Published' AND o.Status = 'Active' AND a.AdoptionStatus <> 'Superseded'
    AND NOT EXISTS (
        SELECT 1 FROM dbo.ProtocolOrchardScopes s
        WHERE s.VarietyLifecycleId = a.VarietyLifecycleId AND s.MemberOrchardId = a.MemberOrchardId
            AND s.State = 'Granted'
    );

COMMIT TRANSACTION;
