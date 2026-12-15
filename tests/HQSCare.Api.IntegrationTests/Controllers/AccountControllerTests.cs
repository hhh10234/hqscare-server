using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Features.Auth.Contracts;
using HQSCare.Application.Features.Users.Contracts;
using HQSCare.Domain.Constants;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public class AccountControllerTests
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
    public async Task GetMyProfile_WhenCustomer_ReturnsOwnProfile()
    {
        // Arrange: Seed and login as an orchard owner with specific details
        var unique = Guid.NewGuid().ToString("N")[..8];
        var username = $"cust_profile_{unique}";
        var email = $"cust_profile_{unique}@hqscare.com";
        var password = "CustomerPassword123!";
        var fullName = "Dedicated Customer User";
        var phoneNumber = "0912345678";

        await TestAuthHelpers.SeedUserAsync(
            _factory,
            username,
            email,
            password,
            fullName: fullName,
            phoneNumber: phoneNumber,
            role: Roles.OrchardOwner);

        var loginResponse = await _client.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = password });
        var authData = await loginResponse.Content.ReadFromJsonAsync<AuthResponse>(_jsonOptions);
        Assert.That(authData, Is.Not.Null);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", authData!.AccessToken);

        // Act: Customer queries GET /api/account/me
        var response = await _client.GetAsync("/api/account/me");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var profile = await response.Content.ReadFromJsonAsync<UserProfileResponse>(_jsonOptions);

        // Assert: Receives own profile (email, fullName, role), not admin profile
        Assert.Multiple(() =>
        {
            Assert.That(profile, Is.Not.Null);
            Assert.That(profile!.Username, Is.EqualTo(username));
            Assert.That(profile.Email, Is.EqualTo(email));
            Assert.That(profile.FullName, Is.EqualTo(fullName));
            Assert.That(profile.PhoneNumber, Is.EqualTo(phoneNumber));
            Assert.That(profile.Role, Is.EqualTo(Roles.OrchardOwner));
        });
    }

    [Test]
    public async Task UpdateProfile_WhenValid_UpdatesProfile()
    {
        // Arrange
        var (token, _, _, _) = await _client.CreateAndLoginCustomerAsync(_factory);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var initialProfile = await _client.GetFromJsonAsync<UserProfileResponse>("/api/account/me", _jsonOptions);
        Assert.That(initialProfile, Is.Not.Null);
        var updateRequest = new
        {
            FullName = "Updated Full Name",
            PhoneNumber = "0999888777",
            RowVersion = initialProfile!.RowVersion
        };

        // Act
        var updateResponse = await _client.PutAsJsonAsync("/api/account/me", updateRequest);
        Assert.That(updateResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // Assert
        var getProfileResponse = await _client.GetAsync("/api/account/me");
        var profile = await getProfileResponse.Content.ReadFromJsonAsync<UserProfileResponse>(_jsonOptions);

        Assert.Multiple(() =>
        {
            Assert.That(profile, Is.Not.Null);
            Assert.That(profile!.FullName, Is.EqualTo("Updated Full Name"));
            Assert.That(profile.PhoneNumber, Is.EqualTo("0999888777"));
            Assert.That(profile.RowVersion, Is.Not.Null.And.Not.Empty);
            Assert.That(profile.RowVersion, Is.Not.EqualTo(initialProfile.RowVersion));
        });
    }

    [Test]
    public async Task UpdateProfile_WhenRowVersionMissing_ReturnsFieldValidationProblem()
    {
        var (token, _, _, _) = await _client.CreateAndLoginCustomerAsync(_factory);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await _client.PutAsJsonAsync("/api/account/me", new
        {
            FullName = "Missing Version",
            PhoneNumber = "0999888777"
        });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(problem.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ValidationFailed"));
        Assert.That(problem.RootElement.GetProperty("validationErrors").EnumerateArray().Any(e =>
            e.GetProperty("field").GetString() == "rowVersion" &&
            e.GetProperty("code").GetString() == "User.RowVersion.Required"), Is.True);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public async Task UpdateProfile_WhenOwnerWithBlankPhoneNumber_ReturnsFieldValidationProblem(string? blankPhone)
    {
        var (token, _, _, _) = await _client.CreateAndLoginCustomerAsync(_factory);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var initialProfile = await _client.GetFromJsonAsync<UserProfileResponse>("/api/account/me", _jsonOptions);
        Assert.That(initialProfile, Is.Not.Null);

        var response = await _client.PutAsJsonAsync("/api/account/me", new
        {
            FullName = initialProfile!.FullName,
            PhoneNumber = blankPhone,
            RowVersion = initialProfile.RowVersion
        });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(problem.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ValidationFailed"));
        Assert.That(problem.RootElement.GetProperty("validationErrors").EnumerateArray().Any(e =>
            e.GetProperty("field").GetString() == "phoneNumber" &&
            e.GetProperty("code").GetString() == "User.PhoneNumber.Required"), Is.True);
        var profile = await _client.GetFromJsonAsync<UserProfileResponse>("/api/account/me", _jsonOptions);
        Assert.That(profile, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(profile!.PhoneNumber, Is.EqualTo(initialProfile.PhoneNumber));
            Assert.That(profile.RowVersion, Is.EqualTo(initialProfile.RowVersion));
        });
    }

    [Test]
    public async Task ChangePassword_WhenValid_UpdatesPasswordAndAllowsLoginWithNewPassword()
    {
        // Arrange
        var (token, username, email, oldPassword) = await _client.CreateAndLoginCustomerAsync(_factory);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var newPassword = "BrandNewPassword123!";
        var changePasswordRequest = new
        {
            CurrentPassword = oldPassword,
            NewPassword = newPassword
        };

        // Act: Change password
        var changeResponse = await _client.PostAsJsonAsync("/api/account/change-password", changePasswordRequest);
        Assert.That(changeResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // Assert: Login with old password fails
        _client.DefaultRequestHeaders.Authorization = null;
        var oldLoginResponse = await _client.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = oldPassword });
        Assert.That(oldLoginResponse.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

        // Assert: Login with new password succeeds
        var newLoginResponse = await _client.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = newPassword });
        Assert.That(newLoginResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task ChangePassword_WhenCurrentPasswordWrong_ReturnsBadRequest()
    {
        // Arrange
        var (token, _, _, _) = await _client.CreateAndLoginCustomerAsync(_factory);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var changePasswordRequest = new
        {
            CurrentPassword = "WrongCurrentPassword123!",
            NewPassword = "BrandNewPassword123!"
        };

        // Act
        var response = await _client.PostAsJsonAsync("/api/account/change-password", changePasswordRequest);

        // Assert: Verify status code before reading JSON body
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        var jsonDoc = await response.Content.ReadFromJsonAsync<JsonDocument>();

        Assert.Multiple(() =>
        {
            Assert.That(jsonDoc, Is.Not.Null);
            Assert.That(jsonDoc!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("User.InvalidCurrentPassword"));
        });
    }

    [TestCase("")]
    [TestCase("   ")]
    public async Task SeedUser_WithBlankPhoneNumber_StoresNullAndReturnsNullInProfile(string blankPhone)
    {
        // Arrange
        var unique = Guid.NewGuid().ToString("N")[..8];
        var username = $"blank_phone_{unique}";
        var email = $"blank_phone_{unique}@hqscare.com";
        var password = "ValidPassword123!";

        await TestAuthHelpers.SeedUserAsync(
            _factory,
            username,
            email,
            password,
            fullName: "Blank Phone User",
            phoneNumber: blankPhone);

        var loginResponse = await _client.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = password });
        var authData = await loginResponse.Content.ReadFromJsonAsync<AuthResponse>(_jsonOptions);
        Assert.That(authData, Is.Not.Null);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", authData!.AccessToken);
        var meResponse = await _client.GetAsync("/api/account/me");
        Assert.That(meResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var profile = await meResponse.Content.ReadFromJsonAsync<UserProfileResponse>(_jsonOptions);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(profile, Is.Not.Null);
            Assert.That(profile!.PhoneNumber, Is.Null);
        });
    }

    [TestCase("")]
    [TestCase("   ")]
    public async Task UpdateProfile_WhenRepresentativeWithBlankPhoneNumber_StoresNullAndReturnsNullInProfile(string blankPhone)
    {
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var initialProfile = await _client.GetFromJsonAsync<UserProfileResponse>("/api/account/me", _jsonOptions);
        Assert.That(initialProfile, Is.Not.Null);

        var updateRequest = new
        {
            FullName = "Updated Name",
            PhoneNumber = blankPhone,
            RowVersion = initialProfile!.RowVersion
        };

        // Act
        var updateResponse = await _client.PutAsJsonAsync("/api/account/me", updateRequest);
        Assert.That(updateResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var meResponse = await _client.GetAsync("/api/account/me");
        Assert.That(meResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var profile = await meResponse.Content.ReadFromJsonAsync<UserProfileResponse>(_jsonOptions);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(profile, Is.Not.Null);
            Assert.That(profile!.PhoneNumber, Is.Null);
        });
    }
}
