using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Features.Auth.DTOs;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Serilog.Core;
using Serilog.Events;

namespace HQSCare.Api.IntegrationTests.Security;

[TestFixture]
public class SecurityLogIntegrationTests
{
    private static int? GetEventId(LogEvent logEvent)
    {
        if (logEvent.Properties.TryGetValue("EventId", out var prop) && prop is StructureValue sv)
        {
            var idProp = sv.Properties.FirstOrDefault(p => p.Name == "Id");
            if (idProp?.Value is ScalarValue scalar && scalar.Value is int id)
            {
                return id;
            }
        }

        return null;
    }

    private static string? GetEventName(LogEvent logEvent)
    {
        if (logEvent.Properties.TryGetValue("EventId", out var prop) && prop is StructureValue sv)
        {
            var nameProp = sv.Properties.FirstOrDefault(p => p.Name == "Name");
            if (nameProp?.Value is ScalarValue scalar)
            {
                return scalar.Value?.ToString();
            }
        }

        return null;
    }

    private InMemoryLogSink _sink = null!;
    private CustomWebApplicationFactory _factory = null!;
    private HttpClient _client = null!;

    [SetUp]
    public void SetUp()
    {
        _sink = new InMemoryLogSink();
        _factory = new CustomWebApplicationFactory();
        var customFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<ILogEventSink>(_sink);
                services.AddSingleton<IStartupFilter>(new RemoteIpStartupFilter(IPAddress.Parse("198.51.100.25")));
            });
        });
        _client = customFactory.CreateClient();
    }

    [TearDown]
    public void TearDown()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    private void AssertNoPiiLeaked(params string[] sensitiveValues)
    {
        var nonNullValues = sensitiveValues.Where(s => !string.IsNullOrEmpty(s)).ToList();
        var eventIndex = 0;
        foreach (var logEvent in _sink.Events)
        {
            var rendered = logEvent.RenderMessage(CultureInfo.InvariantCulture);
            for (var valIndex = 0; valIndex < nonNullValues.Count; valIndex++)
            {
                var val = nonNullValues[valIndex];
                var leakedInRendered = rendered.Contains(val, StringComparison.OrdinalIgnoreCase);
                Assert.That(leakedInRendered, Is.False,
                    $"Rendered message at event index {eventIndex} leaked sensitive value index {valIndex}.");
            }

            foreach (var prop in logEvent.Properties)
            {
                var propVal = prop.Value.ToString();
                for (var valIndex = 0; valIndex < nonNullValues.Count; valIndex++)
                {
                    var val = nonNullValues[valIndex];
                    var leakedInProp = propVal.Contains(val, StringComparison.OrdinalIgnoreCase);
                    Assert.That(leakedInProp, Is.False,
                        $"Property '{prop.Key}' at event index {eventIndex} leaked sensitive value index {valIndex}.");
                }
            }

            eventIndex++;
        }
    }

    [Test]
    public async Task Login_WhenSuccessful_LogsLoginSucceededThroughRealPipeline()
    {
        // Arrange
        var request = new
        {
            Email = _factory.SeedAdminEmail,
            Password = _factory.SeedAdminPassword
        };

        // Act
        var response = await _client.PostAsJsonAsync("/api/auth/login", request);

        // Assert HTTP response
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var authData = await response.Content.ReadFromJsonAsync<AuthResponseDto>();
        Assert.That(authData, Is.Not.Null);
        Assert.That(authData!.AccessToken, Is.Not.Null.And.Not.Empty);

        var jwtHandler = new JwtSecurityTokenHandler();
        var jwt = jwtHandler.ReadJwtToken(authData.AccessToken);
        var subClaim = jwt.Claims.First(c => c.Type == "sub").Value;
        var expectedUserId = Guid.Parse(subClaim);

        // Assert Serilog sink received exactly one security event in [9001, 9099]: LoginSucceeded (EventId 9005)
        var securityEvents = _sink.Events
            .Where(e => GetEventId(e) is >= 9001 and <= 9099)
            .ToList();

        Assert.That(securityEvents, Has.Count.EqualTo(1), "Expected exactly one security log event in Serilog sink.");
        var loginEvent = securityEvents[0];

        Assert.Multiple(() =>
        {
            Assert.That(GetEventId(loginEvent), Is.EqualTo(9005));
            Assert.That(GetEventName(loginEvent), Is.EqualTo("LoginSucceeded"));
            Assert.That(loginEvent.Level, Is.EqualTo(LogEventLevel.Information));
            Assert.That(loginEvent.Properties.ContainsKey("UserId"), Is.True, "LogEvent must contain UserId property.");
            Assert.That(loginEvent.Properties.ContainsKey("ClientIp"), Is.True, "LogEvent must contain ClientIp property.");

            var userIdProp = loginEvent.Properties["UserId"].ToString().Trim('"');
            Assert.That(userIdProp, Is.EqualTo(expectedUserId.ToString()));

            var clientIpProp = loginEvent.Properties["ClientIp"].ToString().Trim('"');
            Assert.That(clientIpProp, Is.EqualTo("198.51.100.25"));
        });

        // Full-sink PII protection: raw credentials and tokens must never appear anywhere in the sink
        AssertNoPiiLeaked(
            _factory.SeedAdminEmail!,
            _factory.SeedAdminPassword!,
            authData.AccessToken,
            authData.RefreshToken);
    }

    [Test]
    public async Task Login_WhenInvalidCredentials_LogsLoginFailedThroughRealPipeline()
    {
        // Arrange
        var testEmail = $"User_Wrong_{Guid.NewGuid():N}@hqscare.com";
        var rawPassword = "WrongPassword123!";
        var request = new
        {
            Email = testEmail,
            Password = rawPassword
        };

        // Act
        var response = await _client.PostAsJsonAsync("/api/auth/login", request);

        // Assert HTTP response
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

        // Assert Serilog sink received exactly one security event in [9001, 9099]: LoginFailed (EventId 9001)
        var securityEvents = _sink.Events
            .Where(e => GetEventId(e) is >= 9001 and <= 9099)
            .ToList();

        Assert.That(securityEvents, Has.Count.EqualTo(1), "Expected exactly one security log event in Serilog sink.");
        var failedEvent = securityEvents[0];

        Assert.Multiple(() =>
        {
            Assert.That(GetEventId(failedEvent), Is.EqualTo(9001));
            Assert.That(GetEventName(failedEvent), Is.EqualTo("LoginFailed"));
            Assert.That(failedEvent.Level, Is.EqualTo(LogEventLevel.Warning));
            Assert.That(failedEvent.Properties.ContainsKey("MaskedEmail"), Is.True, "LogEvent must contain MaskedEmail property.");
            Assert.That(failedEvent.Properties.ContainsKey("ClientIp"), Is.True, "LogEvent must contain ClientIp property.");

            var maskedEmailProp = failedEvent.Properties["MaskedEmail"].ToString().Trim('"');
            Assert.That(maskedEmailProp, Is.EqualTo("use***@hqscare.com"));

            var clientIpProp = failedEvent.Properties["ClientIp"].ToString().Trim('"');
            Assert.That(clientIpProp, Is.EqualTo("198.51.100.25"));
        });

        // Full-sink PII protection: raw email and password must never appear anywhere in the sink
        AssertNoPiiLeaked(
            testEmail,
            testEmail.ToLowerInvariant(),
            rawPassword);
    }

    [Test]
    public async Task AccessDenied_WhenForbidden_LogsAccessDeniedWithUserIdAndPathWithoutQueryString()
    {
        // Arrange: Register customer
        var email = $"cust_{Guid.NewGuid():N}@hqscare.com";
        var password = "CustomerPassword123!";
        var regRequest = new
        {
            Email = email,
            Password = password,
            FullName = "Customer User",
            PhoneNumber = "0911223344"
        };
        var regResponse = await _client.PostAsJsonAsync("/api/auth/register", regRequest);
        Assert.That(regResponse.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var customerId = await regResponse.Content.ReadFromJsonAsync<Guid>();

        var loginResponse = await _client.PostAsJsonAsync("/api/auth/login", new { Email = email, Password = password });
        Assert.That(loginResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var authData = await loginResponse.Content.ReadFromJsonAsync<AuthResponseDto>();
        Assert.That(authData, Is.Not.Null);

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/users?pageNumber=1&pageSize=10");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", authData!.AccessToken);

        // Act: Customer tries to access Admin-only endpoint with query string
        var response = await _client.SendAsync(request);

        // Assert HTTP response
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));

        // Assert Serilog sink received exactly ONE AccessDenied security event (EventId 9012)
        var accessDeniedEvents = _sink.Events
            .Where(e => GetEventId(e) == 9012 || e.MessageTemplate.Text.Contains("Access denied for user", StringComparison.OrdinalIgnoreCase))
            .ToList();

        Assert.That(accessDeniedEvents, Has.Count.EqualTo(1), "Expected exactly one AccessDenied security log event in Serilog sink.");
        var accessDeniedEvent = accessDeniedEvents[0];

        Assert.Multiple(() =>
        {
            Assert.That(GetEventId(accessDeniedEvent), Is.EqualTo(9012));
            Assert.That(GetEventName(accessDeniedEvent), Is.EqualTo("AccessDenied"));
            Assert.That(accessDeniedEvent.Level, Is.EqualTo(LogEventLevel.Warning));

            Assert.That(accessDeniedEvent.Properties.ContainsKey("UserId"), Is.True, "LogEvent must contain UserId property.");
            Assert.That(accessDeniedEvent.Properties.ContainsKey("Path"), Is.True, "LogEvent must contain Path property.");
            Assert.That(accessDeniedEvent.Properties.ContainsKey("ClientIp"), Is.True, "LogEvent must contain ClientIp property.");

            var userIdProp = accessDeniedEvent.Properties["UserId"].ToString().Trim('"');
            Assert.That(userIdProp, Is.EqualTo(customerId.ToString()));

            var clientIpProp = accessDeniedEvent.Properties["ClientIp"].ToString().Trim('"');
            Assert.That(clientIpProp, Is.EqualTo("198.51.100.25"));

            var pathProp = accessDeniedEvent.Properties["Path"].ToString().Trim('"');
            Assert.That(pathProp, Is.EqualTo("/api/users"));
            Assert.That(pathProp, Does.Not.Contain("?"), "Path property must not contain query string.");

            var renderedMessage = accessDeniedEvent.RenderMessage(CultureInfo.InvariantCulture);
            Assert.That(renderedMessage, Does.Not.Contain("?"), "Rendered message must not contain query string.");
            Assert.That(renderedMessage, Does.Not.Contain("pageNumber"));
        });
    }

    [Test]
    public async Task Challenged_WhenUnauthenticated_DoesNotLogAccessDenied()
    {
        // Act: Unauthenticated request to /api/users with query string
        var response = await _client.GetAsync("/api/users?pageNumber=1");

        // Assert HTTP response
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

        // Assert Serilog sink received NO AccessDenied events
        var accessDeniedEvents = _sink.Events
            .Where(e => GetEventId(e) == 9012 || e.MessageTemplate.Text.Contains("Access denied", StringComparison.OrdinalIgnoreCase))
            .ToList();

        Assert.That(accessDeniedEvents, Is.Empty, "Challenged (401) must NOT log AccessDenied security event.");
    }

    [Test]
    public async Task RateLimitRejected_WhenLimitExceeded_LogsRateLimitRejectedWithPolicyAndPath()
    {
        // Arrange: Use factory with permitLimit: 1 and inject dedicated sink
        var rateLimitSink = new InMemoryLogSink();
        using var limitedFactory = new CustomWebApplicationFactory(permitLimit: 1);
        using var customFactory = limitedFactory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<ILogEventSink>(rateLimitSink);
            });
        });
        using var client = customFactory.CreateClient();

        var dummyPayload = new { Email = "ratelimit_test@hqscare.com", Password = "Password123!" };

        // Act 1: 1st request consumes the permit
        var res1 = await client.PostAsJsonAsync("/api/auth/login", dummyPayload);
        Assert.That(res1.StatusCode, Is.Not.EqualTo(HttpStatusCode.TooManyRequests));

        // Act 2: 2nd request exceeds limit -> 429
        var res2 = await client.PostAsJsonAsync("/api/auth/login", dummyPayload);
        Assert.That(res2.StatusCode, Is.EqualTo(HttpStatusCode.TooManyRequests));

        // Assert Serilog sink received RateLimitRejected security event (EventId 9013)
        var rejectedEvents = rateLimitSink.Events
            .Where(e => GetEventId(e) == 9013 || e.MessageTemplate.Text.Contains("Rate limit rejected", StringComparison.OrdinalIgnoreCase))
            .ToList();

        Assert.That(rejectedEvents, Has.Count.EqualTo(1), "Expected exactly one RateLimitRejected security log event in Serilog sink.");
        var rejectedEvent = rejectedEvents[0];

        Assert.Multiple(() =>
        {
            Assert.That(GetEventId(rejectedEvent), Is.EqualTo(9013));
            Assert.That(GetEventName(rejectedEvent), Is.EqualTo("RateLimitRejected"));
            Assert.That(rejectedEvent.Level, Is.EqualTo(LogEventLevel.Warning));

            Assert.That(rejectedEvent.Properties.ContainsKey("Policy"), Is.True, "LogEvent must contain Policy property.");
            Assert.That(rejectedEvent.Properties.ContainsKey("Path"), Is.True, "LogEvent must contain Path property.");
            Assert.That(rejectedEvent.Properties.ContainsKey("ClientIp"), Is.True, "LogEvent must contain ClientIp property.");

            var policyProp = rejectedEvent.Properties["Policy"].ToString().Trim('"');
            Assert.That(policyProp, Is.EqualTo("auth-login"));

            var pathProp = rejectedEvent.Properties["Path"].ToString().Trim('"');
            Assert.That(pathProp, Is.EqualTo("/api/auth/login"));
            Assert.That(pathProp, Does.Not.Contain("?"), "Path property must not contain query string.");
        });
    }
}
