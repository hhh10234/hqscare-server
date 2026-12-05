using System.Data;
using System.Globalization;
using HQSCare.Api.IntegrationTests.Common;
using Microsoft.Data.SqlClient;
using NUnit.Framework;
using StackExchange.Redis;

namespace HQSCare.Api.IntegrationTests.Security;

[TestFixture]
public class PasswordResetGenerationInvariantTests
{
    private static readonly string _connectionString = CustomWebApplicationFactory.GetIntegrationConnectionString();
    private ConnectionMultiplexer? _redisMultiplexer;
    private IDatabase _redisDb = null!;

    private const string _activateLuaScript = @"
local pendingKey = KEYS[1]
local activeKey = KEYS[2]
local reqGen = tonumber(ARGV[1])
local reqAttempt = tonumber(ARGV[2])
local ttlSeconds = tonumber(ARGV[3])

local pendingGen = tonumber(redis.call('HGET', pendingKey, 'generation'))
local pendingAttempt = tonumber(redis.call('HGET', pendingKey, 'attemptNumber'))
local codeHash = redis.call('HGET', pendingKey, 'codeHash')

if not pendingGen or not pendingAttempt or not codeHash then
    return 0
end

if pendingGen ~= reqGen or pendingAttempt ~= reqAttempt then
    return 0
end

local activeGen = tonumber(redis.call('HGET', activeKey, 'generation'))
if activeGen and activeGen > reqGen then
    return 0
end

redis.call('HMSET', activeKey, 'generation', reqGen, 'codeHash', codeHash)
redis.call('EXPIRE', activeKey, ttlSeconds)
redis.call('DEL', pendingKey)

return 1";

    [OneTimeSetUp]
    public async Task OneTimeSetUpAsync()
    {
        CustomWebApplicationFactory.AssertSafeIntegrationTestDatabase(_connectionString);

        var ct = TestContext.CurrentContext.CancellationToken;
        await using var connection = CreateDdlConnection();
        await connection.OpenAsync(ct);
#if NAME_KEY_DROP || NAME_KEY_ENFORCE
        await IntegrationTestSetup.VerifyDropDdlTargetAsync(connection, ct);
#endif

        const string createTablesSql = @"
IF OBJECT_ID('Test_PasswordResetJobs', 'U') IS NOT NULL DROP TABLE Test_PasswordResetJobs;
IF OBJECT_ID('Test_PasswordResetCoordinations', 'U') IS NOT NULL DROP TABLE Test_PasswordResetCoordinations;

CREATE TABLE Test_PasswordResetCoordinations (
    UserId UNIQUEIDENTIFIER NOT NULL PRIMARY KEY,
    LatestCommittedGeneration INT NOT NULL,
    RowVersion ROWVERSION NOT NULL
);

CREATE TABLE Test_PasswordResetJobs (
    Id UNIQUEIDENTIFIER NOT NULL PRIMARY KEY,
    UserId UNIQUEIDENTIFIER NOT NULL,
    Generation INT NOT NULL,
    Status INT NOT NULL, -- 0 = Pending, 1 = Claimed, 2 = Activated, 3 = Failed
    AttemptNumber INT NOT NULL,
    LeaseOwner NVARCHAR(100) NULL,
    LeaseExpiresAtUtc DATETIME2 NULL
);";

        await using var cmd = new SqlCommand(createTablesSql, connection);
        await cmd.ExecuteNonQueryAsync(ct);
#if NAME_KEY_DROP || NAME_KEY_ENFORCE
        await IntegrationTestSetup.VerifyDropDdlTargetAsync(connection, ct);
#endif

        _redisMultiplexer = await ConnectionMultiplexer.ConnectAsync(CustomWebApplicationFactory.GetIntegrationRedisEndpoint());
        _redisDb = _redisMultiplexer.GetDatabase();
    }

    [OneTimeTearDown]
    public async Task OneTimeTearDownAsync()
    {
        try
        {
            await using var connection = CreateDdlConnection();
            await connection.OpenAsync();
#if NAME_KEY_DROP || NAME_KEY_ENFORCE
            await IntegrationTestSetup.VerifyDropDdlTargetAsync(connection, CancellationToken.None);
#endif
            const string dropTablesSql = @"
IF OBJECT_ID('Test_PasswordResetJobs', 'U') IS NOT NULL DROP TABLE Test_PasswordResetJobs;
IF OBJECT_ID('Test_PasswordResetCoordinations', 'U') IS NOT NULL DROP TABLE Test_PasswordResetCoordinations;";
            await using var cmd = new SqlCommand(dropTablesSql, connection);
            await cmd.ExecuteNonQueryAsync();
#if NAME_KEY_DROP || NAME_KEY_ENFORCE
            await IntegrationTestSetup.VerifyDropDdlTargetAsync(connection, CancellationToken.None);
#endif
        }
        catch
        {
            // Ignore cleanup failure in teardown
        }

        if (_redisMultiplexer is not null)
        {
            await _redisMultiplexer.CloseAsync();
            await _redisMultiplexer.DisposeAsync();
        }
    }

