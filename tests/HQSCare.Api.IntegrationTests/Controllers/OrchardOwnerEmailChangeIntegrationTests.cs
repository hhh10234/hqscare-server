using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NUnit.Framework;
using StackExchange.Redis;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public sealed class OrchardOwnerEmailChangeIntegrationTests
{
    private const string Password = "StrongPassword123!";
    private CustomWebApplicationFactory _factory = null!;
    private HttpClient _representative = null!;

    [SetUp]
    public async Task SetUp()
    {
        _factory = new CustomWebApplicationFactory();
        _representative = _factory.CreateClient();
        _representative.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", await _representative.GetAdminTokenAsync(_factory));
    }

    [TearDown]
    public void TearDown()
    {
        _representative.Dispose();
        _factory.Dispose();
    }

    [Test]
    public async Task EmailChange_WhenOwnerConfirmsCode_ChangesEmailMarksVerifiedAndAuditsBothActors()
    {
        var owner = await SeedOwnerAsync(emailVerified: true);
        var newEmail = NewEmail();

        using var requested = await RequestChangeAsync(owner.Id, "  " + newEmail.ToUpperInvariant() + " ", owner.RowVersion);

        Assert.That(requested.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await requested.Content.ReadAsStringAsync(), Is.Empty);
        var code = _factory.FakeSmtpSender.SentEmails.Single(e => e.Email == newEmail).Code;
        Assert.That(_factory.FakeSmtpSender.SentEmails.Any(e => e.Email == owner.Email), Is.False);
        using (var before = await _representative.GetFromJsonAsync<JsonDocument>($"/api/orchard-owners/{owner.Id}"))
        {
            Assert.That(before!.RootElement.GetProperty("email").GetString(), Is.EqualTo(owner.Email));
            Assert.That(before.RootElement.GetProperty("emailVerified").GetBoolean(), Is.True);
        }

        using var ownerClient = await LoginOwnerAsync(owner.Email);
        using var me = await ownerClient.GetFromJsonAsync<JsonDocument>("/api/account/me");
        using var confirmed = await ownerClient.PostAsJsonAsync("/api/account/recovery-email/confirm", new
        {
            email = newEmail,
            code,
            rowVersion = me!.RootElement.GetProperty("rowVersion").GetString()
        });

        Assert.That(confirmed.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var after = await _representative.GetFromJsonAsync<JsonDocument>($"/api/orchard-owners/{owner.Id}");
        Assert.Multiple(() =>
        {
            Assert.That(after!.RootElement.GetProperty("email").GetString(), Is.EqualTo(newEmail));
            Assert.That(after.RootElement.GetProperty("emailVerified").GetBoolean(), Is.True);
        });
        var audits = await AuditsAsync(owner.Id);
        var representativeId = await RepresentativeIdAsync();
        Assert.That(audits, Has.Count.EqualTo(2));
        Assert.Multiple(() =>
        {
            Assert.That(audits[0].ChangedFields, Is.EqualTo("PendingEmail"));
            Assert.That(audits[0].ChangedBy, Is.EqualTo(representativeId));
            Assert.That(audits[0].Reason, Is.EqualTo("Owner asked at the office"));
            Assert.That(audits[0].NewValues, Does.Contain(newEmail));
            Assert.That(audits[1].ChangedFields, Is.EqualTo("Email,EmailVerifiedAt"));
            Assert.That(audits[1].ChangedBy, Is.EqualTo(owner.Id));
            Assert.That(audits[1].NewValues, Does.Contain(representativeId.ToString()));
            Assert.That(audits[0].NewValues + audits[1].NewValues, Does.Not.Contain(code));
        });
    }

    [Test]
    public async Task EmailChange_WhenOwnerConfirmsWithOtherEmailOrAnotherAccount_RejectsCode()
    {
        var owner = await SeedOwnerAsync();
        var other = await SeedOwnerAsync();
        var newEmail = NewEmail();
        using var requested = await RequestChangeAsync(owner.Id, newEmail, owner.RowVersion);
        Assert.That(requested.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var code = _factory.FakeSmtpSender.SentEmails.Single(e => e.Email == newEmail).Code;
        using var otherClient = await LoginOwnerAsync(other.Email);
        using var ownerClient = await LoginOwnerAsync(owner.Email);

        using var stolen = await otherClient.PostAsJsonAsync("/api/account/recovery-email/confirm",
            new { email = newEmail, code, rowVersion = await OwnerVersionAsync(otherClient) });
        using var wrongEmail = await ownerClient.PostAsJsonAsync("/api/account/recovery-email/confirm",
            new { email = NewEmail(), code, rowVersion = await OwnerVersionAsync(ownerClient) });

        await AssertProblemAsync(stolen, HttpStatusCode.BadRequest, "User.InvalidEmailChangeCode");
        await AssertProblemAsync(wrongEmail, HttpStatusCode.BadRequest, "User.InvalidEmailChangeCode");
        using var detail = await _representative.GetFromJsonAsync<JsonDocument>($"/api/orchard-owners/{owner.Id}");
        Assert.That(detail!.RootElement.GetProperty("email").GetString(), Is.EqualTo(owner.Email));
    }

    [Test]
    public async Task EmailChange_BeforeConfirmation_OldEmailStillSignsIn()
    {
        var owner = await SeedOwnerAsync();
        using var requested = await RequestChangeAsync(owner.Id, NewEmail(), owner.RowVersion);
        Assert.That(requested.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var fresh = _factory.CreateClient();
        using var login = await fresh.PostAsJsonAsync("/api/auth/login", new { Identifier = owner.Email, Password });

        Assert.That(login.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task EmailChange_WhenTargetInactiveNotOwnerOrMissing_RejectsWithoutSending()
    {
        var inactive = await SeedOwnerAsync(active: false);
        var representativeTarget = await SeedOwnerAsync(role: Roles.CooperativeRepresentative);

        using var inactiveResponse = await RequestChangeAsync(inactive.Id, NewEmail(), inactive.RowVersion);
        using var nonOwnerResponse = await RequestChangeAsync(representativeTarget.Id, NewEmail(), representativeTarget.RowVersion);
        using var missingResponse = await RequestChangeAsync(Guid.NewGuid(), NewEmail(), inactive.RowVersion);

        await AssertProblemAsync(inactiveResponse, HttpStatusCode.Conflict, "User.AccountInactive");
        await AssertProblemAsync(nonOwnerResponse, HttpStatusCode.Forbidden, "User.CannotModifyNonOrchardOwner");
        await AssertProblemAsync(missingResponse, HttpStatusCode.NotFound, "User.NotFound");
        Assert.That(_factory.FakeSmtpSender.SendCallCount, Is.Zero);
        Assert.That(await AuditsAsync(inactive.Id), Is.Empty);
    }

    [Test]
    public async Task EmailChange_WhenEmailTakenOrUnchanged_RejectsWithoutSending()
    {
        var owner = await SeedOwnerAsync();
        var other = await SeedOwnerAsync();

        using var taken = await RequestChangeAsync(owner.Id, other.Email, owner.RowVersion);
        using var unchanged = await RequestChangeAsync(owner.Id, owner.Email.ToUpperInvariant(), owner.RowVersion);

        await AssertProblemAsync(taken, HttpStatusCode.Conflict, "User.EmailAlreadyExists");
        await AssertProblemAsync(unchanged, HttpStatusCode.Conflict, "User.EmailUnchanged");
        Assert.That(_factory.FakeSmtpSender.SendCallCount, Is.Zero);
        Assert.That(await AuditsAsync(owner.Id), Is.Empty);
    }

    [TestCase("reason-missing")]
    [TestCase("reason-blank")]
    [TestCase("reason-too-long")]
    [TestCase("email-invalid")]
    [TestCase("version-missing")]
    public async Task EmailChange_WhenInputInvalid_Returns400WithFieldCode(string variant)
    {
        var owner = await SeedOwnerAsync();
        var version = Convert.ToBase64String(owner.RowVersion);
        object body = variant switch
        {
            "reason-missing" => new { email = NewEmail(), rowVersion = version },
            "reason-blank" => new { email = NewEmail(), reason = "   ", rowVersion = version },
            "reason-too-long" => new { email = NewEmail(), reason = new string('R', 501), rowVersion = version },
            "email-invalid" => new { email = "not-an-email", reason = "Reason", rowVersion = version },
            _ => new { email = NewEmail(), reason = "Reason" }
        };
        var (field, code) = variant switch
        {
            "reason-missing" or "reason-blank" => ("reason", "User.Reason.Required"),
            "reason-too-long" => ("reason", "User.Reason.TooLong"),
            "email-invalid" => ("email", "User.Email.InvalidFormat"),
            _ => ("rowVersion", "User.RowVersion.Required")
        };

        using var response = await _representative.PostAsJsonAsync($"/api/orchard-owners/{owner.Id}/email-change", body);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "Common.ValidationFailed");
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(problem.RootElement.GetProperty("validationErrors").EnumerateArray()
            .Any(e => e.GetProperty("field").GetString() == field && e.GetProperty("code").GetString() == code), Is.True);
        Assert.That(_factory.FakeSmtpSender.SendCallCount, Is.Zero);
        Assert.That(await AuditsAsync(owner.Id), Is.Empty);
    }

    [Test]
    public async Task EmailChange_WhenVersionStaleOrCooldownActive_Returns409()
    {
        var owner = await SeedOwnerAsync();

        using var stale = await RequestChangeAsync(owner.Id, NewEmail(), [0, 0, 0, 0, 0, 0, 0, 1]);
        using var first = await RequestChangeAsync(owner.Id, NewEmail(), owner.RowVersion);
        using var second = await RequestChangeAsync(owner.Id, NewEmail(), owner.RowVersion);

        await AssertProblemAsync(stale, HttpStatusCode.Conflict, "Common.ConcurrencyConflict");
        Assert.That(first.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        await AssertProblemAsync(second, HttpStatusCode.Conflict, "User.EmailChangeCooldown");
        Assert.That(_factory.FakeSmtpSender.SendCallCount, Is.EqualTo(1));
        Assert.That(await AuditsAsync(owner.Id), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task EmailChange_ReplacesOwnersPendingChallenge()
    {
        var owner = await SeedOwnerAsync();
        using var ownerClient = await LoginOwnerAsync(owner.Email);
        var version = await OwnerVersionAsync(ownerClient);
        var ownEmail = NewEmail();
        using var ownRequest = await ownerClient.PostAsJsonAsync("/api/account/recovery-email/request", new { email = ownEmail, rowVersion = version });
        Assert.That(ownRequest.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var ownCode = _factory.FakeSmtpSender.SentEmails.Single(e => e.Email == ownEmail).Code;
        await ExpireCooldownAsync(owner.Id);

        var representativeEmail = NewEmail();
        // The owner's sign-in changed the row version, so the representative reads the current one first.
        using var current = await _representative.GetFromJsonAsync<JsonDocument>($"/api/orchard-owners/{owner.Id}");
        var currentVersion = Convert.FromBase64String(current!.RootElement.GetProperty("rowVersion").GetString()!);
        using var replaced = await RequestChangeAsync(owner.Id, representativeEmail, currentVersion);
        Assert.That(replaced.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var representativeCode = _factory.FakeSmtpSender.SentEmails.Single(e => e.Email == representativeEmail).Code;

        using var oldCode = await ownerClient.PostAsJsonAsync("/api/account/recovery-email/confirm", new { email = ownEmail, code = ownCode, rowVersion = version });
        using var newCode = await ownerClient.PostAsJsonAsync("/api/account/recovery-email/confirm", new { email = representativeEmail, code = representativeCode, rowVersion = version });

        await AssertProblemAsync(oldCode, HttpStatusCode.BadRequest, "User.InvalidEmailChangeCode");
        Assert.That(newCode.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var me = await ownerClient.GetFromJsonAsync<JsonDocument>("/api/account/me");
        Assert.That(me!.RootElement.GetProperty("email").GetString(), Is.EqualTo(representativeEmail));
    }

    [Test]
    public async Task EmailChange_WhenSmtpFails_Returns500WithoutUsableCodeOrAudit()
    {
        var owner = await SeedOwnerAsync();
        var newEmail = NewEmail();
        string? attemptedCode = null;
        _factory.FakeSmtpSender.BeforeSendHook = (_, code) => { attemptedCode = code; return Task.CompletedTask; };
        _factory.FakeSmtpSender.ShouldFail = true;

        using var response = await RequestChangeAsync(owner.Id, newEmail, owner.RowVersion);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
        Assert.That(attemptedCode, Is.Not.Null);
        _factory.FakeSmtpSender.ShouldFail = false;
        _factory.FakeSmtpSender.BeforeSendHook = null;
        Assert.That(await AuditsAsync(owner.Id), Is.Empty);
        using var ownerClient = await LoginOwnerAsync(owner.Email);
        using var confirm = await ownerClient.PostAsJsonAsync("/api/account/recovery-email/confirm",
            new { email = newEmail, code = attemptedCode, rowVersion = await OwnerVersionAsync(ownerClient) });
        await AssertProblemAsync(confirm, HttpStatusCode.BadRequest, "User.InvalidEmailChangeCode");
    }

    [Test]
    public async Task EmailChange_WhenAnonymousOrOwnerCalls_IsRejected()
    {
        var owner = await SeedOwnerAsync();
        using var anonymous = _factory.CreateClient();
        using var ownerClient = await LoginOwnerAsync(owner.Email);
        var body = new { email = NewEmail(), reason = "Reason", rowVersion = Convert.ToBase64String(owner.RowVersion) };

        using var anonymousResponse = await anonymous.PostAsJsonAsync($"/api/orchard-owners/{owner.Id}/email-change", body);
        using var ownerResponse = await ownerClient.PostAsJsonAsync($"/api/orchard-owners/{owner.Id}/email-change", body);

        Assert.Multiple(() =>
        {
            Assert.That(anonymousResponse.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
            Assert.That(ownerResponse.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        });
        Assert.That(_factory.FakeSmtpSender.SendCallCount, Is.Zero);
    }

    private Task<HttpResponseMessage> RequestChangeAsync(Guid ownerId, string email, byte[] version)
        => _representative.PostAsJsonAsync($"/api/orchard-owners/{ownerId}/email-change", new
        {
            email,
            reason = "  Owner asked at the office  ",
            rowVersion = Convert.ToBase64String(version)
        });

    private async Task<User> SeedOwnerAsync(bool emailVerified = false, bool active = true, string role = Roles.OrchardOwner)
    {
        var suffix = Guid.NewGuid().ToString("N")[..10];
        var id = await TestAuthHelpers.SeedUserAsync(_factory, $"chg_{suffix}", $"chg_{suffix}@example.com", Password,
            role: role, phoneNumber: "09" + RandomNumberGenerator.GetInt32(100_000_000).ToString("D8", CultureInfo.InvariantCulture));
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var user = await db.Users.SingleAsync(u => u.Id == id);
        if (emailVerified)
        {
            user.MarkEmailVerified(DateTimeOffset.UtcNow);
        }

        if (!active)
        {
            user.Deactivate(DateTimeOffset.UtcNow);
        }

        await db.SaveChangesAsync();
        return await db.Users.AsNoTracking().SingleAsync(u => u.Id == id);
    }

    private async Task<HttpClient> LoginOwnerAsync(string identifier)
    {
        var client = _factory.CreateClient();
        using var login = await client.PostAsJsonAsync("/api/auth/login", new { Identifier = identifier, Password });
        Assert.That(login.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var auth = await login.Content.ReadFromJsonAsync<JsonDocument>();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", auth!.RootElement.GetProperty("accessToken").GetString());
        return client;
    }

    private static async Task<string> OwnerVersionAsync(HttpClient ownerClient)
    {
        using var me = await ownerClient.GetFromJsonAsync<JsonDocument>("/api/account/me");
        return me!.RootElement.GetProperty("rowVersion").GetString()!;
    }

    private async Task ExpireCooldownAsync(Guid ownerId)
    {
        // Advance only this owner's cooldown in the factory's isolated namespace; no wall-clock sleeps.
        var options = _factory.Services.GetRequiredService<IOptions<RedisOptions>>().Value;
        var redis = _factory.Services.GetRequiredService<IConnectionMultiplexer>().GetDatabase();
        await redis.KeyExpireAsync($"{options.KeyPrefix}:emailchange:{{{ownerId:N}}}:cooldown", TimeSpan.Zero);
    }

    private async Task<Guid> RepresentativeIdAsync()
    {
        using var me = await _representative.GetFromJsonAsync<JsonDocument>("/api/account/me");
        return me!.RootElement.GetProperty("id").GetGuid();
    }

    private async Task<List<ChangeHistory>> AuditsAsync(Guid ownerId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await db.ChangeHistories.AsNoTracking().Where(h => h.EntityId == ownerId).OrderBy(h => h.ChangedAt).ToListAsync();
    }

    private static string NewEmail() => $"new_{Guid.NewGuid():N}@example.com";

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string errorCode)
    {
        Assert.That(response.StatusCode, Is.EqualTo(status));
        using var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.That(problem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(errorCode));
    }
}
