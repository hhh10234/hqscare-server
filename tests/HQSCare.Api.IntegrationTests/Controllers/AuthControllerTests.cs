using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Features.Auth.Contracts;
using HQSCare.Application.Features.Users.Contracts;
using HQSCare.Domain.Constants;
using Microsoft.IdentityModel.Tokens;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public class AuthControllerTests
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
    public async Task Login_WithValidAdminCredentials_ReturnsOkAndJwtTokens()
    {
        // Arrange
        var request = new
        {
            Identifier = _factory.SeedAdminUsername,
            Password = _factory.SeedAdminPassword
        };

        // Act
        var response = await _client.PostAsJsonAsync("/api/auth/login", request);
        var result = await response.Content.ReadFromJsonAsync<AuthResponse>(_jsonOptions);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(result, Is.Not.Null);
            Assert.That(result!.AccessToken, Is.Not.Empty);
            Assert.That(result.RefreshToken, Is.Not.Empty);
            Assert.That(result.Role, Is.EqualTo(Roles.CooperativeRepresentative));
        });
    }

    [Test]
    public async Task Login_WithUppercaseAndPaddedUsername_ReturnsOkAndJwtTokens()
    {
        // Arrange: Username with surrounding spaces and uppercase letters
        var paddedUsername = $"  {_factory.SeedAdminUsername!.ToUpperInvariant()}  ";
        var request = new
        {
            Identifier = paddedUsername,
            Password = _factory.SeedAdminPassword
        };

        // Act
        var response = await _client.PostAsJsonAsync("/api/auth/login", request);
        var result = await response.Content.ReadFromJsonAsync<AuthResponse>(_jsonOptions);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(result, Is.Not.Null);
            Assert.That(result!.AccessToken, Is.Not.Empty);
            Assert.That(result.Role, Is.EqualTo(Roles.CooperativeRepresentative));
        });
    }

    [Test]
    public async Task Login_WithInvalidPassword_ReturnsUnauthorized()
    {
        // Arrange: Use a dedicated test user to avoid polluting admin lockout state
        var unique = Guid.NewGuid().ToString("N")[..8];
        var testUsername = $"user_wrongpw_{unique}";
        var testEmail = $"user_wrongpw_{unique}@hqscare.com";
        var password = "CorrectPassword123!";
        await TestAuthHelpers.SeedUserAsync(_factory, testUsername, testEmail, password);

        var request = new
        {
            Identifier = testUsername,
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
    public async Task Register_WhenCalled_ReturnsNotFound()
    {
        // Arrange: Public registration is removed in Auth Evolution
        var request = new
        {
            Username = "some_user",
            Email = "some_user@hqscare.com",
            Password = "StrongPassword123!",
            FullName = "Registration Attempt"
        };

        // Act
        var response = await _client.PostAsJsonAsync("/api/auth/register", request);

        // Assert: Endpoint no longer exists
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task RefreshToken_WithValidToken_ReturnsRotatedTokens()
    {
        // Arrange: Login as admin to obtain a refresh token
        var loginRequest = new
        {
            Identifier = _factory.SeedAdminUsername,
            Password = _factory.SeedAdminPassword
        };
        var loginResponse = await _client.PostAsJsonAsync("/api/auth/login", loginRequest);
        var authData = await loginResponse.Content.ReadFromJsonAsync<AuthResponse>(_jsonOptions);
        Assert.That(authData, Is.Not.Null);

        var refreshRequest = new
        {
            RefreshToken = authData!.RefreshToken
        };

        // Act
        var refreshResponse = await _client.PostAsJsonAsync("/api/auth/refresh-token", refreshRequest);
        var rotatedData = await refreshResponse.Content.ReadFromJsonAsync<AuthResponse>(_jsonOptions);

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
            Identifier = _factory.SeedAdminUsername,
            Password = _factory.SeedAdminPassword
        };
        var loginResponse = await _client.PostAsJsonAsync("/api/auth/login", loginRequest);
        var authData = await loginResponse.Content.ReadFromJsonAsync<AuthResponse>(_jsonOptions);
        Assert.That(authData, Is.Not.Null);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", authData!.AccessToken);

        // Act
        var response = await _client.GetAsync("/api/account/me");
        var profile = await response.Content.ReadFromJsonAsync<UserProfileResponse>(_jsonOptions);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(profile, Is.Not.Null);
            Assert.That(profile!.Username, Is.EqualTo(_factory.SeedAdminUsername));
            Assert.That(profile.Email, Is.EqualTo(_factory.SeedAdminEmail));
            Assert.That(profile.Role, Is.EqualTo(Roles.CooperativeRepresentative));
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
    public async Task Authorize_WithIdenticalClaims_ValidKeyReturnsOkAndDifferentKeyReturnsUnauthorized()
    {
        // Arrange: Seed a real user to obtain a real user ID
        var unique = Guid.NewGuid().ToString("N")[..8];
        var username = $"jwttest_{unique}";
        var email = $"jwttest_{unique}@hqscare.com";
        var password = "StrongPassword123!";
        var userId = await TestAuthHelpers.SeedUserAsync(_factory, username, email, password, role: Roles.OrchardOwner);

        const string issuer = "HQSCare";
        const string audience = "HQSCareClient";
        var expiresAt = DateTime.UtcNow.AddMinutes(15);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, userId.ToString()),
            new(ClaimTypes.NameIdentifier, userId.ToString()),
            new(JwtRegisteredClaimNames.Email, email),
            new(ClaimTypes.Role, Roles.OrchardOwner),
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
