using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests;

[SetUpFixture]
public class IntegrationTestSetup
{
    [OneTimeSetUp]
    public async Task OneTimeSetUpAsync()
    {
        var connectionString = CustomWebApplicationFactory.GetIntegrationConnectionString();

        CustomWebApplicationFactory.AssertSafeIntegrationTestDatabase(connectionString);

        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(connectionString, sqlOptions => sqlOptions.UseNetTopologySuite())
            .Options;

        await using var context = new ApplicationDbContext(options);
        await context.Database.EnsureDeletedAsync();
        await context.Database.MigrateAsync();

        SqlConnection.ClearAllPools();
        await using var conn = new SqlConnection(connectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            DECLARE @sql nvarchar(max) = N'ALTER DATABASE ' + QUOTENAME(DB_NAME()) + N' SET ALLOW_SNAPSHOT_ISOLATION ON;';
            EXEC (@sql);
            """;
        await cmd.ExecuteNonQueryAsync();
        SqlConnection.ClearAllPools();
    }
}
