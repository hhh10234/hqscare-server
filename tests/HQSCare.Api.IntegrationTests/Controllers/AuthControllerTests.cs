using System.Buffers.Binary;
using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Features.Auth.DTOs;
using HQSCare.Application.Features.Users.DTOs;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public class AuthControllerTests
{
    private static readonly JsonSerializerOptions JsonOptions = TestJsonOptions.CaseInsensitive;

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
    public async Task Login_WithValidAdminCredentials_ReturnsOkAndJwtTokens()
    {
        // Arrange
        var request = new
        {
            Email = _factory.SeedAdminEmail,
            Password = _factory.SeedAdminPassword
        };

        // Act
        var response = await _client.PostAsJsonAsync("/api/auth/login", request);
        var result = await response.Content.ReadFromJsonAsync<AuthResponseDto>(JsonOptions);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(result, Is.Not.Null);
            Assert.That(result!.AccessToken, Is.Not.Empty);
            Assert.That(result.RefreshToken, Is.Not.Empty);
            Assert.That(result.Role, Is.EqualTo("Admin"));
        });
    }

    [Test]
    public async Task Login_WithUppercaseAndPaddedEmail_ReturnsOkAndJwtTokens()
    {
        // Arrange: Email with surrounding spaces and uppercase letters
        var paddedEmail = $"  {_factory.SeedAdminEmail!.ToUpperInvariant()}  ";
        var request = new
        {
            Email = paddedEmail,
            Password = _factory.SeedAdminPassword
        };

        // Act
        var response = await _client.PostAsJsonAsync("/api/auth/login", request);
        var result = await response.Content.ReadFromJsonAsync<AuthResponseDto>(JsonOptions);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(result, Is.Not.Null);
            Assert.That(result!.AccessToken, Is.Not.Empty);
            Assert.That(result.Role, Is.EqualTo("Admin"));
        });
    }

    [Test]
    public async Task Login_WithInvalidPassword_ReturnsUnauthorized()
    {
        // Arrange: Use a dedicated test user to avoid polluting admin lockout state
        var testEmail = $"user_wrongpw_{Guid.NewGuid():N}@hqscare.com";
        var password = "CorrectPassword123!";
        var registerRequest = new
        {
            Email = testEmail,
            Password = password,
            FullName = "Wrong PW Test User"
        };
        var regResponse = await _client.PostAsJsonAsync("/api/auth/register", registerRequest);
        Assert.That(regResponse.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        var request = new
        {
            Email = testEmail,
            Password = "WrongPassword123!"
        };

        // Act
        var response = await _client.PostAsJsonAsync("/api/auth/login", request);
        var jsonDoc = await response.Content.ReadFromJsonAsync<JsonDocument>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
            Assert.That(jsonDoc, Is.Not.Null);
            Assert.That(jsonDoc!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("User.InvalidCredentials"));
        });
    }

    [Test]
    public async Task Register_WithValidData_ReturnsCreatedAndCanLogin()
    {
        // Arrange
        var uniqueEmail = $"user_{Guid.NewGuid():N}@hqscare.com";
        var password = "StrongPassword123!";
        var registerRequest = new
        {
            Email = uniqueEmail,
            Password = password,
            FullName = "Integration Test User",
            PhoneNumber = "0987654321"
        };

        // Act 1: Register
        var registerResponse = await _client.PostAsJsonAsync("/api/auth/register", registerRequest);

        // Assert 1
        Assert.That(registerResponse.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        // Act 2: Login with the registered user
        var loginRequest = new
        {
            Email = uniqueEmail,
            Password = password
        };
        var loginResponse = await _client.PostAsJsonAsync("/api/auth/login", loginRequest);
        var result = await loginResponse.Content.ReadFromJsonAsync<AuthResponseDto>(JsonOptions);

        // Assert 2
        Assert.Multiple(() =>
        {
            Assert.That(loginResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(result, Is.Not.Null);
            Assert.That(result!.AccessToken, Is.Not.Empty);
            Assert.That(result.Role, Is.EqualTo("Customer"));
        });
    }

    [Test]
    public async Task Register_WhenCalled_StoresSecurePasswordHashInDatabase()
    {
        // Arrange
        var password = "SecurePassword123!";
        var email1 = $"hash_user1_{Guid.NewGuid():N}@hqscare.com";
        var email2 = $"hash_user2_{Guid.NewGuid():N}@hqscare.com";

        var registerRequest1 = new
        {
            Email = email1,
            Password = password,
            FullName = "Hash User One"
        };
        var registerRequest2 = new
        {
            Email = email2,
            Password = password,
            FullName = "Hash User Two"
        };

        // Act
        var response1 = await _client.PostAsJsonAsync("/api/auth/register", registerRequest1);
        var response2 = await _client.PostAsJsonAsync("/api/auth/register", registerRequest2);

        Assert.Multiple(() =>
        {
            Assert.That(response1.StatusCode, Is.EqualTo(HttpStatusCode.Created));
            Assert.That(response2.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        });

        // Read PasswordHash from DB
        string hash1;
        string hash2;
        using (var scope = _factory.Services.CreateScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var user1 = await dbContext.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Email == email1);
            var user2 = await dbContext.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Email == email2);

            Assert.That(user1, Is.Not.Null);
            Assert.That(user2, Is.Not.Null);

            hash1 = user1!.PasswordHash;
            hash2 = user2!.PasswordHash;
        }

        // Assert: Different from plain text password and different from each other
        Assert.Multiple(() =>
        {
            Assert.That(hash1, Is.Not.EqualTo(password));
            Assert.That(hash2, Is.Not.EqualTo(password));
            Assert.That(hash1, Is.Not.EqualTo(hash2), "Two users with the same password must have different hashes due to random salt.");
        });

        // Assert: Identity V3 format inspection
        var bytes1 = Convert.FromBase64String(hash1);
        var bytes2 = Convert.FromBase64String(hash2);

        Assert.Multiple(() =>
        {
            // Format marker byte 0 must be 0x01 (Identity V3)
            Assert.That(bytes1[0], Is.EqualTo(0x01));
            Assert.That(bytes2[0], Is.EqualTo(0x01));

            // PRF (bytes 1..4): 2 corresponds to KeyDerivationPrf.HMACSHA512
            var prf1 = BinaryPrimitives.ReadUInt32BigEndian(bytes1.AsSpan(1, 4));
            var prf2 = BinaryPrimitives.ReadUInt32BigEndian(bytes2.AsSpan(1, 4));
            Assert.That(prf1, Is.EqualTo(2u));
            Assert.That(prf2, Is.EqualTo(2u));

            // Iteration count (bytes 5..8): >= 100,000
            var iter1 = BinaryPrimitives.ReadUInt32BigEndian(bytes1.AsSpan(5, 4));
            var iter2 = BinaryPrimitives.ReadUInt32BigEndian(bytes2.AsSpan(5, 4));
            Assert.That(iter1, Is.GreaterThanOrEqualTo(100_000u));
            Assert.That(iter2, Is.GreaterThanOrEqualTo(100_000u));
        });
    }

    [Test]
    public async Task RefreshToken_WithValidToken_ReturnsRotatedTokens()
    {
        // Arrange: Login as admin to obtain a refresh token
        var loginRequest = new
        {
            Email = _factory.SeedAdminEmail,
            Password = _factory.SeedAdminPassword
        };
        var loginResponse = await _client.PostAsJsonAsync("/api/auth/login", loginRequest);
        var authData = await loginResponse.Content.ReadFromJsonAsync<AuthResponseDto>(JsonOptions);
        Assert.That(authData, Is.Not.Null);

        var refreshRequest = new
        {
            RefreshToken = authData!.RefreshToken
        };

        // Act
        var refreshResponse = await _client.PostAsJsonAsync("/api/auth/refresh-token", refreshRequest);
        var rotatedData = await refreshResponse.Content.ReadFromJsonAsync<AuthResponseDto>(JsonOptions);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(refreshResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(rotatedData, Is.Not.Null);
            Assert.That(rotatedData!.AccessToken, Is.Not.Empty);
            Assert.That(rotatedData.RefreshToken, Is.Not.Empty);
            Assert.That(rotatedData.RefreshToken, Is.Not.EqualTo(authData.RefreshToken));
        });
    }

    [Test]
    public async Task GetMyProfile_WithoutToken_ReturnsUnauthorized()
    {
        // Act
        var response = await _client.GetAsync("/api/account/me");

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task GetMyProfile_WithValidAdminToken_ReturnsProfile()
    {
        // Arrange: Login as admin
        var loginRequest = new
        {
            Email = _factory.SeedAdminEmail,
            Password = _factory.SeedAdminPassword
        };
        var loginResponse = await _client.PostAsJsonAsync("/api/auth/login", loginRequest);
        var authData = await loginResponse.Content.ReadFromJsonAsync<AuthResponseDto>(JsonOptions);
        Assert.That(authData, Is.Not.Null);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", authData!.AccessToken);

        // Act
        var response = await _client.GetAsync("/api/account/me");
        var profile = await response.Content.ReadFromJsonAsync<UserProfileDto>(JsonOptions);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(profile, Is.Not.Null);
            Assert.That(profile!.Email, Is.EqualTo(_factory.SeedAdminEmail));
            Assert.That(profile.Role, Is.EqualTo("Admin"));
        });
    }

    [Test]
    public async Task GetMyProfile_WithoutToken_ReturnsUnauthorizedProblemDetails()
    {
        // Arrange
        _client.DefaultRequestHeaders.Authorization = null;

        // Act
        var response = await _client.GetAsync("/api/account/me");
        var jsonDoc = await response.Content.ReadFromJsonAsync<JsonDocument>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
            Assert.That(jsonDoc, Is.Not.Null);
            Assert.That(jsonDoc!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Auth.Unauthorized"));
            Assert.That(jsonDoc.RootElement.GetProperty("title").GetString(), Is.EqualTo("Unauthorized"));
            Assert.That(jsonDoc.RootElement.GetProperty("status").GetInt32(), Is.EqualTo(401));
            Assert.That(jsonDoc.RootElement.TryGetProperty("traceId", out _), Is.True);
        });
    }

    [Test]
    public async Task Register_WithEmptyEmail_ReturnsBadRequestWithValidationErrorsContainingEmailRequired()
    {
        // Arrange
        var request = new
        {
            Email = string.Empty,
            Password = "Password@123",
            FullName = "Test User"
        };

        // Act
        var response = await _client.PostAsJsonAsync("/api/auth/register", request);
        var jsonDoc = await response.Content.ReadFromJsonAsync<JsonDocument>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(jsonDoc, Is.Not.Null);

            var root = jsonDoc!.RootElement;
            Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ValidationFailed"));
            Assert.That(root.TryGetProperty("validationErrors", out var validationErrorsProp), Is.True);

            var codes = new List<string>();
            foreach (var item in validationErrorsProp.EnumerateArray())
            {
                if (item.TryGetProperty("code", out var codeProp) && codeProp.GetString() is { } code)
                {
                    codes.Add(code);
                }
            }

            Assert.That(codes, Does.Contain("User.Email.Required"));
        });
    }

    [Test]
    public async Task Register_WithDuplicateEmail_ReturnsConflictWithEmailAlreadyExists()
    {
        // Arrange
        var email = $"dup_{Guid.NewGuid():N}@hqscare.com";
        var password = "StrongPassword123!";
        var originalRequest = new
        {
            Email = email,
            Password = password,
            FullName = "Original User",
            PhoneNumber = "0912345678"
        };

        // Act 1: First registration -> 201 Created
        var firstResponse = await _client.PostAsJsonAsync("/api/auth/register", originalRequest);
        Assert.That(firstResponse.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        // Act 2: Second registration with exact same email -> 409 Conflict with User.EmailAlreadyExists
        var duplicateExactRequest = new
        {
            Email = email,
            Password = "AnotherPassword123!",
            FullName = "Duplicate User",
            PhoneNumber = "0987654321"
        };
        var secondResponse = await _client.PostAsJsonAsync("/api/auth/register", duplicateExactRequest);
        var doc2 = await secondResponse.Content.ReadFromJsonAsync<JsonDocument>();

        Assert.Multiple(() =>
        {
            Assert.That(secondResponse.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            Assert.That(doc2, Is.Not.Null);
            Assert.That(doc2!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("User.EmailAlreadyExists"));
        });

        // Act 3: Third registration with UPPERCASE email variant -> 409 Conflict with User.EmailAlreadyExists
        var uppercaseEmail = email.ToUpperInvariant();
        var duplicateUpperRequest = new
        {
            Email = uppercaseEmail,
            Password = "YetAnotherPassword123!",
            FullName = "Uppercase Duplicate User",
            PhoneNumber = "0911223344"
        };
        var thirdResponse = await _client.PostAsJsonAsync("/api/auth/register", duplicateUpperRequest);
        var doc3 = await thirdResponse.Content.ReadFromJsonAsync<JsonDocument>();

        Assert.Multiple(() =>
        {
            Assert.That(thirdResponse.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            Assert.That(doc3, Is.Not.Null);
            Assert.That(doc3!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("User.EmailAlreadyExists"));
        });
    }

    [Test]
    public async Task Authorize_WithIdenticalClaims_ValidKeyReturnsOkAndDifferentKeyReturnsUnauthorized()
    {
        // Arrange: Register a real user to obtain a real user ID
        var email = $"jwttest_{Guid.NewGuid():N}@hqscare.com";
        var password = "StrongPassword123!";
        var registerRequest = new
        {
            Email = email,
            Password = password,
            FullName = "JWT Verification User"
        };
        var regResponse = await _client.PostAsJsonAsync("/api/auth/register", registerRequest);
        Assert.That(regResponse.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        // Retrieve the real user from DB
        Guid userId;
        using (var scope = _factory.Services.CreateScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var user = await dbContext.Users.AsNoTracking().FirstAsync(u => u.Email == email);
            userId = user.Id;
        }

        const string issuer = "HQSCare";
        const string audience = "HQSCareClient";
        var expiresAt = DateTime.UtcNow.AddMinutes(15);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, userId.ToString()),
            new(ClaimTypes.NameIdentifier, userId.ToString()),
            new(JwtRegisteredClaimNames.Email, email),
            new(ClaimTypes.Role, "Customer"),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new("sid", Guid.NewGuid().ToString()),
            new("iat_ms", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture)),
        };

        var tokenHandler = new JwtSecurityTokenHandler();

        // 1. Create token signed with factory's actual JwtKey (Control group)
        var validKeyBytes = Convert.FromBase64String(_factory.JwtKey);
        var validTokenDescriptor = new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(claims),
            Expires = expiresAt,
            Issuer = issuer,
            Audience = audience,
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(validKeyBytes),
                SecurityAlgorithms.HmacSha256)
        };
        var validToken = tokenHandler.WriteToken(tokenHandler.CreateToken(validTokenDescriptor));

        // 2. Create identical token with identical claims/issuer/audience/sub, but signed with a DIFFERENT random key
        var differentKeyBytes = RandomNumberGenerator.GetBytes(32);
        var differentTokenDescriptor = new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(claims),
            Expires = expiresAt,
            Issuer = issuer,
            Audience = audience,
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(differentKeyBytes),
                SecurityAlgorithms.HmacSha256)
        };
        var differentKeyToken = tokenHandler.WriteToken(tokenHandler.CreateToken(differentTokenDescriptor));

        // Act & Assert 1 (Control): Request with validly-signed token returns 200 OK
        using var validRequest = new HttpRequestMessage(HttpMethod.Get, "/api/account/me");
        validRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", validToken);
        var validResponse = await _client.SendAsync(validRequest);
        Assert.That(validResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // Act & Assert 2 (Experiment): Identical token signed with different key returns 401 Unauthorized ProblemDetails
        using var differentKeyRequest = new HttpRequestMessage(HttpMethod.Get, "/api/account/me");
        differentKeyRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", differentKeyToken);
        var differentResponse = await _client.SendAsync(differentKeyRequest);

        Assert.Multiple(() =>
        {
            Assert.That(differentResponse.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
            Assert.That(differentResponse.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        });

        var problemDoc = await differentResponse.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Multiple(() =>
        {
            Assert.That(problemDoc, Is.Not.Null);
            Assert.That(problemDoc!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Auth.Unauthorized"));
            Assert.That(problemDoc.RootElement.GetProperty("status").GetInt32(), Is.EqualTo(401));
        });
    }
}
