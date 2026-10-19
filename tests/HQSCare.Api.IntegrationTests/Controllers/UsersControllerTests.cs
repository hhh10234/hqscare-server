using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Users;
using HQSCare.Application.Features.Users.DTOs;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public class UsersControllerTests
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
    public async Task GetUsers_WhenAdmin_ReturnsPaginatedList()
    {
        // Arrange
        var token = await _client.GetAdminTokenAsync(_factory);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // Act
        var response = await _client.GetAsync("/api/users?pageNumber=1&pageSize=10");
        var result = await response.Content.ReadFromJsonAsync<PaginatedList<UserDto>>(JsonOptions);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(result, Is.Not.Null);
            Assert.That(result!.Items, Is.Not.Empty);
            Assert.That(result.Metadata.TotalCount, Is.GreaterThanOrEqualTo(1));
        });
    }

    [Test]
    public async Task GetUsers_WhenAdminRequestsWithPagination_ReturnsCorrectPagesAndMetadata()
    {
        // Arrange: Generate a unique prefix for this test run
        var prefix = $"paged_{Guid.NewGuid():N}";
        var password = "CustomerPassword123!";

        // Register 3 users with the unique prefix in their email
        var emails = new[]
        {
            $"{prefix}_1@hqscare.com",
            $"{prefix}_2@hqscare.com",
            $"{prefix}_3@hqscare.com"
        };

        foreach (var email in emails)
        {
            var regRequest = new
            {
                Email = email,
                Password = password,
                FullName = "Paged Test User",
                PhoneNumber = "0912345678"
            };
            var regResponse = await _client.PostAsJsonAsync("/api/auth/register", regRequest);
            Assert.That(regResponse.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        }

        var adminToken = await _client.GetAdminTokenAsync(_factory);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        // Act 1: Request page 1 with pageSize = 2
        var responsePage1 = await _client.GetAsync($"/api/users?searchTerm={prefix}&pageNumber=1&pageSize=2");
        var resultPage1 = await responsePage1.Content.ReadFromJsonAsync<PaginatedList<UserDto>>(JsonOptions);

        // Act 2: Request page 2 with pageSize = 2
        var responsePage2 = await _client.GetAsync($"/api/users?searchTerm={prefix}&pageNumber=2&pageSize=2");
        var resultPage2 = await responsePage2.Content.ReadFromJsonAsync<PaginatedList<UserDto>>(JsonOptions);

        // Assert
        Assert.Multiple(() =>
        {
            // Status codes
            Assert.That(responsePage1.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(responsePage2.StatusCode, Is.EqualTo(HttpStatusCode.OK));

            Assert.That(resultPage1, Is.Not.Null);
            Assert.That(resultPage2, Is.Not.Null);

            // Item counts: page 1 has 2 items, page 2 has 1 item
            Assert.That(resultPage1!.Items.Count, Is.EqualTo(2));
            Assert.That(resultPage2!.Items.Count, Is.EqualTo(1));

            // Metadata page 1
            Assert.That(resultPage1.Metadata.TotalCount, Is.EqualTo(3));
            Assert.That(resultPage1.Metadata.TotalPages, Is.EqualTo(2));
            Assert.That(resultPage1.Metadata.PageNumber, Is.EqualTo(1));
            Assert.That(resultPage1.Metadata.PageSize, Is.EqualTo(2));
            Assert.That(resultPage1.Metadata.HasPreviousPage, Is.False);
            Assert.That(resultPage1.Metadata.HasNextPage, Is.True);

            // Metadata page 2
            Assert.That(resultPage2.Metadata.TotalCount, Is.EqualTo(3));
            Assert.That(resultPage2.Metadata.TotalPages, Is.EqualTo(2));
            Assert.That(resultPage2.Metadata.PageNumber, Is.EqualTo(2));
            Assert.That(resultPage2.Metadata.PageSize, Is.EqualTo(2));
            Assert.That(resultPage2.Metadata.HasPreviousPage, Is.True);
            Assert.That(resultPage2.Metadata.HasNextPage, Is.False);

            // Two pages do not overlap
            var page1Ids = resultPage1.Items.Select(u => u.Id).ToHashSet();
            var page2Ids = resultPage2.Items.Select(u => u.Id).ToHashSet();
            Assert.That(page1Ids.Overlaps(page2Ids), Is.False, "Page 1 and Page 2 items must not overlap.");

            // Total set of items across both pages matches the 3 created users
            var allFetchedEmails = resultPage1.Items.Select(u => u.Email)
                .Concat(resultPage2.Items.Select(u => u.Email));
            Assert.That(allFetchedEmails, Is.EquivalentTo(emails));
        });
    }

    [Test]
    public async Task GetUsers_WhenCustomer_ReturnsForbidden()
    {
        // Arrange
        var (token, _, _) = await _client.CreateAndLoginCustomerAsync();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // Act
        var response = await _client.GetAsync("/api/users");
        var jsonDoc = await response.Content.ReadFromJsonAsync<JsonDocument>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
            Assert.That(jsonDoc, Is.Not.Null);
            Assert.That(jsonDoc!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Auth.Forbidden"));
            Assert.That(jsonDoc.RootElement.GetProperty("title").GetString(), Is.EqualTo("Forbidden"));
            Assert.That(jsonDoc.RootElement.GetProperty("status").GetInt32(), Is.EqualTo(403));
            Assert.That(jsonDoc.RootElement.TryGetProperty("traceId", out _), Is.True);
        });
    }

    [Test]
    public async Task UpdateStatus_WhenAdminDeactivatesUser_UserCannotLogin()
    {
        // Arrange: Create a new customer and verify login
        var (_, email, password) = await _client.CreateAndLoginCustomerAsync();
        var adminToken = await _client.GetAdminTokenAsync(_factory);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var usersResponse = await _client.GetAsync($"/api/users?searchTerm={email}");
        var userList = await usersResponse.Content.ReadFromJsonAsync<PaginatedList<UserDto>>(JsonOptions);
        var targetUser = userList!.Items.First(u => u.Email == email);

        // Act: Admin deactivates user
        var statusRequest = new { IsActive = false };
        var updateResponse = await _client.PutAsJsonAsync($"/api/users/{targetUser.Id}/status", statusRequest);
        Assert.That(updateResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // Assert: Login attempt fails with 403 AccountLocked
        _client.DefaultRequestHeaders.Authorization = null;
        var loginResponse = await _client.PostAsJsonAsync("/api/auth/login", new { Email = email, Password = password });
        var jsonDoc = await loginResponse.Content.ReadFromJsonAsync<JsonDocument>();

        Assert.Multiple(() =>
        {
            Assert.That(loginResponse.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
            Assert.That(jsonDoc!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("User.AccountLocked"));
        });
    }

    [Test]
    public async Task UpdateStatus_WhenBodyIsEmptyObject_ReturnsBadRequestWithIsActiveRequiredAndUserRemainsActive()
    {
        // Arrange: Create a new customer and verify active
        var (_, email, password) = await _client.CreateAndLoginCustomerAsync();
        var adminToken = await _client.GetAdminTokenAsync(_factory);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var usersResponse = await _client.GetAsync($"/api/users?searchTerm={email}");
        var userList = await usersResponse.Content.ReadFromJsonAsync<PaginatedList<UserDto>>(JsonOptions);
        var targetUser = userList!.Items.First(u => u.Email == email);

        // Act: Admin sends empty object {}
        using var content = new StringContent("{}", Encoding.UTF8, "application/json");
        var updateResponse = await _client.PutAsync($"/api/users/{targetUser.Id}/status", content);

        // Assert 1: HTTP 400 Bad Request with User.IsActive.Required
        Assert.That(updateResponse.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        var jsonDoc = await updateResponse.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Multiple(() =>
        {
            Assert.That(jsonDoc!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ValidationFailed"));

            var validationErrors = jsonDoc.RootElement.GetProperty("validationErrors").EnumerateArray().ToList();
            var isActiveError = validationErrors.FirstOrDefault(e => e.GetProperty("field").GetString() == "isActive");
            Assert.That(isActiveError.ValueKind, Is.Not.EqualTo(JsonValueKind.Undefined), "Must have validation error for 'isActive'");
            Assert.That(isActiveError.GetProperty("code").GetString(), Is.EqualTo(UserValidationCodes.IsActiveRequired));
        });

        // Assert 2: User remains active and can still login
        _client.DefaultRequestHeaders.Authorization = null;
        var loginResponse = await _client.PostAsJsonAsync("/api/auth/login", new { Email = email, Password = password });
        Assert.That(loginResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK), "User must remain active after invalid status update attempt");
    }

    [Test]
    public async Task UpdateStatus_WhenIsActiveIsNull_ReturnsBadRequestWithIsActiveRequired()
    {
        // Arrange
        var (_, email, _) = await _client.CreateAndLoginCustomerAsync();
        var adminToken = await _client.GetAdminTokenAsync(_factory);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var usersResponse = await _client.GetAsync($"/api/users?searchTerm={email}");
        var userList = await usersResponse.Content.ReadFromJsonAsync<PaginatedList<UserDto>>(JsonOptions);
        var targetUser = userList!.Items.First(u => u.Email == email);

        // Act: Admin sends {"isActive": null}
        using var content = new StringContent("""{"isActive": null}""", Encoding.UTF8, "application/json");
        var updateResponse = await _client.PutAsync($"/api/users/{targetUser.Id}/status", content);

        // Assert: HTTP 400 with User.IsActive.Required
        Assert.That(updateResponse.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        var jsonDoc = await updateResponse.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Multiple(() =>
        {
            Assert.That(jsonDoc!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ValidationFailed"));

            var validationErrors = jsonDoc.RootElement.GetProperty("validationErrors").EnumerateArray().ToList();
            var isActiveError = validationErrors.FirstOrDefault(e => e.GetProperty("field").GetString() == "isActive");
            Assert.That(isActiveError.ValueKind, Is.Not.EqualTo(JsonValueKind.Undefined), "Must have validation error for 'isActive'");
            Assert.That(isActiveError.GetProperty("code").GetString(), Is.EqualTo(UserValidationCodes.IsActiveRequired));
        });
    }

    [Test]
    public async Task UpdateStatus_WhenIsActiveIsString_ReturnsInvalidInputType()
    {
        // Arrange
        var (_, email, _) = await _client.CreateAndLoginCustomerAsync();
        var adminToken = await _client.GetAdminTokenAsync(_factory);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var usersResponse = await _client.GetAsync($"/api/users?searchTerm={email}");
        var userList = await usersResponse.Content.ReadFromJsonAsync<PaginatedList<UserDto>>(JsonOptions);
        var targetUser = userList!.Items.First(u => u.Email == email);

        // Act: Admin sends string for boolean: {"isActive": "true"}
        using var content = new StringContent("""{"isActive": "true"}""", Encoding.UTF8, "application/json");
        var updateResponse = await _client.PutAsync($"/api/users/{targetUser.Id}/status", content);

        // Assert: HTTP 400 with Common.InvalidInputType
        Assert.That(updateResponse.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        var jsonDoc = await updateResponse.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Multiple(() =>
        {
            Assert.That(jsonDoc!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ValidationFailed"));

            var validationErrors = jsonDoc.RootElement.GetProperty("validationErrors").EnumerateArray().ToList();
            var isActiveError = validationErrors.FirstOrDefault(e => e.GetProperty("field").GetString() == "isActive");
            Assert.That(isActiveError.ValueKind, Is.Not.EqualTo(JsonValueKind.Undefined), "Must have validation error for 'isActive'");
            Assert.That(isActiveError.GetProperty("code").GetString(), Is.EqualTo("Common.InvalidInputType"));
            Assert.That(isActiveError.GetProperty("message").GetString(), Is.EqualTo("The value has an invalid type."));
        });
    }

    [Test]
    public async Task DeleteUser_WhenAdminDeletesUser_UserIsSoftDeletedAndCannotLogin()
    {
        // Arrange: Create a new customer and retrieve admin profile
        var (_, email, password) = await _client.CreateAndLoginCustomerAsync();
        var adminToken = await _client.GetAdminTokenAsync(_factory);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var adminProfileResponse = await _client.GetAsync("/api/account/me");
        Assert.That(adminProfileResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var adminProfile = await adminProfileResponse.Content.ReadFromJsonAsync<UserProfileDto>(JsonOptions);
        var adminId = adminProfile!.Id;

        var usersResponse = await _client.GetAsync($"/api/users?searchTerm={email}");
        var userList = await usersResponse.Content.ReadFromJsonAsync<PaginatedList<UserDto>>(JsonOptions);
        var targetUser = userList!.Items.First(u => u.Email == email);

        // Act: Admin deletes user (keeping existing 200 OK status code)
        var deleteResponse = await _client.DeleteAsync($"/api/users/{targetUser.Id}");
        Assert.That(deleteResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // Assert 1: User no longer appears in normal queries (search by email)
        var usersAfterDeleteResponse = await _client.GetAsync($"/api/users?searchTerm={email}");
        Assert.That(usersAfterDeleteResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var usersAfterDeleteList = await usersAfterDeleteResponse.Content.ReadFromJsonAsync<PaginatedList<UserDto>>(JsonOptions);
        Assert.That(usersAfterDeleteList!.Items.Any(u => u.Id == targetUser.Id), Is.False);

        // Assert 2: GET /api/users/{id} returns 404 User.NotFound
        var getByIdResponse = await _client.GetAsync($"/api/users/{targetUser.Id}");
        Assert.That(getByIdResponse.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        var notFoundDoc = await getByIdResponse.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.That(notFoundDoc!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("User.NotFound"));

        // Assert 3: Record still exists in DB when queried with IgnoreQueryFilters
        using (var scope = _factory.Services.CreateScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var deletedUserInDb = await dbContext.Users
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync(u => u.Id == targetUser.Id);

            Assert.Multiple(() =>
            {
                Assert.That(deletedUserInDb, Is.Not.Null);
                Assert.That(deletedUserInDb!.IsDeleted, Is.True);
                Assert.That(deletedUserInDb.DeletedAt, Is.Not.Null);
                Assert.That(deletedUserInDb.DeletedBy, Is.EqualTo(adminId));
            });
        }

        // Assert 4: Login fails because user is soft-deleted
        _client.DefaultRequestHeaders.Authorization = null;
        var loginResponse = await _client.PostAsJsonAsync("/api/auth/login", new { Email = email, Password = password });

        Assert.That(loginResponse.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized)); // User.InvalidCredentials
    }

    [Test]
    public async Task UpdateStatus_WhenAdminDeactivatesSelf_ReturnsBadRequestCannotDeactivateSelf()
    {
        // Arrange: Admin logs in and gets their own profile
        var token = await _client.GetAdminTokenAsync(_factory);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var profileResponse = await _client.GetAsync("/api/account/me");
        Assert.That(profileResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var profile = await profileResponse.Content.ReadFromJsonAsync<UserProfileDto>(JsonOptions);
        var adminId = profile!.Id;

        // Act: Admin attempts to deactivate themselves
        var statusRequest = new { IsActive = false };
        var updateResponse = await _client.PutAsJsonAsync($"/api/users/{adminId}/status", statusRequest);

        // Assert: Verify status code before reading JSON body
        Assert.That(updateResponse.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        var jsonDoc = await updateResponse.Content.ReadFromJsonAsync<JsonDocument>();

        Assert.Multiple(() =>
        {
            Assert.That(updateResponse.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
            Assert.That(jsonDoc, Is.Not.Null);
            Assert.That(jsonDoc!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("User.CannotDeactivateSelf"));
            Assert.That(jsonDoc.RootElement.GetProperty("status").GetInt32(), Is.EqualTo(400));
        });

        // Admin can still log in afterwards
        _client.DefaultRequestHeaders.Authorization = null;
        var loginResponse = await _client.PostAsJsonAsync("/api/auth/login", new
        {
            Email = _factory.SeedAdminEmail,
            Password = _factory.SeedAdminPassword
        });
        Assert.That(loginResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public void GetPagedListAsync_WhenOffsetExceedsIntMaxValue_ThrowsArgumentOutOfRangeException()
    {
        // Arrange
        using var scope = _factory.Services.CreateScope();
        var userQueries = scope.ServiceProvider.GetRequiredService<IUserQueries>();

        // Act & Assert: Directly calling repository with pageNumber=42_949_674, pageSize=100
        // On old code without repository guard, unchecked arithmetic wraps offset to 4,
        // so no ArgumentOutOfRangeException is thrown by the guard, causing this assertion to fail.
        var ex = Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            async () => await userQueries.GetPagedListAsync(42_949_674, 100, ct: default));

        Assert.That(ex!.ParamName, Is.EqualTo("pageNumber"));
    }

    [Test]
    public async Task GetUsers_WhenOffsetOverflows_ReturnsBadRequestProblemDetails()
    {
        // Arrange
        var token = await _client.GetAdminTokenAsync(_factory);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // Act: Probe request on old code (offset wraps to 4)
        var response = await _client.GetAsync("/api/users?pageNumber=42949674&pageSize=100");

        // Assert: Expected behavior according to new defense-in-depth design
        // On old code, validator lets request pass, and repository queries offset 4, returning HTTP 200 OK.
        // Therefore, this assertion fails on old code.
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));

        var jsonDoc = await response.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.That(jsonDoc, Is.Not.Null);
        var root = jsonDoc!.RootElement;
        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("status").GetInt32(), Is.EqualTo(400));
            Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ValidationFailed"));
            Assert.That(root.TryGetProperty("validationErrors", out var validationErrors), Is.True);
            var errors = validationErrors.EnumerateArray().ToList();
            Assert.That(errors.Any(e =>
                e.GetProperty("field").GetString() == "pageNumber" &&
                e.GetProperty("code").GetString() == CommonValidationCodes.PageNumberOutOfRange &&
                e.GetProperty("message").GetString() == "Page number is too large for the specified page size."),
                Is.True);
        });
    }

    [Test]
    public async Task GetUsers_WhenNearBoundaryValidOffset_ReturnsOk()
    {
        // Arrange: pageNumber=21_474_837, pageSize=100 -> offset = 2_147_483_600 <= int.MaxValue
        var token = await _client.GetAdminTokenAsync(_factory);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // Act
        var response = await _client.GetAsync("/api/users?pageNumber=21474837&pageSize=100");

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task GetUsers_WhenNearBoundaryOverflowOffset_ReturnsBadRequest()
    {
        // Arrange: pageNumber=21_474_838, pageSize=100 -> offset = 2_147_483_700 > int.MaxValue
        var token = await _client.GetAdminTokenAsync(_factory);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // Act
        var response = await _client.GetAsync("/api/users?pageNumber=21474838&pageSize=100");

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        var jsonDoc = await response.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.That(jsonDoc, Is.Not.Null);
        var root = jsonDoc!.RootElement;
        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ValidationFailed"));
            Assert.That(root.TryGetProperty("validationErrors", out var validationErrors), Is.True);
            var errors = validationErrors.EnumerateArray().ToList();
            Assert.That(errors.Any(e =>
                e.GetProperty("field").GetString() == "pageNumber" &&
                e.GetProperty("code").GetString() == CommonValidationCodes.PageNumberOutOfRange),
                Is.True);
        });
    }

    [Test]
    public async Task GetUsers_WhenMaxIntPageNumber_ReturnsBadRequest()
    {
        // Arrange: pageNumber=int.MaxValue, pageSize=100 -> offset far exceeds int.MaxValue
        var token = await _client.GetAdminTokenAsync(_factory);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // Act
        var response = await _client.GetAsync($"/api/users?pageNumber={int.MaxValue}&pageSize=100");

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [TestCase(1, 1)]
    [TestCase(1, 100)]
    public async Task GetUsers_WhenMinBoundaryValid_ReturnsOk(int pageNumber, int pageSize)
    {
        // Arrange
        var token = await _client.GetAdminTokenAsync(_factory);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // Act
        var response = await _client.GetAsync($"/api/users?pageNumber={pageNumber}&pageSize={pageSize}");

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task GetUsers_WhenFarPageWithIsolatedData_ReturnsEmptyItemsAndCorrectMetadata()
    {
        // Arrange: Generate unique prefix for this test run
        var prefix = $"paged_{Guid.NewGuid():N}";
        var password = "CustomerPassword123!";

        // Register 3 users with the unique prefix in their email
        var emails = new[]
        {
            $"{prefix}_1@hqscare.com",
            $"{prefix}_2@hqscare.com",
            $"{prefix}_3@hqscare.com"
        };

        foreach (var email in emails)
        {
            var regRequest = new
            {
                Email = email,
                Password = password,
                FullName = "Far Page Test User",
                PhoneNumber = "0912345678"
            };
            var regResponse = await _client.PostAsJsonAsync("/api/auth/register", regRequest);
            Assert.That(regResponse.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        }

        var adminToken = await _client.GetAdminTokenAsync(_factory);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        // Act: Request far page 1000 with pageSize = 10, filtered by unique prefix
        var response = await _client.GetAsync($"/api/users?searchTerm={prefix}&pageNumber=1000&pageSize=10");
        var result = await response.Content.ReadFromJsonAsync<PaginatedList<UserDto>>(JsonOptions);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(result, Is.Not.Null);
            Assert.That(result!.Items, Is.Empty);
            Assert.That(result.Metadata.TotalCount, Is.EqualTo(3));
            Assert.That(result.Metadata.TotalPages, Is.EqualTo(1));
            Assert.That(result.Metadata.PageNumber, Is.EqualTo(1000));
            Assert.That(result.Metadata.PageSize, Is.EqualTo(10));
            Assert.That(result.Metadata.HasPreviousPage, Is.True);
            Assert.That(result.Metadata.HasNextPage, Is.False);
        });
    }
}
