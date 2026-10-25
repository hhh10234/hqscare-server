using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests;

[SetUpFixture]
public class IntegrationTestSetup
{
    [OneTimeSetUp]
    public async Task OneTimeSetUpAsync()
    {
        var connectionString = CustomWebApplicationFactory.DefaultIntegrationConnectionString;

        CustomWebApplicationFactory.AssertSafeIntegrationTestDatabase(connectionString);

        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(connectionString, sqlOptions => sqlOptions.UseNetTopologySuite())
            .Options;

        await using var context = new ApplicationDbContext(options);
        await context.Database.EnsureDeletedAsync();
        await context.Database.MigrateAsync();
    }
}
