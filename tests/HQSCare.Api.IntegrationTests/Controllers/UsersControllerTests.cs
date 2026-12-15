using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Users;
using HQSCare.Application.Features.Users.Contracts;
using HQSCare.Domain.Constants;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public class UsersControllerTests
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

    private async Task<OrchardOwnerResponse> GetOwnerAsync(Guid targetUserId)
    {
        var response = await _client.GetAsync($"/api/orchard-owners/{targetUserId}");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var owner = await response.Content.ReadFromJsonAsync<OrchardOwnerResponse>(_jsonOptions);
        Assert.That(owner, Is.Not.Null);
        return owner!;
    }

    private async Task<List<Guid>> GetExpectedOwnerIdsAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await db.Users.AsNoTracking()
            .Where(user => user.Role == Roles.OrchardOwner)
            .OrderByDescending(user => user.CreatedAt)
            .ThenBy(user => user.Id)
            .Select(user => user.Id)
            .ToListAsync();
    }

    [Test]
    public async Task GetOrchardOwners_WhenRepresentative_ReturnsOwnerOnlyPaginatedList()
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory);
        var token = await _client.GetAdminTokenAsync(_factory);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var expectedIds = await GetExpectedOwnerIdsAsync();

        var response = await _client.GetAsync("/api/orchard-owners?pageNumber=1&pageSize=10");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var result = await response.Content.ReadFromJsonAsync<PaginatedList<OrchardOwnerResponse>>(_jsonOptions);

        Assert.That(result, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(expectedIds, Does.Contain(ownerId));
            Assert.That(result!.Items.Select(owner => owner.Id), Is.EqualTo(expectedIds.Take(10)));
            Assert.That(result.Items.All(owner => owner.Role == Roles.OrchardOwner), Is.True);
            Assert.That(result.Items.All(owner => !string.IsNullOrEmpty(owner.RowVersion)), Is.True);
            Assert.That(result.Metadata.TotalCount, Is.EqualTo(expectedIds.Count));
        });
    }

    [Test]
    public async Task GetOrchardOwners_WhenRepresentativeRequestsPages_ReturnsStableOrderAndCorrectMetadata()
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

        for (int i = 0; i < emails.Length; i++)
        {
            await TestAuthHelpers.SeedUserAsync(
                _factory,
                $"{prefix}_{i + 1}",
                emails[i],
                password,
                fullName: "Paged Test User",
                phoneNumber: "0912345678");
        }

        var adminToken = await _client.GetAdminTokenAsync(_factory);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var expectedIds = await GetExpectedOwnerIdsAsync();
        var expectedPageCount = (expectedIds.Count + 1) / 2;

        var responsePage1 = await _client.GetAsync("/api/orchard-owners?pageNumber=1&pageSize=2");
        Assert.That(responsePage1.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var resultPage1 = await responsePage1.Content.ReadFromJsonAsync<PaginatedList<OrchardOwnerResponse>>(_jsonOptions);

        var responsePage2 = await _client.GetAsync("/api/orchard-owners?pageNumber=2&pageSize=2");
        Assert.That(responsePage2.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var resultPage2 = await responsePage2.Content.ReadFromJsonAsync<PaginatedList<OrchardOwnerResponse>>(_jsonOptions);

        // Assert
        Assert.Multiple(() =>
        {
            // Status codes
            Assert.That(responsePage1.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(responsePage2.StatusCode, Is.EqualTo(HttpStatusCode.OK));

            Assert.That(resultPage1, Is.Not.Null);
            Assert.That(resultPage2, Is.Not.Null);

            Assert.That(resultPage1!.Items.Select(owner => owner.Id), Is.EqualTo(expectedIds.Take(2)));
            Assert.That(resultPage2!.Items.Select(owner => owner.Id), Is.EqualTo(expectedIds.Skip(2).Take(2)));

            Assert.That(resultPage1.Metadata.TotalCount, Is.EqualTo(expectedIds.Count));
            Assert.That(resultPage1.Metadata.TotalPages, Is.EqualTo(expectedPageCount));
            Assert.That(resultPage1.Metadata.PageNumber, Is.EqualTo(1));
            Assert.That(resultPage1.Metadata.PageSize, Is.EqualTo(2));
            Assert.That(resultPage1.Metadata.HasPreviousPage, Is.False);
            Assert.That(resultPage1.Metadata.HasNextPage, Is.True);

            // Metadata page 2
            Assert.That(resultPage2.Metadata.TotalCount, Is.EqualTo(expectedIds.Count));
            Assert.That(resultPage2.Metadata.TotalPages, Is.EqualTo(expectedPageCount));
            Assert.That(resultPage2.Metadata.PageNumber, Is.EqualTo(2));
            Assert.That(resultPage2.Metadata.PageSize, Is.EqualTo(2));
            Assert.That(resultPage2.Metadata.HasPreviousPage, Is.True);
            Assert.That(resultPage2.Metadata.HasNextPage, Is.EqualTo(expectedPageCount > 2));

            // Two pages do not overlap
            var page1Ids = resultPage1.Items.Select(u => u.Id).ToHashSet();
            var page2Ids = resultPage2.Items.Select(u => u.Id).ToHashSet();
            Assert.That(page1Ids.Overlaps(page2Ids), Is.False, "Page 1 and Page 2 items must not overlap.");

            var allFetchedIds = resultPage1.Items.Select(owner => owner.Id)
                .Concat(resultPage2.Items.Select(owner => owner.Id));
            Assert.That(allFetchedIds, Is.EqualTo(expectedIds.Take(4)));
        });
    }

    [Test]
    public async Task GetOrchardOwners_WhenCustomer_ReturnsForbidden()
    {
        // Arrange
        var (token, _, _, _) = await _client.CreateAndLoginCustomerAsync(_factory);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // Act
        var response = await _client.GetAsync("/api/orchard-owners");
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
        var (_, username, _, password, targetUserId) = await _client.CreateAndLoginUserAsync(_factory);
        var adminToken = await _client.GetAdminTokenAsync(_factory);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var targetUser = await GetOwnerAsync(targetUserId);

        // Act: Admin deactivates user
        var statusRequest = new { IsActive = false, Reason = "Account suspended for review", targetUser.RowVersion };
        var updateResponse = await _client.PutAsJsonAsync($"/api/orchard-owners/{targetUser.Id}/status", statusRequest);
        Assert.That(updateResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // Assert: Login attempt fails with 403 AccountLocked
        _client.DefaultRequestHeaders.Authorization = null;
        var loginResponse = await _client.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = password });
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
        var (_, username, _, password, targetUserId) = await _client.CreateAndLoginUserAsync(_factory);
        var adminToken = await _client.GetAdminTokenAsync(_factory);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var targetUser = await GetOwnerAsync(targetUserId);

        // Act: Admin sends empty object {}
        using var content = new StringContent("{}", Encoding.UTF8, "application/json");
        var updateResponse = await _client.PutAsync($"/api/orchard-owners/{targetUser.Id}/status", content);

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
        var loginResponse = await _client.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = password });
        Assert.That(loginResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK), "User must remain active after invalid status update attempt");
    }

    [Test]
    public async Task UpdateStatus_WhenIsActiveIsNull_ReturnsBadRequestWithIsActiveRequired()
    {
        // Arrange
        var (_, _, _, _, targetUserId) = await _client.CreateAndLoginUserAsync(_factory);
        var adminToken = await _client.GetAdminTokenAsync(_factory);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var targetUser = await GetOwnerAsync(targetUserId);

        // Act: Admin sends {"isActive": null}
        using var content = new StringContent("""{"isActive": null}""", Encoding.UTF8, "application/json");
        var updateResponse = await _client.PutAsync($"/api/orchard-owners/{targetUser.Id}/status", content);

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
        var (_, _, _, _, targetUserId) = await _client.CreateAndLoginUserAsync(_factory);
        var adminToken = await _client.GetAdminTokenAsync(_factory);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var targetUser = await GetOwnerAsync(targetUserId);

        // Act: Admin sends string for boolean: {"isActive": "true"}
        using var content = new StringContent("""{"isActive": "true"}""", Encoding.UTF8, "application/json");
        var updateResponse = await _client.PutAsync($"/api/orchard-owners/{targetUser.Id}/status", content);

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
    public async Task DeleteUser_WhenRetiredRouteIsCalled_DoesNotDeleteOwnerOrRevokeAccess()
    {
        var (ownerToken, username, _, password, targetUserId) = await _client.CreateAndLoginUserAsync(_factory);
        var adminToken = await _client.GetAdminTokenAsync(_factory);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var before = await GetOwnerAsync(targetUserId);

        var response = await _client.DeleteAsync($"/api/users/{targetUserId}");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        using var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.That(problem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Common.EndpointNotFound"));

        var after = await GetOwnerAsync(targetUserId);
        Assert.That(after.RowVersion, Is.EqualTo(before.RowVersion));
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var persisted = await db.Users.IgnoreQueryFilters().AsNoTracking().SingleAsync(user => user.Id == targetUserId);
            Assert.Multiple(() =>
            {
                Assert.That(persisted.IsDeleted, Is.False);
                Assert.That(persisted.IsActive, Is.True);
                Assert.That(persisted.DeletedAt, Is.Null);
                Assert.That(persisted.DeletedBy, Is.Null);
            });
        }

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);
        var profileResponse = await _client.GetAsync("/api/account/me");
        Assert.That(profileResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        _client.DefaultRequestHeaders.Authorization = null;
        var loginResponse = await _client.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = password });
        Assert.That(loginResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task UpdateStatus_WhenRepresentativeTargetsSelf_ReturnsForbiddenAndPreservesAccess()
    {
        // Arrange: Admin logs in and gets their own profile
        var token = await _client.GetAdminTokenAsync(_factory);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var profileResponse = await _client.GetAsync("/api/account/me");
        Assert.That(profileResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var profile = await profileResponse.Content.ReadFromJsonAsync<UserProfileResponse>(_jsonOptions);
        var adminId = profile!.Id;

        // Act: Admin attempts to deactivate themselves
        var statusRequest = new { IsActive = false, Reason = "Attempt to suspend representative", profile.RowVersion };
        var updateResponse = await _client.PutAsJsonAsync($"/api/orchard-owners/{adminId}/status", statusRequest);

        Assert.That(updateResponse.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        var jsonDoc = await updateResponse.Content.ReadFromJsonAsync<JsonDocument>();

        Assert.Multiple(() =>
        {
            Assert.That(updateResponse.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
            Assert.That(jsonDoc, Is.Not.Null);
            Assert.That(jsonDoc!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("User.CannotModifyNonOrchardOwner"));
            Assert.That(jsonDoc.RootElement.GetProperty("status").GetInt32(), Is.EqualTo(403));
        });

        // Admin can still log in afterwards
        _client.DefaultRequestHeaders.Authorization = null;
        var loginResponse = await _client.PostAsJsonAsync("/api/auth/login", new
        {
            Identifier = _factory.SeedAdminUsername,
            Password = _factory.SeedAdminPassword
        });
        Assert.That(loginResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public void GetOrchardOwnersPagedAsync_WhenOffsetExceedsIntMaxValue_ThrowsArgumentOutOfRangeException()
    {
        // Arrange
        using var scope = _factory.Services.CreateScope();
        var userQueries = scope.ServiceProvider.GetRequiredService<IUserQueries>();

        // Act & Assert: Directly calling repository with pageNumber=42_949_674, pageSize=100
        // On old code without repository guard, unchecked arithmetic wraps offset to 4,
        // so no ArgumentOutOfRangeException is thrown by the guard, causing this assertion to fail.
        var ex = Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            async () => await userQueries.GetOrchardOwnersPagedAsync(42_949_674, 100, ct: default));

        Assert.That(ex!.ParamName, Is.EqualTo("pageNumber"));
    }

    [Test]
    public async Task GetOrchardOwners_WhenOffsetOverflows_ReturnsBadRequestProblemDetails()
    {
        // Arrange
        var token = await _client.GetAdminTokenAsync(_factory);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // Act: Probe request on old code (offset wraps to 4)
        var response = await _client.GetAsync("/api/orchard-owners?pageNumber=42949674&pageSize=100");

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
    public async Task GetOrchardOwners_WhenNearBoundaryValidOffset_ReturnsOk()
    {
        // Arrange: pageNumber=21_474_837, pageSize=100 -> offset = 2_147_483_600 <= int.MaxValue
        var token = await _client.GetAdminTokenAsync(_factory);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // Act
        var response = await _client.GetAsync("/api/orchard-owners?pageNumber=21474837&pageSize=100");

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task GetOrchardOwners_WhenNearBoundaryOverflowOffset_ReturnsBadRequest()
    {
        // Arrange: pageNumber=21_474_838, pageSize=100 -> offset = 2_147_483_700 > int.MaxValue
        var token = await _client.GetAdminTokenAsync(_factory);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // Act
        var response = await _client.GetAsync("/api/orchard-owners?pageNumber=21474838&pageSize=100");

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
    public async Task GetOrchardOwners_WhenMaxIntPageNumber_ReturnsBadRequest()
    {
        // Arrange: pageNumber=int.MaxValue, pageSize=100 -> offset far exceeds int.MaxValue
        var token = await _client.GetAdminTokenAsync(_factory);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // Act
        var response = await _client.GetAsync($"/api/orchard-owners?pageNumber={int.MaxValue}&pageSize=100");

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [TestCase(1, 1)]
    [TestCase(1, 100)]
    public async Task GetOrchardOwners_WhenMinBoundaryValid_ReturnsOk(int pageNumber, int pageSize)
    {
        // Arrange
        var token = await _client.GetAdminTokenAsync(_factory);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // Act
        var response = await _client.GetAsync($"/api/orchard-owners?pageNumber={pageNumber}&pageSize={pageSize}");

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task GetOrchardOwners_WhenFarPageWithIsolatedData_ReturnsEmptyItemsAndCorrectMetadata()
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

        for (int i = 0; i < emails.Length; i++)
        {
            await TestAuthHelpers.SeedUserAsync(
                _factory,
                $"{prefix}_{i + 1}",
                emails[i],
                password,
                fullName: "Far Page Test User",
                phoneNumber: "0912345678");
        }

        var adminToken = await _client.GetAdminTokenAsync(_factory);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var expectedIds = await GetExpectedOwnerIdsAsync();
        var totalPages = (expectedIds.Count + 9) / 10;
        var farPage = totalPages + 1000;
        var response = await _client.GetAsync($"/api/orchard-owners?pageNumber={farPage}&pageSize=10");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var result = await response.Content.ReadFromJsonAsync<PaginatedList<OrchardOwnerResponse>>(_jsonOptions);

        Assert.That(result, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(result!.Items, Is.Empty);
            Assert.That(result.Metadata.TotalCount, Is.EqualTo(expectedIds.Count));
            Assert.That(result.Metadata.TotalPages, Is.EqualTo(totalPages));
            Assert.That(result.Metadata.PageNumber, Is.EqualTo(farPage));
            Assert.That(result.Metadata.PageSize, Is.EqualTo(10));
            Assert.That(result.Metadata.HasPreviousPage, Is.True);
            Assert.That(result.Metadata.HasNextPage, Is.False);
        });
    }
}
