using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using HQSCare.Api.IntegrationTests.Common;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Pipeline;

[TestFixture]
public class FrameworkErrorHandlingIntegrationTests
{
    private static readonly Regex _hex32Regex = new("^[0-9a-f]{32}$", RegexOptions.Compiled);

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

    [TestCase(null)]
    [TestCase("text/plain")]
    [TestCase("text/html")]
    [TestCase("application/json")]
    [TestCase("application/problem+json")]
    public async Task NonExistentRoute_Returns404ProblemDetailsWithEndpointNotFoundCodeAndTraceId(string? acceptHeader)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/nonexistent-route-for-testing-404");
        if (acceptHeader != null)
        {
            request.Headers.TryAddWithoutValidation("Accept", acceptHeader);
        }

        var response = await _client.SendAsync(request);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));

        var body = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;

        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("status").GetInt32(), Is.EqualTo(404));
            Assert.That(root.GetProperty("type").GetString(), Is.EqualTo("https://datatracker.ietf.org/doc/html/rfc9457"));
            Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo("Common.EndpointNotFound"));
            Assert.That(root.TryGetProperty("traceId", out var traceIdProp), Is.True);
            Assert.That(_hex32Regex.IsMatch(traceIdProp.GetString() ?? string.Empty), Is.True, $"traceId must be 32 hex chars, but was: '{traceIdProp.GetString()}'");
        });
    }

    [TestCase(null)]
    [TestCase("text/plain")]
    [TestCase("text/html")]
    [TestCase("application/json")]
    [TestCase("application/problem+json")]
    public async Task MethodNotAllowed_Returns405ProblemDetailsWithMethodNotAllowedCodeAndTraceId(string? acceptHeader)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, "/api/auth/login");
        if (acceptHeader != null)
        {
            request.Headers.TryAddWithoutValidation("Accept", acceptHeader);
        }

        var response = await _client.SendAsync(request);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.MethodNotAllowed));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));

        var body = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;

        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("status").GetInt32(), Is.EqualTo(405));
            Assert.That(root.GetProperty("type").GetString(), Is.EqualTo("https://datatracker.ietf.org/doc/html/rfc9457"));
            Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo("Common.MethodNotAllowed"));
            Assert.That(root.TryGetProperty("traceId", out var traceIdProp), Is.True);
            Assert.That(_hex32Regex.IsMatch(traceIdProp.GetString() ?? string.Empty), Is.True, $"traceId must be 32 hex chars, but was: '{traceIdProp.GetString()}'");
        });
    }

    [TestCase(null)]
    [TestCase("text/plain")]
    [TestCase("text/html")]
    [TestCase("application/json")]
    [TestCase("application/problem+json")]
    public async Task UnsupportedMediaType_Returns415ProblemDetailsWithUnsupportedMediaTypeCodeAndTraceId(string? acceptHeader)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login");
        request.Content = new StringContent("{}", Encoding.UTF8, "text/plain");
        if (acceptHeader != null)
        {
            request.Headers.TryAddWithoutValidation("Accept", acceptHeader);
        }

        var response = await _client.SendAsync(request);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.UnsupportedMediaType));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));

        var body = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;

        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("status").GetInt32(), Is.EqualTo(415));
            Assert.That(root.GetProperty("type").GetString(), Is.EqualTo("https://datatracker.ietf.org/doc/html/rfc9457"));
            Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo("Common.UnsupportedMediaType"));
            Assert.That(root.TryGetProperty("traceId", out var traceIdProp), Is.True);
            Assert.That(_hex32Regex.IsMatch(traceIdProp.GetString() ?? string.Empty), Is.True, $"traceId must be 32 hex chars, but was: '{traceIdProp.GetString()}'");
        });
    }
}