    private static SqlConnection CreateDdlConnection()
    {
#if NAME_KEY_DROP || NAME_KEY_ENFORCE
        var connection = new SqlConnectionStringBuilder(_connectionString) { Pooling = false, ConnectRetryCount = 0 };
        return new SqlConnection(connection.ConnectionString);
#else
        return new SqlConnection(_connectionString);
#endif
    }

    private static string GetPendingKey(string prefix, Guid userId) => $"{prefix}pwreset:pending:{userId:N}";
    private static string GetActiveKey(string prefix, Guid userId) => $"{prefix}pwreset:active:{userId:N}";

    private async Task SetPendingCodeAsync(string prefix, Guid userId, int generation, int attemptNumber, string codeHash)
    {
        var pendingKey = GetPendingKey(prefix, userId);
        await _redisDb.HashSetAsync(pendingKey,
        [
            new HashEntry("generation", generation),
            new HashEntry("attemptNumber", attemptNumber),
            new HashEntry("codeHash", codeHash)
        ]);
        await _redisDb.KeyExpireAsync(pendingKey, TimeSpan.FromMinutes(10));
    }

    private static async Task<(bool Success, int Generation, Guid JobId, int Spid, string? ErrorMessage)> CommitRequestAsync(
        Guid userId,
        Func<int, Task>? beforeCommitHook = null,
        Guid? forcedJobId = null,
        CancellationToken cancellationToken = default)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        const string getSpidSql = "SELECT @@SPID;";
        await using var spidCmd = new SqlCommand(getSpidSql, connection);
        var spid = Convert.ToInt32(await spidCmd.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture);

        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        var jobId = forcedJobId ?? Guid.NewGuid();
        var newGen = 0;

