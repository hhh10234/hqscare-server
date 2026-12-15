using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Security;
using HQSCare.Application.Features.Users.Contracts;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Constants;
using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Security;
using HQSCare.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Logging;
using NUnit.Framework;
using Serilog.Core;
using StackExchange.Redis;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public sealed class RecoveryEmailChangeIntegrationTests
{
    private CustomWebApplicationFactory _factory = null!;
    private HttpClient _client = null!;
    private UserProfileResponse _profile = null!;
    private FakeSmtpEmailSender _smtp = null!;
    private string _newEmail = null!;
    private InMemoryLogSink _logs = null!;
    private Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> _host = null!;
    private Func<Task>? _beforeConsume;
    private EmailSaveFailureInterceptor _saveFailure = null!;
    private bool _redisUnavailable;

    [SetUp]
    public async Task SetUp()
    {
        _factory = new CustomWebApplicationFactory();
        _logs = new InMemoryLogSink();
        _beforeConsume = null;
        _redisUnavailable = false;
        _saveFailure = new EmailSaveFailureInterceptor();
        _host = _factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.AddSingleton<ILogEventSink>(_logs);
            services.AddSingleton<IInterceptor>(_saveFailure);
            var registration = services.Single(d => d.ServiceType == typeof(IRecoveryEmailChangeService));
            services.RemoveAll<IRecoveryEmailChangeService>();
            services.AddScoped<IRecoveryEmailChangeService>(sp => new HookedEmailChangeService(
                (IRecoveryEmailChangeService)ActivatorUtilities.CreateInstance(sp, registration.ImplementationType!),
                () => _beforeConsume?.Invoke() ?? Task.CompletedTask,
                () => _redisUnavailable));
        }));
        _client = _host.CreateClient();
        var (token, _, _, _) = await _client.CreateAndLoginCustomerAsync(_factory);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        _profile = (await _client.GetFromJsonAsync<UserProfileResponse>("/api/account/me"))!;
        _smtp = _factory.FakeSmtpSender;
        _newEmail = $"changed_{Guid.NewGuid():N}@example.com";
    }

    [TearDown]
    public void TearDown()
    {
        _client.Dispose();
        _host.Dispose();
        _factory.Dispose();
    }

    [Test]
    public async Task Confirm_WhenCodeValid_UpdatesOnlyAfterVerificationAndAudits()
    {
        var code = await RequestCodeAsync();
        await AssertEmailAsync(_profile.Email, false);

        using var response = await ConfirmAsync(code);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        await AssertEmailAsync(_newEmail, true);
        using var replay = await ConfirmAsync(code);
        Assert.That(replay.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
    }

    [Test]
    public async Task Confirm_WhenWrongCodeExhaustsAttempts_RejectsCorrectCodeAndDoesNotSave()
    {
        var code = await RequestCodeAsync();
        var wrong = code == "000000" ? "111111" : "000000";
        for (var i = 0; i < 5; i++)
        {
            using var response = await ConfirmAsync(wrong);
            await AssertInvalidCodeAsync(response);
        }

        using var correct = await ConfirmAsync(code);
        await AssertInvalidCodeAsync(correct);
        await AssertEmailAsync(_profile.Email, false);
    }

    [Test]
    public async Task Confirm_WhenChallengeExpires_RejectsWithoutSaving()
    {
        var code = await RequestCodeAsync();
        // Expire only this actor's challenge in this factory's isolated namespace; no wall-clock sleeps.
        var options = _host.Services.GetRequiredService<IOptions<RedisOptions>>().Value;
        var redis = _host.Services.GetRequiredService<IConnectionMultiplexer>().GetDatabase();
        await redis.KeyExpireAsync($"{options.KeyPrefix}:emailchange:{{{_profile.Id:N}}}", TimeSpan.Zero);

        using var response = await ConfirmAsync(code);

        await AssertInvalidCodeAsync(response);
        await AssertEmailAsync(_profile.Email, false);
    }

    [Test]
    public async Task Confirm_WhenNewEmailDoesNotMatchChallenge_RejectsWithoutSaving()
    {
        var code = await RequestCodeAsync();
        using var response = await _client.PostAsJsonAsync("/api/account/recovery-email/confirm", new
        {
            Email = $"different_{Guid.NewGuid():N}@example.com",
            Code = code,
            _profile.RowVersion
        });

        await AssertInvalidCodeAsync(response);
        await AssertEmailAsync(_profile.Email, false);
    }

    [Test]
    public async Task Confirm_WhenAnotherActorUsesCode_RejectsWithoutSaving()
    {
        var code = await RequestCodeAsync();
        using var other = _factory.CreateClient();
        var (token, _, _, _) = await other.CreateAndLoginCustomerAsync(_factory);
        other.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var profile = (await other.GetFromJsonAsync<UserProfileResponse>("/api/account/me"))!;
        using var response = await other.PostAsJsonAsync("/api/account/recovery-email/confirm", new
        {
            Email = _newEmail,
            Code = code,
            profile.RowVersion
        });

        await AssertInvalidCodeAsync(response);
        await AssertEmailAsync(_profile.Email, false);
    }

    [Test]
    public async Task Confirm_WhenProfileChangedAfterSend_RejectsStaleChallenge()
    {
        var code = await RequestCodeAsync();
        using var update = await _client.PutAsJsonAsync("/api/account/me", new
        {
            FullName = "Updated While Challenge Pending",
            _profile.PhoneNumber,
            _profile.RowVersion
        });
        Assert.That(update.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var stale = await ConfirmAsync(code);
        Assert.That(stale.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        var latest = (await _client.GetFromJsonAsync<UserProfileResponse>("/api/account/me"))!;
        using var forgedVersion = await _client.PostAsJsonAsync("/api/account/recovery-email/confirm", new
        {
            Email = _newEmail,
            Code = code,
            latest.RowVersion
        });
        await AssertInvalidCodeAsync(forgedVersion);
        using var scope = _host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await db.Users.Where(u => u.Id == _profile.Id).Select(u => u.Email).SingleAsync(), Is.EqualTo(_profile.Email));
    }

    [Test]
    public async Task Request_WhenSmtpFails_DoesNotActivateCodeOrChangeEmail()
    {
        string? attemptedCode = null;
        _smtp.BeforeSendHook = (_, code) => { attemptedCode = code; return Task.CompletedTask; };
        _smtp.ShouldFail = true;
        using var response = await _client.PostAsJsonAsync("/api/account/recovery-email/request", new
        {
            Email = _newEmail,
            _profile.RowVersion
        });
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
        Assert.That(attemptedCode is not null, Is.True);
        using var confirm = await ConfirmAsync(attemptedCode!);
        await AssertInvalidCodeAsync(confirm);
        await AssertEmailAsync(_profile.Email, false);
    }

    [Test]
    public async Task Request_WhenOlderSmtpCompletesAfterReplacement_DoesNotActivateOldChallenge()
    {
        var firstEmail = _newEmail;
        var arrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        string? firstCode = null;
        _smtp.BeforeSendHook = async (email, code) =>
        {
            if (email == firstEmail)
            {
                firstCode = code;
                arrived.TrySetResult();
                await release.Task.WaitAsync(TimeSpan.FromSeconds(20));
            }
        };
        var firstSend = _client.PostAsJsonAsync("/api/account/recovery-email/request", new
        {
            Email = firstEmail,
            _profile.RowVersion
        });
        try
        {
            await arrived.Task.WaitAsync(TimeSpan.FromSeconds(10));
            var options = _host.Services.GetRequiredService<IOptions<RedisOptions>>().Value;
            var redis = _host.Services.GetRequiredService<IConnectionMultiplexer>().GetDatabase();
            // Advance only this actor's cooldown boundary; the pending send remains paused.
            await redis.KeyExpireAsync($"{options.KeyPrefix}:emailchange:{{{_profile.Id:N}}}:cooldown", TimeSpan.Zero);
            _newEmail = $"replacement_{Guid.NewGuid():N}@example.com";
            var replacementCode = await RequestCodeAsync();
            release.TrySetResult();
            using var oldResponse = await firstSend;
            Assert.That(oldResponse.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            using var oldConfirm = await _client.PostAsJsonAsync("/api/account/recovery-email/confirm", new
            {
                Email = firstEmail,
                Code = firstCode,
                _profile.RowVersion
            });
            await AssertInvalidCodeAsync(oldConfirm);
            await AssertEmailAsync(_profile.Email, false);
            using var replacement = await ConfirmAsync(replacementCode);
            Assert.That(replacement.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            await AssertEmailAsync(_newEmail, true);
        }
        finally
        {
            release.TrySetResult();
            using var completed = await firstSend;
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Confirm_WhenDatabaseChangesAfterPreflight_RollsBackAndKeepsCodeConsumed(bool emailBecomesTaken)
    {
        var code = await RequestCodeAsync();
        var interleaved = false;
        _beforeConsume = async () =>
        {
            if (emailBecomesTaken)
            {
                await TestAuthHelpers.SeedUserAsync(_factory, $"late_duplicate_{Guid.NewGuid():N}",
                    _newEmail, "OtherPassword123!");
            }
            else
            {
                using var mutation = _host.Services.CreateScope();
                var db = mutation.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var user = await db.Users.SingleAsync(u => u.Id == _profile.Id);
                user.UpdateDetails("Concurrent Profile Change", user.Email, user.PhoneNumber);
                await db.SaveChangesAsync();
            }

            interleaved = true;
        };
        using var response = await ConfirmAsync(code);
        Assert.That(interleaved, Is.True, "The database mutation must occur after handler preflight.");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        using var verification = _host.Services.CreateScope();
        var freshDb = verification.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persisted = await freshDb.Users.AsNoTracking().SingleAsync(u => u.Id == _profile.Id);
        Assert.Multiple(() =>
        {
            Assert.That(persisted.Email, Is.EqualTo(_profile.Email));
            Assert.That(persisted.FullName, Is.EqualTo(emailBecomesTaken ? _profile.FullName : "Concurrent Profile Change"));
        });
        Assert.That(await freshDb.ChangeHistories.CountAsync(h => h.EntityId == _profile.Id), Is.Zero);
        var service = verification.ServiceProvider.GetRequiredService<IRecoveryEmailChangeService>();
        _beforeConsume = null;
        Assert.That((await service.VerifyAndConsumeAsync(_profile.Id, _newEmail, _profile.RowVersion, code)).IsValid, Is.False);
    }

    [Test]
    public async Task Request_WhenRepeated_EnforcesActorCooldown()
    {
        await RequestCodeAsync();
        using var repeat = await _client.PostAsJsonAsync("/api/account/recovery-email/request", new
        {
            Email = $"another_{Guid.NewGuid():N}@example.com",
            _profile.RowVersion
        });
        Assert.That(repeat.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That(_smtp.SendCallCount, Is.EqualTo(1));
        await AssertEmailAsync(_profile.Email, false);
    }

    [Test]
    public async Task Confirm_WhenEmailTakenAfterSend_DoesNotSaveOrConsumeCode()
    {
        var code = await RequestCodeAsync();
        await TestAuthHelpers.SeedUserAsync(_factory, $"other_{Guid.NewGuid():N}", _newEmail, "OtherPassword123!");
        using var response = await ConfirmAsync(code);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        using var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.That(problem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("User.EmailAlreadyExists"));
        await AssertEmailAsync(_profile.Email, false);
        using var scope = _host.Services.CreateScope();
        var changes = scope.ServiceProvider.GetRequiredService<IRecoveryEmailChangeService>();
        Assert.That((await changes.VerifyAndConsumeAsync(_profile.Id, _newEmail, _profile.RowVersion, code)).IsValid, Is.True,
            "Duplicate-email rejection must happen before consuming the valid challenge.");
    }

    [Test]
    public async Task Confirm_WhenReplayedWithOldVersion_DoesNotCommitTwice()
    {
        var code = await RequestCodeAsync();
        using var first = await ConfirmAsync(code);
        using var second = await ConfirmAsync(code);
        Assert.Multiple(() =>
        {
            Assert.That(first.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(second.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        });
        await AssertEmailAsync(_newEmail, true);
    }

    [Test]
    public async Task Confirm_WhenBothRequestsReachConsume_OnlyOneCommits()
    {
        var code = await RequestCodeAsync();
        var arrived = 0;
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _beforeConsume = async () =>
        {
            if (Interlocked.Increment(ref arrived) == 2)
            {
                release.TrySetResult();
            }

            await release.Task.WaitAsync(TimeSpan.FromSeconds(10));
        };

        var responses = await Task.WhenAll(ConfirmAsync(code), ConfirmAsync(code));
        try
        {
            Assert.Multiple(() =>
            {
                Assert.That(arrived, Is.EqualTo(2));
                Assert.That(responses.Count(r => r.StatusCode == HttpStatusCode.OK), Is.EqualTo(1));
                Assert.That(responses.Count(r => r.StatusCode == HttpStatusCode.BadRequest), Is.EqualTo(1));
            });
            await AssertEmailAsync(_newEmail, true);
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }
    }

    [Test]
    public async Task Confirm_WhenSqlSaveFails_RollsBackEmailAndAuditWithoutRestoringCode()
    {
        var code = await RequestCodeAsync();
        _saveFailure.Enabled = true;
        using var response = await ConfirmAsync(code);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
        _saveFailure.Enabled = false;
        await AssertEmailAsync(_profile.Email, false);
        using var replay = await ConfirmAsync(code);
        await AssertInvalidCodeAsync(replay);
        await AssertEmailAsync(_profile.Email, false);
    }

    [Test]
    public async Task Confirm_WhenAuditForeignKeyFails_RollsBackEmailAndAuditButKeepsCodeConsumed()
    {
        var code = await RequestCodeAsync();
        _saveFailure.InvalidAuditActor = true;
        using var response = await ConfirmAsync(code);
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
            Assert.That(response.Content.Headers.ContentType!.MediaType, Is.EqualTo("application/problem+json"));
            Assert.That(_saveFailure.AuditFaultInjected, Is.True);
            Assert.That(_logs.Events.Any(e => e.Exception is DbUpdateException
            { InnerException: Microsoft.Data.SqlClient.SqlException { Number: 547 } }), Is.True,
                "SQL Server must reject the audit foreign key, not a pre-save exception.");
        });
        _saveFailure.InvalidAuditActor = false;
        await AssertEmailAsync(_profile.Email, false);
        using (var verification = _host.Services.CreateScope())
        {
            var db = verification.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var version = await db.Users.AsNoTracking().Where(u => u.Id == _profile.Id)
                .Select(u => u.RowVersion).SingleAsync();
            Assert.That(version, Is.EqualTo(_profile.RowVersion));
        }

        using var replay = await ConfirmAsync(code);
        await AssertInvalidCodeAsync(replay);
        await AssertEmailAsync(_profile.Email, false);
    }

    [TestCase("request")]
    [TestCase("confirm")]
    public async Task EmailChange_WhenRedisBoundaryFails_DoesNotSaveAndCanRetryAfterRecovery(string action)
    {
        var code = action == "confirm" ? await RequestCodeAsync() : null;
        var sendsBeforeFailure = _smtp.SendCallCount;
        _redisUnavailable = true;
        using var response = await _client.PostAsJsonAsync($"/api/account/recovery-email/{action}", new
        {
            Email = _newEmail,
            Code = code,
            _profile.RowVersion
        });
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
            Assert.That(response.Content.Headers.ContentType!.MediaType, Is.EqualTo("application/problem+json"));
            Assert.That(_smtp.SendCallCount, Is.EqualTo(sendsBeforeFailure));
            Assert.That(_logs.Events.Any(e => e.Exception is RedisConnectionException), Is.True);
        });
        await AssertEmailAsync(_profile.Email, false);
        _redisUnavailable = false;
        code ??= await RequestCodeAsync();
        using var retry = await ConfirmAsync(code);
        Assert.That(retry.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        await AssertEmailAsync(_newEmail, true);
    }

    [Test]
    public async Task Confirm_WhenReplayedWithFreshVersion_RejectsConsumedCode()
    {
        var code = await RequestCodeAsync();
        using var first = await ConfirmAsync(code);
        Assert.That(first.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var latest = (await _client.GetFromJsonAsync<UserProfileResponse>("/api/account/me"))!;
        using var replay = await _client.PostAsJsonAsync("/api/account/recovery-email/confirm", new
        {
            Email = _newEmail,
            Code = code,
            latest.RowVersion
        });
        await AssertInvalidCodeAsync(replay);
        await AssertEmailAsync(_newEmail, true);
    }

    [TestCase("request")]
    [TestCase("confirm")]
    public async Task EmailChange_WhenAnonymous_ReturnsUnauthorizedWithoutSending(string action)
    {
        using var anonymous = _host.CreateClient();
        using var response = await anonymous.PostAsJsonAsync($"/api/account/recovery-email/{action}", new
        {
            Email = _newEmail,
            Code = "000000",
            _profile.RowVersion
        });
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(_smtp.SendCallCount, Is.Zero);
        await AssertEmailAsync(_profile.Email, false);
    }

    [TestCase("request")]
    [TestCase("confirm")]
    public async Task EmailChange_WhenRequiredFieldsOmitted_ReturnsCatalogValidationWithoutSending(string action)
    {
        using var response = await _client.PostAsJsonAsync($"/api/account/recovery-email/{action}", new { });
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();
        var errors = problem!.RootElement.GetProperty("validationErrors").EnumerateArray()
            .Select(e => e.GetProperty("code").GetString()).ToArray();
        Assert.That(errors, Does.Contain("User.Email.Required"));
        Assert.That(errors, Does.Contain("User.RowVersion.Required"));
        if (action == "confirm")
        {
            Assert.That(errors, Does.Contain("User.Code.Required"));
        }

        Assert.That(_smtp.SendCallCount, Is.Zero);
        await AssertEmailAsync(_profile.Email, false);
    }

    [TestCase("12345")]
    [TestCase("abcdef")]
    [TestCase("1234567")]
    public async Task Confirm_WhenCodeFormatInvalid_DoesNotConsumeValidChallenge(string invalidCode)
    {
        var code = await RequestCodeAsync();
        using var invalid = await ConfirmAsync(invalidCode);
        Assert.That(invalid.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using var problem = await invalid.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.That(problem!.RootElement.GetProperty("validationErrors").EnumerateArray()
            .Select(e => e.GetProperty("code").GetString()), Does.Contain("User.Code.InvalidFormat"));
        using var valid = await ConfirmAsync(code);
        Assert.That(valid.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        await AssertEmailAsync(_newEmail, true);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task PasswordReset_WhenContactChanges_RejectsPreviouslyIssuedCode(bool restoreOriginalEmail)
    {
        const string resetCode = "482731";
        using (var scope = _host.Services.CreateScope())
        {
            var options = scope.ServiceProvider.GetRequiredService<IOptions<RedisOptions>>().Value;
            var redis = scope.ServiceProvider.GetRequiredService<IConnectionMultiplexer>().GetDatabase();
            var emailHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(_profile.Email)));
            var codeHash = PasswordResetCodeBinding.Hash(_profile.Id, _profile.RowVersion, resetCode);
            // Seed the active-code boundary without depending on the asynchronous delivery worker.
            await redis.ScriptEvaluateAsync(
                "redis.call('HMSET', KEYS[1], 'generation', '1', 'codeHash', ARGV[1], 'failedAttempts', '0'); redis.call('EXPIRE', KEYS[1], 600); return 1",
                [$"{options.KeyPrefix}:pwdreset:active:{emailHash}"], [codeHash]);
        }

        var emailCode = await RequestCodeAsync();
        using var changed = await ConfirmAsync(emailCode);
        Assert.That(changed.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        Guid resetTargetId;
        using (var scope = _host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            if (restoreOriginalEmail)
            {
                // A direct representative-style update must not resurrect an older recovery code.
                var original = await db.Users.SingleAsync(u => u.Id == _profile.Id);
                original.UpdateDetails(original.FullName, _profile.Email, original.PhoneNumber);
                await db.SaveChangesAsync();
                resetTargetId = original.Id;
            }
            else
            {
                resetTargetId = await TestAuthHelpers.SeedUserAsync(_factory, $"replacement_{Guid.NewGuid():N}",
                    _profile.Email, "ReplacementPassword123!");
            }
        }

        string beforeHash;
        using (var scope = _host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            beforeHash = await db.Users.Where(u => u.Id == resetTargetId).Select(u => u.PasswordHash).SingleAsync();
        }

        using var response = await _client.PostAsJsonAsync("/api/auth/password-reset/confirm", new
        {
            Email = _profile.Email,
            Code = resetCode,
            NewPassword = "MustNotBeSaved123!"
        });
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized),
            "A code issued before a contact change must not reset the current email owner's password.");
        using var verification = _host.Services.CreateScope();
        var freshDb = verification.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var unchanged = await freshDb.Users.Where(u => u.Id == resetTargetId).Select(u => u.PasswordHash).SingleAsync();
        Assert.That(unchanged == beforeHash, Is.True, "The password must remain unchanged.");
    }

    [Test]
    public async Task PasswordReset_WhenEmailChangesDuringSmtp_DeliveredCodeCannotResetNewOwner()
    {
        // Polling worker is disabled by default in test factory; one manually driven production attempt owns the barrier.
        var emailCode = await RequestCodeAsync();
        _smtp.Reset();
        var emailChanged = false;
        _smtp.BeforeSendHook = async (email, _) =>
        {
            Assert.That(email, Is.EqualTo(_profile.Email));
            using var changed = await ConfirmAsync(emailCode);
            Assert.That(changed.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            await TestAuthHelpers.SeedUserAsync(_factory, $"race_owner_{Guid.NewGuid():N}",
                _profile.Email, "RaceOwnerPassword123!");
            emailChanged = true;
        };
        using (var scope = _host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.PasswordResetCoordinations.Add(PasswordResetCoordination.Create(_profile.Id, 1));
            db.PasswordResetDeliveries.Add(PasswordResetDelivery.Create(_profile.Id, 1, DateTimeOffset.UtcNow));
            await db.SaveChangesAsync();
        }

        var worker = new PasswordResetDeliveryWorker(
            _host.Services.GetRequiredService<IServiceScopeFactory>(),
            _host.Services.GetRequiredService<TimeProvider>(),
            _host.Services.GetRequiredService<ILogger<PasswordResetDeliveryWorker>>());
        Assert.That(await worker.ProcessNextJobAsync(CancellationToken.None), Is.True);
        Assert.That(emailChanged, Is.True, "The contact change must occur inside the SMTP send attempt.");
        var sent = _smtp.SentEmails.Single(e => e.Email == _profile.Email);
        using var response = await _client.PostAsJsonAsync("/api/auth/password-reset/confirm", new
        {
            Email = _profile.Email,
            Code = sent.Code,
            NewPassword = "MustNotReplacePassword123!"
        });
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        using var verification = _host.Services.CreateScope();
        var freshDb = verification.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var replacement = await freshDb.Users.AsNoTracking().SingleAsync(u => u.Email == _profile.Email);
        var hasher = verification.ServiceProvider.GetRequiredService<IPasswordHasher>();
        Assert.That(hasher.VerifyHashedPassword(replacement.PasswordHash, "RaceOwnerPassword123!"),
            Is.Not.EqualTo(PasswordCheckResult.Failed));
    }

    [Test]
    public async Task Confirm_WhenRepresentativeChangesContact_RejectsPendingSelfServiceChallenge()
    {
        var code = await RequestCodeAsync();
        using var representative = _host.CreateClient();
        var (token, _, _, _, representativeId) = await representative.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        representative.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        // Since DELTA-UC007-009 §3 a representative can no longer set the email directly; any representative edit
        // (here the phone) still changes the version and must invalidate the owner's pending self-service code.
        var directPhone = "09" + RandomNumberGenerator.GetInt32(100_000_000).ToString("D8", System.Globalization.CultureInfo.InvariantCulture);
        using var update = await representative.PutAsJsonAsync($"/api/orchard-owners/{_profile.Id}", new
        {
            _profile.FullName,
            PhoneNumber = directPhone,
            _profile.RowVersion
        });
        Assert.That(update.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(_smtp.SendCallCount, Is.EqualTo(1), "The representative's direct update must not send another OTP.");
        using var stale = await ConfirmAsync(code);
        Assert.That(stale.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        var latest = (await _client.GetFromJsonAsync<UserProfileResponse>("/api/account/me"))!;
        using var forgedVersion = await _client.PostAsJsonAsync("/api/account/recovery-email/confirm", new
        {
            Email = _newEmail,
            Code = code,
            latest.RowVersion
        });
        await AssertInvalidCodeAsync(forgedVersion);
        using var verification = _host.Services.CreateScope();
        var freshDb = verification.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await freshDb.Users.Where(u => u.Id == _profile.Id).Select(u => u.Email).SingleAsync(), Is.EqualTo(_profile.Email));
        var history = await freshDb.ChangeHistories.AsNoTracking().Where(h => h.EntityId == _profile.Id).ToListAsync();
        Assert.That(history, Has.Count.EqualTo(1));
        Assert.That(history[0].ChangedBy, Is.EqualTo(representativeId));
        Assert.That(history[0].ChangedFields, Is.EqualTo("PhoneNumber"));
    }

    [Test]
    public async Task Confirm_WhenActorIsRepresentative_VerifiesTheirOwnEmail()
    {
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        _profile = (await _client.GetFromJsonAsync<UserProfileResponse>("/api/account/me"))!;
        var code = await RequestCodeAsync();
        using var response = await ConfirmAsync(code);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        await AssertEmailAsync(_newEmail, true);
    }

    [TestCase("request")]
    [TestCase("confirm")]
    public async Task EmailChange_WhenPasswordChangeRequired_IsForbiddenWithoutSending(string action)
    {
        using (var scope = _host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var user = await db.Users.SingleAsync(u => u.Id == _profile.Id);
            user.RequirePasswordChange();
            await db.SaveChangesAsync();
        }

        using var response = await _client.PostAsJsonAsync($"/api/account/recovery-email/{action}", new
        {
            Email = _newEmail,
            Code = "123456",
            _profile.RowVersion
        });
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(_smtp.SendCallCount, Is.Zero);
        await AssertEmailAsync(_profile.Email, false);
    }

    private sealed class HookedEmailChangeService(
        IRecoveryEmailChangeService inner, Func<Task> beforeConsume, Func<bool> redisUnavailable)
        : IRecoveryEmailChangeService
    {
        public Task<bool> TrySendCodeAsync(Guid actorId, string email, byte[] rowVersion, Guid? initiatedBy, CancellationToken ct = default)
        {
            ThrowIfRedisUnavailable();
            return inner.TrySendCodeAsync(actorId, email, rowVersion, initiatedBy, ct);
        }

        public async Task<EmailChangeVerification> VerifyAndConsumeAsync(Guid actorId, string email, byte[] rowVersion, string code, CancellationToken ct = default)
        {
            ThrowIfRedisUnavailable();
            await beforeConsume();
            return await inner.VerifyAndConsumeAsync(actorId, email, rowVersion, code, ct);
        }

        private void ThrowIfRedisUnavailable()
        {
            if (redisUnavailable())
            {
                throw new RedisConnectionException(ConnectionFailureType.UnableToConnect,
                    "Injected recovery email Redis boundary failure.");
            }
        }
    }

    private sealed class EmailSaveFailureInterceptor : SaveChangesInterceptor
    {
        public bool Enabled { get; set; }
        public bool InvalidAuditActor { get; set; }
        public bool AuditFaultInjected { get; private set; }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (Enabled)
            {
                throw new InvalidOperationException("Simulated recovery email SQL save failure.");
            }

            if (InvalidAuditActor)
            {
                var audit = eventData.Context!.ChangeTracker.Entries<ChangeHistory>()
                    .Single(e => e.State == EntityState.Added);
                audit.Property(h => h.ChangedBy).CurrentValue = Guid.NewGuid();
                AuditFaultInjected = true;
            }

            return ValueTask.FromResult(result);
        }
    }

    private async Task<string> RequestCodeAsync()
    {
        using var response = await _client.PostAsJsonAsync("/api/account/recovery-email/request", new
        {
            Email = "  " + _newEmail.ToUpperInvariant() + "  ",
            _profile.RowVersion
        });
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK),
            string.Join(" | ", _logs.Events.Where(e => e.Exception is not null)
                .Select(e => e.Exception!.GetType().Name + ": " +
                    (e.Exception.Message.Contains("wrong number of arguments", StringComparison.OrdinalIgnoreCase)
                        ? "Redis command arity mismatch" : e.Exception.StackTrace))));
        return _smtp.SentEmails.Single(e => e.Email == _newEmail).Code;
    }

    private Task<HttpResponseMessage> ConfirmAsync(string code)
        => _client.PostAsJsonAsync("/api/account/recovery-email/confirm", new { Email = _newEmail, Code = code, _profile.RowVersion });

    private static async Task AssertInvalidCodeAsync(HttpResponseMessage response)
    {
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.That(problem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("User.InvalidEmailChangeCode"));
    }

    private async Task AssertEmailAsync(string expected, bool auditExpected)
    {
        using var scope = _host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var user = await db.Users.AsNoTracking().SingleAsync(u => u.Id == _profile.Id);
        var audit = await db.ChangeHistories.AsNoTracking().Where(h => h.EntityId == _profile.Id).ToListAsync();
        Assert.Multiple(() =>
        {
            Assert.That(user.Email, Is.EqualTo(expected));
            Assert.That(user.EmailVerifiedAt.HasValue, Is.EqualTo(auditExpected));
            Assert.That(user.FullName, Is.EqualTo(_profile.FullName));
            Assert.That(user.PhoneNumber, Is.EqualTo(_profile.PhoneNumber));
            Assert.That(audit.Count, Is.EqualTo(auditExpected ? 1 : 0));
        });
        if (auditExpected)
        {
            Assert.Multiple(() =>
            {
                Assert.That(audit[0].ChangedFields, Is.EqualTo("Email,EmailVerifiedAt"));
                Assert.That(audit[0].ChangedBy, Is.EqualTo(_profile.Id));
            });
        }
    }
}
