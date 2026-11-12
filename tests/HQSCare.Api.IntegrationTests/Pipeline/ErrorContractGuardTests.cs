using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Pipeline;

[TestFixture]
public class ErrorContractGuardTests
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

    private static void AssertProblemDetailsStructure(JsonElement root, int expectedStatus, string expectedErrorCode)
    {
        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("status").GetInt32(), Is.EqualTo(expectedStatus));
            Assert.That(root.GetProperty("type").GetString(), Is.EqualTo("https://datatracker.ietf.org/doc/html/rfc9457"));
            Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo(expectedErrorCode));
            Assert.That(root.TryGetProperty("traceId", out var traceIdProp), Is.True);
            Assert.That(_hex32Regex.IsMatch(traceIdProp.GetString() ?? string.Empty), Is.True, $"traceId '{traceIdProp.GetString()}' must be 32 hex chars");
        });
    }

    [TestCase(null)]
    [TestCase("text/plain")]
    [TestCase("text/html")]
    [TestCase("application/json")]
    [TestCase("application/problem+json")]
    public async Task ModelBinding_MalformedJson_ReturnsProblemDetailsWithErrorCodeAndTraceId(string? acceptHeader)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = new StringContent("{ invalid_json }", Encoding.UTF8, "application/json")
        };
        if (acceptHeader != null)
        {
            request.Headers.TryAddWithoutValidation("Accept", acceptHeader);
        }

        var response = await _client.SendAsync(request);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));

        var body = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;

        AssertProblemDetailsStructure(root, 400, "Common.ValidationFailed");
        Assert.That(root.TryGetProperty("validationErrors", out var valErrors), Is.True);
        Assert.That(valErrors.EnumerateArray().Any(e => e.GetProperty("code").GetString() == "Common.InvalidJsonFormat"), Is.True);
    }

    [TestCase(null)]
    [TestCase("text/plain")]
    [TestCase("text/html")]
    [TestCase("application/json")]
    [TestCase("application/problem+json")]
    public async Task Validation_InvalidFields_ReturnsProblemDetailsWithErrorCodeAndTraceId(string? acceptHeader)
    {
        var invalidPayload = new
        {
            Identifier = "ab",
            Password = "short"
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = JsonContent.Create(invalidPayload)
        };
        if (acceptHeader != null)
        {
            request.Headers.TryAddWithoutValidation("Accept", acceptHeader);
        }

        var response = await _client.SendAsync(request);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));

        var body = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;

        AssertProblemDetailsStructure(root, 400, "Common.ValidationFailed");
        Assert.That(root.TryGetProperty("validationErrors", out var valErrors), Is.True);
        Assert.That(valErrors.GetArrayLength(), Is.GreaterThan(0));
    }

    [TestCase(null)]
    [TestCase("text/plain")]
    [TestCase("text/html")]
    [TestCase("application/json")]
    [TestCase("application/problem+json")]
    public async Task Result_Unauthorized_ReturnsProblemDetailsWithErrorCodeAndTraceId(string? acceptHeader)
    {
        var wrongCredentials = new
        {
            Identifier = $"unauth_{Guid.NewGuid():N}"[..15],
            Password = "WrongPassword123!"
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = JsonContent.Create(wrongCredentials)
        };
        if (acceptHeader != null)
        {
            request.Headers.TryAddWithoutValidation("Accept", acceptHeader);
        }

        var response = await _client.SendAsync(request);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));

        var body = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;

        AssertProblemDetailsStructure(root, 401, "User.InvalidCredentials");
    }

    [TestCase(null)]
    [TestCase("text/plain")]
    [TestCase("text/html")]
    [TestCase("application/json")]
    [TestCase("application/problem+json")]
    public async Task Middleware_MissingToken_ReturnsProblemDetailsWithErrorCodeAndTraceId(string? acceptHeader)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/account/me");
        if (acceptHeader != null)
        {
            request.Headers.TryAddWithoutValidation("Accept", acceptHeader);
        }

        var response = await _client.SendAsync(request);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));

        var body = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;

        AssertProblemDetailsStructure(root, 401, "Auth.Unauthorized");
    }

    [TestCase(null)]
    [TestCase("text/plain")]
    [TestCase("text/html")]
    [TestCase("application/json")]
    [TestCase("application/problem+json")]
    public async Task Middleware_ForbiddenRole_ReturnsProblemDetailsWithErrorCodeAndTraceId(string? acceptHeader)
    {
        var (normalToken, _, _, _) = await _client.CreateAndLoginCustomerAsync(_factory);

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/orchard-owners");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", normalToken);
        if (acceptHeader != null)
        {
            request.Headers.TryAddWithoutValidation("Accept", acceptHeader);
        }

        var response = await _client.SendAsync(request);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));

        var body = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;

        AssertProblemDetailsStructure(root, 403, "Auth.Forbidden");
    }

    [TestCase(null)]
    [TestCase("text/plain")]
    [TestCase("text/html")]
    [TestCase("application/json")]
    [TestCase("application/problem+json")]
    public async Task Result_NotFound_ReturnsProblemDetailsWithErrorCodeAndTraceId(string? acceptHeader)
    {
        var adminToken = await _client.GetAdminTokenAsync(_factory);

        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/orchard-owners/{Guid.NewGuid()}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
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

        AssertProblemDetailsStructure(root, 404, "User.NotFound");
    }

    [TestCase(null)]
    [TestCase("text/plain")]
    [TestCase("text/html")]
    [TestCase("application/json")]
    [TestCase("application/problem+json")]
    public async Task Result_Conflict_ReturnsProblemDetailsWithErrorCodeAndTraceId(string? acceptHeader)
    {
        var adminToken = await _client.GetAdminTokenAsync(_factory);
        var existingUsername = $"conflict_{Guid.NewGuid():N}"[..15];
        await TestAuthHelpers.SeedUserAsync(_factory, existingUsername, $"{existingUsername}@hqscare.com", "Password123!");

        var payload = new
        {
            Username = existingUsername,
            Email = $"unique_{Guid.NewGuid():N}@hqscare.com",
            InitialPassword = "Password123!",
            FullName = "First User",
            PhoneNumber = "0987654321",
            OrchardId = Guid.NewGuid()
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/orchard-owners")
        {
            Content = JsonContent.Create(payload)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        if (acceptHeader != null)
        {
            request.Headers.TryAddWithoutValidation("Accept", acceptHeader);
        }

        var response = await _client.SendAsync(request);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));

        var body = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;

        AssertProblemDetailsStructure(root, 409, "User.UsernameAlreadyExists");
    }

    [TestCase(null)]
    [TestCase("text/plain")]
    [TestCase("text/html")]
    [TestCase("application/json")]
    [TestCase("application/problem+json")]
    public async Task RateLimiting_Exceeded_ReturnsProblemDetailsWithErrorCodeAndTraceId(string? acceptHeader)
    {
        using var limitedFactory = new CustomWebApplicationFactory(permitLimit: 1);
        using var client = limitedFactory.CreateClient();

        var payload = new { Identifier = "rl_user", Password = "SomePassword123!" };

        var res1 = await client.PostAsJsonAsync("/api/auth/login", payload);
        Assert.That(res1.StatusCode, Is.Not.EqualTo(HttpStatusCode.TooManyRequests));

        using var req2 = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = JsonContent.Create(payload)
        };
        if (acceptHeader != null)
        {
            req2.Headers.TryAddWithoutValidation("Accept", acceptHeader);
        }

        var res2 = await client.SendAsync(req2);

        Assert.That(res2.StatusCode, Is.EqualTo(HttpStatusCode.TooManyRequests));
        Assert.That(res2.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));

        var body = await res2.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;

        AssertProblemDetailsStructure(root, 429, "Common.TooManyRequests");
    }

    private sealed class CrashingUserRepository : IUserRepository
    {
        public Task<User?> GetByIdAsync(Guid id, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<User?> GetByUsernameAsync(string normalizedUsername, CancellationToken ct = default) =>
            throw new InvalidOperationException("Simulated repository failure");
        public Task<User?> GetByEmailAsync(string email, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<User?> GetByRefreshTokenHashAsync(string tokenHash, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<bool> ExistsByUsernameAsync(string normalizedUsername, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<bool> ExistsByEmailAsync(string normalizedEmail, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<bool> ExistsByEmailAsync(string email, Guid? excludeUserId, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<bool> ExistsByPhoneNumberAsync(string phoneNumber, Guid? excludeUserId = null, CancellationToken ct = default) => throw new NotImplementedException();
        public Task AddAsync(User user, CancellationToken ct = default) => throw new NotImplementedException();
    }

    [TestCase(null)]
    [TestCase("text/plain")]
    [TestCase("text/html")]
    [TestCase("application/json")]
    [TestCase("application/problem+json")]
    public async Task Exception_500_ReturnsProblemDetailsWithErrorCodeAndTraceId(string? acceptHeader)
    {
        using var crashingFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IUserRepository>();
                services.AddScoped<IUserRepository>(_ => new CrashingUserRepository());
            });
        });
        using var client = crashingFactory.CreateClient();

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = JsonContent.Create(new { Identifier = "crash_user", Password = "Password123!" })
        };
        if (acceptHeader != null)
        {
            request.Headers.TryAddWithoutValidation("Accept", acceptHeader);
        }

        var response = await client.SendAsync(request);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));

        var body = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;

        AssertProblemDetailsStructure(root, 500, "Common.UnexpectedError");
    }

    [Test]
    public async Task RuntimeNegotiation_TextJsonRequest_AcceptedAndReturnsJson()
    {
        using var content = new StringContent(
            JsonSerializer.Serialize(new { Identifier = "invalid", Password = "" }),
            Encoding.UTF8,
            "text/json");

        var response = await _client.PostAsync("/api/auth/login", content);

        Assert.That(response.StatusCode, Is.Not.EqualTo(HttpStatusCode.UnsupportedMediaType), "text/json must not be rejected with 415");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
    }

    [Test]
    public async Task RuntimeNegotiation_CustomJsonMediaTypeRequest_AcceptedAndReturnsJson()
    {
        using var content = new StringContent(
            JsonSerializer.Serialize(new { Identifier = "invalid", Password = "" }),
            Encoding.UTF8,
            "application/vnd.hqscare+json");

        var response = await _client.PostAsync("/api/auth/login", content);

        Assert.That(response.StatusCode, Is.Not.EqualTo(HttpStatusCode.UnsupportedMediaType), "application/vnd.*+json must not be rejected with 415");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
    }

    [Test]
    public async Task RuntimeNegotiation_AcceptTextPlain_StillReturnsApplicationJson()
    {
        var loginPayload = new
        {
            Identifier = _factory.SeedAdminUsername,
            Password = _factory.SeedAdminPassword
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = JsonContent.Create(loginPayload)
        };
        request.Headers.Accept.Clear();
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/plain"));

        var response = await _client.SendAsync(request);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/json"), "2xx response must remain application/json even with Accept: text/plain");
    }
}
