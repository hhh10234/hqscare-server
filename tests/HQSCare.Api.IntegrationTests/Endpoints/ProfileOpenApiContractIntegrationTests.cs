using System.Net;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Endpoints;

[TestFixture]
public class ProfileOpenApiContractIntegrationTests
{
    private static readonly string[] UpdatePropertyNames = ["fullName", "phoneNumber", "rowVersion"];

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

    private static string ResolveArtifactPath([System.Runtime.CompilerServices.CallerFilePath] string sourcePath = "")
    {
        if (OperatingSystem.IsLinux() && File.Exists("/.dockerenv") && File.Exists("/test-content/openapi.json"))
        {
            return "/test-content/openapi.json";
        }

        var current = new DirectoryInfo(Path.GetDirectoryName(sourcePath)!);
        while (current is not null)
        {
            var candidate = Path.Combine(current.FullName, "src", "Api", "openapi.json");
            if (File.Exists(candidate))
            {
                return candidate;
            }

            current = current.Parent;
        }

        throw new FileNotFoundException("The profile contract artifact could not be located from the test source tree.");
    }

    private async Task<JsonDocument> GetOpenApiDocumentAsync()
    {
        var response = await _client.GetAsync("/openapi/v1.json");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var content = await response.Content.ReadAsStringAsync();
        return JsonDocument.Parse(content);
    }

    [Test]
    public async Task OpenApiContract_ProfileSchemas_MeetContractRequirements()
    {
        using var doc = await GetOpenApiDocumentAsync();
        var schemas = doc.RootElement.GetProperty("components").GetProperty("schemas");

        // 1. UpdateProfileRequest schema assertions
        Assert.That(schemas.TryGetProperty("UpdateProfileRequest", out var updateCmdSchema), Is.True);
        var cmdProps = updateCmdSchema.GetProperty("properties");

        Assert.That(cmdProps.TryGetProperty("rowVersion", out var cmdRowVersion), Is.True);
        Assert.That(cmdRowVersion.GetProperty("type").GetString(), Is.EqualTo("string"));
        Assert.That(cmdRowVersion.GetProperty("format").GetString(), Is.EqualTo("byte"));
        Assert.That(cmdProps.EnumerateObject().Select(p => p.Name), Is.EquivalentTo(UpdatePropertyNames));
        Assert.That(cmdProps.GetProperty("phoneNumber").GetProperty("type").EnumerateArray().Select(t => t.GetString()), Does.Contain("null"));

        var cmdRequired = updateCmdSchema.GetProperty("required").EnumerateArray()
            .Select(e => e.GetString()!)
            .ToHashSet();

        Assert.Multiple(() =>
        {
            Assert.That(cmdRequired, Contains.Item("fullName"));
            Assert.That(cmdRequired, Contains.Item("rowVersion"));
            Assert.That(cmdRequired, Does.Not.Contain("phoneNumber"), "phoneNumber should be conditionally required by role, not schema required.");
        });

        // 2. UserProfileResponse schema assertions
        Assert.That(schemas.TryGetProperty("UserProfileResponse", out var profileDtoSchema), Is.True);
        var dtoProps = profileDtoSchema.GetProperty("properties");

        Assert.Multiple(() =>
        {
            Assert.That(dtoProps.TryGetProperty("rowVersion", out var dtoRowVersion), Is.True);
            Assert.That(dtoRowVersion.GetProperty("type").GetString(), Is.EqualTo("string"));
            Assert.That(dtoRowVersion.GetProperty("format").GetString(), Is.EqualTo("byte"));

            Assert.That(dtoProps.TryGetProperty("mustChangePassword", out var mustChangePwd), Is.True);
            Assert.That(mustChangePwd.GetProperty("type").GetString(), Is.EqualTo("boolean"));

            Assert.That(dtoProps.TryGetProperty("orchardAddress", out var orchardAddr), Is.True);
            Assert.That(dtoProps.TryGetProperty("orchardName", out _), Is.True);
            Assert.That(dtoProps.TryGetProperty("orchardId", out _), Is.True);
        });

        foreach (var field in new[] { "mustChangePassword", "orchardId", "orchardName", "orchardAddress" })
        {
            Assert.That(dtoProps.GetProperty(field).GetProperty("readOnly").GetBoolean(), Is.True, field);
        }

        foreach (var field in new[] { "orchardId", "orchardName", "orchardAddress" })
        {
            Assert.That(dtoProps.GetProperty(field).GetProperty("type").EnumerateArray().Select(t => t.GetString()), Does.Contain("null"), field);
        }

        var dtoRequired = profileDtoSchema.GetProperty("required").EnumerateArray()
            .Select(e => e.GetString()!)
            .ToHashSet();

        Assert.Multiple(() =>
        {
            Assert.That(dtoRequired, Contains.Item("id"));
            Assert.That(dtoRequired, Contains.Item("username"));
            Assert.That(dtoRequired, Contains.Item("email"));
            Assert.That(dtoRequired, Contains.Item("fullName"));
            Assert.That(dtoRequired, Contains.Item("role"));
            Assert.That(dtoRequired, Contains.Item("rowVersion"));
        });
    }

