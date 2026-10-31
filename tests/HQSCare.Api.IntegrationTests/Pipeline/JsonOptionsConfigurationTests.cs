using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using HQSCare.Api.IntegrationTests.Common;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Pipeline;

[ApiController]
[Route("api/test-integer-body")]
public sealed class TestIntegerBodyController : ControllerBase
{
    public sealed record IntegerPayload(int N);

    [HttpPost]
    public IActionResult Post([FromBody] IntegerPayload payload)
    {
        return Ok(new { value = payload.N });
    }
}

[TestFixture]
public class JsonOptionsConfigurationTests
{
    private sealed class IntegerTestWebApplicationFactory : CustomWebApplicationFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureServices(services =>
            {
                services.AddControllers()
                    .AddApplicationPart(typeof(TestIntegerBodyController).Assembly);
            });
        }
    }

    private CustomWebApplicationFactory _factory = null!;
    private IntegerTestWebApplicationFactory _integerFactory = null!;
    private HttpClient _integerClient = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        _factory = new CustomWebApplicationFactory();
        _integerFactory = new IntegerTestWebApplicationFactory();
    }

    [SetUp]
    public void SetUp()
    {
        _integerClient = _integerFactory.CreateClient();
    }

    [TearDown]
    public void TearDown()
    {
        _integerClient.Dispose();
    }

    [OneTimeTearDown]
    public void OneTimeTearDown()
    {
        _factory.Dispose();
        _integerFactory.Dispose();
    }

    private sealed record TestNumberRecord(int N);

    [Test]
    public void JsonOptions_MvcAndHttpJson_ShouldHaveIdenticalStrictConfiguration()
    {
        var mvcOptions = _factory.Services.GetRequiredService<IOptions<Microsoft.AspNetCore.Mvc.JsonOptions>>().Value;
        var httpJsonOptions = _factory.Services.GetRequiredService<IOptions<Microsoft.AspNetCore.Http.Json.JsonOptions>>().Value;

        Assert.Multiple(() =>
        {
            Assert.That(mvcOptions.JsonSerializerOptions.NumberHandling, Is.EqualTo(JsonNumberHandling.Strict), "MVC JsonOptions must have NumberHandling = Strict");
            Assert.That(httpJsonOptions.SerializerOptions.NumberHandling, Is.EqualTo(JsonNumberHandling.Strict), "Http.Json JsonOptions must have NumberHandling = Strict");

            Assert.That(mvcOptions.JsonSerializerOptions.PropertyNamingPolicy, Is.EqualTo(JsonNamingPolicy.CamelCase), "MVC JsonOptions must use CamelCase");
            Assert.That(httpJsonOptions.SerializerOptions.PropertyNamingPolicy, Is.EqualTo(JsonNamingPolicy.CamelCase), "Http.Json JsonOptions must use CamelCase");

            Assert.That(mvcOptions.JsonSerializerOptions.Converters.Any(c => c is JsonStringEnumConverter), Is.True, "MVC JsonOptions must contain JsonStringEnumConverter");
            Assert.That(httpJsonOptions.SerializerOptions.Converters.Any(c => c is JsonStringEnumConverter), Is.True, "Http.Json JsonOptions must contain JsonStringEnumConverter");
        });
    }

    [Test]
    public void MvcJsonOptions_DeserializingStringIntoInteger_ThrowsJsonException()
    {
        var mvcOptions = _factory.Services.GetRequiredService<IOptions<Microsoft.AspNetCore.Mvc.JsonOptions>>().Value;

        Assert.Throws<JsonException>(() =>
        {
            JsonSerializer.Deserialize<TestNumberRecord>("{\"n\":\"1\"}", mvcOptions.JsonSerializerOptions);
        });
    }

    [Test]
    public async Task TestEndpoint_WithIntBody_RejectsStringNumberWithInvalidInputType()
    {
        using var content = new StringContent(
            "{\"n\":\"1\"}",
            Encoding.UTF8,
            "application/json");

        var response = await _integerClient.PostAsync("/api/test-integer-body", content);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        var body = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;

        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("status").GetInt32(), Is.EqualTo(400));
            Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ValidationFailed"));

            Assert.That(root.TryGetProperty("validationErrors", out var valErrors), Is.True);
            var item = valErrors.EnumerateArray().FirstOrDefault(e => e.GetProperty("field").GetString() == "n");
            Assert.That(item.ValueKind, Is.Not.EqualTo(JsonValueKind.Undefined), "Must contain validation error for field 'n'");
            Assert.That(item.GetProperty("code").GetString(), Is.EqualTo("Common.InvalidInputType"));
            Assert.That(item.GetProperty("message").GetString(), Is.EqualTo("The value has an invalid type."));
        });
    }

    private static readonly Regex _hex32Regex = new("^[0-9a-f]{32}$", RegexOptions.Compiled);

    [Test]
    public void CustomizeProblemDetails_FallbackAndPreserveBehavior()
    {
        var options = _factory.Services.GetRequiredService<IOptions<ProblemDetailsOptions>>().Value;
        Assert.That(options.CustomizeProblemDetails, Is.Not.Null);

        using var activity = new Activity("test-trace").Start();
        var httpContext = new DefaultHttpContext();

        // 1. 4xx other than 404/405/415 without errorCode -> Common.InvalidInput
        var pd422 = new ProblemDetails { Status = StatusCodes.Status422UnprocessableEntity };
        var ctx422 = new ProblemDetailsContext { HttpContext = httpContext, ProblemDetails = pd422 };
        options.CustomizeProblemDetails!(ctx422);
        Assert.That(pd422.Extensions["errorCode"], Is.EqualTo("Common.InvalidInput"));

        // 2. 5xx without errorCode -> Common.UnexpectedError
        var pd500 = new ProblemDetails { Status = StatusCodes.Status500InternalServerError };
        var ctx500 = new ProblemDetailsContext { HttpContext = httpContext, ProblemDetails = pd500 };
        options.CustomizeProblemDetails!(ctx500);
        Assert.That(pd500.Extensions["errorCode"], Is.EqualTo("Common.UnexpectedError"));

        var pd503 = new ProblemDetails { Status = StatusCodes.Status503ServiceUnavailable };
        var ctx503 = new ProblemDetailsContext { HttpContext = httpContext, ProblemDetails = pd503 };
        options.CustomizeProblemDetails!(ctx503);
        Assert.That(pd503.Extensions["errorCode"], Is.EqualTo("Common.UnexpectedError"));

        // 3. Existing errorCode is preserved
        var pdPreserved = new ProblemDetails
        {
            Status = StatusCodes.Status400BadRequest,
            Extensions = { ["errorCode"] = "Custom.BusinessError" }
        };
        var ctxPreserved = new ProblemDetailsContext { HttpContext = httpContext, ProblemDetails = pdPreserved };
        options.CustomizeProblemDetails!(ctxPreserved);
        Assert.That(pdPreserved.Extensions["errorCode"], Is.EqualTo("Custom.BusinessError"));

        // 4. traceId is always assigned as 32 hex chars
        Assert.That(pd422.Extensions.TryGetValue("traceId", out var traceId), Is.True);
        Assert.That(_hex32Regex.IsMatch(traceId?.ToString() ?? string.Empty), Is.True);
    }

    [Test]
    public async Task TestEndpoint_WithIntBody_AcceptsJsonNumberWithSuccess()
    {
        using var content = new StringContent(
            "{\"n\":1}",
            Encoding.UTF8,
            "application/json");

        var response = await _integerClient.PostAsync("/api/test-integer-body", content);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }
}
