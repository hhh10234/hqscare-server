using System.Net;
using System.Net.Http.Json;
using HQSCare.Api.IntegrationTests.Common;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Pipeline;

[TestFixture]
public class CorsIntegrationTests
{
    [Test]
    public async Task RateLimitedRequest_WithValidOrigin_ExposesRetryAfterAndAllowsCredentials()
    {
        using var factory = new CustomWebApplicationFactory(permitLimit: 1);
        using var client = factory.CreateClient();

        const string origin = "http://localhost:4200";
        var payload = new { Email = "cors_test@hqscare.com", Password = "SomePassword123!" };

        using var request1 = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = JsonContent.Create(payload)
        };
        request1.Headers.Add("Origin", origin);

        var response1 = await client.SendAsync(request1);
        Assert.That(response1.StatusCode, Is.Not.EqualTo(HttpStatusCode.TooManyRequests));

        using var request2 = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = JsonContent.Create(payload)
        };
        request2.Headers.Add("Origin", origin);

        var response2 = await client.SendAsync(request2);

        Assert.Multiple(() =>
        {
            Assert.That(response2.StatusCode, Is.EqualTo(HttpStatusCode.TooManyRequests));
            Assert.That(response2.Headers.RetryAfter, Is.Not.Null, "Retry-After header must be present on 429");

            Assert.That(response2.Headers.Contains("Access-Control-Allow-Origin"), Is.True, "Access-Control-Allow-Origin must be present");
            Assert.That(response2.Headers.GetValues("Access-Control-Allow-Origin").FirstOrDefault(), Is.EqualTo(origin));

            Assert.That(response2.Headers.Contains("Access-Control-Allow-Credentials"), Is.True, "Access-Control-Allow-Credentials must be present");
            Assert.That(response2.Headers.GetValues("Access-Control-Allow-Credentials").FirstOrDefault(), Is.EqualTo("true"));

            Assert.That(response2.Headers.Contains("Access-Control-Expose-Headers"), Is.True, "Access-Control-Expose-Headers must be present");
            var exposedHeaders = response2.Headers.GetValues("Access-Control-Expose-Headers").FirstOrDefault() ?? string.Empty;
            Assert.That(exposedHeaders, Does.Contain("Retry-After"), "Access-Control-Expose-Headers must contain Retry-After");
        });
    }
}
