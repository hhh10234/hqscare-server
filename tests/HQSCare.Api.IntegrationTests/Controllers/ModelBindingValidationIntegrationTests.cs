using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public class ModelBindingValidationIntegrationTests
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
    public async Task Body_WithInvalidType_ReturnsInvalidInputTypeErrorCodeAndNormalizedPathAndFixedMessage()
    {
        // Case 1: Body JSON has invalid type (identifier is array instead of string)
        using var content = new StringContent(
            """{"identifier": [1, 2], "password": "ValidPassword123!"}""",
            Encoding.UTF8,
            "application/json");

        var response = await _client.PostAsync("/api/auth/login", content);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        var body = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;

        Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ValidationFailed"));

        var errors = root.GetProperty("errors");
        Assert.That(errors.TryGetProperty("identifier", out var identifierErrors), Is.True, "errors must have 'identifier' key");
        Assert.That(errors.TryGetProperty("command", out _), Is.False, "errors must not contain redundant 'command' parameter key");

        var validationErrors = root.GetProperty("validationErrors").EnumerateArray().ToList();
        Assert.That(validationErrors.Any(e => e.GetProperty("field").GetString() == "command"), Is.False, "validationErrors must not contain 'command'");

        var identifierItem = validationErrors.FirstOrDefault(e => e.GetProperty("field").GetString() == "identifier");
        Assert.That(identifierItem.ValueKind, Is.Not.EqualTo(JsonValueKind.Undefined), "Must have validation error for 'identifier'");
        Assert.That(identifierItem.GetProperty("code").GetString(), Is.EqualTo("Common.InvalidInputType"));
        Assert.That(identifierItem.GetProperty("message").GetString(), Is.EqualTo("The value has an invalid type."));
    }

    [Test]
    public async Task Body_WithPascalCaseKeyAndInvalidType_ReturnsCamelCasedField()
    {
        // Case 2: Body JSON sent with PascalCase key and invalid type
        using var content = new StringContent(
            """{"Identifier": [1, 2], "Password": "ValidPassword123!"}""",
            Encoding.UTF8,
            "application/json");

        var response = await _client.PostAsync("/api/auth/login", content);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        var body = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;

        Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ValidationFailed"));

        var errors = root.GetProperty("errors");
        Assert.That(errors.TryGetProperty("identifier", out _), Is.True, "errors must have camelCase 'identifier' key");
        Assert.That(errors.TryGetProperty("Identifier", out _), Is.False, "errors must not have PascalCase 'Identifier' key");
        Assert.That(errors.TryGetProperty("$.Identifier", out _), Is.False, "errors must not have raw JSON path '$.Identifier'");

        var validationErrors = root.GetProperty("validationErrors").EnumerateArray().ToList();
        var identifierItem = validationErrors.FirstOrDefault(e => e.GetProperty("field").GetString() == "identifier");
        Assert.That(identifierItem.ValueKind, Is.Not.EqualTo(JsonValueKind.Undefined), "validationErrors must have normalized 'identifier' field");
        Assert.That(identifierItem.GetProperty("code").GetString(), Is.EqualTo("Common.InvalidInputType"));
        Assert.That(identifierItem.GetProperty("message").GetString(), Is.EqualTo("The value has an invalid type."));
    }

    [Test]
    public async Task Body_WithMalformedJson_ReturnsInvalidJsonFormatAndEmptyField()
    {
        // Case 3: Syntax error JSON
        using var content = new StringContent(
            """{ invalid_json }""",
            Encoding.UTF8,
            "application/json");

        var response = await _client.PostAsync("/api/auth/login", content);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        var body = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;

        Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ValidationFailed"));

        var errors = root.GetProperty("errors");
        Assert.That(errors.TryGetProperty("", out _), Is.True, "errors must have empty string key for root body syntax error");
        Assert.That(errors.TryGetProperty("command", out _), Is.False, "errors must not have 'command' key");

        var validationErrors = root.GetProperty("validationErrors").EnumerateArray().ToList();
        Assert.That(validationErrors, Has.Count.EqualTo(1));
        var item = validationErrors[0];
        Assert.That(item.GetProperty("field").GetString(), Is.EqualTo(string.Empty));
        Assert.That(item.GetProperty("code").GetString(), Is.EqualTo("Common.InvalidJsonFormat"));
        Assert.That(item.GetProperty("message").GetString(), Does.Not.Contain("HQSCare"));
    }

    [Test]
    public async Task Body_WhenEmpty_ReturnsInvalidInputAndEmptyField()
    {
        // Case 4: Empty body
        using var content = new StringContent(
            string.Empty,
            Encoding.UTF8,
            "application/json");

        var response = await _client.PostAsync("/api/auth/login", content);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        var body = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;

        Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ValidationFailed"));

        var errors = root.GetProperty("errors");
        Assert.That(errors.TryGetProperty("", out _), Is.True, "errors must have empty string key for missing body");

        var validationErrors = root.GetProperty("validationErrors").EnumerateArray().ToList();
        var item = validationErrors.FirstOrDefault(e => e.GetProperty("field").GetString() == string.Empty);
        Assert.That(item.ValueKind, Is.Not.EqualTo(JsonValueKind.Undefined), "Must have item with empty field");
        Assert.That(item.GetProperty("code").GetString(), Is.EqualTo("Common.InvalidInput"));
    }

    [Test]
    public async Task Body_WhenJsonNull_ReturnsInvalidInputAndEmptyField()
    {
        // Case 5: JSON null
        using var content = new StringContent(
            "null",
            Encoding.UTF8,
            "application/json");

        var response = await _client.PostAsync("/api/auth/login", content);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        var body = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;

        Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ValidationFailed"));

        var errors = root.GetProperty("errors");
        Assert.That(errors.TryGetProperty("", out _), Is.True, "errors must map sole parameter error to empty string key");
        Assert.That(errors.TryGetProperty("command", out _), Is.False, "errors must not expose 'command' key");

        var validationErrors = root.GetProperty("validationErrors").EnumerateArray().ToList();
        Assert.That(validationErrors, Has.Count.EqualTo(1));
        var item = validationErrors[0];
        Assert.That(item.GetProperty("field").GetString(), Is.EqualTo(string.Empty));
        Assert.That(item.GetProperty("code").GetString(), Is.EqualTo("Common.InvalidInput"));
    }

    [Test]
    public async Task Query_WithInvalidType_ReturnsInvalidInputTypeAndNormalizedPath()
    {
        // Case 6: Query parameter with invalid type
        var adminToken = await _client.GetAdminTokenAsync(_factory);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var response = await _client.GetAsync("/api/orchard-owners?pageNumber=not_a_number");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        var body = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;

        Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ValidationFailed"));

        var errors = root.GetProperty("errors");
        Assert.That(errors.TryGetProperty("pageNumber", out _), Is.True, "errors must have 'pageNumber' key");

        var validationErrors = root.GetProperty("validationErrors").EnumerateArray().ToList();
        var item = validationErrors.FirstOrDefault(e => e.GetProperty("field").GetString() == "pageNumber");
        Assert.That(item.ValueKind, Is.Not.EqualTo(JsonValueKind.Undefined), "Must have item with 'pageNumber' field");
        Assert.That(item.GetProperty("code").GetString(), Is.EqualTo("Common.InvalidInputType"));
        Assert.That(item.GetProperty("message").GetString(), Is.EqualTo("The value has an invalid type."));
    }

    [Test]
    public async Task Query_WhenValueIsEmpty_ReturnsInvalidInputAndNormalizedPath()
    {
        // Case 6b (ADR-016 §4 "Còn lại"): Query parameter with empty value (?pageNumber=)
        var adminToken = await _client.GetAdminTokenAsync(_factory);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var response = await _client.GetAsync("/api/orchard-owners?pageNumber=");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        var body = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;

        Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ValidationFailed"));

        var errors = root.GetProperty("errors");
        Assert.That(errors.TryGetProperty("pageNumber", out _), Is.True, "errors must have 'pageNumber' key");

        var validationErrors = root.GetProperty("validationErrors").EnumerateArray().ToList();
        var item = validationErrors.FirstOrDefault(e => e.GetProperty("field").GetString() == "pageNumber");
        Assert.That(item.ValueKind, Is.Not.EqualTo(JsonValueKind.Undefined), "Must have item with 'pageNumber' field");
        Assert.That(item.GetProperty("code").GetString(), Is.EqualTo("Common.InvalidInput"));
        Assert.That(item.GetProperty("message").GetString(), Is.EqualTo("The value '' is invalid."));
    }

    [Test]
    public async Task Body_WhenMissingRequiredProperty_ReturnsValidatorErrorCodeAndNormalizedPath()
    {
        // Case 7 (ADR-016 §4 "Sửa đổi 2026-10-01"): Body JSON missing a required property ("identifier" missing, "password" provided)
        // FluentValidation is the sole source of "Required" validation: returns 3-segment User.Identifier.Required
        using var content = new StringContent(
            """{"password": "ValidPassword123!"}""",
            Encoding.UTF8,
            "application/json");

        var response = await _client.PostAsync("/api/auth/login", content);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        var body = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;

        Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ValidationFailed"));

        var errors = root.GetProperty("errors");
        Assert.That(errors.TryGetProperty("identifier", out _), Is.True, "errors must have 'identifier' key");
        Assert.That(errors.TryGetProperty("command", out _), Is.False, "errors must not contain 'command' key");

        var validationErrors = root.GetProperty("validationErrors").EnumerateArray().ToList();
        Assert.That(validationErrors.Any(e => e.GetProperty("field").GetString() == "command"), Is.False, "validationErrors must not contain 'command'");

        var identifierItem = validationErrors.FirstOrDefault(e => e.GetProperty("field").GetString() == "identifier");
        Assert.That(identifierItem.ValueKind, Is.Not.EqualTo(JsonValueKind.Undefined), "Must have validation error for 'identifier'");
        Assert.That(identifierItem.GetProperty("code").GetString(), Is.EqualTo("User.Identifier.Required"));
        Assert.That(identifierItem.GetProperty("message").GetString(), Is.EqualTo("Identifier is required."));
    }
}
