using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Auth.Contracts;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Services;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Persistence;

[TestFixture]
public class MigrationIntegrationTests
{
    private sealed class MigrationTestWebApplicationFactory : CustomWebApplicationFactory
    {
        protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IHostedService>();
            });
        }
    }

    private MigrationTestWebApplicationFactory _factory = null!;

    private const string _priorMigration = "20261021141116_Phase1_InputProducts_UnfilteredUniqueNameManufacturer";
    private const string _targetMigration = "20261021150000_Phase1B_Auth_Evolution_Username_And_Roles";

    [SetUp]
    public void SetUp()
    {
        _factory = new MigrationTestWebApplicationFactory();
    }

    [TearDown]
    public async Task TearDownAsync() => await _factory.DisposeAsync();

#if !NAME_KEY_DROP && !NAME_KEY_ENFORCE
    [TestCase(false)]
    [TestCase(true)]
    public async Task HistoricalMigration_WhenResetSucceedsOrFails_PreservesRuntimeSchema(bool invalidMigration)
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        var runtimeOptions = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(CustomWebApplicationFactory.GetIntegrationConnectionString(), sql => sql.UseNetTopologySuite())
            .Options;
        await using var runtime = new ApplicationDbContext(runtimeOptions);
        var before = await ReadRuntimeSchemaAsync(runtime, ct);
        await using var historical = new ApplicationDbContext(HistoricalMigrationDatabase.CreateOptions());
        var database = historical.Database.GetDbConnection().Database;
        Assert.That(database, Is.Not.EqualTo(runtime.Database.GetDbConnection().Database));

        if (invalidMigration)
        {
            Assert.ThrowsAsync<InvalidOperationException>(async () =>
            {
                await using var lease = await HistoricalMigrationDatabase.ResetAndMigrateAsync(historical, "20990101000000_MigrationDoesNotExist");
            });
        }
        else
        {
            await using var lease = await HistoricalMigrationDatabase.ResetAndMigrateAsync(historical, _priorMigration);
            Assert.That((await historical.Database.GetAppliedMigrationsAsync(ct)).Last(), Is.EqualTo(_priorMigration));
            Assert.That(await ReadRuntimeSchemaAsync(runtime, ct), Is.EqualTo(before));
        }

        var remaining = await runtime.Database.SqlQuery<int>($"""
            SELECT CASE WHEN DB_ID({database}) IS NULL THEN 0 ELSE 1 END AS [Value]
            """).SingleAsync(ct);
        Assert.Multiple(() =>
        {
            Assert.That(remaining, Is.Zero, "The historical database must be removed even after a failed migration.");
            Assert.That(before, Does.EndWith("|1|1"), "The runtime must have MemberOrchards and the NameKey bridge.");
        });
        Assert.That(await ReadRuntimeSchemaAsync(runtime, ct), Is.EqualTo(before));
    }

    private static Task<string> ReadRuntimeSchemaAsync(ApplicationDbContext db, CancellationToken ct) =>
        db.Database.SqlQueryRaw<string>("""
            SELECT CONCAT(
                DB_NAME(), N'|',
                (SELECT MAX(MigrationId) FROM dbo.__EFMigrationsHistory), N'|',
                CASE WHEN OBJECT_ID(N'dbo.MemberOrchards', N'U') IS NULL THEN 0 ELSE 1 END, N'|',
                CASE WHEN COL_LENGTH(N'dbo.MemberOrchards', N'OrchardCode') IS NOT NULL
                      AND COL_LENGTH(N'dbo.MemberOrchards', N'NormalizedNameKey') IS NOT NULL THEN 1 ELSE 0 END
            ) AS [Value]
            """).SingleAsync(ct);