    [Test]
    public async Task OpenApiContract_RecoveryEmailActions_RequireBoundInputsAndDescribeErrors()
    {
        using var doc = await GetOpenApiDocumentAsync();
        var schemas = doc.RootElement.GetProperty("components").GetProperty("schemas");
        (string SchemaName, string Route, string OperationId, string[] Fields)[] cases =
        [
            ("RequestRecoveryEmailChangeRequest", "/api/account/recovery-email/request", "Account_RequestRecoveryEmailChange", ["email", "rowVersion"]),
            ("ConfirmRecoveryEmailChangeRequest", "/api/account/recovery-email/confirm", "Account_ConfirmRecoveryEmailChange", ["email", "code", "rowVersion"])
        ];
        foreach (var (schemaName, route, operationId, fields) in cases)
        {
            var schema = schemas.GetProperty(schemaName);
            var properties = schema.GetProperty("properties");
            Assert.That(properties.EnumerateObject().Select(p => p.Name), Is.EquivalentTo(fields));
            Assert.That(schema.GetProperty("required").EnumerateArray().Select(p => p.GetString()), Is.EquivalentTo(fields));
            Assert.That(properties.GetProperty("email").GetProperty("format").GetString(), Is.EqualTo("email"));
            Assert.That(properties.GetProperty("email").GetProperty("maxLength").GetInt32(), Is.EqualTo(256));
            Assert.That(properties.GetProperty("rowVersion").GetProperty("format").GetString(), Is.EqualTo("byte"));
            var operation = doc.RootElement.GetProperty("paths").GetProperty(route).GetProperty("post");
            Assert.That(operation.GetProperty("operationId").GetString(), Is.EqualTo(operationId));
            var responses = operation.GetProperty("responses");
            Assert.That(responses.GetProperty("200").TryGetProperty("content", out _), Is.False);
            foreach (var status in new[] { "400", "401", "403", "404", "409", "415", "429" })
            {
                Assert.That(responses.GetProperty(status).GetProperty("content").TryGetProperty("application/problem+json", out _), Is.True, status);
            }
        }

        var code = schemas.GetProperty("ConfirmRecoveryEmailChangeRequest").GetProperty("properties").GetProperty("code");
        Assert.That(code.GetProperty("pattern").GetString(), Is.EqualTo("^[0-9]{6}$"));
        Assert.That(code.GetProperty("writeOnly").GetBoolean(), Is.True);
    }

    [Test]
    public async Task OpenApiContract_EmailVerificationActions_RequireBoundInputsAndExposeFlag()
    {
        using var doc = await GetOpenApiDocumentAsync();
        var schemas = doc.RootElement.GetProperty("components").GetProperty("schemas");
        (string SchemaName, string Route, string OperationId, string[] Fields)[] cases =
        [
            ("RequestEmailVerificationRequest", "/api/account/email-verification/request", "Account_RequestEmailVerification", ["rowVersion"]),
            ("ConfirmEmailVerificationRequest", "/api/account/email-verification/confirm", "Account_ConfirmEmailVerification", ["code", "rowVersion"])
        ];
        foreach (var (schemaName, route, operationId, fields) in cases)
        {
            var schema = schemas.GetProperty(schemaName);
            var properties = schema.GetProperty("properties");
            Assert.That(properties.EnumerateObject().Select(p => p.Name), Is.EquivalentTo(fields));
            Assert.That(schema.GetProperty("required").EnumerateArray().Select(p => p.GetString()), Is.EquivalentTo(fields));
            Assert.That(properties.GetProperty("rowVersion").GetProperty("format").GetString(), Is.EqualTo("byte"));
            var operation = doc.RootElement.GetProperty("paths").GetProperty(route).GetProperty("post");
            Assert.That(operation.GetProperty("operationId").GetString(), Is.EqualTo(operationId));
            var responses = operation.GetProperty("responses");
            Assert.That(responses.GetProperty("200").TryGetProperty("content", out _), Is.False);
            foreach (var status in new[] { "400", "401", "403", "404", "409", "415", "429" })
            {
                Assert.That(responses.GetProperty(status).GetProperty("content").TryGetProperty("application/problem+json", out _), Is.True, status);
            }
        }

        var code = schemas.GetProperty("ConfirmEmailVerificationRequest").GetProperty("properties").GetProperty("code");
        Assert.That(code.GetProperty("pattern").GetString(), Is.EqualTo("^[0-9]{6}$"));
        Assert.That(code.GetProperty("writeOnly").GetBoolean(), Is.True);
        var profile = schemas.GetProperty("UserProfileResponse");
        Assert.That(profile.GetProperty("properties").GetProperty("emailVerified").GetProperty("type").GetString(), Is.EqualTo("boolean"));
        Assert.That(profile.GetProperty("required").EnumerateArray().Select(p => p.GetString()), Does.Contain("emailVerified"));
        var owner = schemas.GetProperty("OrchardOwnerResponse");
        Assert.That(owner.GetProperty("properties").GetProperty("emailVerified").GetProperty("type").GetString(), Is.EqualTo("boolean"));
    }