        try
        {
            const string mergeSql = @"
MERGE Test_PasswordResetCoordinations WITH (UPDLOCK, HOLDLOCK) AS target
USING (SELECT @UserId AS UserId) AS source
ON target.UserId = source.UserId
WHEN MATCHED THEN
    UPDATE SET LatestCommittedGeneration = target.LatestCommittedGeneration + 1
WHEN NOT MATCHED THEN
    INSERT (UserId, LatestCommittedGeneration) VALUES (@UserId, 1)
OUTPUT inserted.LatestCommittedGeneration;";

            await using var cmd = new SqlCommand(mergeSql, connection, transaction);
            cmd.Parameters.AddWithValue("@UserId", userId);
            newGen = (int)(await cmd.ExecuteScalarAsync(cancellationToken))!;

            const string insertJobSql = @"
INSERT INTO Test_PasswordResetJobs (Id, UserId, Generation, Status, AttemptNumber, LeaseOwner, LeaseExpiresAtUtc)
VALUES (@JobId, @UserId, @Generation, 0, 0, NULL, NULL);";

            await using var jobCmd = new SqlCommand(insertJobSql, connection, transaction);
            jobCmd.Parameters.AddWithValue("@JobId", jobId);
            jobCmd.Parameters.AddWithValue("@UserId", userId);
            jobCmd.Parameters.AddWithValue("@Generation", newGen);
            await jobCmd.ExecuteNonQueryAsync(cancellationToken);

            if (beforeCommitHook != null)
            {
                await beforeCommitHook(spid);
            }

            await transaction.CommitAsync(cancellationToken);
            return (true, newGen, jobId, spid, null);
        }
        catch (SqlException ex)
        {
            await transaction.RollbackAsync(cancellationToken);
            return (false, newGen, jobId, spid, ex.Message);
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync(cancellationToken);
            return (false, newGen, jobId, spid, ex.Message);
        }
    }

    private static async Task<(bool Claimed, int AttemptNumber, string LeaseOwner)> ClaimJobAsync(
        Guid jobId,
        string workerId,
        TimeSpan leaseDuration,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        const string claimSql = @"
UPDATE Test_PasswordResetJobs
SET Status = 1,
    AttemptNumber = AttemptNumber + 1,
    LeaseOwner = @WorkerId,
    LeaseExpiresAtUtc = @LeaseExpiresAtUtc
WHERE Id = @JobId AND (Status = 0 OR (Status = 1 AND LeaseExpiresAtUtc < @Now));";

        await using var cmd = new SqlCommand(claimSql, connection);
        cmd.Parameters.AddWithValue("@JobId", jobId);
        cmd.Parameters.AddWithValue("@WorkerId", workerId);
        cmd.Parameters.AddWithValue("@LeaseExpiresAtUtc", now.Add(leaseDuration).UtcDateTime);
        cmd.Parameters.AddWithValue("@Now", now.UtcDateTime);

        var rows = await cmd.ExecuteNonQueryAsync(cancellationToken);
        if (rows == 0)
        {
            return (false, 0, string.Empty);
        }

        const string querySql = "SELECT AttemptNumber, LeaseOwner FROM Test_PasswordResetJobs WHERE Id = @JobId;";
        await using var qCmd = new SqlCommand(querySql, connection);
        qCmd.Parameters.AddWithValue("@JobId", jobId);
        await using var reader = await qCmd.ExecuteReaderAsync(cancellationToken);
        if (await reader.ReadAsync(cancellationToken))
        {
            return (true, reader.GetInt32(0), reader.GetString(1));
        }

        return (false, 0, string.Empty);
    }

    private async Task<(bool Success, string Reason, int? LatestCommittedGen, int Spid)> ActivateWorkerAsync(
        string prefix,
        Guid userId,
        Guid jobId,
        int generation,
        int attemptNumber,
        string workerId,
        Func<int, Task>? whileHoldingLockHook = null,
        bool injectRedisFault = false,
        bool failSqlAfterRedis = false,
        CancellationToken cancellationToken = default)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        const string getSpidSql = "SELECT @@SPID;";
        await using var spidCmd = new SqlCommand(getSpidSql, connection);
        var spid = Convert.ToInt32(await spidCmd.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture);

        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        int? latestCommittedGen = null;

        try
        {
            // 1. Acquire exclusive lock on user coordination row
            const string lockSql = @"
SELECT LatestCommittedGeneration
FROM Test_PasswordResetCoordinations WITH (UPDLOCK, ROWLOCK)
WHERE UserId = @UserId;";

            await using var lockCmd = new SqlCommand(lockSql, connection, transaction);
            lockCmd.Parameters.AddWithValue("@UserId", userId);
            var scalar = await lockCmd.ExecuteScalarAsync(cancellationToken);

            if (scalar == null || scalar == DBNull.Value)
            {
                await transaction.RollbackAsync(cancellationToken);
                return (false, "CoordinationNotFound", null, spid);
            }

            latestCommittedGen = (int)scalar;
            if (generation < latestCommittedGen)
            {
                await transaction.RollbackAsync(cancellationToken);
                return (false, "StaleGeneration", latestCommittedGen, spid);
            }

            // 2. Fencing check: verify job lease and attempt in SQL before touching Redis
            const string verifyJobSql = @"
SELECT Status, AttemptNumber, LeaseOwner, LeaseExpiresAtUtc
FROM Test_PasswordResetJobs WITH (UPDLOCK, ROWLOCK)
WHERE Id = @JobId;";

            await using var verifyCmd = new SqlCommand(verifyJobSql, connection, transaction);
            verifyCmd.Parameters.AddWithValue("@JobId", jobId);
            await using var reader = await verifyCmd.ExecuteReaderAsync(cancellationToken);

            if (!await reader.ReadAsync(cancellationToken))
            {
                await transaction.RollbackAsync(cancellationToken);
                return (false, "JobNotFound", latestCommittedGen, spid);
            }

            var currentStatus = reader.GetInt32(0);
            var currentAttempt = reader.GetInt32(1);
            var currentOwner = reader.GetString(2);
            var leaseExpires = reader.GetDateTime(3);
            await reader.CloseAsync();

            if (DateTime.UtcNow > leaseExpires)
            {
                await transaction.RollbackAsync(cancellationToken);
                return (false, "LeaseExpiredBeforeActivation", latestCommittedGen, spid);
            }

            if (currentStatus != 1 || currentAttempt != attemptNumber || currentOwner != workerId)
            {
                await transaction.RollbackAsync(cancellationToken);
                return (false, "FencingLostLeaseBeforeActivation", latestCommittedGen, spid);
            }

            if (whileHoldingLockHook != null)
            {
                await whileHoldingLockHook(spid);
            }

            if (injectRedisFault)
            {
                try
                {
                    // Execute script that raises runtime error in Redis engine to test real Redis failure
                    await _redisDb.ScriptEvaluateAsync("error('Simulated Redis crash at boundary')", []);
                }
                catch (Exception ex)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return (false, $"RedisException:{ex.GetType().Name}", latestCommittedGen, spid);
                }
            }

            // 3. Redis atomic activation
            var pendingKey = GetPendingKey(prefix, userId);
            var activeKey = GetActiveKey(prefix, userId);

            var redisResult = (int)await _redisDb.ScriptEvaluateAsync(
                _activateLuaScript,
                [pendingKey, activeKey],
                [generation, attemptNumber, 600]);

            if (redisResult != 1)
            {
                await transaction.RollbackAsync(cancellationToken);
                return (false, "RedisRejected", latestCommittedGen, spid);
            }

            if (failSqlAfterRedis)
            {
                // Force a real SQL Server engine error inside the active transaction after Redis activation
                const string sqlCrash = "THROW 50000, 'Simulated SQL Server engine crash after Redis activation', 1;";
                await using var errCmd = new SqlCommand(sqlCrash, connection, transaction);
                await errCmd.ExecuteNonQueryAsync(cancellationToken);
            }

            // 4. Update SQL job status to Activated (2)
            const string updateJobSql = @"
