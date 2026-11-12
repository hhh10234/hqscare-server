using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Api.IntegrationTests.Controllers;
using HQSCare.Application.Features.Auth.DTOs;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;
using HQSCare.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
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
    private Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> _customFactory = null!;
    private HttpClient _client = null!;

    [SetUp]
    public void SetUp()
    {
        _sink = new InMemoryLogSink();
        _factory = new CustomWebApplicationFactory();
        _customFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<ILogEventSink>(_sink);
                services.AddSingleton<IStartupFilter>(new RemoteIpStartupFilter(IPAddress.Parse("198.51.100.25")));
            });
        });
        _client = _customFactory.CreateClient();
    }

    [TearDown]
    public void TearDown()
    {
        _client.Dispose();
        _customFactory.Dispose();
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
            Identifier = _factory.SeedAdminUsername,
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
            _factory.SeedAdminUsername!,
            _factory.SeedAdminPassword!,
            authData.AccessToken,
            authData.RefreshToken);
    }

    [Test]
    public async Task Login_WhenInvalidCredentials_LogsLoginFailedThroughRealPipeline()
    {
        // Arrange
        var testUsername = $"user_wrong_{Guid.NewGuid():N}"[..15];
        var rawPassword = "WrongPassword123!";
        var request = new
        {
            Identifier = testUsername,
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
            Assert.That(failedEvent.Properties.ContainsKey("MaskedIdentifier"), Is.True, "LogEvent must contain MaskedIdentifier property.");
            Assert.That(failedEvent.Properties.ContainsKey("ClientIp"), Is.True, "LogEvent must contain ClientIp property.");

            var maskedIdentifierProp = failedEvent.Properties["MaskedIdentifier"].ToString().Trim('"');
            Assert.That(maskedIdentifierProp, Is.EqualTo("use***"));

            var clientIpProp = failedEvent.Properties["ClientIp"].ToString().Trim('"');
            Assert.That(clientIpProp, Is.EqualTo("198.51.100.25"));
        });

        // Full-sink PII protection: raw identifier and password must never appear anywhere in the sink
        AssertNoPiiLeaked(
            testUsername,
            testUsername.ToLowerInvariant(),
            rawPassword);
    }

    [Test]
    public async Task AccessDenied_WhenForbidden_LogsAccessDeniedWithUserIdAndPathWithoutQueryString()
    {
        // Arrange: Seed orchard owner user
        var unique = Guid.NewGuid().ToString("N")[..8];
        var username = $"cust_{unique}";
        var email = $"{username}@hqscare.com";
        var password = "CustomerPassword123!";
        var customerId = await TestAuthHelpers.SeedUserAsync(_customFactory, username, email, password, fullName: "Customer User", phoneNumber: "0911223344", role: Roles.OrchardOwner);

        var loginResponse = await _client.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = password });
        Assert.That(loginResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var authData = await loginResponse.Content.ReadFromJsonAsync<AuthResponseDto>();
        Assert.That(authData, Is.Not.Null);

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/orchard-owners?pageNumber=1&pageSize=10");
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
            Assert.That(pathProp, Is.EqualTo("/api/orchard-owners"));
            Assert.That(pathProp, Does.Not.Contain("?"), "Path property must not contain query string.");

            var renderedMessage = accessDeniedEvent.RenderMessage(CultureInfo.InvariantCulture);
            Assert.That(renderedMessage, Does.Not.Contain("?"), "Rendered message must not contain query string.");
            Assert.That(renderedMessage, Does.Not.Contain("pageNumber"));
        });
    }

    [Test]
    public async Task Challenged_WhenUnauthenticated_DoesNotLogAccessDenied()
    {
        // Act: Unauthenticated request to /api/orchard-owners with query string
        var response = await _client.GetAsync("/api/orchard-owners?pageNumber=1");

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

        var dummyPayload = new { Identifier = "ratelimit_test", Password = "Password123!" };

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

    [Test]
    public async Task CreateOrchardOwner_Success_EmitsUserRegisteredEventId9007_AfterCommit()
    {
        var adminToken = await _client.GetAdminTokenAsync(_factory);

        var suffix = Guid.NewGuid().ToString("N")[..8];
        Guid orchardId;
        using (var scope = _customFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var orchard = MemberOrchard.Create($"LOG_{suffix}", $"Log Orchard {suffix}", "Ben Tre", 5000m, ownerId: null);
            db.MemberOrchards.Add(orchard);
            await db.SaveChangesAsync();
            orchardId = orchard.Id;
        }

        var username = $"log_user_{suffix}";
        var payload = new
        {
            Username = username,
            Email = $"log_user_{suffix}@hqscare.com",
            FullName = "Log Test User",
            PhoneNumber = "0987111222",
            InitialPassword = "StrongPassword123!",
            OrchardId = orchardId
        };

        using var req = new HttpRequestMessage(HttpMethod.Post, "/api/orchard-owners")
        {
            Content = JsonContent.Create(payload)
        };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var response = await _client.SendAsync(req);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        var registeredEvents = _sink.Events
            .Where(e => GetEventId(e) == 9007 || e.MessageTemplate.Text.Contains("registered", StringComparison.OrdinalIgnoreCase))
            .ToList();

        Assert.That(registeredEvents, Has.Count.EqualTo(1), "Expected exactly one UserRegistered security log event.");
        var regEvent = registeredEvents[0];

        Assert.Multiple(() =>
        {
            Assert.That(GetEventId(regEvent), Is.EqualTo(9007));
            Assert.That(GetEventName(regEvent), Is.EqualTo("UserRegistered"));
            Assert.That(regEvent.Level, Is.EqualTo(LogEventLevel.Information));
            Assert.That(regEvent.Properties.ContainsKey("UserId"), Is.True);
            Assert.That(regEvent.Properties.ContainsKey("ClientIp"), Is.True);

            var clientIp = regEvent.Properties["ClientIp"].ToString().Trim('"');
            Assert.That(clientIp, Is.EqualTo("198.51.100.25"));
        });
    }

    [Test]
    public async Task CreateOrchardOwner_Failure_DoesNotEmitUserRegisteredEventId9007()
    {
        var adminToken = await _client.GetAdminTokenAsync(_factory);

        var payload = new
        {
            Username = $"fail_{Guid.NewGuid():N}"[..15],
            Email = $"fail_{Guid.NewGuid():N}@hqscare.com",
            FullName = "Fail User",
            PhoneNumber = "0987333444",
            InitialPassword = "StrongPassword123!",
            OrchardId = Guid.NewGuid() // Non-existent
        };

        using var req = new HttpRequestMessage(HttpMethod.Post, "/api/orchard-owners")
        {
            Content = JsonContent.Create(payload)
        };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var response = await _client.SendAsync(req);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));

        var registeredEvents = _sink.Events
            .Where(e => GetEventId(e) == 9007 || e.MessageTemplate.Text.Contains("registered", StringComparison.OrdinalIgnoreCase))
            .ToList();

        Assert.That(registeredEvents, Is.Empty, "Failed request must NOT emit UserRegistered security log event.");
    }

    [Test]
    public async Task CreateOrchardOwner_WhenUnitOfWorkFailsPostEnqueue_EmitsUserRegisteredOnlyForWinner_LoserEmitsZero()
    {
        var barrierState = new CreateOrchardOwnerIntegrationTests.ConcurrencyBarrierState();
        var sink = new InMemoryLogSink();

        using var baseFactory = new CustomWebApplicationFactory();
        using var factory = baseFactory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<ILogEventSink>(sink);
                services.AddSingleton<IStartupFilter>(new RemoteIpStartupFilter(IPAddress.Parse("198.51.100.25")));

                var descriptor = services.FirstOrDefault(s => s.ServiceType == typeof(IMemberOrchardRepository));
                if (descriptor is not null)
                {
                    services.Remove(descriptor);
                    services.AddScoped<IMemberOrchardRepository>(sp =>
                    {
                        var inner = (IMemberOrchardRepository)ActivatorUtilities.GetServiceOrCreateInstance(sp, descriptor.ImplementationType!);
                        return new CreateOrchardOwnerIntegrationTests.ConcurrencyBarrierMemberOrchardRepository(inner, barrierState);
                    });
                }
            });
        });

        using var client1 = factory.CreateClient();
        using var client2 = factory.CreateClient();

        Guid orchard1Id;
        Guid orchard2Id;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var suffix1 = Guid.NewGuid().ToString("N")[..8];
            var suffix2 = Guid.NewGuid().ToString("N")[..8];

            var orchard1 = MemberOrchard.Create($"LOG_UOW1_{suffix1}", $"Log UoW Orchard 1 {suffix1}", "Ben Tre", 5000m, ownerId: null);
            var orchard2 = MemberOrchard.Create($"LOG_UOW2_{suffix2}", $"Log UoW Orchard 2 {suffix2}", "Ben Tre", 6000m, ownerId: null);
            await db.MemberOrchards.AddRangeAsync(orchard1, orchard2);
            await db.SaveChangesAsync();

            orchard1Id = orchard1.Id;
            orchard2Id = orchard2.Id;
        }

        var adminToken = await client1.GetAdminTokenAsync(baseFactory);

        // 2 requests with the EXACT SAME USERNAME targeting 2 DIFFERENT orchards.
        // Both pass handler pre-checks and both enqueue UserRegisteredEvent,
        // but exactly one fails at Unit of Work SaveChangesAsync (DB unique constraint on IX_Users_Username).
        var sharedUsername = $"race_log_{Guid.NewGuid():N}"[..15];
        var payload1 = new
        {
            Username = sharedUsername,
            Email = $"uow1_{Guid.NewGuid():N}@hqscare.com",
            PhoneNumber = "09" + Random.Shared.NextInt64(1_000_000_000_000).ToString("D12", CultureInfo.InvariantCulture),
            FullName = "UoW Race User 1",
            InitialPassword = "StrongPassword123!",
            OrchardId = orchard1Id
        };

        var payload2 = new
        {
            Username = sharedUsername,
            Email = $"uow2_{Guid.NewGuid():N}@hqscare.com",
            PhoneNumber = "08" + Random.Shared.NextInt64(1_000_000_000_000).ToString("D12", CultureInfo.InvariantCulture),
            FullName = "UoW Race User 2",
            InitialPassword = "StrongPassword123!",
            OrchardId = orchard2Id
        };

        using var req1 = new HttpRequestMessage(HttpMethod.Post, "/api/orchard-owners")
        {
            Content = JsonContent.Create(payload1)
        };
        req1.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        using var req2 = new HttpRequestMessage(HttpMethod.Post, "/api/orchard-owners")
        {
            Content = JsonContent.Create(payload2)
        };
        req2.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var task1 = client1.SendAsync(req1);
        var task2 = client2.SendAsync(req2);

        var responses = await Task.WhenAll(task1, task2);

        Assert.That(barrierState.ArrivedBeforeRelease, Is.EqualTo(2),
            "Barrier must confirm both requests passed pre-checks and arrived before release.");

        var statusCodes = responses.Select(r => r.StatusCode).ToList();
        Assert.Multiple(() =>
        {
            Assert.That(statusCodes, Does.Contain(HttpStatusCode.Created), "Winner must get 201 Created.");
            Assert.That(statusCodes, Does.Contain(HttpStatusCode.Conflict), "Loser must fail with 409 Conflict at Unit of Work.");
        });

        // Verify database: exactly 1 user persisted (no orphan user)
        User winnerUser;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var users = await db.Users.AsNoTracking().Where(u => u.Username == sharedUsername).ToListAsync();
            Assert.That(users, Has.Count.EqualTo(1), "Exactly one user must be committed to database.");
            winnerUser = users[0];
        }

        // Verify Serilog sink (R4):
        // Winner emitted exactly ONE EventId 9007 (UserRegistered) with winner's UserId.
        // Loser (which passed enqueueing in handler but failed at UoW SaveChangesAsync) emitted ZERO EventId 9007.
        var registeredEvents = sink.Events
            .Where(e => GetEventId(e) == 9007 || e.MessageTemplate.Text.Contains("registered", StringComparison.OrdinalIgnoreCase))
            .ToList();

        Assert.That(registeredEvents, Has.Count.EqualTo(1),
            "Expected exactly one UserRegistered security log event in Serilog sink (only for winner).");

        var regEvent = registeredEvents[0];
        Assert.Multiple(() =>
        {
            Assert.That(GetEventId(regEvent), Is.EqualTo(9007));
            Assert.That(GetEventName(regEvent), Is.EqualTo("UserRegistered"));
            Assert.That(regEvent.Level, Is.EqualTo(LogEventLevel.Information));
            Assert.That(regEvent.Properties.ContainsKey("UserId"), Is.True);
            Assert.That(regEvent.Properties.ContainsKey("ClientIp"), Is.True);

            var loggedUserId = regEvent.Properties["UserId"].ToString().Trim('"');
            Assert.That(loggedUserId, Is.EqualTo(winnerUser.Id.ToString()),
                "Emitted UserRegistered event must belong to the winner user, never the loser (R4).");

            var clientIp = regEvent.Properties["ClientIp"].ToString().Trim('"');
            Assert.That(clientIp, Is.EqualTo("198.51.100.25"));
        });
    }
}
