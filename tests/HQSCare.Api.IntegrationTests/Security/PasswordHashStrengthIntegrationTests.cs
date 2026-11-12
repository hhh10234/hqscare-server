using System.Buffers.Binary;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Features.Auth.DTOs;
using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Security;

[TestFixture]
public class PasswordHashStrengthIntegrationTests
{
    private static readonly JsonSerializerOptions _jsonOptions = TestJsonOptions.CaseInsensitive;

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

    [Test]
    public async Task NewPasswordHash_HasAtLeast210000Iterations_IdentityV3Format()
    {
        // Arrange
        var unique = Guid.NewGuid().ToString("N")[..8];
        var username = $"user_{unique}";
        var email = $"hash_strength_{unique}@hqscare.com";
        const string password = "StrongPassword123!";

        // Act: Seed user using system password hasher
        var userId = await TestAuthHelpers.SeedUserAsync(_factory, username, email, password, fullName: "Hash Strength User", phoneNumber: "0901234567");

        // Read hash from DB
        using var scope = _factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var user = await dbContext.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
        Assert.That(user, Is.Not.Null);

        var bytes = Convert.FromBase64String(user!.PasswordHash);

        // Assert: Identity V3 format inspection
        Assert.Multiple(() =>
        {
            // Format marker byte 0 must be 0x01 (Identity V3)
            Assert.That(bytes[0], Is.EqualTo(0x01), "Header byte 0 must be 0x01 for Identity V3 format.");

            // PRF (bytes 1..4): 2 corresponds to HMACSHA512
            var prf = BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(1, 4));
            Assert.That(prf, Is.EqualTo(2u), "PRF must be 2 (HMACSHA512).");

            // Iteration count (bytes 5..8): >= 210,000 (OWASP 2023)
            var iterationCount = BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(5, 4));
            Assert.That(iterationCount, Is.GreaterThanOrEqualTo(210_000u), "New password hash must have at least 210,000 iterations.");
        });
    }

    [Test]
    public async Task Login_WhenUserHas100000IterationsHash_RehashesToAtLeast210000IterationsAndMaintainsExistingSessions()
    {
        // Arrange: Generate legacy 100,000 iteration hash using Identity V3 hasher
        var legacyHasher = new PasswordHasher<object>(new OptionsWrapper<PasswordHasherOptions>(new PasswordHasherOptions
        {
            CompatibilityMode = PasswordHasherCompatibilityMode.IdentityV3,
            IterationCount = 100_000
        }));

        var unique = Guid.NewGuid().ToString("N")[..8];
        var username = $"user_{unique}";
        var email = $"rehash_user_{unique}@hqscare.com";
        const string password = "MySecretPassword123!";
        var legacyHash = legacyHasher.HashPassword(new object(), password);

        // Verify legacy hash indeed has 100,000 iterations
        var legacyBytes = Convert.FromBase64String(legacyHash);
        Assert.That(BinaryPrimitives.ReadUInt32BigEndian(legacyBytes.AsSpan(5, 4)), Is.EqualTo(100_000u));

        // Seed user into database with legacy hash
        var user = User.Create(username, email, legacyHash, "Legacy Hash User");
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.Users.AddAsync(user);
            await db.SaveChangesAsync();
        }

        // Establish an existing active session (Session 1) BEFORE the login that triggers rehash
        var firstLoginResponse = await _client.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = password });
        Assert.That(firstLoginResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var session1Auth = await firstLoginResponse.Content.ReadFromJsonAsync<AuthResponseDto>(_jsonOptions);
        Assert.That(session1Auth, Is.Not.Null);

        // Reset the hash back to legacyHash in DB to specifically test rehash during subsequent login
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var u = await db.Users.FirstAsync(x => x.Id == user.Id);
            u.RehashPassword(legacyHash);
            await db.SaveChangesAsync();
        }

        // Act: Login with correct password -> triggers rehashing
        var loginResponse = await _client.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = password });
        Assert.That(loginResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var session2Auth = await loginResponse.Content.ReadFromJsonAsync<AuthResponseDto>(_jsonOptions);
        Assert.That(session2Auth, Is.Not.Null);

        // Assert 1: Database hash is upgraded to >= 210,000 iterations
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var updatedUser = await db.Users.AsNoTracking().FirstAsync(u => u.Id == user.Id);
            var updatedBytes = Convert.FromBase64String(updatedUser.PasswordHash);
            var upgradedIterations = BinaryPrimitives.ReadUInt32BigEndian(updatedBytes.AsSpan(5, 4));

            Assert.Multiple(() =>
            {
                Assert.That(updatedUser.PasswordHash, Is.Not.EqualTo(legacyHash));
                Assert.That(upgradedIterations, Is.GreaterThanOrEqualTo(210_000u),
                    "Rehashed password in DB must have at least 210,000 iterations.");
            });
        }

        // Assert 2: Subsequent login with the same password succeeds
        var subsequentLoginRes = await _client.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = password });
        Assert.That(subsequentLoginRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // Assert 3: Session 1 created BEFORE the rehash login is STILL VALID (access 200, refresh 200)
        // Access token test on /api/account/me
        using var profileRequest = new HttpRequestMessage(HttpMethod.Get, "/api/account/me");
        profileRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", session1Auth!.AccessToken);
        var profileResponse = await _client.SendAsync(profileRequest);
        Assert.That(profileResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK),
            "Pre-existing session access token must remain valid (not revoked by rehash).");

        // Refresh token test on /api/auth/refresh-token
        var refreshResponse = await _client.PostAsJsonAsync("/api/auth/refresh-token", new { RefreshToken = session1Auth.RefreshToken });
        Assert.That(refreshResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK),
            "Pre-existing session refresh token must remain valid (not revoked by rehash).");
    }

    [Test]
    public async Task Login_WhenPasswordIncorrect_DoesNotChangePasswordHash()
    {
        // Arrange
        var legacyHasher = new PasswordHasher<object>(new OptionsWrapper<PasswordHasherOptions>(new PasswordHasherOptions
        {
            CompatibilityMode = PasswordHasherCompatibilityMode.IdentityV3,
            IterationCount = 100_000
        }));

        var unique = Guid.NewGuid().ToString("N")[..8];
        var username = $"user_{unique}";
        var email = $"wrong_pw_user_{unique}@hqscare.com";
        const string correctPassword = "CorrectPassword123!";
        var legacyHash = legacyHasher.HashPassword(new object(), correctPassword);

        var user = User.Create(username, email, legacyHash, "Legacy User");
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.Users.AddAsync(user);
            await db.SaveChangesAsync();
        }

        // Act: Login with wrong password
        var loginResponse = await _client.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = "WrongPassword!" });
        Assert.That(loginResponse.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

        // Assert: Database hash is identical to legacyHash
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var currentUser = await db.Users.AsNoTracking().FirstAsync(u => u.Id == user.Id);
            Assert.That(currentUser.PasswordHash, Is.EqualTo(legacyHash),
                "Failed login must NOT change the password hash in the database.");
        }
    }
}
