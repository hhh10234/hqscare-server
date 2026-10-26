using HQSCare.Api.IntegrationTests.Common;
using NUnit.Framework;

namespace HQSCare.ArchitectureTests;

[TestFixture]
public class IntegrationTestDatabaseSafetyTests
{
    [TestCase("Server=localhost;Database=HQSCareDb_IntegrationTests;Trusted_Connection=True;")]
    [TestCase("Server=localhost;Initial Catalog=HQSCareDb_IntegrationTests;Trusted_Connection=True;")]
    [TestCase("Data Source=localhost;Initial Catalog=HQSCareDb_IntegrationTests;Trusted_Connection=True;")]
    [TestCase("server=LOCALHOST;database=hqscaredb_integrationtests;Trusted_Connection=True;")]
    public void AssertSafeIntegrationTestDatabase_WhenLocalhostAndExactCatalog_Passes(string connectionString)
    {
        Assert.That(() => CustomWebApplicationFactory.AssertSafeIntegrationTestDatabase(connectionString), Throws.Nothing);
    }

    [TestCase("Server=localhost;Database=CustomApp_IntegrationTests;Trusted_Connection=True;")]
    [TestCase("Server=localhost;Database=HQSCareDb;Trusted_Connection=True;")]
    [TestCase("Server=localhost;Database=HQSCareDb_Dev;Trusted_Connection=True;")]
    [TestCase("Server=localhost;Database=HQSCareDb_Production;Trusted_Connection=True;")]
    [TestCase("Server=localhost;Trusted_Connection=True;")]
    [TestCase("Server=localhost;Database=;Trusted_Connection=True;")]
    [TestCase("Server=127.0.0.1;Database=HQSCareDb_IntegrationTests;Trusted_Connection=True;")]
    [TestCase("Server=(local);Database=HQSCareDb_IntegrationTests;Trusted_Connection=True;")]
    [TestCase("Server=remote-host;Database=HQSCareDb_IntegrationTests;Trusted_Connection=True;")]
    [TestCase("Server=localhost,1433;Database=HQSCareDb_IntegrationTests;Trusted_Connection=True;")]
    [TestCase("Server=localhost\\SQLEXPRESS;Database=HQSCareDb_IntegrationTests;Trusted_Connection=True;")]
    [TestCase("Server=localhost;Database=HQSCareDb_IntegrationTests;Failover Partner=mirror;Trusted_Connection=True;")]
    [TestCase("Database=HQSCareDb_IntegrationTests;Trusted_Connection=True;")]
    public void AssertSafeIntegrationTestDatabase_WhenNotLocalhostOrNotExactCatalog_ThrowsInvalidOperationException(string connectionString)
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => CustomWebApplicationFactory.AssertSafeIntegrationTestDatabase(connectionString));

        Assert.That(ex!.Message, Does.Contain("DataSource must be exactly 'localhost' and InitialCatalog must be exactly 'HQSCareDb_IntegrationTests'"));
        Assert.That(ex.Message, Does.Not.Contain(connectionString));
    }

    [Test]
    public void AssertSafeIsolatedTestDatabase_WhenNameCreatedByFactory_Passes()
    {
        var name = CustomWebApplicationFactory.CreateIsolatedTestDatabaseName("SeedLog");

        Assert.That(
            () => CustomWebApplicationFactory.AssertSafeIsolatedTestDatabase($"Server=localhost;Database={name};Trusted_Connection=True;"),
            Throws.Nothing);
    }

    [TestCase("Server=localhost;Database=HQSCareDb;Trusted_Connection=True;")]
    [TestCase("Server=localhost;Database=HQSCareDb_IntegrationTests;Trusted_Connection=True;")]
    [TestCase("Server=localhost;Database=HQSCareDb_Dev;Trusted_Connection=True;")]
    [TestCase("Server=localhost;Database=HQSCareDb_Production;Trusted_Connection=True;")]
    [TestCase("Server=localhost;Database=HQSCareDb_SeedLog_IntegrationTests;Trusted_Connection=True;")]
    [TestCase("Server=localhost;Database=HQSCareDb_SeedLog_0123456789abcdef_IntegrationTests;Trusted_Connection=True;")]
    [TestCase("Server=localhost;Database=HQSCareDb_SeedLog_0123456789abcdef0123456789abcdef;Trusted_Connection=True;")]
    [TestCase("Server=localhost;Database=Other_SeedLog_0123456789abcdef0123456789abcdef_IntegrationTests;Trusted_Connection=True;")]
    [TestCase("Server=localhost;Trusted_Connection=True;")]
    [TestCase("Server=127.0.0.1;Database=HQSCareDb_SeedLog_0123456789abcdef0123456789abcdef_IntegrationTests;Trusted_Connection=True;")]
    [TestCase("Server=remote-host;Database=HQSCareDb_SeedLog_0123456789abcdef0123456789abcdef_IntegrationTests;Trusted_Connection=True;")]
    [TestCase("Server=localhost,1433;Database=HQSCareDb_SeedLog_0123456789abcdef0123456789abcdef_IntegrationTests;Trusted_Connection=True;")]
    [TestCase("Server=localhost;Database=HQSCareDb_SeedLog_0123456789abcdef0123456789abcdef_IntegrationTests;Failover Partner=mirror;Trusted_Connection=True;")]
    public void AssertSafeIsolatedTestDatabase_WhenNotLocalhostOrNotThrowawayCatalog_ThrowsInvalidOperationException(string connectionString)
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => CustomWebApplicationFactory.AssertSafeIsolatedTestDatabase(connectionString));

        Assert.That(ex!.Message, Does.Contain("InitialCatalog must match 'HQSCareDb_<Purpose>_<32 hex GUID>_IntegrationTests'"));
        Assert.That(ex.Message, Does.Not.Contain(connectionString));
    }
}
