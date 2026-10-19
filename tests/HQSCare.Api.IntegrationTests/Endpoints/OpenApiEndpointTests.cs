using System.Net;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Endpoints;

[TestFixture]
public class OpenApiEndpointTests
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
    public async Task Get_OpenApiDocument_Returns_Ok_And_Valid_Json()
    {
        var response = await _client.GetAsync("/openapi/v1.json");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var json = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        Assert.Multiple(() =>
        {
            Assert.That(root.TryGetProperty("openapi", out var openApiProp), Is.True);
            Assert.That(openApiProp.GetString(), Does.StartWith("3."));
            Assert.That(root.TryGetProperty("info", out var infoProp), Is.True);
            Assert.That(infoProp.TryGetProperty("title", out var titleProp), Is.True);
            Assert.That(titleProp.GetString(), Does.Contain("HQSCare.Api"));

            var paths = root.GetProperty("paths");
            var meGet = paths.GetProperty("/api/account/me").GetProperty("get");
            Assert.That(meGet.TryGetProperty("security", out var meSecurity), Is.True);
            Assert.That(meSecurity.GetArrayLength(), Is.GreaterThan(0));

            var loginPost = paths.GetProperty("/api/auth/login").GetProperty("post");
            Assert.That(loginPost.TryGetProperty("security", out _), Is.False);
        });
    }

    [Test]
    public async Task Get_SwaggerUi_Returns_Ok()
    {
        var response = await _client.GetAsync("/swagger/index.html");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }
}
