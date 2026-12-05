#if !NAME_KEY_DROP
using HQSCare.Api.IntegrationTests.Common;
using Microsoft.Data.SqlClient;
using NUnit.Framework;

namespace HQSCare.ArchitectureTests;

[TestFixture]
public class IntegrationTestDatabaseSafetyTests
{
    private static readonly string ExpectedDatabaseName =
        new SqlConnectionStringBuilder(CustomWebApplicationFactory.DefaultIntegrationConnectionString).InitialCatalog;

    private static readonly string[] ApprovedConnectionStrings =
    [
        $"Server=localhost;Database={ExpectedDatabaseName};Trusted_Connection=True;",
        $"Server=localhost;Initial Catalog={ExpectedDatabaseName};Trusted_Connection=True;",
        $"Data Source=localhost;Initial Catalog={ExpectedDatabaseName};Trusted_Connection=True;",
        $"server=LOCALHOST;database={ExpectedDatabaseName.ToLowerInvariant()};Trusted_Connection=True;",
        $"Server=localhost\\SQLEXPRESS;Database={ExpectedDatabaseName};Trusted_Connection=True;",
        $"Server=LOCALHOST\\sqlexpress;Database={ExpectedDatabaseName.ToLowerInvariant()};Trusted_Connection=True;",
    ];

    private static IEnumerable<string> UnsafeConnectionStrings()
    {
        yield return "Server=localhost;Database=CustomApp_IntegrationTests;Trusted_Connection=True;";
        yield return "Server=localhost;Database=HQSCareDb;Trusted_Connection=True;";
        yield return "Server=localhost;Database=HQSCareDb_Dev;Trusted_Connection=True;";
        yield return "Server=localhost;Database=HQSCareDb_Production;Trusted_Connection=True;";
        yield return "Server=localhost;Database=HQSCareDropRuntime_IntegrationTests;Trusted_Connection=True;";
        yield return string.Equals(ExpectedDatabaseName, "HQSCareEnforceRuntime_IntegrationTests", StringComparison.OrdinalIgnoreCase)
            ? "Server=localhost;Database=HQSCareDb_IntegrationTests;Trusted_Connection=True;"
            : "Server=localhost;Database=HQSCareEnforceRuntime_IntegrationTests;Trusted_Connection=True;";
        yield return "Server=localhost;Trusted_Connection=True;";
        yield return "Server=localhost;Database=;Trusted_Connection=True;";
        yield return $"Server=127.0.0.1;Database={ExpectedDatabaseName};Trusted_Connection=True;";
        yield return $"Server=(local);Database={ExpectedDatabaseName};Trusted_Connection=True;";
        yield return $"Server=remote-host;Database={ExpectedDatabaseName};Trusted_Connection=True;";
        yield return $"Server=localhost,1433;Database={ExpectedDatabaseName};Trusted_Connection=True;";
        yield return $"Server=localhost\\SQLEXPRESS01;Database={ExpectedDatabaseName};Trusted_Connection=True;";
        yield return $"Server=localhost\\MSSQLSERVEREXPRESS;Database={ExpectedDatabaseName};Trusted_Connection=True;";
        yield return $"Server=localhost\\SQLEXPRESS,1433;Database={ExpectedDatabaseName};Trusted_Connection=True;";
        yield return "Server=localhost\\SQLEXPRESS;Database=HQSCareDb;Trusted_Connection=True;";
        yield return "Server=localhost\\SQLEXPRESS;Database=CustomApp_IntegrationTests;Trusted_Connection=True;";
        yield return "Server=localhost\\SQLEXPRESS;Database=;Trusted_Connection=True;";
        yield return $"Server=localhost\\SQLEXPRESS;Database={ExpectedDatabaseName};Failover Partner=mirror;Trusted_Connection=True;";
        yield return $"Server=localhost;Database={ExpectedDatabaseName};Failover Partner=mirror;Trusted_Connection=True;";
        yield return $"Server=localhost;Database={ExpectedDatabaseName};AttachDBFilename=C:\\temp\\hqscare-attach.mdf;Trusted_Connection=True;";
        yield return $"Server=localhost\\SQLEXPRESS;Database={ExpectedDatabaseName};AttachDBFilename=C:\\temp\\hqscare-attach.mdf;Trusted_Connection=True;";
        yield return $"Database={ExpectedDatabaseName};Trusted_Connection=True;";
    }

    [TestCaseSource(nameof(ApprovedConnectionStrings))]
    public void AssertSafeIntegrationTestDatabase_WhenApprovedEndpointAndExactCatalog_Passes(string connectionString)
    {
        Assert.That(() => CustomWebApplicationFactory.AssertSafeIntegrationTestDatabase(connectionString), Throws.Nothing);
    }

    [TestCaseSource(nameof(UnsafeConnectionStrings))]
    public void AssertSafeIntegrationTestDatabase_WhenNotLocalhostOrNotExactCatalog_ThrowsInvalidOperationException(string connectionString)
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => CustomWebApplicationFactory.AssertSafeIntegrationTestDatabase(connectionString));

        Assert.That(
            ex!.Message,
            Does.Contain($"Refusing execution: Use localhost or localhost\\SQLEXPRESS and database {ExpectedDatabaseName}, without failover or attach."));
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
            Assert.That(builder.InitialCatalog, Is.AnyOf("HQSCareDb_IntegrationTests", "HQSCareEnforceRuntime_IntegrationTests"));
            Assert.That(builder.IntegratedSecurity, Is.True);
            Assert.That(() => CustomWebApplicationFactory.AssertSafeIntegrationTestDatabase(connectionString), Throws.Nothing);
        });
    }
}
#endif
