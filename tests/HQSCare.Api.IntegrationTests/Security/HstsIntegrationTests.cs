using HQSCare.Api.IntegrationTests.Common;
using Microsoft.AspNetCore.Mvc.Testing;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Security;

[TestFixture]
public class HstsIntegrationTests
{
    [Test]
    public async Task Hsts_WhenStagingEnvironmentAndHttpsNonLocalhost_EmitsStrictTransportSecurityHeaderWithMaxAge30Days()
    {
        // Arrange: Factory configured for non-Development ("Staging" environment, avoids Production file logging)
        using var stagingFactory = new CustomWebApplicationFactory(environment: "Staging");
        using var client = stagingFactory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://api.hqscare.com")
        });

        // Act: HTTPS request to a non-localhost host
        var response = await client.GetAsync("/openapi/v1.json");

        // Assert: Header Strict-Transport-Security is present with max-age=2592000 (30 days)
        Assert.Multiple(() =>
        {
            Assert.That(response.Headers.Contains("Strict-Transport-Security"), Is.True,
                "Strict-Transport-Security header must be emitted for HTTPS non-localhost requests in non-Development environment.");

            var hstsHeader = response.Headers.GetValues("Strict-Transport-Security").FirstOrDefault();
            Assert.That(hstsHeader, Is.EqualTo("max-age=2592000"),
                "Strict-Transport-Security header must have max-age=2592000 (30 days) without preload or includeSubDomains.");
        });
    }

    [Test]
    public async Task Hsts_WhenDevelopmentEnvironment_DoesNotEmitStrictTransportSecurityHeader()
    {
        // Arrange: Factory configured for default "Development" environment
        using var devFactory = new CustomWebApplicationFactory(environment: "Development");
        using var client = devFactory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://api.hqscare.com")
        });

        // Act
        var response = await client.GetAsync("/openapi/v1.json");

        // Assert
        Assert.That(response.Headers.Contains("Strict-Transport-Security"), Is.False,
            "Strict-Transport-Security header must NOT be emitted in Development environment.");
    }

    [Test]
    public async Task Hsts_WhenStagingEnvironmentAndHttp_DoesNotEmitStrictTransportSecurityHeader()
    {
        // Arrange: Factory configured for "Staging" environment but request is over HTTP (Đối chứng)
        using var stagingFactory = new CustomWebApplicationFactory(environment: "Staging");
        using var client = stagingFactory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("http://api.hqscare.com")
        });

        // Act: HTTP request
        var response = await client.GetAsync("/openapi/v1.json");

        // Assert
        Assert.That(response.Headers.Contains("Strict-Transport-Security"), Is.False,
            "Strict-Transport-Security header must NOT be emitted over HTTP requests even in non-Development environment.");
    }
}
