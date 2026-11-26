using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public sealed class EmailVerificationIntegrationTests
{
    private const string RequestUrl = "/api/account/email-verification/request";
    private const string ConfirmUrl = "/api/account/email-verification/confirm";
    private CustomWebApplicationFactory _factory = null!;
    private HttpClient _client = null!;
    private Guid _userId;
    private string _email = null!;

    [SetUp]
    public async Task SetUp()
    {
        _factory = new CustomWebApplicationFactory();
        _client = _factory.CreateClient();
        var login = await _client.CreateAndLoginUserAsync(_factory);
        _userId = login.UserId;
        _email = login.Email;
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.Token);
    }

    [TearDown]
    public void TearDown()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    [Test]
    public async Task VerifyCurrentEmail_WhenCodeValid_MarksVerifiedBumpsVersionAndAudits()
    {
        var before = await GetMeAsync();
        Assert.That(before.GetProperty("emailVerified").GetBoolean(), Is.False);
        var version = before.GetProperty("rowVersion").GetString()!;

        using var requested = await _client.PostAsJsonAsync(RequestUrl, new { rowVersion = version });
        Assert.That(requested.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var code = _factory.FakeSmtpSender.SentEmails.Single(e => e.Email == _email).Code;

        using var confirmed = await _client.PostAsJsonAsync(ConfirmUrl, new { code, rowVersion = version });

        Assert.That(confirmed.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await confirmed.Content.ReadAsStringAsync(), Is.Empty);
        var after = await GetMeAsync();
        Assert.Multiple(() =>
        {
            Assert.That(after.GetProperty("emailVerified").GetBoolean(), Is.True);
            Assert.That(after.GetProperty("rowVersion").GetString(), Is.Not.EqualTo(version));
            Assert.That(after.GetProperty("email").GetString(), Is.EqualTo(_email));
        });
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var user = await db.Users.AsNoTracking().SingleAsync(u => u.Id == _userId);
        var audit = await db.ChangeHistories.AsNoTracking().Where(h => h.EntityId == _userId).ToListAsync();
        Assert.Multiple(() =>
        {
            Assert.That(user.EmailVerifiedAt, Is.Not.Null);
            Assert.That(audit, Has.Count.EqualTo(1));
        });
        Assert.Multiple(() =>
        {
            Assert.That(audit[0].ChangedFields, Is.EqualTo("EmailVerifiedAt"));
            Assert.That(audit[0].ChangedBy, Is.EqualTo(_userId));
            Assert.That(audit[0].NewValues, Does.Not.Contain(code));
        });
    }

    [Test]
    public async Task VerifyCurrentEmail_WhenAlreadyVerified_Returns409WithoutSending()
    {
        await VerifyAsync();
        var version = (await GetMeAsync()).GetProperty("rowVersion").GetString()!;
        var sentBefore = _factory.FakeSmtpSender.SendCallCount;

        using var requested = await _client.PostAsJsonAsync(RequestUrl, new { rowVersion = version });
        using var confirmed = await _client.PostAsJsonAsync(ConfirmUrl, new { code = "123456", rowVersion = version });

        await AssertProblemAsync(requested, HttpStatusCode.Conflict, "User.EmailAlreadyVerified");
        await AssertProblemAsync(confirmed, HttpStatusCode.Conflict, "User.EmailAlreadyVerified");
        Assert.That(_factory.FakeSmtpSender.SendCallCount, Is.EqualTo(sentBefore));
    }

    [Test]
    public async Task Confirm_WhenCodeWrong_Returns400AndStaysUnverified()
    {
        var version = (await GetMeAsync()).GetProperty("rowVersion").GetString()!;
        using var requested = await _client.PostAsJsonAsync(RequestUrl, new { rowVersion = version });
        Assert.That(requested.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var code = _factory.FakeSmtpSender.SentEmails.Single(e => e.Email == _email).Code;
        var wrong = code == "000000" ? "111111" : "000000";

        using var confirmed = await _client.PostAsJsonAsync(ConfirmUrl, new { code = wrong, rowVersion = version });

        await AssertProblemAsync(confirmed, HttpStatusCode.BadRequest, "User.InvalidEmailVerificationCode");
        await AssertVerifiedAsync(false);
    }

    [Test]
    public async Task Confirm_WhenProfileChangedAfterSend_RejectsStaleChallenge()
    {
        var me = await GetMeAsync();
        var version = me.GetProperty("rowVersion").GetString()!;
        using var requested = await _client.PostAsJsonAsync(RequestUrl, new { rowVersion = version });
        var code = _factory.FakeSmtpSender.SentEmails.Single(e => e.Email == _email).Code;
        using var profileUpdate = await _client.PutAsJsonAsync("/api/account/me", new
        {
            fullName = "Renamed During Verification",
            phoneNumber = me.GetProperty("phoneNumber").GetString(),
            rowVersion = version
        });
        Assert.That(profileUpdate.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var newVersion = (await GetMeAsync()).GetProperty("rowVersion").GetString()!;

        using var stale = await _client.PostAsJsonAsync(ConfirmUrl, new { code, rowVersion = version });
        using var rebound = await _client.PostAsJsonAsync(ConfirmUrl, new { code, rowVersion = newVersion });

        await AssertProblemAsync(stale, HttpStatusCode.Conflict, "Common.ConcurrencyConflict");
        await AssertProblemAsync(rebound, HttpStatusCode.BadRequest, "User.InvalidEmailVerificationCode");
        await AssertVerifiedAsync(false);
    }

    [Test]
    public async Task Confirm_WhenAnotherActorUsesCode_Rejects()
    {
        var version = (await GetMeAsync()).GetProperty("rowVersion").GetString()!;
        using var requested = await _client.PostAsJsonAsync(RequestUrl, new { rowVersion = version });
        var code = _factory.FakeSmtpSender.SentEmails.Single(e => e.Email == _email).Code;
        using var other = _factory.CreateClient();
        var otherLogin = await other.CreateAndLoginUserAsync(_factory);
        other.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", otherLogin.Token);
        using var otherMe = await other.GetFromJsonAsync<JsonDocument>("/api/account/me");
        var otherVersion = otherMe!.RootElement.GetProperty("rowVersion").GetString()!;

        using var stolen = await other.PostAsJsonAsync(ConfirmUrl, new { code, rowVersion = otherVersion });

        await AssertProblemAsync(stolen, HttpStatusCode.BadRequest, "User.InvalidEmailVerificationCode");
        await AssertVerifiedAsync(false);
    }

    [Test]
    public async Task Request_WhenSmtpFails_DoesNotActivateCode()
    {
        var version = (await GetMeAsync()).GetProperty("rowVersion").GetString()!;
        string? attemptedCode = null;
        _factory.FakeSmtpSender.BeforeSendHook = (_, code) => { attemptedCode = code; return Task.CompletedTask; };
        _factory.FakeSmtpSender.ShouldFail = true;

        using var requested = await _client.PostAsJsonAsync(RequestUrl, new { rowVersion = version });

        Assert.That(requested.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
        Assert.That(attemptedCode, Is.Not.Null);
        _factory.FakeSmtpSender.ShouldFail = false;
        _factory.FakeSmtpSender.BeforeSendHook = null;
        using var confirmed = await _client.PostAsJsonAsync(ConfirmUrl, new { code = attemptedCode, rowVersion = version });
        await AssertProblemAsync(confirmed, HttpStatusCode.BadRequest, "User.InvalidEmailVerificationCode");
        await AssertVerifiedAsync(false);
    }

    [TestCase(RequestUrl)]
    [TestCase(ConfirmUrl)]
    public async Task Endpoints_WhenPasswordChangeRequired_Return403(string url)
    {
        var version = (await GetMeAsync()).GetProperty("rowVersion").GetString()!;
        using (var scope = _factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IPasswordChangeGateService>().SetMustChangePasswordAsync(_userId);
        }

        using var response = await _client.PostAsJsonAsync(url, new { code = "123456", rowVersion = version });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(_factory.FakeSmtpSender.SendCallCount, Is.Zero);
    }

    [TestCase(RequestUrl)]
    [TestCase(ConfirmUrl)]
    public async Task Endpoints_WhenAnonymous_Return401(string url)
    {
        using var anonymous = _factory.CreateClient();

        using var response = await anonymous.PostAsJsonAsync(url, new { code = "123456", rowVersion = "AAAAAAAAAAE=" });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task Verification_DoesNotReplaceOrAcceptPendingRecoveryEmailChallenge()
    {
        var version = (await GetMeAsync()).GetProperty("rowVersion").GetString()!;
        var newEmail = $"pending_{Guid.NewGuid():N}@example.com";
        using var changeRequested = await _client.PostAsJsonAsync("/api/account/recovery-email/request", new { email = newEmail, rowVersion = version });
        Assert.That(changeRequested.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var verifyRequested = await _client.PostAsJsonAsync(RequestUrl, new { rowVersion = version });
        Assert.That(verifyRequested.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var changeCode = _factory.FakeSmtpSender.SentEmails.Single(e => e.Email == newEmail).Code;
        var verifyCode = _factory.FakeSmtpSender.SentEmails.Single(e => e.Email == _email).Code;

        if (changeCode != verifyCode)
        {
            using var crossed = await _client.PostAsJsonAsync(ConfirmUrl, new { code = changeCode, rowVersion = version });
            await AssertProblemAsync(crossed, HttpStatusCode.BadRequest, "User.InvalidEmailVerificationCode");
        }

        using var changed = await _client.PostAsJsonAsync("/api/account/recovery-email/confirm", new { email = newEmail, code = changeCode, rowVersion = version });

        Assert.That(changed.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var me = await GetMeAsync();
        Assert.Multiple(() =>
        {
            Assert.That(me.GetProperty("email").GetString(), Is.EqualTo(newEmail));
            Assert.That(me.GetProperty("emailVerified").GetBoolean(), Is.True);
        });
    }

    [Test]
    public async Task Request_SharesIpRateLimitWithRecoveryEmailRequest()
    {
        using var limited = new CustomWebApplicationFactory();
        using var host = limited.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("RateLimiting:Policies:RecoveryEmailRequest:PermitLimit", "1");
            builder.UseSetting("RateLimiting:Policies:RecoveryEmailRequest:WindowSeconds", "3600");
        });
        using var client = host.CreateClient();
        var login = await client.CreateAndLoginUserAsync(limited);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.Token);
        using var me = await client.GetFromJsonAsync<JsonDocument>("/api/account/me");
        var version = me!.RootElement.GetProperty("rowVersion").GetString()!;
        using var change = await client.PostAsJsonAsync("/api/account/recovery-email/request",
            new { email = $"quota_{Guid.NewGuid():N}@example.com", rowVersion = version });
        Assert.That(change.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var verify = await client.PostAsJsonAsync(RequestUrl, new { rowVersion = version });

        await AssertProblemAsync(verify, HttpStatusCode.TooManyRequests, "Common.TooManyRequests");
        Assert.That(limited.FakeSmtpSender.SentEmails.Any(e => e.Email == login.Email), Is.False);
    }

    [Test]
    public async Task OrchardOwnerList_AndDetail_ReturnEmailVerifiedFlag()
    {
        Guid verifiedId;
        Guid legacyId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var suffix = Guid.NewGuid().ToString("N")[..8];
            var verified = User.Create($"ver_{suffix}", $"ver_{suffix}@example.com", "hash", "Verified Owner", "0912000001", Roles.OrchardOwner);
            verified.MarkEmailVerified(DateTimeOffset.UtcNow);
            var legacy = User.Create($"leg_{suffix}", $"leg_{suffix}@example.com", "hash", "Legacy Owner", "0912000002", Roles.OrchardOwner);
            await db.Users.AddRangeAsync(verified, legacy);
            await db.SaveChangesAsync();
            verifiedId = verified.Id;
            legacyId = legacy.Id;
        }

        using var admin = _factory.CreateClient();
        admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await admin.GetAdminTokenAsync(_factory));

        using var verifiedDetail = await admin.GetFromJsonAsync<JsonDocument>($"/api/orchard-owners/{verifiedId}");
        using var legacyDetail = await admin.GetFromJsonAsync<JsonDocument>($"/api/orchard-owners/{legacyId}");
        var listed = await FindListedFlagsAsync(admin, verifiedId, legacyId);

        Assert.Multiple(() =>
        {
            Assert.That(verifiedDetail!.RootElement.GetProperty("emailVerified").GetBoolean(), Is.True);
            Assert.That(legacyDetail!.RootElement.GetProperty("emailVerified").GetBoolean(), Is.False);
            Assert.That(listed[verifiedId], Is.True);
            Assert.That(listed[legacyId], Is.False);
        });
    }

    private static async Task<Dictionary<Guid, bool>> FindListedFlagsAsync(HttpClient client, params Guid[] ids)
    {
        var found = new Dictionary<Guid, bool>();
        for (var page = 1; found.Count < ids.Length; page++)
        {
            using var doc = await client.GetFromJsonAsync<JsonDocument>($"/api/orchard-owners?pageNumber={page}&pageSize=100");
            var items = doc!.RootElement.GetProperty("items");
            foreach (var item in items.EnumerateArray())
            {
                var id = item.GetProperty("id").GetGuid();
                if (ids.Contains(id))
                {
                    found[id] = item.GetProperty("emailVerified").GetBoolean();
                }
            }

            if (!doc.RootElement.GetProperty("metadata").GetProperty("hasNextPage").GetBoolean())
            {
                break;
            }
        }

        return found;
    }

    private async Task VerifyAsync()
    {
        var version = (await GetMeAsync()).GetProperty("rowVersion").GetString()!;
        using var requested = await _client.PostAsJsonAsync(RequestUrl, new { rowVersion = version });
        Assert.That(requested.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var code = _factory.FakeSmtpSender.SentEmails.Single(e => e.Email == _email).Code;
        using var confirmed = await _client.PostAsJsonAsync(ConfirmUrl, new { code, rowVersion = version });
        Assert.That(confirmed.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    private async Task<JsonElement> GetMeAsync()
    {
        using var doc = await _client.GetFromJsonAsync<JsonDocument>("/api/account/me");
        return doc!.RootElement.Clone();
    }

    private async Task AssertVerifiedAsync(bool expected)
    {
        Assert.That((await GetMeAsync()).GetProperty("emailVerified").GetBoolean(), Is.EqualTo(expected));
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await db.ChangeHistories.AnyAsync(h => h.EntityId == _userId && h.ChangedFields == "EmailVerifiedAt"),
            Is.EqualTo(expected));
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string errorCode)
    {
        Assert.That(response.StatusCode, Is.EqualTo(status));
        using var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.That(problem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(errorCode));
    }
}
