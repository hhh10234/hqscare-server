using System.Net;
using System.Net.Http.Json;
using HQSCare.Api.IntegrationTests.Common;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Serilog.Core;
using Serilog.Events;

namespace HQSCare.Api.IntegrationTests.Security;

[TestFixture]
public class ForwardedHeadersSecurityLogIntegrationTests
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

    [Test]
    public async Task Login_WhenNoKnownProxiesAndForwardedHeaderSent_IgnoresHeaderAndLogsRemoteIp()
    {
        // Arrange
        var sink = new InMemoryLogSink();
        var remoteIp = IPAddress.Parse("203.0.113.10");
        using var factory = new CustomWebApplicationFactory();
        using var customFactory = factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<ILogEventSink>(sink);
                services.AddSingleton<IStartupFilter>(new RemoteIpStartupFilter(remoteIp));
            });
        });
        using var client = customFactory.CreateClient();

        var testUsername = $"user_fwd_{Guid.NewGuid():N}"[..15];
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = JsonContent.Create(new { Identifier = testUsername, Password = "WrongPassword123!" })
        };
        request.Headers.Add("X-Forwarded-For", "198.51.100.7");

        // Act
        var response = await client.SendAsync(request);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        var securityEvents = sink.Events
            .Where(e => GetEventId(e) is >= 9001 and <= 9099)
            .ToList();
        Assert.That(securityEvents, Has.Count.EqualTo(1));
        Assert.That(GetEventId(securityEvents[0]), Is.EqualTo(9001));
        var clientIp = securityEvents[0].Properties["ClientIp"].ToString().Trim('"');
        Assert.That(clientIp, Is.EqualTo("203.0.113.10"));
    }

    [Test]
    public async Task Login_WhenNoKnownProxiesAndLoopbackConnection_IgnoresForwardedForAndLogsLoopbackIp()
    {
        // Arrange
        var sink = new InMemoryLogSink();
        var remoteIp = IPAddress.Parse("127.0.0.1");
        using var factory = new CustomWebApplicationFactory();
        using var customFactory = factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<ILogEventSink>(sink);
                services.AddSingleton<IStartupFilter>(new RemoteIpStartupFilter(remoteIp));
            });
        });
        using var client = customFactory.CreateClient();

        var testUsername = $"user_loop_{Guid.NewGuid():N}"[..15];
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = JsonContent.Create(new { Identifier = testUsername, Password = "WrongPassword123!" })
        };
        request.Headers.Add("X-Forwarded-For", "198.51.100.7");

        // Act
        var response = await client.SendAsync(request);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        var securityEvents = sink.Events
            .Where(e => GetEventId(e) is >= 9001 and <= 9099)
            .ToList();
        Assert.That(securityEvents, Has.Count.EqualTo(1));
        Assert.That(GetEventId(securityEvents[0]), Is.EqualTo(9001));
        var clientIp = securityEvents[0].Properties["ClientIp"].ToString().Trim('"');
        Assert.That(clientIp, Is.EqualTo("127.0.0.1"));
    }

    [Test]
    public async Task Login_WhenKnownProxyAndForwardedHeaderSentFromKnownProxy_ConsumesHeaderAndLogsClientIp()
    {
        // Arrange
        var sink = new InMemoryLogSink();
        var remoteIp = IPAddress.Parse("10.0.0.1");
        using var factory = new CustomWebApplicationFactory();
        using var customFactory = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ForwardedHeaders:KnownProxies:0", "10.0.0.1");
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<ILogEventSink>(sink);
                services.AddSingleton<IStartupFilter>(new RemoteIpStartupFilter(remoteIp));
            });
        });
        using var client = customFactory.CreateClient();

        var testUsername = $"user_proxy_{Guid.NewGuid():N}"[..15];
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = JsonContent.Create(new { Identifier = testUsername, Password = "WrongPassword123!" })
        };
        request.Headers.Add("X-Forwarded-For", "198.51.100.7");

        // Act
        var response = await client.SendAsync(request);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        var securityEvents = sink.Events
            .Where(e => GetEventId(e) is >= 9001 and <= 9099)
            .ToList();
        Assert.That(securityEvents, Has.Count.EqualTo(1));
        Assert.That(GetEventId(securityEvents[0]), Is.EqualTo(9001));
        var clientIp = securityEvents[0].Properties["ClientIp"].ToString().Trim('"');
        Assert.That(clientIp, Is.EqualTo("198.51.100.7"));
    }

    [Test]
    public async Task Login_WhenKnownProxyConfiguredAndForwardedHeaderSentFromUnknownProxy_IgnoresHeaderAndLogsRemoteIp()
    {
        // Arrange
        var sink = new InMemoryLogSink();
        var remoteIp = IPAddress.Parse("203.0.113.10");
        using var factory = new CustomWebApplicationFactory();
        using var customFactory = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ForwardedHeaders:KnownProxies:0", "10.0.0.1");
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<ILogEventSink>(sink);
                services.AddSingleton<IStartupFilter>(new RemoteIpStartupFilter(remoteIp));
            });
        });
        using var client = customFactory.CreateClient();

        var testUsername = $"user_untrusted_{Guid.NewGuid():N}"[..15];
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = JsonContent.Create(new { Identifier = testUsername, Password = "WrongPassword123!" })
        };
        request.Headers.Add("X-Forwarded-For", "198.51.100.7");

        // Act
        var response = await client.SendAsync(request);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        var securityEvents = sink.Events
            .Where(e => GetEventId(e) is >= 9001 and <= 9099)
            .ToList();
        Assert.That(securityEvents, Has.Count.EqualTo(1));
        Assert.That(GetEventId(securityEvents[0]), Is.EqualTo(9001));
        var clientIp = securityEvents[0].Properties["ClientIp"].ToString().Trim('"');
        Assert.That(clientIp, Is.EqualTo("203.0.113.10"));
    }

    [TestCase("127.0.0.1")]
    [TestCase("::1")]
    public async Task Login_WhenKnownProxyConfiguredAndForwardedHeaderSentFromUndeclaredLoopback_IgnoresHeaderAndLogsLoopbackIp(string loopbackIp)
    {
        // Arrange
        var sink = new InMemoryLogSink();
        var remoteIp = IPAddress.Parse(loopbackIp);
        using var factory = new CustomWebApplicationFactory();
        using var customFactory = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ForwardedHeaders:KnownProxies:0", "10.0.0.1");
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<ILogEventSink>(sink);
                services.AddSingleton<IStartupFilter>(new RemoteIpStartupFilter(remoteIp));
            });
        });
        using var client = customFactory.CreateClient();

        var testUsername = $"user_loopback_{Guid.NewGuid():N}"[..15];
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = JsonContent.Create(new { Identifier = testUsername, Password = "WrongPassword123!" })
        };
        request.Headers.Add("X-Forwarded-For", "198.51.100.7");

        // Act
        var response = await client.SendAsync(request);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        var securityEvents = sink.Events
            .Where(e => GetEventId(e) is >= 9001 and <= 9099)
            .ToList();
        Assert.That(securityEvents, Has.Count.EqualTo(1));
        Assert.That(GetEventId(securityEvents[0]), Is.EqualTo(9001));
        var clientIp = securityEvents[0].Properties["ClientIp"].ToString().Trim('"');
        Assert.That(clientIp, Is.EqualTo(loopbackIp));
    }
}
