using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Diagnostics;

[TestFixture]
public class TraceIdIntegrationTests
{
    private CustomWebApplicationFactory _factory = null!;
    private HttpClient _client = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        _factory = new CustomWebApplicationFactory();
    }

    [SetUp]
    public void SetUp()
    {
        _client = _factory.CreateClient();
    }

    [TearDown]
    public void TearDown()
    {
        _client.Dispose();
    }

    [OneTimeTearDown]
    public void OneTimeTearDown()
    {
        _factory.Dispose();
    }

    [Test]
    public async Task TraceId_WhenBusinessError_ReturnsExpected32HexTraceId()
    {
        var expectedTraceId = "4bf92f3577b34da6a3ce929d0e0e4736";
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = JsonContent.Create(new { Email = "nonexistent@hqscare.com", Password = "WrongPassword123!" })
        };
        request.Headers.Add("traceparent", $"00-{expectedTraceId}-00f067aa0ba902b7-01");

        var response = await _client.SendAsync(request);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        var doc = await response.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.That(doc, Is.Not.Null);
        var traceId = doc!.RootElement.GetProperty("traceId").GetString();
        Assert.That(traceId, Is.EqualTo(expectedTraceId));
    }

    [Test]
    public async Task TraceId_WhenUnauthenticated_ReturnsExpected32HexTraceId()
    {
        var expectedTraceId = "5cf92f3577b34da6a3ce929d0e0e4737";
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/account/me");
        request.Headers.Add("traceparent", $"00-{expectedTraceId}-00f067aa0ba902b7-01");

        var response = await _client.SendAsync(request);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        var doc = await response.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.That(doc, Is.Not.Null);
        var traceId = doc!.RootElement.GetProperty("traceId").GetString();
        Assert.That(traceId, Is.EqualTo(expectedTraceId));
    }

    [Test]
    public async Task TraceId_WhenMalformedJson_ReturnsExpected32HexTraceId()
    {
        var expectedTraceId = "6df92f3577b34da6a3ce929d0e0e4738";
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = new StringContent("{ invalid json syntax", Encoding.UTF8, "application/json")
        };
        request.Headers.Add("traceparent", $"00-{expectedTraceId}-00f067aa0ba902b7-01");

        var response = await _client.SendAsync(request);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        var doc = await response.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.That(doc, Is.Not.Null);
        var traceId = doc!.RootElement.GetProperty("traceId").GetString();
        Assert.That(traceId, Is.EqualTo(expectedTraceId));
    }

    [Test]
    public async Task TraceId_WhenRateLimitExceeded_ReturnsExpected32HexTraceId()
    {
        var expectedTraceId = "7ef92f3577b34da6a3ce929d0e0e4739";
        using var limitedFactory = new CustomWebApplicationFactory(permitLimit: 1);
        using var client = limitedFactory.CreateClient();

        var payload = new { Email = "ratelimit_trace@hqscare.com", Password = "SomePassword123!" };

        // 1st request uses the 1 available permit
        var res1 = await client.PostAsJsonAsync("/api/auth/login", payload);
        Assert.That(res1.StatusCode, Is.Not.EqualTo(HttpStatusCode.TooManyRequests));

        // 2nd request exceeds limit -> 429
        using var request2 = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = JsonContent.Create(payload)
        };
        request2.Headers.Add("traceparent", $"00-{expectedTraceId}-00f067aa0ba902b7-01");

        var res2 = await client.SendAsync(request2);

        Assert.That(res2.StatusCode, Is.EqualTo(HttpStatusCode.TooManyRequests));
        var doc = await res2.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.That(doc, Is.Not.Null);
        var traceId = doc!.RootElement.GetProperty("traceId").GetString();
        Assert.That(traceId, Is.EqualTo(expectedTraceId));
    }
}
