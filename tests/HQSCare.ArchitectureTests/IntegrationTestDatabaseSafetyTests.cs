using HQSCare.Api.IntegrationTests.Common;
using Microsoft.Data.SqlClient;
using NUnit.Framework;

namespace HQSCare.ArchitectureTests;

[TestFixture]
public class IntegrationTestDatabaseSafetyTests
{
    [TestCase("Server=localhost;Database=HQSCareDb_IntegrationTests;Trusted_Connection=True;")]
    [TestCase("Server=localhost;Initial Catalog=HQSCareDb_IntegrationTests;Trusted_Connection=True;")]
    [TestCase("Data Source=localhost;Initial Catalog=HQSCareDb_IntegrationTests;Trusted_Connection=True;")]
    [TestCase("server=LOCALHOST;database=hqscaredb_integrationtests;Trusted_Connection=True;")]
    [TestCase("Server=localhost\\SQLEXPRESS;Database=HQSCareDb_IntegrationTests;Trusted_Connection=True;")]
    [TestCase("Server=LOCALHOST\\sqlexpress;Database=hqscaredb_integrationtests;Trusted_Connection=True;")]
    public void AssertSafeIntegrationTestDatabase_WhenApprovedEndpointAndExactCatalog_Passes(string connectionString)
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
    [TestCase("Server=localhost\\SQLEXPRESS01;Database=HQSCareDb_IntegrationTests;Trusted_Connection=True;")]
    [TestCase("Server=localhost\\MSSQLSERVEREXPRESS;Database=HQSCareDb_IntegrationTests;Trusted_Connection=True;")]
    [TestCase("Server=localhost\\SQLEXPRESS,1433;Database=HQSCareDb_IntegrationTests;Trusted_Connection=True;")]
    [TestCase("Server=localhost\\SQLEXPRESS;Database=HQSCareDb;Trusted_Connection=True;")]
    [TestCase("Server=localhost\\SQLEXPRESS;Database=CustomApp_IntegrationTests;Trusted_Connection=True;")]
    [TestCase("Server=localhost\\SQLEXPRESS;Database=;Trusted_Connection=True;")]
    [TestCase("Server=localhost\\SQLEXPRESS;Database=HQSCareDb_IntegrationTests;Failover Partner=mirror;Trusted_Connection=True;")]
    [TestCase("Server=localhost;Database=HQSCareDb_IntegrationTests;Failover Partner=mirror;Trusted_Connection=True;")]
    [TestCase("Database=HQSCareDb_IntegrationTests;Trusted_Connection=True;")]
    public void AssertSafeIntegrationTestDatabase_WhenNotLocalhostOrNotExactCatalog_ThrowsInvalidOperationException(string connectionString)
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => CustomWebApplicationFactory.AssertSafeIntegrationTestDatabase(connectionString));

        Assert.That(ex!.Message, Does.Contain("DataSource must be exactly 'localhost' or 'localhost\\SQLEXPRESS', InitialCatalog must be exactly 'HQSCareDb_IntegrationTests', and FailoverPartner must be empty."));
        Assert.That(ex.Message, Does.Not.Contain(connectionString));
    }

    [Test]
    public void DefaultIntegrationConnectionString_WhenParsed_UsesApprovedLocalTestDatabase()
    {
        var connectionString = CustomWebApplicationFactory.DefaultIntegrationConnectionString;
        var builder = new SqlConnectionStringBuilder(connectionString);

        Assert.Multiple(() =>
        {
            Assert.That(builder.DataSource, Is.EqualTo("localhost\\SQLEXPRESS"));
            Assert.That(builder.InitialCatalog, Is.EqualTo("HQSCareDb_IntegrationTests"));
            Assert.That(builder.IntegratedSecurity, Is.True);
            Assert.That(() => CustomWebApplicationFactory.AssertSafeIntegrationTestDatabase(connectionString), Throws.Nothing);
        });
    }
}