UPDATE Test_PasswordResetJobs
SET Status = 2
WHERE Id = @JobId AND Generation = @Generation AND AttemptNumber = @AttemptNumber AND LeaseOwner = @WorkerId AND Status = 1;";

            await using var updateCmd = new SqlCommand(updateJobSql, connection, transaction);
            updateCmd.Parameters.AddWithValue("@JobId", jobId);
            updateCmd.Parameters.AddWithValue("@Generation", generation);
            updateCmd.Parameters.AddWithValue("@AttemptNumber", attemptNumber);
            updateCmd.Parameters.AddWithValue("@WorkerId", workerId);
            var rowsAffected = await updateCmd.ExecuteNonQueryAsync(cancellationToken);

            if (rowsAffected == 0)
            {
                await transaction.RollbackAsync(cancellationToken);
                return (false, "FencingLostLease", latestCommittedGen, spid);
            }

            await transaction.CommitAsync(cancellationToken);
            return (true, "Success", latestCommittedGen, spid);
        }
        catch (SqlException ex)
        {
            await transaction.RollbackAsync(cancellationToken);
            return (false, $"SqlException:{ex.Number}:{ex.Message}", latestCommittedGen, spid);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    [Test]
    public async Task BarrierA_RequestHeldBeforeCommit_JobActivationProceeds_AndRequestRollbackKeepsJobValid()
    {
        var userId = Guid.NewGuid();
        var prefix = $"hqscare:test:pwreset:{Guid.NewGuid():N}:";

        var (req1Success, gen1, job1Id, _, _) = await CommitRequestAsync(userId);
        Assert.That(req1Success, Is.True);
        Assert.That(gen1, Is.EqualTo(1));

        var (claimed1, attempt1, worker1Id) = await ClaimJobAsync(job1Id, "worker_1", TimeSpan.FromMinutes(5), DateTimeOffset.UtcNow);
        Assert.That(claimed1, Is.True);
        await SetPendingCodeAsync(prefix, userId, 1, attempt1, "hash_gen_1");

        using var request2ArrivedAtDoor = new SemaphoreSlim(0, 1);
        using var releaseRequest2 = new SemaphoreSlim(0, 1);

        var request2Task = Task.Run(async () =>
        {
            return await CommitRequestAsync(
                userId,
                beforeCommitHook: async (_) =>
                {
                    request2ArrivedAtDoor.Release();
                    await releaseRequest2.WaitAsync();
                    throw new InvalidOperationException("Simulated transaction abort before commit");
                });
        });

        await request2ArrivedAtDoor.WaitAsync();

        var worker1Task = Task.Run(async () =>
        {
            return await ActivateWorkerAsync(prefix, userId, job1Id, 1, attempt1, worker1Id);
        });

        releaseRequest2.Release();
        var (req2Success, _, _, _, req2Error) = await request2Task;
        Assert.Multiple(() =>
        {
            Assert.That(req2Success, Is.False, "Request 2 transaction aborted before commit");
            Assert.That(req2Error, Does.Contain("Simulated transaction abort"));
        });

        var (worker1Success, worker1Reason, latestGen, _) = await worker1Task;
        Assert.Multiple(() =>
        {
            Assert.That(worker1Success, Is.True);
            Assert.That(worker1Reason, Is.EqualTo("Success"));
            Assert.That(latestGen, Is.EqualTo(1));
        });

        var activeGen = await _redisDb.HashGetAsync(GetActiveKey(prefix, userId), "generation");
        Assert.That((int)activeGen, Is.EqualTo(1));
    }

    [Test]
    public async Task BarrierB_NewRequestCommittedFirst_WorkerActivationDetectsStale_AndAbortsWithoutTouchingRedis()
    {
        var userId = Guid.NewGuid();
        var prefix = $"hqscare:test:pwreset:{Guid.NewGuid():N}:";

        var (_, _, job1Id, _, _) = await CommitRequestAsync(userId);
        var (claimed1, attempt1, worker1Id) = await ClaimJobAsync(job1Id, "worker_1", TimeSpan.FromMinutes(5), DateTimeOffset.UtcNow);
        Assert.That(claimed1, Is.True);
        await SetPendingCodeAsync(prefix, userId, 1, attempt1, "hash_gen_1");

        var (req2Success, gen2, _, _, _) = await CommitRequestAsync(userId);
        Assert.That(req2Success, Is.True);
        Assert.That(gen2, Is.EqualTo(2));

        var (workerSuccess, workerReason, latestGen, _) = await ActivateWorkerAsync(prefix, userId, job1Id, 1, attempt1, worker1Id);

        Assert.Multiple(() =>
        {
            Assert.That(workerSuccess, Is.False);
            Assert.That(workerReason, Is.EqualTo("StaleGeneration"));
            Assert.That(latestGen, Is.EqualTo(2));
        });

        var activeExists = await _redisDb.KeyExistsAsync(GetActiveKey(prefix, userId));
        Assert.That(activeExists, Is.False);
    }

    [Test]
    public async Task BarrierC_WorkerHoldingLockAcrossRedisActivation_BlocksConcurrentRequestCommit()
    {
        var userId = Guid.NewGuid();
        var prefix = $"hqscare:test:pwreset:{Guid.NewGuid():N}:";

        var (_, gen1, job1Id, _, _) = await CommitRequestAsync(userId);
        Assert.That(gen1, Is.EqualTo(1));

        var (claimed, attemptNumber, workerId) = await ClaimJobAsync(job1Id, "worker_1", TimeSpan.FromMinutes(5), DateTimeOffset.UtcNow);
        Assert.That(claimed, Is.True);
        await SetPendingCodeAsync(prefix, userId, 1, attemptNumber, "hash_gen_1");

        using var workerHoldingLock = new SemaphoreSlim(0, 1);
        using var releaseWorker = new SemaphoreSlim(0, 1);
        int workerSpid = 0;

        var workerTask = Task.Run(async () =>
        {
            return await ActivateWorkerAsync(
                prefix,
                userId,
                job1Id,
                1,
                attemptNumber,
                workerId,
                whileHoldingLockHook: async (spid) =>
                {
                    workerSpid = spid;
                    workerHoldingLock.Release();
                    await releaseWorker.WaitAsync();
                });
        });

        await workerHoldingLock.WaitAsync();

        var request2Task = Task.Run(async () =>
        {
            return await CommitRequestAsync(userId);
        });

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var isBlockedByWorkerLock = false;
        string? observedWaitType = null;

        await using (var monitorConn = new SqlConnection(_connectionString))
        {
            await monitorConn.OpenAsync(cts.Token);

            while (!cts.IsCancellationRequested)
            {
                const string checkWaitSql = @"
SELECT w.wait_type, w.blocking_session_id
FROM sys.dm_os_waiting_tasks w
WHERE w.blocking_session_id = @workerSpid;";

                await using var checkCmd = new SqlCommand(checkWaitSql, monitorConn);
                checkCmd.Parameters.AddWithValue("@workerSpid", workerSpid);
                await using var reader = await checkCmd.ExecuteReaderAsync(cts.Token);
                if (await reader.ReadAsync(cts.Token))
                {
                    observedWaitType = reader.GetString(0);
                    var blocker = reader.GetInt16(1);
                    if (blocker == workerSpid && observedWaitType.StartsWith("LCK", StringComparison.OrdinalIgnoreCase))
                    {
                        isBlockedByWorkerLock = true;
                        break;
                    }
                }

                await reader.CloseAsync();
                await Task.Yield();
            }
        }

        Assert.Multiple(() =>
        {
            Assert.That(isBlockedByWorkerLock, Is.True, $"Request 2 must be observed in sys.dm_os_waiting_tasks blocked by worker SPID {workerSpid}");
            Assert.That(observedWaitType, Does.StartWith("LCK"), "Wait type in SQL Server engine must be a lock wait (e.g. LCK_M_U or LCK_M_X)");
            Assert.That(request2Task.IsCompleted, Is.False, "Request 2 task must be blocked waiting for Worker lock to release");
        });

        releaseWorker.Release();

        var (workerSuccess, _, _, _) = await workerTask;
        Assert.That(workerSuccess, Is.True);

        var (req2Success, req2Gen, _, _, _) = await request2Task;
        Assert.Multiple(() =>
        {
            Assert.That(req2Success, Is.True);
            Assert.That(req2Gen, Is.EqualTo(2));
        });

        var activeGen = await _redisDb.HashGetAsync(GetActiveKey(prefix, userId), "generation");
        Assert.That((int)activeGen, Is.EqualTo(1));
    }

    [Test]
    public async Task BarrierD_ReversedOrder_NewRequestCommitted_OldWorkerRejected_NewWorkerSucceeds()
    {
        var userId = Guid.NewGuid();
        var prefix = $"hqscare:test:pwreset:{Guid.NewGuid():N}:";

        var (_, _, job1Id, _, _) = await CommitRequestAsync(userId);
        var (claimed1, attempt1, worker1Id) = await ClaimJobAsync(job1Id, "worker_1", TimeSpan.FromMinutes(5), DateTimeOffset.UtcNow);
        Assert.That(claimed1, Is.True);
        await SetPendingCodeAsync(prefix, userId, 1, attempt1, "hash_gen_1");

        var (_, _, job2Id, _, _) = await CommitRequestAsync(userId);
        var (claimed2, attempt2, worker2Id) = await ClaimJobAsync(job2Id, "worker_2", TimeSpan.FromMinutes(5), DateTimeOffset.UtcNow);
        Assert.That(claimed2, Is.True);
        await SetPendingCodeAsync(prefix, userId, 2, attempt2, "hash_gen_2");

        var (worker1Success, worker1Reason, _, _) = await ActivateWorkerAsync(prefix, userId, job1Id, 1, attempt1, worker1Id);
        Assert.That(worker1Success, Is.False);
        Assert.That(worker1Reason, Is.EqualTo("StaleGeneration"));

        var (worker2Success, worker2Reason, latestGen, _) = await ActivateWorkerAsync(prefix, userId, job2Id, 2, attempt2, worker2Id);
        Assert.Multiple(() =>
        {
            Assert.That(worker2Success, Is.True);
            Assert.That(worker2Reason, Is.EqualTo("Success"));
            Assert.That(latestGen, Is.EqualTo(2));
        });

        var activeGen = await _redisDb.HashGetAsync(GetActiveKey(prefix, userId), "generation");
        Assert.That((int)activeGen, Is.EqualTo(2));
    }

    [Test]
    public async Task RealInsertFailure_DuplicateJobIdConstraintViolation_RollsBackCoordinationGeneration()
    {
        var userId = Guid.NewGuid();

        var (req1Success, gen1, job1Id, _, _) = await CommitRequestAsync(userId);
        Assert.That(req1Success, Is.True);
        Assert.That(gen1, Is.EqualTo(1));

        var (req2Success, _, _, _, errorMessage) = await CommitRequestAsync(userId, forcedJobId: job1Id);

        Assert.Multiple(() =>
        {
            Assert.That(req2Success, Is.False, "Request must fail due to real primary key violation");
            Assert.That(errorMessage, Does.Contain("PRIMARY KEY").IgnoreCase.Or.Contain("duplicate key").IgnoreCase);
        });

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        const string queryCoordination = "SELECT LatestCommittedGeneration FROM Test_PasswordResetCoordinations WHERE UserId = @UserId";
        await using var cmd1 = new SqlCommand(queryCoordination, connection);
        cmd1.Parameters.AddWithValue("@UserId", userId);
        var currentGen = (int)(await cmd1.ExecuteScalarAsync())!;
        Assert.That(currentGen, Is.EqualTo(1), "Committed generation must not increment on real insert failure");

        const string countJobsSql = "SELECT COUNT(*) FROM Test_PasswordResetJobs WHERE UserId = @UserId";
        await using var cmd2 = new SqlCommand(countJobsSql, connection);
        cmd2.Parameters.AddWithValue("@UserId", userId);
        var jobCount = (int)(await cmd2.ExecuteScalarAsync())!;
        Assert.That(jobCount, Is.EqualTo(1), "Failed request must not leave any orphan job row");
    }

    [Test]
    public async Task AttemptFencing_WhenJobReclaimedInSql_WorkerIsBlockedBeforeTouchingRedis()
    {
        var userId = Guid.NewGuid();
        var prefix = $"hqscare:test:pwreset:{Guid.NewGuid():N}:";

        var (_, _, job1Id, _, _) = await CommitRequestAsync(userId);

        // Worker 1 claims job -> Attempt 1
        var (claimed1, attempt1, worker1Id) = await ClaimJobAsync(job1Id, "worker_1", TimeSpan.FromMinutes(5), DateTimeOffset.UtcNow);
        Assert.That(claimed1, Is.True);
        await SetPendingCodeAsync(prefix, userId, 1, attempt1, "hash_attempt_1");

        // Worker 2 reclaims job in SQL -> Attempt 2, owner worker_2
        // CRITICAL: Worker 2 has NOT YET updated Redis pending! Redis pending still has Attempt 1.
        var (claimed2, attempt2, worker2Id) = await ClaimJobAsync(job1Id, "worker_2", TimeSpan.FromMinutes(5), DateTimeOffset.UtcNow.AddMinutes(10));
        Assert.That(claimed2, Is.True);
        Assert.That(attempt2, Is.EqualTo(2));

        // Worker 1 tries to activate. SQL fencing must block Worker 1 BEFORE calling Redis!
        var (worker1Success, worker1Reason, _, _) = await ActivateWorkerAsync(prefix, userId, job1Id, 1, attempt1, worker1Id);
        Assert.Multiple(() =>
        {
            Assert.That(worker1Success, Is.False);
            Assert.That(worker1Reason, Is.EqualTo("FencingLostLeaseBeforeActivation"));
        });

        // Verify Redis was NEVER activated by Worker 1
        var activeExists = await _redisDb.KeyExistsAsync(GetActiveKey(prefix, userId));
        Assert.That(activeExists, Is.False, "Redis active key must not be created when worker was fenced in SQL");

        // Now Worker 2 sets pending and activates legitimately
        await SetPendingCodeAsync(prefix, userId, 1, attempt2, "hash_attempt_2");
        var (worker2Success, worker2Reason, _, _) = await ActivateWorkerAsync(prefix, userId, job1Id, 1, attempt2, worker2Id);
        Assert.Multiple(() =>
        {
            Assert.That(worker2Success, Is.True);
            Assert.That(worker2Reason, Is.EqualTo("Success"));
        });

        var activeGen = await _redisDb.HashGetAsync(GetActiveKey(prefix, userId), "generation");
        Assert.That((int)activeGen, Is.EqualTo(1));
    }

    [Test]
    public async Task AttemptFencing_WhenLeaseExpiredInSql_WorkerIsBlockedBeforeTouchingRedis()
    {
        var userId = Guid.NewGuid();
        var prefix = $"hqscare:test:pwreset:{Guid.NewGuid():N}:";

        var (_, _, job1Id, _, _) = await CommitRequestAsync(userId);

        // Worker 1 claims job with an expired lease (negative duration)
        var (claimed, attemptNumber, workerId) = await ClaimJobAsync(job1Id, "worker_1", TimeSpan.FromMinutes(-1), DateTimeOffset.UtcNow);
        Assert.That(claimed, Is.True);
        await SetPendingCodeAsync(prefix, userId, 1, attemptNumber, "hash_expired_lease");

        // Worker attempts activation with expired lease
        var (workerSuccess, workerReason, _, _) = await ActivateWorkerAsync(prefix, userId, job1Id, 1, attemptNumber, workerId);
        Assert.Multiple(() =>
        {
            Assert.That(workerSuccess, Is.False);
            Assert.That(workerReason, Is.EqualTo("LeaseExpiredBeforeActivation"));
        });

        // Verify Redis active key was never set
        var activeExists = await _redisDb.KeyExistsAsync(GetActiveKey(prefix, userId));
        Assert.That(activeExists, Is.False, "Worker with expired lease must not touch or activate Redis");
    }

    [Test]
    public async Task BoundaryError_RealRedisServerExceptionDuringSqlLock_RollsBackSqlTransactionCleanly()
    {
        var userId = Guid.NewGuid();
        var prefix = $"hqscare:test:pwreset:{Guid.NewGuid():N}:";

        var (_, _, job1Id, _, _) = await CommitRequestAsync(userId);
        var (claimed, attemptNumber, workerId) = await ClaimJobAsync(job1Id, "worker_1", TimeSpan.FromMinutes(5), DateTimeOffset.UtcNow);
        Assert.That(claimed, Is.True);

        await SetPendingCodeAsync(prefix, userId, 1, attemptNumber, "hash_gen_1");

        // Worker attempts activation with real Redis failure injected via invalid script execution
        var (workerSuccess, workerReason, _, _) = await ActivateWorkerAsync(
            prefix,
            userId,
            job1Id,
            1,
            attemptNumber,
            workerId,
            injectRedisFault: true);

        Assert.Multiple(() =>
        {
            Assert.That(workerSuccess, Is.False);
            Assert.That(workerReason, Does.StartWith("RedisException:RedisServerException"));
        });

        // Verify SQL job status is NOT activated (remains Claimed = 1)
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        const string queryStatus = "SELECT Status FROM Test_PasswordResetJobs WHERE Id = @JobId";
        await using var cmd = new SqlCommand(queryStatus, connection);
        cmd.Parameters.AddWithValue("@JobId", job1Id);
        var status = (int)(await cmd.ExecuteScalarAsync())!;
        Assert.That(status, Is.EqualTo(1), "Job status must remain Claimed (1) and not Activated after Redis failure rollback");

        // Verify SQL lock was completely released: a subsequent worker activation can immediately succeed
        var (retrySuccess, retryReason, _, _) = await ActivateWorkerAsync(
            prefix,
            userId,
            job1Id,
            1,
            attemptNumber,
            workerId);

        Assert.Multiple(() =>
        {
            Assert.That(retrySuccess, Is.True, "Lock must be released so subsequent attempt can succeed");
            Assert.That(retryReason, Is.EqualTo("Success"));
        });
    }

    [Test]
    public async Task BoundaryError_RealSqlExceptionAfterRedisActivation_RollsBackSqlJobWhileRedisActiveKeyPersists()
    {
        var userId = Guid.NewGuid();
        var prefix = $"hqscare:test:pwreset:{Guid.NewGuid():N}:";

        var (_, _, job1Id, _, _) = await CommitRequestAsync(userId);
        var (claimed, attemptNumber, workerId) = await ClaimJobAsync(job1Id, "worker_1", TimeSpan.FromMinutes(5), DateTimeOffset.UtcNow);
        Assert.That(claimed, Is.True);

        await SetPendingCodeAsync(prefix, userId, 1, attemptNumber, "secret_code_hash_123");

        // Worker activates Redis, but post-activation SQL command triggers a real SQL Server engine error (THROW 50000)
        var (workerSuccess, workerReason, _, _) = await ActivateWorkerAsync(
            prefix,
            userId,
            job1Id,
            1,
            attemptNumber,
            workerId,
            failSqlAfterRedis: true);

        Assert.Multiple(() =>
        {
            Assert.That(workerSuccess, Is.False);
            Assert.That(workerReason, Does.StartWith("SqlException:50000:Simulated SQL Server engine crash after Redis activation"));
        });

        // 1. Verify SQL state: job transaction rolled back and remains Claimed (1), NOT Activated (2)
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        const string querySql = "SELECT Status FROM Test_PasswordResetJobs WHERE Id = @JobId;";
        await using var cmd = new SqlCommand(querySql, connection);
        cmd.Parameters.AddWithValue("@JobId", job1Id);
        var sqlStatus = (int)(await cmd.ExecuteScalarAsync())!;
        Assert.That(sqlStatus, Is.EqualTo(1), "SQL job status remains Claimed (1) because SQL transaction rolled back on engine error");

        // 2. Verify Redis state: activeKey was already activated with codeHash and generation = 1
        var activeKey = GetActiveKey(prefix, userId);
        var activeGen = await _redisDb.HashGetAsync(activeKey, "generation");
        var activeHash = await _redisDb.HashGetAsync(activeKey, "codeHash");
        Assert.Multiple(() =>
        {
            Assert.That((int)activeGen, Is.EqualTo(1), "Redis active key is created and remains in cache");
            Assert.That((string?)activeHash, Is.EqualTo("secret_code_hash_123"));
        });
    }
}
