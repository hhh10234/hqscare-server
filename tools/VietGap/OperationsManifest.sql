-- In one batch, supply @Source, @Target, @Point, @Mode, @Manifest, @ReviewedGrants.
-- Only Capture reads expectations from the source. Verify accepts the sealed copy.
SET NOCOUNT ON;
SET XACT_ABORT ON;
IF NULLIF(@Source,'') IS NULL OR NULLIF(@Target,'') IS NULL OR @Source=@Target
   OR @Point IS NULL OR @Mode IS NULL OR @Mode NOT IN ('Capture','Verify')
   OR DB_NAME()<>CASE WHEN @Mode='Capture' THEN @Source ELSE @Target END
   THROW 50100,'Wrong restore database, mode or checkpoint.',1;
IF NOT EXISTS (SELECT 1 FROM sys.databases WHERE database_id=DB_ID() AND snapshot_isolation_state=1)
   THROW 50101,'Snapshot isolation required.',1;
SET TRANSACTION ISOLATION LEVEL SNAPSHOT;
BEGIN TRANSACTION;
DECLARE @ExpectedDatabase sysname=DB_NAME();
-- Include the original reviewed-grant guard in this transaction.
-- GRANT_CHECK
DECLARE @schemaVersion nvarchar(150)=(SELECT MAX(MigrationId) FROM dbo.__EFMigrationsHistory);
IF @schemaVersion IS NULL OR NOT EXISTS(SELECT 1 FROM dbo.SeasonOperations)
   THROW 50102,'Missing operations or migration history.',1;
CREATE TABLE #Groups (name sysname PRIMARY KEY, shape char(64) NOT NULL, n bigint NOT NULL);
CREATE TABLE #Actual (name sysname, id nvarchar(400), digest char(64) NOT NULL, PRIMARY KEY NONCLUSTERED(name,id));
DECLARE @name sysname,@obj int,@columns nvarchar(max),@pk nvarchar(max),@sql nvarchar(max),@shape nvarchar(max);
DECLARE objects CURSOR LOCAL FAST_FORWARD FOR
   SELECT name,object_id FROM sys.tables WHERE schema_id=SCHEMA_ID('dbo') AND is_ms_shipped=0 ORDER BY name;
OPEN objects;
FETCH NEXT FROM objects INTO @name,@obj;
WHILE @@FETCH_STATUS=0
BEGIN
    SELECT @columns=STRING_AGG(CONVERT(nvarchar(max),
        CASE WHEN TYPE_NAME(user_type_id) IN ('geography','geometry','hierarchyid')
             THEN 'CONVERT(varbinary(max),d.'+QUOTENAME(name)+')'
             ELSE 'd.'+QUOTENAME(name) END+' AS '+QUOTENAME(name)),',') WITHIN GROUP (ORDER BY column_id)
        FROM sys.columns WHERE object_id=@obj;
    SELECT @pk=STRING_AGG(CONVERT(nvarchar(max),'d.'+QUOTENAME(c.name)),',') WITHIN GROUP (ORDER BY k.key_ordinal)
        FROM sys.indexes i JOIN sys.index_columns k ON k.object_id=i.object_id AND k.index_id=i.index_id
        JOIN sys.columns c ON c.object_id=k.object_id AND c.column_id=k.column_id
        WHERE i.object_id=@obj AND i.is_primary_key=1 AND k.key_ordinal>0;
    IF @pk IS NULL THROW 50103,'Cannot reconcile table without primary key.',1;
    SET @shape=(SELECT name,TYPE_NAME(user_type_id) AS [type],max_length,precision,scale,is_nullable,collation_name
        FROM sys.columns WHERE object_id=@obj ORDER BY column_id FOR JSON PATH, INCLUDE_NULL_VALUES);
    SET @sql=N'INSERT #Actual(name,id,digest) SELECT @groupName,
       (SELECT '+@pk+' FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES),
       CONVERT(char(64),HASHBYTES(''SHA2_256'',(SELECT '+@columns+' FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES)),2)
       FROM dbo.'+QUOTENAME(@name)+' d;';
    EXEC sys.sp_executesql @sql,N'@groupName sysname',@groupName=@name;
    INSERT #Groups SELECT @name,CONVERT(char(64),HASHBYTES('SHA2_256',@shape+@pk),2),COUNT_BIG(*) FROM #Actual WHERE name=@name;
    FETCH NEXT FROM objects INTO @name,@obj;
