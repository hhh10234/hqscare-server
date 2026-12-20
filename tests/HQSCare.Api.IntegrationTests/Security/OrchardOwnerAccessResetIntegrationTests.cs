using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Application.Features.Users.Contracts;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Security;
using HQSCare.Application.Features.Auth.Contracts;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Security;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NUnit.Framework;
using StackExchange.Redis;

namespace HQSCare.Api.IntegrationTests.Security;

[TestFixture]
public class OrchardOwnerAccessResetIntegrationTests
{
    private const string NewOwnerPassword = "LinkChosenOwnerPassword123!";

    [Test]
    public async Task ResetAccess_SendsOneTimeLink_RevokesSessions_AndLinkSetsNewPassword()
    {
        using var factory = new CustomWebApplicationFactory();
        using var representative = factory.CreateClient();
        var (actorToken, _, _, _, actorId) = await representative.CreateAndLoginUserAsync(factory, Roles.CooperativeRepresentative);
        representative.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", actorToken);
        using var owner = factory.CreateClient();
        var (ownerToken, username, email, password, ownerId) = await owner.CreateAndLoginUserAsync(factory, Roles.OrchardOwner);
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);
        var (rowVersion, originalHash) = await VerifyEmailAndLockAsync(factory, ownerId, username, lockOut: true);

