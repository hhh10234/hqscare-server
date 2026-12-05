SET NOCOUNT ON;
IF XACT_STATE() <> 1 OR APPLOCK_MODE(N'public', N'CatalogCodeDropV1', N'Transaction') <> 'Exclusive'
    THROW 51101, 'Catalog code Drop requires the transaction-owned release lock.', 1;

IF OBJECT_ID(N'dbo._LegacyCodeSnapshots') IS NOT NULL OR OBJECT_ID(N'dbo.CatalogCodeDropReceipt') IS NOT NULL
    THROW 51102, 'Catalog code Drop found an unexpected archive or release receipt.', 1;

DECLARE @legacy TABLE (ObjectId int PRIMARY KEY, ColumnName sysname NOT NULL, IndexName sysname NOT NULL);
INSERT @legacy (ObjectId, ColumnName, IndexName) VALUES
    (OBJECT_ID(N'dbo.MemberOrchards', N'U'), N'OrchardCode', N'IX_MemberOrchards_OrchardCode'),
    (OBJECT_ID(N'dbo.Zones', N'U'), N'ZoneCode', N'IX_Zones_MemberOrchardId_ZoneCode'),
    (OBJECT_ID(N'dbo.PlantingRows', N'U'), N'RowCode', N'IX_PlantingRows_ZoneId_RowCode'),
    (OBJECT_ID(N'dbo.FruitTypes', N'U'), N'Code', N'IX_FruitTypes_Code'),
    (OBJECT_ID(N'dbo.Varieties', N'U'), N'Code', N'UQ_Varieties_FruitType_Code');

IF (SELECT COUNT(*) FROM @legacy l JOIN sys.columns c ON c.object_id = l.ObjectId AND c.name = l.ColumnName
    WHERE c.system_type_id = TYPE_ID(N'varchar') AND c.user_type_id = c.system_type_id AND c.max_length = 50
        AND c.is_nullable = 0 AND c.is_computed = 0 AND c.default_object_id = 0 AND c.rule_object_id = 0) <> 5
    THROW 51103, 'Catalog code Drop found an incompatible legacy column.', 1;

IF EXISTS (SELECT 1 FROM @legacy l JOIN sys.columns c ON c.object_id = l.ObjectId AND c.name = l.ColumnName
    JOIN sys.index_columns ic ON ic.object_id = c.object_id AND ic.column_id = c.column_id
    JOIN sys.indexes i ON i.object_id = ic.object_id AND i.index_id = ic.index_id
    WHERE i.name <> l.IndexName OR ic.is_included_column = 1 OR i.is_unique_constraint = 1)
    OR EXISTS (SELECT 1 FROM @legacy l JOIN sys.indexes i ON i.object_id = l.ObjectId AND i.name = l.IndexName
        JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
        WHERE ic.is_included_column = 1)
    OR EXISTS (SELECT 1 FROM @legacy l JOIN sys.columns c ON c.object_id = l.ObjectId AND c.name = l.ColumnName
        JOIN sys.sql_expression_dependencies d ON d.referenced_id = c.object_id
            AND (d.referenced_minor_id = c.column_id OR d.referenced_minor_id = 0))
    OR EXISTS (SELECT 1 FROM @legacy l JOIN sys.columns c ON c.object_id = l.ObjectId AND c.name = l.ColumnName
        JOIN sys.foreign_key_columns f ON (f.parent_object_id = c.object_id AND f.parent_column_id = c.column_id)
            OR (f.referenced_object_id = c.object_id AND f.referenced_column_id = c.column_id))
    THROW 51104, 'Catalog code Drop found dependencies outside the allowed legacy indexes.', 1;

-- Byte storage avoids collation equality and preserves case, spaces and the original code-page bytes.
CREATE TABLE dbo._LegacyCodeSnapshots (
    Catalog tinyint NOT NULL CHECK (Catalog BETWEEN 1 AND 5),
    EntityId uniqueidentifier NOT NULL,
    ScopeId uniqueidentifier NULL,
    CodeBytes varbinary(50) NOT NULL,
    ReleaseId int NOT NULL CHECK (ReleaseId = 1),
    PRIMARY KEY (Catalog, EntityId)
);

SELECT Catalog, EntityId, ScopeId, CodeBytes, DATALENGTH(CodeBytes) AS ByteLength INTO #CatalogCodeDropSource
FROM (
    SELECT CONVERT(tinyint, 1) AS Catalog, Id AS EntityId, CONVERT(uniqueidentifier, NULL) AS ScopeId,
        CONVERT(varbinary(50), OrchardCode) AS CodeBytes FROM dbo.MemberOrchards
    UNION ALL SELECT 2, Id, MemberOrchardId, CONVERT(varbinary(50), ZoneCode) FROM dbo.Zones
    UNION ALL SELECT 3, Id, ZoneId, CONVERT(varbinary(50), RowCode) FROM dbo.PlantingRows
    UNION ALL SELECT 4, Id, NULL, CONVERT(varbinary(50), Code) FROM dbo.FruitTypes
    UNION ALL SELECT 5, Id, FruitTypeId, CONVERT(varbinary(50), Code) FROM dbo.Varieties
) AS source;

INSERT dbo._LegacyCodeSnapshots (Catalog, EntityId, ScopeId, CodeBytes, ReleaseId)
SELECT Catalog, EntityId, ScopeId, CodeBytes, 1 FROM #CatalogCodeDropSource;

IF EXISTS (SELECT Catalog, EntityId, ScopeId, CodeBytes, ByteLength FROM #CatalogCodeDropSource
    EXCEPT SELECT Catalog, EntityId, ScopeId, CodeBytes, DATALENGTH(CodeBytes) FROM dbo._LegacyCodeSnapshots)
    OR EXISTS (SELECT Catalog, EntityId, ScopeId, CodeBytes, DATALENGTH(CodeBytes) FROM dbo._LegacyCodeSnapshots
    EXCEPT SELECT Catalog, EntityId, ScopeId, CodeBytes, ByteLength FROM #CatalogCodeDropSource)
    THROW 51105, 'Catalog code Drop archive does not exactly cover the source rows.', 1;

DROP INDEX IX_MemberOrchards_OrchardCode ON dbo.MemberOrchards;
DROP INDEX IX_Zones_MemberOrchardId_ZoneCode ON dbo.Zones;
DROP INDEX IX_PlantingRows_ZoneId_RowCode ON dbo.PlantingRows;
DROP INDEX IX_FruitTypes_Code ON dbo.FruitTypes;
DROP INDEX UQ_Varieties_FruitType_Code ON dbo.Varieties;
ALTER TABLE dbo.MemberOrchards DROP COLUMN OrchardCode;
ALTER TABLE dbo.Zones DROP COLUMN ZoneCode;
ALTER TABLE dbo.PlantingRows DROP COLUMN RowCode;
ALTER TABLE dbo.FruitTypes DROP COLUMN Code;
ALTER TABLE dbo.Varieties DROP COLUMN Code;
CREATE TABLE dbo.CatalogCodeDropReceipt (ReleaseId int NOT NULL PRIMARY KEY CHECK (ReleaseId = 1),
    Contract varchar(32) NOT NULL, TableHash binary(32) NOT NULL);
