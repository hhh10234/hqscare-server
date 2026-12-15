using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Features.Users.Contracts;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Security;

[TestFixture]
public sealed class RecoveryEmailRateLimitingIntegrationTests
{
    [Test]
    public async Task Request_WhenAnotherActorExhaustsIpQuota_RejectsWithoutSendingAndLeavesConfirmIndependent()
    {
        using var factory = new CustomWebApplicationFactory();
        using var host = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("RateLimiting:Policies:RecoveryEmailRequest:PermitLimit", "1");
            builder.UseSetting("RateLimiting:Policies:RecoveryEmailRequest:WindowSeconds", "3600");
            builder.UseSetting("RateLimiting:Policies:RecoveryEmailConfirm:PermitLimit", "2");
            builder.UseSetting("RateLimiting:Policies:RecoveryEmailConfirm:WindowSeconds", "3600");
        });
        using var first = host.CreateClient();
        using var second = host.CreateClient();
        var firstProfile = await AuthenticateAsync(first, factory);
        var secondProfile = await AuthenticateAsync(second, factory);
        var email = $"limited_{Guid.NewGuid():N}@example.com";
        using var sent = await first.PostAsJsonAsync("/api/account/recovery-email/request", new
        {
            Email = email,
            firstProfile.RowVersion
        });
        Assert.That(sent.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var rejected = await second.PostAsJsonAsync("/api/account/recovery-email/request", new
        {
            Email = $"blocked_{Guid.NewGuid():N}@example.com",
            secondProfile.RowVersion
        });
        await AssertRateLimitedAsync(rejected);
        Assert.That(factory.FakeSmtpSender.SendCallCount, Is.EqualTo(1));
        await AssertUnchangedAsync(second, secondProfile);

        // Request and confirm have separate IP partitions, so exhausting sends cannot prevent verification.
        var code = factory.FakeSmtpSender.SentEmails.Single(e => e.Email == email).Code;
        using var confirmed = await first.PostAsJsonAsync("/api/account/recovery-email/confirm", new
        {
            Email = email,
            Code = code,
            firstProfile.RowVersion
        });
        Assert.That(confirmed.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var updated = await first.GetFromJsonAsync<UserProfileResponse>("/api/account/me");
        Assert.That(updated!.Email, Is.EqualTo(email));
    }

    [Test]
    public async Task Confirm_WhenAnotherActorExhaustsIpQuota_RejectsValidCodeWithoutSqlOrAuditChanges()
    {
        using var factory = new CustomWebApplicationFactory();
        using var host = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("RateLimiting:Policies:RecoveryEmailRequest:PermitLimit", "1");
            builder.UseSetting("RateLimiting:Policies:RecoveryEmailRequest:WindowSeconds", "3600");
            builder.UseSetting("RateLimiting:Policies:RecoveryEmailConfirm:PermitLimit", "2");
            builder.UseSetting("RateLimiting:Policies:RecoveryEmailConfirm:WindowSeconds", "3600");
        });
        using var first = host.CreateClient();
        using var second = host.CreateClient();
        var firstProfile = await AuthenticateAsync(first, factory);
        var secondProfile = await AuthenticateAsync(second, factory);
        var email = $"limited_{Guid.NewGuid():N}@example.com";
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var historyCount = await db.ChangeHistories.CountAsync();
        using var sent = await first.PostAsJsonAsync("/api/account/recovery-email/request", new
        {
            Email = email,
            firstProfile.RowVersion
        });
        Assert.That(sent.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        for (var i = 0; i < 2; i++)
        {
            using var invalid = await second.PostAsJsonAsync("/api/account/recovery-email/confirm", new
            {
                Email = email,
                Code = "000000",
                secondProfile.RowVersion
            });
            Assert.That(invalid.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        }

        var code = factory.FakeSmtpSender.SentEmails.Single(e => e.Email == email).Code;
        using var rejected = await first.PostAsJsonAsync("/api/account/recovery-email/confirm", new
        {
            Email = email,
            Code = code,
            firstProfile.RowVersion
        });
        await AssertRateLimitedAsync(rejected);
        await AssertUnchangedAsync(first, firstProfile);
        await AssertUnchangedAsync(second, secondProfile);
        var historyCountAfter = await db.ChangeHistories.CountAsync();
        Assert.Multiple(() =>
        {
            Assert.That(factory.FakeSmtpSender.SendCallCount, Is.EqualTo(1));
            Assert.That(historyCountAfter, Is.EqualTo(historyCount));
        });
    }

    private static async Task<UserProfileResponse> AuthenticateAsync(HttpClient client, CustomWebApplicationFactory factory)
    {
        var (token, _, _, _) = await client.CreateAndLoginCustomerAsync(factory);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return (await client.GetFromJsonAsync<UserProfileResponse>("/api/account/me"))!;
    }

    private static async Task AssertUnchangedAsync(HttpClient client, UserProfileResponse expected)
    {
        var actual = (await client.GetFromJsonAsync<UserProfileResponse>("/api/account/me"))!;
        Assert.Multiple(() =>
        {
            Assert.That(actual.Email, Is.EqualTo(expected.Email));
            Assert.That(actual.RowVersion, Is.EqualTo(expected.RowVersion));
        });
    }

    private static async Task AssertRateLimitedAsync(HttpResponseMessage response)
    {
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.TooManyRequests));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        Assert.That(response.Headers.RetryAfter?.Delta, Is.GreaterThan(TimeSpan.Zero));
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(body.RootElement.GetProperty("status").GetInt32(), Is.EqualTo(429));
        Assert.That(body.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Common.TooManyRequests"));
        Assert.That(body.RootElement.GetProperty("traceId").GetString(), Is.Not.Empty);
    }
}