        var response = await representative.PostAsJsonAsync($"/api/orchard-owners/{ownerId}/reset-access",
            new ResetOrchardOwnerAccessRequest(true, "Owner identity checked", rowVersion));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(response.Headers.CacheControl?.NoStore, Is.True);
        Assert.That(await response.Content.ReadAsStringAsync(), Is.Empty);
        var link = factory.FakeSmtpSender.SentEmails.Single(e => e.Email == email).Code;
        Assert.That(link, Does.StartWith(CustomWebApplicationFactory.FrontendBaseUrl + "/auth/reset-access?token="));
        var token = Uri.UnescapeDataString(link[(link.IndexOf("token=", StringComparison.Ordinal) + "token=".Length)..]);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var persisted = await db.Users.AsNoTracking().SingleAsync(u => u.Id == ownerId);
            var history = await db.ChangeHistories.AsNoTracking().SingleAsync(h => h.EntityId == ownerId && h.ChangedFields == "MustChangePassword,Sessions");
            Assert.Multiple(() =>
            {
                Assert.That(persisted.MustChangePassword, Is.True);
                Assert.That(persisted.HasTemporaryPassword, Is.False);
                Assert.That(persisted.PasswordHash, Is.EqualTo(originalHash), "Reset must not set a credential the representative could know.");
                Assert.That(history.ChangedBy, Is.EqualTo(actorId));
                Assert.That(history.Reason, Is.EqualTo("Owner identity checked"));
                Assert.That(history.NewValues + history.OldValues, Does.Not.Contain(token));
            });
            Assert.That(await scope.ServiceProvider.GetRequiredService<ILoginAttemptService>().IsLockedOutAsync(username), Is.False);
        }

        Assert.That((await owner.GetAsync("/api/account/me")).StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        owner.DefaultRequestHeaders.Authorization = null;
        using (var oldLogin = await owner.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = password }))
        {
            Assert.That(oldLogin.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            var auth = await oldLogin.Content.ReadFromJsonAsync<AuthResponse>(TestJsonOptions.CaseInsensitive);
            Assert.That(auth!.MustChangePassword, Is.True, "An owner who still knows the old password only reaches the password-change gate.");
            using var gated = factory.CreateClient();
            gated.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
            Assert.That((await gated.PutAsJsonAsync("/api/account/me", new { FullName = "Not Allowed", PhoneNumber = "0901234567", RowVersion = rowVersion })).StatusCode,
                Is.EqualTo(HttpStatusCode.Forbidden));
        }

        using var confirmed = await owner.PostAsJsonAsync("/api/auth/access-reset/confirm", new { token, newPassword = NewOwnerPassword });
        Assert.That(confirmed.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using (var newLogin = await owner.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = NewOwnerPassword }))
        {
            Assert.That(newLogin.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            var auth = await newLogin.Content.ReadFromJsonAsync<AuthResponse>(TestJsonOptions.CaseInsensitive);
            Assert.That(auth!.MustChangePassword, Is.False, "Setting the password through the link is the required change.");
        }

        Assert.That((await owner.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = password })).StatusCode,
            Is.EqualTo(HttpStatusCode.Unauthorized));
        using var replay = await owner.PostAsJsonAsync("/api/auth/access-reset/confirm", new { token, newPassword = "YetAnotherOwnerPassword123!" });
        await AssertProblemAsync(replay, HttpStatusCode.BadRequest, "User.InvalidAccessResetToken");
        using var finalScope = factory.Services.CreateScope();
        var audit = await finalScope.ServiceProvider.GetRequiredService<ApplicationDbContext>().ChangeHistories.AsNoTracking()
            .SingleAsync(h => h.EntityId == ownerId && h.ChangedFields == "Password,MustChangePassword");
        Assert.That(audit.ChangedBy, Is.EqualTo(ownerId));
    }

    [Test]
    public async Task ResetAndConfirm_NeverWriteTokenOrLinkToLogs()
    {
        var logs = new InMemoryLogSink();
        using var baseFactory = new CustomWebApplicationFactory();
        using var factory = baseFactory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddSingleton<Serilog.Core.ILogEventSink>(logs)));
        using var representative = factory.CreateClient();
        var (actorToken, _, _, _, _) = await representative.CreateAndLoginUserAsync(baseFactory, Roles.CooperativeRepresentative);
        representative.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", actorToken);
        using var owner = factory.CreateClient();
        var (_, username, email, _, ownerId) = await owner.CreateAndLoginUserAsync(baseFactory, Roles.OrchardOwner);
        var (rowVersion, _) = await VerifyEmailAndLockAsync(baseFactory, ownerId, username, lockOut: false);

        var attempted = new List<string>();
        baseFactory.FakeSmtpSender.BeforeSendHook = (_, link) => { attempted.Add(link); return Task.CompletedTask; };
        baseFactory.FakeSmtpSender.ShouldFail = true;
        using (var failed = await representative.PostAsJsonAsync($"/api/orchard-owners/{ownerId}/reset-access",
            new ResetOrchardOwnerAccessRequest(true, "Delivery failure", rowVersion)))
        {
            Assert.That(failed.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
        }

        baseFactory.FakeSmtpSender.ShouldFail = false;
        using (var reset = await representative.PostAsJsonAsync($"/api/orchard-owners/{ownerId}/reset-access",
            new ResetOrchardOwnerAccessRequest(true, "Delivered", rowVersion)))
        {
            Assert.That(reset.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }

        var token = TokenFrom(baseFactory.FakeSmtpSender.SentEmails.Last(e => e.Email == email).Code);
        using (var confirmed = await owner.PostAsJsonAsync("/api/auth/access-reset/confirm", new { token, newPassword = NewOwnerPassword }))
        {
            Assert.That(confirmed.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }

        Assert.That(attempted, Has.Count.EqualTo(2));
        var secrets = attempted.Select(TokenFrom).Append(NewOwnerPassword).ToList();
        var written = logs.Events.Select(e => e.RenderMessage(System.Globalization.CultureInfo.InvariantCulture) + " " + string.Join(" ", e.Properties.Values) + " " + e.Exception).ToList();
        Assert.That(written, Is.Not.Empty);
        Assert.That(written.Where(line => secrets.Any(secret => line.Contains(secret, StringComparison.Ordinal))), Is.Empty,
            "Reset tokens, links and passwords must never reach logs.");
    }

    [Test]
    public async Task ResetAccess_WhenEmailNotVerified_Returns409WithoutMail()
    {
        using var factory = new CustomWebApplicationFactory();
        using var representative = await RepresentativeAsync(factory);
        using var owner = factory.CreateClient();
        var (_, _, _, _, ownerId) = await owner.CreateAndLoginUserAsync(factory, Roles.OrchardOwner);
        var rowVersion = await RowVersionAsync(factory, ownerId);

        using var response = await representative.PostAsJsonAsync($"/api/orchard-owners/{ownerId}/reset-access",
            new ResetOrchardOwnerAccessRequest(true, "Identity checked", rowVersion));

        await AssertProblemAsync(response, HttpStatusCode.Conflict, "User.ContactEmailNotVerified");
        Assert.That(factory.FakeSmtpSender.SendCallCount, Is.Zero);
    }

    [Test]
    public async Task ResetAccess_WhenSmtpFails_Returns503WithoutRevokingOrFlagging()
    {
        using var factory = new CustomWebApplicationFactory();
        using var representative = await RepresentativeAsync(factory);
        using var owner = factory.CreateClient();
        var (ownerToken, username, _, _, ownerId) = await owner.CreateAndLoginUserAsync(factory, Roles.OrchardOwner);
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);
        var (rowVersion, _) = await VerifyEmailAndLockAsync(factory, ownerId, username, lockOut: false);
        string? attemptedLink = null;
        factory.FakeSmtpSender.BeforeSendHook = (_, link) => { attemptedLink = link; return Task.CompletedTask; };
        factory.FakeSmtpSender.ShouldFail = true;

        using var response = await representative.PostAsJsonAsync($"/api/orchard-owners/{ownerId}/reset-access",
            new ResetOrchardOwnerAccessRequest(true, "Identity checked", rowVersion));

        await AssertProblemAsync(response, HttpStatusCode.ServiceUnavailable, "User.AccessResetDeliveryFailed");
        factory.FakeSmtpSender.ShouldFail = false;
        Assert.That(attemptedLink, Is.Not.Null);
        Assert.That((await owner.GetAsync("/api/account/me")).StatusCode, Is.EqualTo(HttpStatusCode.OK), "Sessions stay valid when delivery fails.");
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.That((await db.Users.AsNoTracking().SingleAsync(u => u.Id == ownerId)).MustChangePassword, Is.False);
            Assert.That(await db.ChangeHistories.AnyAsync(h => h.EntityId == ownerId && h.ChangedFields == "MustChangePassword,Sessions"), Is.False);
        }

        var token = Uri.UnescapeDataString(attemptedLink![(attemptedLink.IndexOf("token=", StringComparison.Ordinal) + "token=".Length)..]);
        using var anonymous = factory.CreateClient();
        using var confirm = await anonymous.PostAsJsonAsync("/api/auth/access-reset/confirm", new { token, newPassword = NewOwnerPassword });
        await AssertProblemAsync(confirm, HttpStatusCode.BadRequest, "User.InvalidAccessResetToken");
    }

    [TestCase("replaced")]
    [TestCase("expired")]
    [TestCase("password-changed")]
    [TestCase("deactivated")]
    public async Task Link_WhenNoLongerValid_IsRejectedWithSingleSafeError(string variant)
    {
        using var factory = new CustomWebApplicationFactory();
        using var representative = await RepresentativeAsync(factory);
        using var owner = factory.CreateClient();
        var (_, username, email, _, ownerId) = await owner.CreateAndLoginUserAsync(factory, Roles.OrchardOwner);
        var (rowVersion, _) = await VerifyEmailAndLockAsync(factory, ownerId, username, lockOut: false);
        using (var first = await representative.PostAsJsonAsync($"/api/orchard-owners/{ownerId}/reset-access",
            new ResetOrchardOwnerAccessRequest(true, "First reset", rowVersion)))
        {
            Assert.That(first.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }

        var token = TokenFrom(factory.FakeSmtpSender.SentEmails.Last(e => e.Email == email).Code);
        string? replacementToken = null;
        switch (variant)
        {
            case "replaced":
                using (var second = await representative.PostAsJsonAsync($"/api/orchard-owners/{ownerId}/reset-access",
                    new ResetOrchardOwnerAccessRequest(true, "Second reset", await RowVersionAsync(factory, ownerId))))
                {
                    Assert.That(second.StatusCode, Is.EqualTo(HttpStatusCode.OK));
                }

                replacementToken = TokenFrom(factory.FakeSmtpSender.SentEmails.Last(e => e.Email == email).Code);
                break;
            case "expired":
                using (var scope = factory.Services.CreateScope())
                {
                    // Expire only this owner's link in the factory's isolated namespace; no wall-clock sleeps.
                    var options = scope.ServiceProvider.GetRequiredService<IOptions<RedisOptions>>().Value;
                    await scope.ServiceProvider.GetRequiredService<IConnectionMultiplexer>().GetDatabase()
                        .KeyExpireAsync($"{options.KeyPrefix}:accessreset:{{{ownerId:N}}}", TimeSpan.Zero);
                }

                break;
            case "password-changed":
                using (var scope = factory.Services.CreateScope())
                {
                    var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                    var user = await db.Users.SingleAsync(u => u.Id == ownerId);
                    user.ChangePassword(scope.ServiceProvider.GetRequiredService<IPasswordHasher>().HashPassword("ChangedElsewhere123!"), DateTimeOffset.UtcNow);
                    await db.SaveChangesAsync();
                }

                break;
            case "deactivated":
                using (var status = await representative.PutAsJsonAsync($"/api/orchard-owners/{ownerId}/status",
                    new { isActive = false, reason = "Suspended", rowVersion = await RowVersionAsync(factory, ownerId) }))
                {
                    Assert.That(status.StatusCode, Is.EqualTo(HttpStatusCode.OK));
                }

                break;
        }

        using var anonymous = factory.CreateClient();
        using var rejected = await anonymous.PostAsJsonAsync("/api/auth/access-reset/confirm", new { token, newPassword = NewOwnerPassword });

        await AssertProblemAsync(rejected, HttpStatusCode.BadRequest, "User.InvalidAccessResetToken");
        if (replacementToken is not null)
        {
            using var accepted = await anonymous.PostAsJsonAsync("/api/auth/access-reset/confirm", new { token = replacementToken, newPassword = NewOwnerPassword });
            Assert.That(accepted.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }
    }

    [Test]
    public async Task Link_WhenTwoConfirmsRace_OnlyOneSucceeds()
    {
        using var factory = new CustomWebApplicationFactory();
        using var representative = await RepresentativeAsync(factory);
        using var owner = factory.CreateClient();
        var (_, username, email, _, ownerId) = await owner.CreateAndLoginUserAsync(factory, Roles.OrchardOwner);
        var (rowVersion, _) = await VerifyEmailAndLockAsync(factory, ownerId, username, lockOut: false);
        using (var reset = await representative.PostAsJsonAsync($"/api/orchard-owners/{ownerId}/reset-access",
            new ResetOrchardOwnerAccessRequest(true, "Race reset", rowVersion)))
        {
            Assert.That(reset.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }

        var token = TokenFrom(factory.FakeSmtpSender.SentEmails.Single(e => e.Email == email).Code);
        using var first = factory.CreateClient();
        using var second = factory.CreateClient();

        var responses = await Task.WhenAll(
            first.PostAsJsonAsync("/api/auth/access-reset/confirm", new { token, newPassword = NewOwnerPassword }),
            second.PostAsJsonAsync("/api/auth/access-reset/confirm", new { token, newPassword = "RacingOwnerPassword123!" }));

        try
        {
            Assert.That(responses.Count(r => r.StatusCode == HttpStatusCode.OK), Is.EqualTo(1));
            Assert.That(responses.Count(r => r.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Conflict), Is.EqualTo(1));
        }
        finally
        {
            foreach (var r in responses)
            {
                r.Dispose();
            }
        }
    }

    [Test]
    public async Task Confirm_WhenInputInvalidOrRateLimited_ReturnsCatalogErrors()
    {
        using var factory = new CustomWebApplicationFactory();
        using var host = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("RateLimiting:Policies:AccessResetConfirm:PermitLimit", "2");
            builder.UseSetting("RateLimiting:Policies:AccessResetConfirm:WindowSeconds", "3600");
        });
        using var client = host.CreateClient();

        using var malformed = await client.PostAsJsonAsync("/api/auth/access-reset/confirm", new { token = "not-a-token", newPassword = NewOwnerPassword });
        using var weak = await client.PostAsJsonAsync("/api/auth/access-reset/confirm", new { token = "", newPassword = "weak" });
        using var limited = await client.PostAsJsonAsync("/api/auth/access-reset/confirm", new { token = "not-a-token", newPassword = NewOwnerPassword });

        await AssertProblemAsync(malformed, HttpStatusCode.BadRequest, "Common.ValidationFailed");
        using (var problem = JsonDocument.Parse(await malformed.Content.ReadAsStringAsync()))
        {
            Assert.That(problem.RootElement.GetProperty("validationErrors").EnumerateArray()
                .Any(e => e.GetProperty("code").GetString() == "Auth.AccessResetToken.InvalidFormat"), Is.True);
        }

        using (var problem = JsonDocument.Parse(await weak.Content.ReadAsStringAsync()))
        {
            var codes = problem.RootElement.GetProperty("validationErrors").EnumerateArray().Select(e => e.GetProperty("code").GetString()).ToList();
            Assert.That(codes, Does.Contain("Auth.AccessResetToken.Required"));
            Assert.That(codes.Any(c => c!.StartsWith("User.NewPassword.", StringComparison.Ordinal)), Is.True);
        }

        await AssertProblemAsync(limited, HttpStatusCode.TooManyRequests, "Common.TooManyRequests");
    }

    [Test]
    public async Task ResetAccess_WhenPostCommitUnlockFails_LinkStaysInactiveAndFreshVersionRetrySucceeds()
    {
        var observation = new UnlockObservation();
        using var factory = new ObservedUnlockFactory(observation);
        using var representative = await RepresentativeAsync(factory);
        using var owner = factory.CreateClient();
        var (_, username, email, _, ownerId) = await owner.CreateAndLoginUserAsync(factory, Roles.OrchardOwner);
        var (originalVersion, _) = await VerifyEmailAndLockAsync(factory, ownerId, username, lockOut: true);
        observation.FailUnlock = true;

        using var failed = await representative.PostAsJsonAsync($"/api/orchard-owners/{ownerId}/reset-access",
            new ResetOrchardOwnerAccessRequest(true, "First reset attempt", originalVersion));

        Assert.Multiple(() =>
        {
            Assert.That(failed.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
            Assert.That(failed.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
            Assert.That(observation.UnlockCalls, Is.EqualTo(1));
        });
        var firstToken = TokenFrom(factory.FakeSmtpSender.SentEmails.Single(e => e.Email == email).Code);
        using (var anonymous = factory.CreateClient())
        using (var deadLink = await anonymous.PostAsJsonAsync("/api/auth/access-reset/confirm", new { token = firstToken, newPassword = NewOwnerPassword }))
        {
            await AssertProblemAsync(deadLink, HttpStatusCode.BadRequest, "User.InvalidAccessResetToken");
        }

        observation.FailUnlock = false;
        var retryVersion = await RowVersionAsync(factory, ownerId);
        Assert.That(retryVersion.SequenceEqual(originalVersion), Is.False, "The first attempt committed before the unlock failed.");
        using var retry = await representative.PostAsJsonAsync($"/api/orchard-owners/{ownerId}/reset-access",
            new ResetOrchardOwnerAccessRequest(true, "Retry after unlock failure", retryVersion));
        Assert.That(retry.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var secondToken = TokenFrom(factory.FakeSmtpSender.SentEmails.Last(e => e.Email == email).Code);
        using var client = factory.CreateClient();
        using var confirmed = await client.PostAsJsonAsync("/api/auth/access-reset/confirm", new { token = secondToken, newPassword = NewOwnerPassword });
        Assert.That(confirmed.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var scope = factory.Services.CreateScope();
        Assert.That(await scope.ServiceProvider.GetRequiredService<ILoginAttemptService>().IsLockedOutAsync(username), Is.False);
    }

    private static async Task<HttpClient> RepresentativeAsync(CustomWebApplicationFactory factory)
    {
        var client = factory.CreateClient();
        var (token, _, _, _, _) = await client.CreateAndLoginUserAsync(factory, Roles.CooperativeRepresentative);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static async Task<(byte[] RowVersion, string PasswordHash)> VerifyEmailAndLockAsync(
        CustomWebApplicationFactory factory, Guid ownerId, string username, bool lockOut)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var user = await db.Users.SingleAsync(u => u.Id == ownerId);
        user.MarkEmailVerified(DateTimeOffset.UtcNow);
        await db.SaveChangesAsync();
        if (lockOut)
        {
            var attempts = scope.ServiceProvider.GetRequiredService<ILoginAttemptService>();
            for (var i = 0; i < 5; i++)
            {
                await attempts.RecordFailureAsync(username);
            }

            Assert.That(await attempts.IsLockedOutAsync(username), Is.True);
        }

        var persisted = await db.Users.AsNoTracking().SingleAsync(u => u.Id == ownerId);
        return (persisted.RowVersion, persisted.PasswordHash);
    }

    private static async Task<byte[]> RowVersionAsync(CustomWebApplicationFactory factory, Guid ownerId)
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Users.AsNoTracking()
            .Where(u => u.Id == ownerId).Select(u => u.RowVersion).SingleAsync();
    }

    private static string TokenFrom(string link)
        => Uri.UnescapeDataString(link[(link.IndexOf("token=", StringComparison.Ordinal) + "token=".Length)..]);

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string errorCode)
    {
        Assert.That(response.StatusCode, Is.EqualTo(status));
        using var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.That(problem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(errorCode));
    }

    [Test]
    public async Task ResetAccess_WhenActorIsOwnerOrAnonymous_DeniesRequestWithoutChangingPassword()
    {
        using var factory = new CustomWebApplicationFactory();
        using var owner = factory.CreateClient();
        var (token, _, _, _, ownerId) = await owner.CreateAndLoginUserAsync(factory, Roles.OrchardOwner);
        byte[] rowVersion;
        string originalHash;
        using (var scope = factory.Services.CreateScope())
        {
            var user = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Users.AsNoTracking().SingleAsync(u => u.Id == ownerId);
            rowVersion = user.RowVersion;
            originalHash = user.PasswordHash;
        }
        var request = new ResetOrchardOwnerAccessRequest(true, "Identity checked", rowVersion);
        var anonymous = await owner.PostAsJsonAsync($"/api/orchard-owners/{ownerId}/reset-access", request);
        Assert.That(anonymous.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var forbidden = await owner.PostAsJsonAsync($"/api/orchard-owners/{ownerId}/reset-access", request);
        Assert.That(forbidden.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        using var checkScope = factory.Services.CreateScope();
        var persisted = await checkScope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Users.AsNoTracking().SingleAsync(u => u.Id == ownerId);
        Assert.That(persisted.PasswordHash == originalHash, Is.True);
        Assert.That(persisted.HasTemporaryPassword, Is.False);
    }

    [Test]
    public async Task LoginReadBeforeReset_WhenResetCommitsFirst_CannotCommitOldPasswordSession()
    {
        using var factory = new CustomWebApplicationFactory();
        using var client = factory.CreateClient();
        var (_, _, _, _, ownerId) = await client.CreateAndLoginUserAsync(factory, Roles.OrchardOwner);
        using var loginScope = factory.Services.CreateScope();
        using var resetScope = factory.Services.CreateScope();
        var loginDb = loginScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var resetDb = resetScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        // Force both paths to read before either commits rather than rely on request timing.
        var loginUser = await loginDb.Users.SingleAsync(u => u.Id == ownerId);
        var resetUser = await resetDb.Users.SingleAsync(u => u.Id == ownerId);
        var oldSession = Guid.NewGuid();
        Assert.That(loginUser.RegisterSuccessfulLogin(oldSession).IsSuccess, Is.True);
        // Since DELTA-UC007-009 §5 the reset commit sets the password-change gate and revokes sessions (no temporary password).
        resetUser.RequirePasswordChange();
        resetUser.RevokeAllRefreshTokens(resetScope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow());

        await resetDb.SaveChangesAsync();
        var save = await loginScope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync();
        Assert.That(save.IsFailure, Is.True);
        Assert.That(save.Error.Code, Is.EqualTo("Common.ConcurrencyConflict"));
        using var checkScope = factory.Services.CreateScope();
        var persisted = await checkScope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Users.AsNoTracking().SingleAsync(u => u.Id == ownerId);
        Assert.Multiple(() =>
        {
            Assert.That(persisted.LastAuthenticatedSessionId, Is.Not.EqualTo(oldSession));
            Assert.That(persisted.MustChangePassword, Is.True);
            Assert.That(persisted.HasTemporaryPassword, Is.False);
        });
    }

    [Test]
    public async Task TemporaryLogin_WhenTwoContextsReadSameVersion_OnlyOneConsumptionCommits()
    {
        using var factory = new CustomWebApplicationFactory();
        using var client = factory.CreateClient();
        var (_, _, _, _, ownerId) = await client.CreateAndLoginUserAsync(factory, Roles.OrchardOwner);
        using (var setupScope = factory.Services.CreateScope())
        {
            var setupDb = setupScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var user = await setupDb.Users.SingleAsync(u => u.Id == ownerId);
            var hash = setupScope.ServiceProvider.GetRequiredService<IPasswordHasher>().HashPassword("TestTemporaryPassword123!");
            user.SetTemporaryPassword(hash, setupScope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow());
            await setupDb.SaveChangesAsync();
        }

        using var firstScope = factory.Services.CreateScope();
        using var secondScope = factory.Services.CreateScope();
        var firstDb = firstScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var secondDb = secondScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var first = await firstDb.Users.SingleAsync(u => u.Id == ownerId);
        var second = await secondDb.Users.SingleAsync(u => u.Id == ownerId);
        var firstSession = Guid.NewGuid();
        Assert.That(first.RegisterSuccessfulLogin(firstSession).IsSuccess, Is.True);
        Assert.That(second.RegisterSuccessfulLogin(Guid.NewGuid()).IsSuccess, Is.True);

        await firstDb.SaveChangesAsync();
        Assert.That(async () => await secondDb.SaveChangesAsync(), Throws.TypeOf<DbUpdateConcurrencyException>());
        using var checkScope = factory.Services.CreateScope();
        var persisted = await checkScope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Users.AsNoTracking().SingleAsync(u => u.Id == ownerId);
        Assert.That(persisted.LastAuthenticatedSessionId, Is.EqualTo(firstSession));
        Assert.That(persisted.TemporaryPasswordConsumed, Is.True);
    }

    [Test]
    public async Task LoginHttp_WhenResetCommitsBeforeLoginSave_ReturnsConflictWithoutTokens()
    {
        var barrier = new LoginSaveBarrier();
        using var factory = new LoginBarrierFactory(barrier);
        using var representative = factory.CreateClient();
        var (actorToken, _, _, _, _) = await representative.CreateAndLoginUserAsync(factory, Roles.CooperativeRepresentative);
        representative.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", actorToken);
        using var owner = factory.CreateClient();
        var (_, username, _, password, ownerId) = await owner.CreateAndLoginUserAsync(factory, Roles.OrchardOwner);
        var (rowVersion, _) = await VerifyEmailAndLockAsync(factory, ownerId, username, lockOut: false);

        barrier.Arm(ownerId);
        var loginTask = owner.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = password });
        HttpResponseMessage loginResponse;
        try
        {
            await barrier.FirstArrived.WaitAsync(TimeSpan.FromSeconds(15));
            var reset = await representative.PostAsJsonAsync($"/api/orchard-owners/{ownerId}/reset-access",
                new ResetOrchardOwnerAccessRequest(true, "Identity checked during login race", rowVersion));
            Assert.That(reset.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }
        finally
        {
            barrier.Release();
            loginResponse = await loginTask.WaitAsync(TimeSpan.FromSeconds(15));
        }
        using (loginResponse)
        {
            Assert.That(loginResponse.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            using var problem = JsonDocument.Parse(await loginResponse.Content.ReadAsStringAsync());
            Assert.That(problem.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ConcurrencyConflict"));
            Assert.That(problem.RootElement.TryGetProperty("accessToken", out _), Is.False);
            Assert.That(problem.RootElement.TryGetProperty("refreshToken", out _), Is.False);
        }
        using var checkScope = factory.Services.CreateScope();
        var persisted = await checkScope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Users.AsNoTracking()
            .Include(u => u.RefreshTokens).SingleAsync(u => u.Id == ownerId);
        Assert.That(persisted.MustChangePassword, Is.True);
        Assert.That(persisted.HasTemporaryPassword, Is.False);
        Assert.That(persisted.RefreshTokens.All(t => t.IsRevoked), Is.True);
    }

    [Test]
    public async Task TemporaryLoginHttp_WhenBothRequestsReachSave_OnlyOneReceivesTokens()
    {
        var barrier = new LoginSaveBarrier();
        using var factory = new LoginBarrierFactory(barrier);
        using var firstClient = factory.CreateClient();
        using var secondClient = factory.CreateClient();
        var (_, username, _, _, ownerId) = await firstClient.CreateAndLoginUserAsync(factory, Roles.OrchardOwner);
        const string temporaryPassword = "HttpRaceTemporaryPassword123!";
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var user = await db.Users.Include(u => u.RefreshTokens).SingleAsync(u => u.Id == ownerId);
            user.SetTemporaryPassword(scope.ServiceProvider.GetRequiredService<IPasswordHasher>().HashPassword(temporaryPassword),
                scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow());
            await db.SaveChangesAsync();
        }

        barrier.Arm(ownerId);
        var firstTask = firstClient.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = temporaryPassword });
        Task<HttpResponseMessage>? secondTask = null;
        HttpResponseMessage first;
        HttpResponseMessage? second = null;
        try
        {
            await barrier.FirstArrived.WaitAsync(TimeSpan.FromSeconds(15));
            secondTask = secondClient.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = temporaryPassword });
            await barrier.SecondArrived.WaitAsync(TimeSpan.FromSeconds(15));
        }
        finally
        {
            barrier.Release();
            first = await firstTask.WaitAsync(TimeSpan.FromSeconds(15));
            if (secondTask is not null)
            {
                second = await secondTask.WaitAsync(TimeSpan.FromSeconds(15));
            }
        }
        using (first)
        using (second)
        {
            Assert.That(second, Is.Not.Null);
            Assert.That(first.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(second!.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            var auth = await first.Content.ReadFromJsonAsync<AuthResponse>(TestJsonOptions.CaseInsensitive);
            Assert.That(auth, Is.Not.Null);
            Assert.That(auth!.MustChangePassword, Is.True);
            using var problem = JsonDocument.Parse(await second.Content.ReadAsStringAsync());
            Assert.That(problem.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ConcurrencyConflict"));
            Assert.That(problem.RootElement.TryGetProperty("accessToken", out _), Is.False);
            Assert.That(problem.RootElement.TryGetProperty("refreshToken", out _), Is.False);
        }
        using var checkScope = factory.Services.CreateScope();
        var persisted = await checkScope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Users.AsNoTracking()
            .Include(u => u.RefreshTokens).SingleAsync(u => u.Id == ownerId);
        Assert.That(persisted.TemporaryPasswordConsumed, Is.True);
        Assert.That(persisted.RefreshTokens.Count(t => !t.IsRevoked), Is.EqualTo(1));
    }

    private sealed class LoginSaveBarrier : SaveChangesInterceptor
    {
        private readonly TaskCompletionSource _firstArrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _secondArrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _firstCommitted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private Guid _targetId;
        private Guid _firstContextId;
        private int _arrivals;

        public Task FirstArrived => _firstArrived.Task;
        public Task SecondArrived => _secondArrived.Task;

        public void Arm(Guid targetId) => _targetId = targetId;

        public void Release() => _release.TrySetResult();

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            var context = eventData.Context!;
            // SavingChanges interceptors run before EF's automatic change detection.
            context.ChangeTracker.DetectChanges();
            // Reset does not modify this property; only the target login requests enter the barrier.
            var login = context.ChangeTracker.Entries<User>().Any(e =>
                e.Entity.Id == _targetId && e.Property(u => u.LastAuthenticatedSessionId).IsModified);
            if (!login)
            {
                return result;
            }
            var arrival = Interlocked.Increment(ref _arrivals);
            if (arrival == 1)
            {
                _firstContextId = context.ContextId.InstanceId;
                _firstArrived.TrySetResult();
                await _release.Task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);
            }
            else if (arrival == 2)
            {
                _secondArrived.TrySetResult();
                // Keep both original versions, but deterministically commit the first request first.
                await _firstCommitted.Task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);
            }
            return result;
        }

        public override ValueTask<int> SavedChangesAsync(
            SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
        {
            if (eventData.Context!.ContextId.InstanceId == _firstContextId)
            {
                _firstCommitted.TrySetResult();
            }
            return ValueTask.FromResult(result);
        }
    }

    private sealed class LoginBarrierFactory(LoginSaveBarrier barrier) : CustomWebApplicationFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureServices(services =>
                services.AddDbContext<ApplicationDbContext>(options => options.AddInterceptors(barrier)));
        }
    }

    private sealed class UnlockObservation
    {
        public Func<Task>? BeforeUnlock { get; set; }
        public bool FailUnlock { get; set; }
        public int UnlockCalls { get; set; }
        public bool CommittedResetObserved { get; set; }
        public bool CommittedAuditObserved { get; set; }
    }

    private sealed class ObservedUnlockFactory(UnlockObservation observation) : CustomWebApplicationFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureServices(services =>
            {
                var registration = services.Single(d => d.ServiceType == typeof(ILoginAttemptService));
                services.Remove(registration);
                services.AddScoped<ILoginAttemptService>(provider =>
                {
                    var inner = (ILoginAttemptService)ActivatorUtilities.CreateInstance(provider, registration.ImplementationType!);
                    return new ObservedUnlockService(inner, observation);
                });
            });
        }
    }

    private sealed class ObservedUnlockService(ILoginAttemptService inner, UnlockObservation observation) : ILoginAttemptService
    {
        public int LockoutMinutes => inner.LockoutMinutes;

        public Task<bool> IsLockedOutAsync(string normalizedEmail, CancellationToken ct = default) =>
            inner.IsLockedOutAsync(normalizedEmail, ct);

        public Task<LoginFailureResult> RecordFailureAsync(string normalizedEmail, CancellationToken ct = default) =>
            inner.RecordFailureAsync(normalizedEmail, ct);

        public Task ResetAsync(string normalizedEmail, CancellationToken ct = default) =>
            inner.ResetAsync(normalizedEmail, ct);

        public async Task<bool> TryUnlockAsync(string normalizedEmail, CancellationToken ct = default)
        {
            observation.UnlockCalls++;
            if (observation.BeforeUnlock is { } callback)
            {
                await callback();
            }
            if (observation.FailUnlock)
            {
                throw new StackExchange.Redis.RedisConnectionException(
                    StackExchange.Redis.ConnectionFailureType.UnableToConnect, "Injected post-commit unlock failure.");
            }
            return await inner.TryUnlockAsync(normalizedEmail, ct);
        }
    }
}
