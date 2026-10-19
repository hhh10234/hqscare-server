using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Common;

[TestFixture]
public class IntegrationTestDatabaseSafetyTests
{
    [TestCase("Server=localhost;Database=HQSCareDb_IntegrationTests;Trusted_Connection=True;")]
    [TestCase("Server=localhost;Initial Catalog=HQSCareDb_IntegrationTests;Trusted_Connection=True;")]
    [TestCase("Server=localhost;Database=CustomApp_IntegrationTests;Trusted_Connection=True;")]
    public void AssertSafeIntegrationTestDatabase_WhenInitialCatalogEndsWithIntegrationTests_Passes(string connectionString)
    {
        Assert.That(() => CustomWebApplicationFactory.AssertSafeIntegrationTestDatabase(connectionString), Throws.Nothing);
    }

    [TestCase("Server=localhost;Database=HQSCareDb;Trusted_Connection=True;")]
    [TestCase("Server=localhost;Database=HQSCareDb_Dev;Trusted_Connection=True;")]
    [TestCase("Server=localhost;Database=HQSCareDb_Production;Trusted_Connection=True;")]
    [TestCase("Server=localhost;Trusted_Connection=True;")]
    public void AssertSafeIntegrationTestDatabase_WhenInitialCatalogDoesNotEndWithIntegrationTests_ThrowsInvalidOperationException(string connectionString)
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => CustomWebApplicationFactory.AssertSafeIntegrationTestDatabase(connectionString));

        Assert.That(ex!.Message, Does.Contain("_IntegrationTests"));
    }
}