#endif

    [Test]
    public async Task FreshMigration_CreatesSchemaWithUsernameAndFilteredUniqueIndex()
    {
        await using var db = new ApplicationDbContext(HistoricalMigrationDatabase.CreateOptions());
        await using var lease = await HistoricalMigrationDatabase.ResetAndMigrateAsync(db);
        var connStr = db.Database.GetConnectionString()!;

        await using var connection = new SqlConnection(connStr);
        await connection.OpenAsync();

        // 1. Verify Username column in Users table
        await using (var cmd = new SqlCommand(@"
            SELECT c.name, t.name AS type_name, c.max_length, c.is_nullable
            FROM sys.columns c
            INNER JOIN sys.types t ON c.user_type_id = t.user_type_id
            WHERE c.object_id = OBJECT_ID('dbo.Users') AND c.name = 'Username';", connection))
        {
            await using var reader = await cmd.ExecuteReaderAsync();
            Assert.That(await reader.ReadAsync(), Is.True, "Column 'Username' must exist in Users table.");

            var typeName = reader.GetString(1);
            var maxLength = reader.GetInt16(2);
            var isNullable = reader.GetBoolean(3);

            Assert.Multiple(() =>
            {
                Assert.That(typeName, Is.EqualTo("varchar"));
                Assert.That(maxLength, Is.EqualTo(50));
                Assert.That(isNullable, Is.False, "Column 'Username' must be NOT NULL.");
            });
        }

        // 2. Verify IX_Users_Username index exists and is filtered by [IsDeleted] = 0
        await using (var cmd = new SqlCommand(@"
            SELECT i.name, i.is_unique, i.has_filter, i.filter_definition
            FROM sys.indexes i
            WHERE i.object_id = OBJECT_ID('dbo.Users') AND i.name = 'IX_Users_Username';", connection))
        {
            await using var reader = await cmd.ExecuteReaderAsync();
            Assert.That(await reader.ReadAsync(), Is.True, "Index 'IX_Users_Username' must exist on Users table.");

            var isUnique = reader.GetBoolean(1);
            var hasFilter = reader.GetBoolean(2);
            var filterDef = reader.GetString(3);

            Assert.Multiple(() =>
            {
                Assert.That(isUnique, Is.True, "IX_Users_Username must be unique.");
                Assert.That(hasFilter, Is.True, "IX_Users_Username must be a filtered index.");
                Assert.That(filterDef, Does.Contain("[IsDeleted] = 0").Or.Contain("[IsDeleted]=(0)"),
                    "Filter definition must filter by [IsDeleted] = 0.");
            });
        }
    }

    [Test]
    public async Task UpgradeMigration_FromPriorMigrationWithExistingData_GeneratesUsernamesAndMigratesRoles()
    {
        await using var db = new ApplicationDbContext(HistoricalMigrationDatabase.CreateOptions());
        var connStr = db.Database.GetConnectionString()!;
        var ct = TestContext.CurrentContext.CancellationToken;

        var migrator = db.Database.GetService<IMigrator>();

        // Step 1: Establish clean baseline schema and migrate UP to prior baseline migration
        await using var lease = await HistoricalMigrationDatabase.ResetAndMigrateAsync(db, _priorMigration);

        // Step 2: Seed rich legacy data directly into database without Username column
        var deletedAdmin0Id = Guid.NewGuid();
        var admin1Id = Guid.NewGuid();
        var admin2Id = Guid.NewGuid();
        var customerAlice1Id = Guid.NewGuid();
        var customerAlice2Id = Guid.NewGuid();
        var customerAlice2OrigId = Guid.NewGuid();
        var customerShortId = Guid.NewGuid();
        var customerSpecialCharId = Guid.NewGuid();
        var customerNonAsciiId = Guid.NewGuid();
        var customerLongId = Guid.NewGuid();
        var deletedBobId = Guid.NewGuid();
        var activeBobId = Guid.NewGuid();

        var baseTime = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        await using (var connection = new SqlConnection(connStr))
        {
            await connection.OpenAsync();

            // Clear users first to ensure deterministic baseline, unassigning orchards if any
            await using (var cleanCmd = new SqlCommand("UPDATE [MemberOrchards] SET [OwnerId] = NULL; DELETE FROM [RefreshTokens]; DELETE FROM [Users];", connection))
            {
                await cleanCmd.ExecuteNonQueryAsync();
            }

            // Insert deleted Admin earlier than active Admins, 2 active Admins, colliding customers, cross-colliding alice_2, short/special/non-ascii/long, and deleted vs active bob
            const string insertSql = @"
                INSERT INTO [Users] ([Id], [Email], [PasswordHash], [FullName], [Role], [IsActive], [IsDeleted], [CreatedAt])
                VALUES
                    (@DeletedAdmin0Id, 'deladmin@hqscare.com', 'hash_del_admin0', 'Deleted Admin Zero', 'Admin', 1, 1, @T0),
                    (@Admin1Id, 'admin1@hqscare.com', 'hash_admin1', 'Admin One', 'Admin', 1, 0, @T1),
                    (@Admin2Id, 'admin2@hqscare.com', 'hash_admin2', 'Admin Two', 'Admin', 1, 0, @T2),
                    (@CustomerAlice1Id, 'alice@hqscare.com', 'hash_cust1', 'Alice One', 'Customer', 1, 0, @T3),
                    (@CustomerAlice2Id, 'alice@example.com', 'hash_cust2', 'Alice Two', 'Customer', 1, 0, @T4),
                    (@CustomerAlice2OrigId, 'alice_2@other.com', 'hash_cust3', 'Alice Two Orig', 'Customer', 1, 0, @T5),
                    (@CustomerShortId, 'a@hqscare.com', 'hash_short', 'Short User', 'Customer', 1, 0, @T6),
                    (@CustomerSpecialCharId, 'user+test@hqscare.com', 'hash_spec', 'Special User', 'Customer', 1, 0, @T7),
                    (@CustomerNonAsciiId, N'café@hqscare.com', 'hash_nonascii', 'Non Ascii User', 'Customer', 1, 0, @T7b),
                    (@CustomerLongId, 'prefix_that_is_very_long_and_exceeds_thirty_five_characters@hqscare.com', 'hash_long', 'Long User', 'Customer', 1, 0, @T8),
                    (@DeletedBobId, 'bob@hqscare.com', 'hash_deleted_bob', 'Deleted Bob', 'Customer', 1, 1, @T9),
                    (@ActiveBobId, 'bob@active.com', 'hash_active_bob', 'Active Bob', 'Customer', 1, 0, @T10);";

            await using (var insertCmd = new SqlCommand(insertSql, connection))
            {
                insertCmd.Parameters.AddWithValue("@DeletedAdmin0Id", deletedAdmin0Id);
                insertCmd.Parameters.AddWithValue("@Admin1Id", admin1Id);
                insertCmd.Parameters.AddWithValue("@Admin2Id", admin2Id);
                insertCmd.Parameters.AddWithValue("@CustomerAlice1Id", customerAlice1Id);
                insertCmd.Parameters.AddWithValue("@CustomerAlice2Id", customerAlice2Id);
                insertCmd.Parameters.AddWithValue("@CustomerAlice2OrigId", customerAlice2OrigId);
                insertCmd.Parameters.AddWithValue("@CustomerShortId", customerShortId);
                insertCmd.Parameters.AddWithValue("@CustomerSpecialCharId", customerSpecialCharId);
                insertCmd.Parameters.AddWithValue("@CustomerNonAsciiId", customerNonAsciiId);
                insertCmd.Parameters.AddWithValue("@CustomerLongId", customerLongId);
                insertCmd.Parameters.AddWithValue("@DeletedBobId", deletedBobId);
                insertCmd.Parameters.AddWithValue("@ActiveBobId", activeBobId);

                insertCmd.Parameters.AddWithValue("@T0", baseTime.AddHours(0));
                insertCmd.Parameters.AddWithValue("@T1", baseTime.AddHours(1));
                insertCmd.Parameters.AddWithValue("@T2", baseTime.AddHours(2));
                insertCmd.Parameters.AddWithValue("@T3", baseTime.AddHours(3));
                insertCmd.Parameters.AddWithValue("@T4", baseTime.AddHours(4));
                insertCmd.Parameters.AddWithValue("@T5", baseTime.AddHours(5));
                insertCmd.Parameters.AddWithValue("@T6", baseTime.AddHours(6));
                insertCmd.Parameters.AddWithValue("@T7", baseTime.AddHours(7));
                insertCmd.Parameters.AddWithValue("@T7b", baseTime.AddHours(7).AddMinutes(30));
                insertCmd.Parameters.AddWithValue("@T8", baseTime.AddHours(8));
                insertCmd.Parameters.AddWithValue("@T9", baseTime.AddHours(9));
                insertCmd.Parameters.AddWithValue("@T10", baseTime.AddHours(10));

                await insertCmd.ExecuteNonQueryAsync();
            }
        }

        // Step 3: Run target migration UP under the same reset lease.
        await lease.VerifyAsync(ct);
        await migrator.MigrateAsync(_targetMigration, ct);
        await lease.VerifyAsync(ct);

        // Step 4: Verify migrated data directly in database
        await using (var connection = new SqlConnection(connStr))
        {
            await connection.OpenAsync();

            await using var verifyCmd = new SqlCommand(@"
                SELECT [Id], [Username], [Email], [Role], [IsDeleted]
                FROM [Users]
                ORDER BY [CreatedAt] ASC;", connection);

            var rows = new List<(Guid Id, string Username, string Email, string Role, bool IsDeleted)>();
            await using (var reader = await verifyCmd.ExecuteReaderAsync())
            {
                while (await reader.ReadAsync())
                {
                    rows.Add((
                        reader.GetGuid(0),
                        reader.GetString(1),
                        reader.GetString(2),
                        reader.GetString(3),
                        reader.GetBoolean(4)
                    ));
                }
            }

            Assert.That(rows, Has.Count.EqualTo(12), "All 12 legacy users must be preserved across migration.");

            var deletedAdmin0 = rows.First(r => r.Id == deletedAdmin0Id);
            var admin1 = rows.First(r => r.Id == admin1Id);
            var admin2 = rows.First(r => r.Id == admin2Id);
            var customerAlice1 = rows.First(r => r.Id == customerAlice1Id);
            var customerAlice2 = rows.First(r => r.Id == customerAlice2Id);
            var customerAlice2Orig = rows.First(r => r.Id == customerAlice2OrigId);
            var customerShort = rows.First(r => r.Id == customerShortId);
            var customerSpecial = rows.First(r => r.Id == customerSpecialCharId);
            var customerNonAscii = rows.First(r => r.Id == customerNonAsciiId);
            var customerLong = rows.First(r => r.Id == customerLongId);
            var deletedBob = rows.First(r => r.Id == deletedBobId);
            var activeBob = rows.First(r => r.Id == activeBobId);

            Assert.Multiple(() =>
            {
                // Role modernization assertions
                Assert.That(deletedAdmin0.Role, Is.EqualTo(Roles.CooperativeRepresentative));
                Assert.That(admin1.Role, Is.EqualTo(Roles.CooperativeRepresentative));
                Assert.That(admin2.Role, Is.EqualTo(Roles.CooperativeRepresentative));
                Assert.That(customerAlice1.Role, Is.EqualTo(Roles.OrchardOwner));
                Assert.That(customerAlice2.Role, Is.EqualTo(Roles.OrchardOwner));
                Assert.That(customerAlice2Orig.Role, Is.EqualTo(Roles.OrchardOwner));
                Assert.That(customerShort.Role, Is.EqualTo(Roles.OrchardOwner));
                Assert.That(customerSpecial.Role, Is.EqualTo(Roles.OrchardOwner));
                Assert.That(customerNonAscii.Role, Is.EqualTo(Roles.OrchardOwner));
                Assert.That(customerLong.Role, Is.EqualTo(Roles.OrchardOwner));
                Assert.That(deletedBob.Role, Is.EqualTo(Roles.OrchardOwner));
                Assert.That(activeBob.Role, Is.EqualTo(Roles.OrchardOwner));

                // Deterministic username assertions
                Assert.That(admin1.Username, Is.EqualTo("admin"), "First active admin gets 'admin' even though a soft-deleted admin was created earlier (R1).");
                Assert.That(admin2.Username, Is.EqualTo("admin_2"), "Second active admin gets disambiguated 'admin_2'");
                Assert.That(deletedAdmin0.Username, Does.StartWith("del_deladmin_"), "Soft-deleted admin gets 'del_deladmin_<8hex>' without consuming active admin sequence (R1).");
                Assert.That(deletedAdmin0.Username.Length, Is.LessThanOrEqualTo(43), "Soft-deleted admin username length <= 43");

                Assert.That(customerAlice1.Username, Is.EqualTo("alice"), "First customer gets 'alice'");
                Assert.That(customerAlice2.Username, Is.EqualTo("alice_2"), "Colliding customer gets disambiguated 'alice_2'");
                Assert.That(customerAlice2Orig.Username, Is.Not.EqualTo("alice_2"), "Candidate matching already-assigned 'alice_2' must be disambiguated.");
                Assert.That(customerAlice2Orig.Username, Does.StartWith("alice_2_"), "Cross collision gets disambiguated candidate.");

                // Short prefix (<3 chars) padded with 'usr_'
                Assert.That(customerShort.Username, Is.EqualTo("usr_a"), "Prefix 'a' (<3 chars) padded with 'usr_' becomes 'usr_a'");

                // Forbidden chars replaced with '_'
                Assert.That(customerSpecial.Username, Is.EqualTo("user_test"), "'+' replaced with '_' becomes 'user_test'");

                // Non-ASCII characters replaced with '_' (R2)
                Assert.That(customerNonAscii.Username, Is.EqualTo("caf_"), "Non-ASCII character 'é' (Unicode 233) must be sanitized to '_' regardless of database collation (R2).");

                // Long prefix capped at 35 chars
                Assert.That(customerLong.Username.Length, Is.LessThanOrEqualTo(35), "Prefix cut to max 35 characters");
                Assert.That(customerLong.Username, Is.EqualTo("prefix_that_is_very_long_and_exceeds_thirty_five_characters"[..35]));

                // Soft-deleted bob vs active bob
                Assert.That(activeBob.Username, Is.EqualTo("bob"), "Active user gets 'bob'");
                Assert.That(deletedBob.Username, Does.StartWith("del_bob_"), "Soft-deleted user format starts with del_bob_");
                Assert.That(deletedBob.Username.Length, Is.LessThanOrEqualTo(43), "Soft-deleted username length must be <= 43 characters");
            });
        }
    }

    [Test]
    public async Task UpgradeMigration_WithZeroAdmin_CustomerWithAdminPrefix_DoesNotBlockSeeder()
    {
        await using var db = new ApplicationDbContext(HistoricalMigrationDatabase.CreateOptions());
        var connStr = db.Database.GetConnectionString()!;
        var ct = TestContext.CurrentContext.CancellationToken;

        var migrator = db.Database.GetService<IMigrator>();

        // Step 1: Establish clean baseline schema and migrate UP to prior baseline migration
        await using var lease = await HistoricalMigrationDatabase.ResetAndMigrateAsync(db, _priorMigration);

        // Step 2: Seed ZERO Admins, but 1 Customer with email prefix 'admin'
        var customerId = Guid.NewGuid();
        var baseTime = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        await using (var connection = new SqlConnection(connStr))
        {
            await connection.OpenAsync();

            await using (var cleanCmd = new SqlCommand("UPDATE [MemberOrchards] SET [OwnerId] = NULL; DELETE FROM [RefreshTokens]; DELETE FROM [Users];", connection))
            {
                await cleanCmd.ExecuteNonQueryAsync();
            }

            const string insertSql = @"
                INSERT INTO [Users] ([Id], [Email], [PasswordHash], [FullName], [Role], [IsActive], [IsDeleted], [CreatedAt])
                VALUES (@Id, 'admin@example.com', 'hash_pass', 'Admin Prefix Customer', 'Customer', 1, 0, @CreatedAt);";

            await using (var insertCmd = new SqlCommand(insertSql, connection))
            {
                insertCmd.Parameters.AddWithValue("@Id", customerId);
                insertCmd.Parameters.AddWithValue("@CreatedAt", baseTime);
                await insertCmd.ExecuteNonQueryAsync();
            }
        }

        // Step 3: Run target migration UP under the same reset lease.
        await lease.VerifyAsync(ct);
        await migrator.MigrateAsync(_targetMigration, ct);
        await lease.VerifyAsync(ct);

        // Step 4: Verify Customer got namespaced 'user_admin', NOT 'admin'
        await using (var connection = new SqlConnection(connStr))
        {
            await connection.OpenAsync();

            await using var verifyCmd = new SqlCommand("SELECT [Username], [Role] FROM [Users] WHERE [Id] = @Id;", connection);
            verifyCmd.Parameters.AddWithValue("@Id", customerId);

            await using var reader = await verifyCmd.ExecuteReaderAsync();
            Assert.That(await reader.ReadAsync(), Is.True);
            var username = reader.GetString(0);
            var role = reader.GetString(1);

            Assert.Multiple(() =>
            {
                Assert.That(username, Is.EqualTo("user_admin"), "Customer with email prefix 'admin' must receive 'user_admin' to protect admin namespace.");
                Assert.That(role, Is.EqualTo(Roles.OrchardOwner), "Customer role must be migrated to OrchardOwner.");
            });
        }

        // Current application services require the latest schema, after historical migration assertions.
        await lease.VerifyAsync(ct);
        await migrator.MigrateAsync(cancellationToken: ct);
        await lease.VerifyAsync(ct);

        // Step 5: Run the real seeder on the database containing the migrated customer.
        var initialiser = new ApplicationDbContextInitialiser(db, new PasswordHasher(),
            Microsoft.Extensions.Options.Options.Create(new SeedAdminOptions
            {
                Username = _factory.SeedAdminUsername!,
                Email = _factory.SeedAdminEmail!,
                Password = _factory.SeedAdminPassword!,
            }), Microsoft.Extensions.Logging.Abstractions.NullLogger<ApplicationDbContextInitialiser>.Instance);
        Assert.DoesNotThrowAsync(async () => await initialiser.SeedAsync(ct),
            "Seeder must run successfully without colliding with the migrated customer.");

        // Step 6: Verify both 'user_admin' and the seeded admin exist peacefully, and 'admin' is not taken by customer
        var expectedAdminUsername = _factory.SeedAdminUsername ?? "admin";
        await using (var connection = new SqlConnection(connStr))
        {
            await connection.OpenAsync();

            await using var verifyCmd = new SqlCommand("SELECT COUNT(*) FROM [Users] WHERE [Username] IN ('user_admin', @AdminUsername) AND [IsDeleted] = 0;", connection);
            verifyCmd.Parameters.AddWithValue("@AdminUsername", expectedAdminUsername);
            var count = (int)(await verifyCmd.ExecuteScalarAsync())!;
            Assert.That(count, Is.EqualTo(2), "Both 'user_admin' (customer) and seeded admin must coexist.");

            // Also verify that 'admin' was never taken by the customer
            await using var checkCustCmd = new SqlCommand("SELECT [Username] FROM [Users] WHERE [Id] = @Id;", connection);
            checkCustCmd.Parameters.AddWithValue("@Id", customerId);
            var actualCustUsername = (string)(await checkCustCmd.ExecuteScalarAsync())!;
            Assert.That(actualCustUsername, Is.EqualTo("user_admin"), "Customer must have received 'user_admin', leaving 'admin' reserved.");
        }
    }

    [Test]
    public async Task TokenTransition_OptionA_PreMigrationTokens_RemainValidAndProvideNewRole()
    {
        using var scope = _factory.Services.CreateScope();
        await using var db = new ApplicationDbContext(HistoricalMigrationDatabase.CreateOptions(authContinuity: true));
        var ct = TestContext.CurrentContext.CancellationToken;
        var connStr = db.Database.GetConnectionString()!;
        var migrator = db.Database.GetService<IMigrator>();

        // Step 1: Establish clean baseline schema and migrate UP to prior baseline migration
        await using var lease = await HistoricalMigrationDatabase.ResetAndMigrateAsync(db, _priorMigration);

        // Step 2: Seed legacy Customer with active refresh token and known raw token
        var dummyLegacyUser = User.Create(
            "legacycust",
            "legacy_customer@hqscare.com",
            "hash_cust_pwd",
            "Legacy Customer",
            null,
            role: "Customer"); // Legacy role before migration (R3)

        var userId = dummyLegacyUser.Id;
        var sessionId = Guid.NewGuid();
        var rawRefreshToken = $"raw_refresh_token_{Guid.NewGuid():N}";
        var jwtTokenGenerator = scope.ServiceProvider.GetRequiredService<IJwtTokenGenerator>();
        var tokenHash = jwtTokenGenerator.HashRefreshToken(rawRefreshToken);
        var baseTime = DateTimeOffset.UtcNow;

        var (legacyAccessToken, _) = jwtTokenGenerator.GenerateAccessToken(dummyLegacyUser, sessionId);

        // Assert claim before sending to endpoint (R3)
        var jwtHandler = new JwtSecurityTokenHandler();
        var jwt = jwtHandler.ReadJwtToken(legacyAccessToken);
        var roleClaim = jwt.Claims.First(c => c.Type == "role" || c.Type == ClaimTypes.Role).Value;
        Assert.That(roleClaim, Is.EqualTo("Customer"),
            "Legacy access token fixture must actually carry legacy role 'Customer' (R3).");

        await using (var connection = new SqlConnection(connStr))
        {
            await connection.OpenAsync();

            await using (var cleanCmd = new SqlCommand("UPDATE [MemberOrchards] SET [OwnerId] = NULL; DELETE FROM [RefreshTokens]; DELETE FROM [Users];", connection))
            {
                await cleanCmd.ExecuteNonQueryAsync();
            }

            const string insertUserSql = @"
                INSERT INTO [Users] ([Id], [Email], [PasswordHash], [FullName], [Role], [IsActive], [IsDeleted], [CreatedAt])
                VALUES (@Id, 'legacy_customer@hqscare.com', 'hash_cust_pwd', 'Legacy Customer', 'Customer', 1, 0, @CreatedAt);";

            await using (var insertCmd = new SqlCommand(insertUserSql, connection))
            {
                insertCmd.Parameters.AddWithValue("@Id", userId);
                insertCmd.Parameters.AddWithValue("@CreatedAt", baseTime);
                await insertCmd.ExecuteNonQueryAsync();
            }

            const string insertTokenSql = @"
                INSERT INTO [RefreshTokens] ([Id], [UserId], [TokenHash], [ExpiresAt], [CreatedAt], [SessionId])
                VALUES (@Id, @UserId, @TokenHash, @ExpiresAt, @CreatedAt, @SessionId);";

            await using (var insertTokenCmd = new SqlCommand(insertTokenSql, connection))
            {
                insertTokenCmd.Parameters.AddWithValue("@Id", Guid.NewGuid());
                insertTokenCmd.Parameters.AddWithValue("@UserId", userId);
                insertTokenCmd.Parameters.AddWithValue("@TokenHash", tokenHash);
                insertTokenCmd.Parameters.AddWithValue("@ExpiresAt", baseTime.AddDays(7));
                insertTokenCmd.Parameters.AddWithValue("@CreatedAt", baseTime);
                insertTokenCmd.Parameters.AddWithValue("@SessionId", sessionId);
                await insertTokenCmd.ExecuteNonQueryAsync();
            }
        }

        // Step 3: Run target migration UP
        await lease.VerifyAsync(ct);
        await migrator.MigrateAsync(_targetMigration, ct);
        await lease.VerifyAsync(ct);

        // The current API runs against the fully upgraded schema, not a historical model snapshot.
        await migrator.MigrateAsync(cancellationToken: ct);
        await lease.VerifyAsync(ct);

        // Step 4: Act & Assert — Call refresh token endpoint with pre-migration raw refresh token
        await using var authHost = await lease.BindAuthHostAsync(_factory, ct);
        using var client = authHost.CreateClient();

        var refreshResponse = await client.PostAsJsonAsync("/api/auth/refresh-token", new { RefreshToken = rawRefreshToken });
        Assert.That(refreshResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK),
            "Pre-migration refresh token must continue working under Option A.");

        var authDto = await refreshResponse.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.That(authDto, Is.Not.Null);

        Assert.Multiple(() =>
        {
            Assert.That(authDto!.AccessToken, Is.Not.Null.And.Not.Empty);
            Assert.That(authDto.RefreshToken, Is.Not.Null.And.Not.Empty);
            Assert.That(authDto.Role, Is.EqualTo(Roles.OrchardOwner),
                "Refresh token endpoint must issue new access token with the user's migrated role (OrchardOwner).");
        });

        // Step 5: Act & Assert — Call [Authorize] endpoint with pre-migration access token
        using var authReq = new HttpRequestMessage(HttpMethod.Get, "/api/account/me");
        authReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", legacyAccessToken);
        var meResponse = await client.SendAsync(authReq);

        Assert.That(meResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK),
            "Pre-migration access token must be accepted on [Authorize] endpoint until expired under Option A.");
    }

    [Test]
    public async Task TokenTransition_OptionA_PreMigrationTokens_RemainValidAfterUpgradeToLatestMigration()
    {
        using var scope = _factory.Services.CreateScope();
        await using var db = new ApplicationDbContext(HistoricalMigrationDatabase.CreateOptions(authContinuity: true));
        var ct = TestContext.CurrentContext.CancellationToken;
        var connStr = db.Database.GetConnectionString()!;
        var migrator = db.Database.GetService<IMigrator>();

        // Step 1: Establish clean baseline schema and migrate UP to prior baseline migration
        await using var lease = await HistoricalMigrationDatabase.ResetAndMigrateAsync(db, _priorMigration);

        // Step 2: Seed legacy Customer with active refresh token and known raw token
        var dummyLegacyUser = User.Create(
            "legacycust_latest",
            "legacy_customer_latest@hqscare.com",
            "hash_cust_pwd",
            "Legacy Customer Latest",
            null,
            role: "Customer");

        var userId = dummyLegacyUser.Id;
        var sessionId = Guid.NewGuid();
        var rawRefreshToken = $"raw_refresh_token_{Guid.NewGuid():N}";
        var jwtTokenGenerator = scope.ServiceProvider.GetRequiredService<IJwtTokenGenerator>();
        var tokenHash = jwtTokenGenerator.HashRefreshToken(rawRefreshToken);
        var baseTime = DateTimeOffset.UtcNow;

        var (legacyAccessToken, _) = jwtTokenGenerator.GenerateAccessToken(dummyLegacyUser, sessionId);

        var jwtHandler = new JwtSecurityTokenHandler();
        var jwt = jwtHandler.ReadJwtToken(legacyAccessToken);
        var roleClaim = jwt.Claims.First(c => c.Type == "role" || c.Type == ClaimTypes.Role).Value;
        Assert.That(roleClaim, Is.EqualTo("Customer"),
            "Legacy access token fixture must carry legacy role 'Customer'.");

        await using (var connection = new SqlConnection(connStr))
        {
            await connection.OpenAsync();

            await using (var cleanCmd = new SqlCommand("UPDATE [MemberOrchards] SET [OwnerId] = NULL; DELETE FROM [RefreshTokens]; DELETE FROM [Users];", connection))
            {
                await cleanCmd.ExecuteNonQueryAsync();
            }

            const string insertUserSql = @"
                INSERT INTO [Users] ([Id], [Email], [PasswordHash], [FullName], [Role], [IsActive], [IsDeleted], [CreatedAt])
                VALUES (@Id, 'legacy_customer_latest@hqscare.com', 'hash_cust_pwd', 'Legacy Customer Latest', 'Customer', 1, 0, @CreatedAt);";

            await using (var insertCmd = new SqlCommand(insertUserSql, connection))
            {
                insertCmd.Parameters.AddWithValue("@Id", userId);
                insertCmd.Parameters.AddWithValue("@CreatedAt", baseTime);
                await insertCmd.ExecuteNonQueryAsync();
            }

            const string insertTokenSql = @"
                INSERT INTO [RefreshTokens] ([Id], [UserId], [TokenHash], [ExpiresAt], [CreatedAt], [SessionId])
                VALUES (@Id, @UserId, @TokenHash, @ExpiresAt, @CreatedAt, @SessionId);";

            await using (var insertTokenCmd = new SqlCommand(insertTokenSql, connection))
            {
                insertTokenCmd.Parameters.AddWithValue("@Id", Guid.NewGuid());
                insertTokenCmd.Parameters.AddWithValue("@UserId", userId);
                insertTokenCmd.Parameters.AddWithValue("@TokenHash", tokenHash);
                insertTokenCmd.Parameters.AddWithValue("@ExpiresAt", baseTime.AddDays(7));
                insertTokenCmd.Parameters.AddWithValue("@CreatedAt", baseTime);
                insertTokenCmd.Parameters.AddWithValue("@SessionId", sessionId);
                await insertTokenCmd.ExecuteNonQueryAsync();
            }
        }

        // Step 3: Run upgrade all the way to latest migration (Batch 4: 18 migrations DDL batch upgrade)
        // Command timeout is narrowed specifically to this multi-migration DDL upgrade phase to accommodate execution of all 18 migrations
        db.Database.SetCommandTimeout(120);
        await lease.VerifyAsync(ct);
        await db.Database.MigrateAsync(ct);
        await lease.VerifyAsync(ct);
        db.Database.SetCommandTimeout(null);

        // Step 4: Act & Assert — Call refresh token endpoint with pre-migration raw refresh token on latest schema
        await using var authHost = await lease.BindAuthHostAsync(_factory, ct);
        using var client = authHost.CreateClient();

        var refreshResponse = await client.PostAsJsonAsync("/api/auth/refresh-token", new { RefreshToken = rawRefreshToken });
        Assert.That(refreshResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK),
            "Pre-migration refresh token must continue working under Option A after upgrading all the way to latest migration.");

        var authDto = await refreshResponse.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.That(authDto, Is.Not.Null);

        Assert.Multiple(() =>
        {
            Assert.That(authDto!.AccessToken, Is.Not.Null.And.Not.Empty);
            Assert.That(authDto.RefreshToken, Is.Not.Null.And.Not.Empty);
            Assert.That(authDto.Role, Is.EqualTo(Roles.OrchardOwner),
                "Refresh token endpoint must issue new access token with the user's migrated role (OrchardOwner) on latest schema.");
        });

        // Step 5: Act & Assert — Call [Authorize] endpoint with pre-migration access token on latest schema
        using var authReq = new HttpRequestMessage(HttpMethod.Get, "/api/account/me");
        authReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", legacyAccessToken);
        var meResponse = await client.SendAsync(authReq);

        Assert.That(meResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK),
            "Pre-migration access token must be accepted on [Authorize] endpoint until expired under Option A on latest schema.");
    }
}