    [Test]
    public async Task OpenApiContract_ProfileArtifact_MatchesRuntimeSchemasAndOperations()
    {
        using var runtime = await GetOpenApiDocumentAsync();
        var artifactPath = ResolveArtifactPath();
        using var artifact = JsonDocument.Parse(await File.ReadAllTextAsync(artifactPath));
        foreach (var schema in new[] { "UpdateProfileRequest", "UserProfileResponse", "RequestRecoveryEmailChangeRequest", "ConfirmRecoveryEmailChangeRequest" })
        {
            Assert.That(JsonElement.DeepEquals(
                runtime.RootElement.GetProperty("components").GetProperty("schemas").GetProperty(schema),
                artifact.RootElement.GetProperty("components").GetProperty("schemas").GetProperty(schema)), Is.True, schema);
        }

        foreach (var route in new[] { "/api/account/me", "/api/account/recovery-email/request", "/api/account/recovery-email/confirm" })
        {
            Assert.That(JsonElement.DeepEquals(
                runtime.RootElement.GetProperty("paths").GetProperty(route),
                artifact.RootElement.GetProperty("paths").GetProperty(route)), Is.True, route);
        }
    }

    [Test]
    public async Task OpenApiContract_AccountEndpoints_HaveCorrectStatusCodesAndProblemDetails()
    {
        using var doc = await GetOpenApiDocumentAsync();
        var paths = doc.RootElement.GetProperty("paths");

        Assert.That(paths.TryGetProperty("/api/account/me", out var accountMePath), Is.True);

        // GET /api/account/me
        Assert.That(accountMePath.TryGetProperty("get", out var getOp), Is.True);
        var getResponses = getOp.GetProperty("responses");
        Assert.Multiple(() =>
        {
            Assert.That(getResponses.TryGetProperty("200", out _), Is.True);
            Assert.That(getResponses.TryGetProperty("401", out var r401), Is.True);
            Assert.That(r401.GetProperty("content").TryGetProperty("application/problem+json", out _), Is.True);
            Assert.That(getResponses.GetProperty("404").GetProperty("content").TryGetProperty("application/problem+json", out _), Is.True);
        });

        // PUT /api/account/me
        Assert.That(accountMePath.TryGetProperty("put", out var putOp), Is.True);
        var putResponses = putOp.GetProperty("responses");
        Assert.Multiple(() =>
        {
            Assert.That(putResponses.TryGetProperty("200", out var success), Is.True);
            Assert.That(success.TryGetProperty("content", out _), Is.False);
            Assert.That(putResponses.GetProperty("404").GetProperty("content").TryGetProperty("application/problem+json", out _), Is.True);

            Assert.That(putResponses.TryGetProperty("400", out var r400), Is.True);
            Assert.That(r400.GetProperty("content").TryGetProperty("application/problem+json", out _), Is.True);

            Assert.That(putResponses.TryGetProperty("401", out var r401), Is.True);
            Assert.That(r401.GetProperty("content").TryGetProperty("application/problem+json", out _), Is.True);

            Assert.That(putResponses.TryGetProperty("403", out var r403), Is.True, "PUT /api/account/me must declare 403 Forbidden for password change gate.");
            Assert.That(r403.GetProperty("content").TryGetProperty("application/problem+json", out _), Is.True);

            Assert.That(putResponses.TryGetProperty("409", out var r409), Is.True, "PUT /api/account/me must declare 409 Conflict for RowVersion concurrency.");
            Assert.That(r409.GetProperty("content").TryGetProperty("application/problem+json", out _), Is.True);
        });
    }
}
