using System.Net;
using HQSCare.Api.IntegrationTests.Common;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Pipeline;

[TestFixture]
public class ForwardedHeadersPipelineTests
{
    private sealed class RemoteIpStartupFilter(IPAddress remoteIp) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
        {
            return app =>
            {
                app.Use(async (context, nextMiddleware) =>
                {
                    context.Connection.RemoteIpAddress = remoteIp;
                    await nextMiddleware();
                });
                next(app);
            };
        }
    }

    [Test]
    public async Task Pipeline_WhenForwardedProtoHttpsFromKnownProxy_DoesNotRedirectToHttps()
    {
        // Arrange
        var proxyIp = IPAddress.Parse("10.0.0.1");

        using var factory = new CustomWebApplicationFactory();
        using var customFactory = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("https_port", "5001");
            builder.UseSetting("ForwardedHeaders:KnownProxies:0", "10.0.0.1");
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<IStartupFilter>(new RemoteIpStartupFilter(proxyIp));
            });
        });

        using var client = customFactory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("http://localhost")
        });

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/auth/login");
        request.Headers.Add("X-Forwarded-Proto", "https");

        // Act
        var response = await client.SendAsync(request);

        // Assert: If UseForwardedHeaders runs before UseHttpsRedirection,
        // Scheme is recognized as https, so UseHttpsRedirection does NOT redirect (status is not 307 and Location is null).
        // If UseForwardedHeaders is placed after UseHttpsRedirection, UseHttpsRedirection runs on Scheme=http and issues 307.
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.Not.EqualTo(HttpStatusCode.TemporaryRedirect),
                $"Pipeline order incorrect: received 307 Temporary Redirect to '{response.Headers.Location}'. UseForwardedHeaders must run before UseHttpsRedirection.");
            Assert.That(response.Headers.Location, Is.Null,
                "Location header must be absent when forwarded proto https is processed before HTTPS redirection.");
        });
    }
}