END
CLOSE objects;
DEALLOCATE objects;
IF EXISTS (SELECT name FROM (VALUES ('SeasonOperations'),('ProtocolOrchardScopes'),('ChangeHistories'),
    ('CropSeasons'),('VarietyLifecycles'),('OperationalExpenses'),('RevenueTransactions'),('HarvestRecords'),
    ('DeliveryLots'),('DeliveryHolds'),('PhiEvidenceDocuments'),('Users'),('Attachments')) required(name)
    EXCEPT SELECT name FROM #Groups)
    THROW 50104,'Missing mandatory table.',1;

IF @Mode='Capture'
BEGIN
    SET @Manifest=(SELECT 1 AS version,@Source AS sourceDb,@Target AS targetDb,@Point AS checkpointUtc,
        @schemaVersion AS migration,'dbo' AS scope,
        CONVERT(char(64),HASHBYTES('SHA2_256',@ReviewedGrants),2) AS grantsHash,
        JSON_QUERY((SELECT name,shape,n FROM #Groups ORDER BY name FOR JSON PATH)) AS groups,
        JSON_QUERY((SELECT name,id,digest FROM #Actual ORDER BY name,id FOR JSON PATH)) AS items
        FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
    DECLARE @hex varchar(max)=CONVERT(varchar(max),COMPRESS(@Manifest),2), @offset int=1;
    WHILE @offset<=LEN(@hex)
    BEGIN
        PRINT 'HEX:'+SUBSTRING(@hex,@offset,3500);
        SET @offset+=3500;
    END
END
ELSE
BEGIN
    IF ISNULL(ISJSON(@Manifest),0)<>1 OR ISNULL(JSON_VALUE(@Manifest,'$.version'),'')<>'1'
       OR ISNULL(JSON_VALUE(@Manifest,'$.sourceDb'),'')<>@Source OR ISNULL(JSON_VALUE(@Manifest,'$.targetDb'),'')<>@Target
       OR ISNULL(JSON_VALUE(@Manifest,'$.checkpointUtc'),'')<>@Point OR ISNULL(JSON_VALUE(@Manifest,'$.scope'),'')<>'dbo'
       OR ISNULL(JSON_VALUE(@Manifest,'$.migration'),'')<>@schemaVersion
       OR ISNULL(JSON_VALUE(@Manifest,'$.grantsHash'),'')<>CONVERT(char(64),HASHBYTES('SHA2_256',@ReviewedGrants),2)
        THROW 50105,'Unrecognized manifest or wrong source, checkpoint, migration or grant set.',1;
    CREATE TABLE #Expected(name sysname NOT NULL,id nvarchar(400) NOT NULL,digest char(64) NOT NULL,PRIMARY KEY NONCLUSTERED(name,id));
    INSERT #Expected SELECT name,id,digest FROM OPENJSON(@Manifest,'strict $.items')
        WITH (name sysname,id nvarchar(400),digest char(64));
    IF NOT EXISTS(SELECT 1 FROM #Expected) THROW 50106,'Empty manifest.',1;
    SELECT COALESCE(a.name,e.name) AS groupName, COALESCE(a.id,e.id) AS rowId,
        CASE WHEN a.id IS NULL THEN 'Missing' WHEN e.id IS NULL THEN 'Extra' ELSE 'Changed' END AS difference
        INTO #Diff FROM #Expected e FULL JOIN #Actual a ON a.name=e.name AND a.id=e.id
        WHERE a.id IS NULL OR e.id IS NULL OR a.digest<>e.digest;
    IF EXISTS(SELECT 1 FROM #Diff)
    BEGIN
        SELECT * FROM #Diff ORDER BY groupName,rowId;
        THROW 50107,'Restore content mismatch.',1;
    END
    CREATE TABLE #Required(name sysname PRIMARY KEY,shape char(64) NOT NULL,n bigint NOT NULL);
    INSERT #Required SELECT name,shape,n FROM OPENJSON(@Manifest,'strict $.groups') WITH (name sysname,shape char(64),n bigint);
    IF EXISTS(SELECT * FROM #Required EXCEPT SELECT * FROM #Groups) OR EXISTS(SELECT * FROM #Groups EXCEPT SELECT * FROM #Required)
        THROW 50108,'Restore scope, schema or counts differ.',1;
    SELECT @Point AS CheckpointUtc,@schemaVersion AS migration,COUNT(*) AS matchedTables,SUM(n) AS matchedRows FROM #Groups;
    SELECT Kind,COUNT_BIG(*) AS events FROM dbo.SeasonOperations GROUP BY Kind ORDER BY Kind;
END
COMMIT TRANSACTION;
