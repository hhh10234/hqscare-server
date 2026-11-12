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
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public class UpdateOrchardOwnerIntegrationTests
{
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

    private static string CreatePhoneNumber() =>
        "09" + RandomNumberGenerator.GetInt32(1_000_000_000).ToString("D9", CultureInfo.InvariantCulture)
        + RandomNumberGenerator.GetInt32(1_000).ToString("D3", CultureInfo.InvariantCulture);

    private async Task<(User User, MemberOrchard Orchard)> SeedOrchardOwnerAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var user = User.Create(
            $"owner_{suffix}",
            $"owner_{suffix}@hqscare.com",
            "hashed_password_sample",
            $"Owner {suffix}",
            CreatePhoneNumber(),
            Roles.OrchardOwner);

        db.Users.Add(user);
        await db.SaveChangesAsync();

        var orchard = MemberOrchard.Create(
            $"ORC_{suffix}",
            $"Orchard {suffix}",
            $"Address {suffix}",
            approximateArea: 1500m,
            contactInformation: user.PhoneNumber,
            ownerId: user.Id);

        db.MemberOrchards.Add(orchard);
        await db.SaveChangesAsync();

        return (user, orchard);
    }

    [Test]
    public async Task UpdateOrchardOwner_WhenValidRequest_UpdatesUserAndLogsChangeHistory_Returns200OK()
    {
        // Arrange
        var adminToken = await _client.GetAdminTokenAsync(_factory);
        var (user, orchard) = await SeedOrchardOwnerAsync();

        var newFullName = "Updated Full Name";
        var newPhoneNumber = CreatePhoneNumber();

        var payload = new
        {
            Email = user.Email,
            FullName = newFullName,
            PhoneNumber = newPhoneNumber,
            RowVersion = user.RowVersion
        };

        using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/orchard-owners/{user.Id}")
        {
            Content = JsonContent.Create(payload)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        // Act
        var response = await _client.SendAsync(request);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // Verify DB state
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var updatedUser = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == user.Id);
        Assert.That(updatedUser, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(updatedUser!.FullName, Is.EqualTo(newFullName));
            Assert.That(updatedUser.PhoneNumber, Is.EqualTo(newPhoneNumber));
        });

        // Verify Orchard still belongs to this user (GBR-12)
        var persistedOrchard = await db.MemberOrchards.AsNoTracking().FirstOrDefaultAsync(o => o.Id == orchard.Id);
        Assert.That(persistedOrchard, Is.Not.Null);
        Assert.That(persistedOrchard!.OwnerId, Is.EqualTo(user.Id));

        // Verify ChangeHistory audit record
        var audit = await db.ChangeHistories.AsNoTracking()
            .Where(ch => ch.EntityId == user.Id && ch.Action == "Update")
            .OrderByDescending(ch => ch.ChangedAt)
            .FirstOrDefaultAsync();

        Assert.That(audit, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(audit!.EntityType, Is.EqualTo("User"));
            Assert.That(audit.ChangedFields, Is.EqualTo("FullName,PhoneNumber"));
            Assert.That(audit.NewValues, Does.Contain(newFullName));
            Assert.That(audit.NewValues, Does.Contain(newPhoneNumber));
        });
    }

    [Test]
    public async Task UpdateOrchardOwner_WhenEmailChanges_UpdatesDirectlyWithAuditAndPreservesOrchard()
    {
        var adminToken = await _client.GetAdminTokenAsync(_factory);
        var (user, orchard) = await SeedOrchardOwnerAsync();
        var newEmail = $"updated_{Guid.NewGuid():N}@example.com";
        using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/orchard-owners/{user.Id}")
        {
            Content = JsonContent.Create(new
            {
                user.FullName,
                user.PhoneNumber,
                Email = "  " + newEmail.ToUpperInvariant() + "  ",
                user.RowVersion
            })
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        using var response = await _client.SendAsync(request);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persisted = await db.Users.AsNoTracking().SingleAsync(u => u.Id == user.Id);
        var audit = await db.ChangeHistories.AsNoTracking().SingleAsync(h => h.EntityId == user.Id);
        Assert.Multiple(() =>
        {
            Assert.That(persisted.Email, Is.EqualTo(newEmail));
            Assert.That(persisted.RowVersion, Is.Not.EqualTo(user.RowVersion));
            Assert.That(audit.ChangedFields, Is.EqualTo("Email"));
            Assert.That(audit.OldValues, Does.Contain(user.Email));
            Assert.That(audit.NewValues, Does.Contain(newEmail));
        });
        Assert.That(await db.MemberOrchards.Where(o => o.Id == orchard.Id).Select(o => o.OwnerId).SingleAsync(),
            Is.EqualTo(user.Id));
    }

    [Test]
    public async Task UpdateOrchardOwner_WhenDuplicateEmail_DoesNotPersistOtherChangesOrAudit()
    {
        var adminToken = await _client.GetAdminTokenAsync(_factory);
        var (user, _) = await SeedOrchardOwnerAsync();
        var (other, _) = await SeedOrchardOwnerAsync();
        using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/orchard-owners/{user.Id}")
        {
            Content = JsonContent.Create(new
            {
                FullName = "Must Not Persist",
                PhoneNumber = CreatePhoneNumber(),
                other.Email,
                user.RowVersion
            })
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        using var response = await _client.SendAsync(request);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        using var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.That(problem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("User.EmailAlreadyExists"));
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persisted = await db.Users.AsNoTracking().SingleAsync(u => u.Id == user.Id);
        Assert.Multiple(() =>
        {
            Assert.That(persisted.Email, Is.EqualTo(user.Email));
            Assert.That(persisted.FullName, Is.EqualTo(user.FullName));
            Assert.That(persisted.PhoneNumber, Is.EqualTo(user.PhoneNumber));
            Assert.That(persisted.RowVersion, Is.EqualTo(user.RowVersion));
        });
        Assert.That(await db.ChangeHistories.AnyAsync(h => h.EntityId == user.Id), Is.False);
    }

    [Test]
    public async Task UpdateOrchardOwner_WhenMissingRowVersion_Returns400BadRequest()
    {
        // Arrange
        var adminToken = await _client.GetAdminTokenAsync(_factory);
        var (user, _) = await SeedOrchardOwnerAsync();

        var payload = new
        {
            Email = user.Email,
            FullName = "Name Without Version",
            PhoneNumber = CreatePhoneNumber()
        };

        using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/orchard-owners/{user.Id}")
        {
            Content = JsonContent.Create(payload)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        // Act
        var response = await _client.SendAsync(request);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.That(problem, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(problem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ValidationFailed"));
            Assert.That(problem.RootElement.TryGetProperty("validationErrors", out var valErrors), Is.True);
            var errorsJson = valErrors.ToString();
            Assert.That(errorsJson, Does.Contain("User.RowVersion.Required"));
        });
    }

    [Test]
    public async Task UpdateOrchardOwner_WhenEmptyRowVersion_Returns400BadRequest()
    {
        // Arrange
        var adminToken = await _client.GetAdminTokenAsync(_factory);
        var (user, _) = await SeedOrchardOwnerAsync();

        var payload = new
        {
            Email = user.Email,
            FullName = "Name With Empty Version",
            PhoneNumber = CreatePhoneNumber(),
            RowVersion = Array.Empty<byte>()
        };

        using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/orchard-owners/{user.Id}")
        {
            Content = JsonContent.Create(payload)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        // Act
        var response = await _client.SendAsync(request);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.That(problem, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(problem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ValidationFailed"));
            Assert.That(problem.RootElement.TryGetProperty("validationErrors", out var valErrors), Is.True);
            var errorsJson = valErrors.ToString();
            Assert.That(errorsJson, Does.Contain("User.RowVersion.Required"));
        });
    }

    [Test]
    public async Task UpdateOrchardOwner_WhenStaleRowVersion_Returns409Conflict()
    {
        // Arrange
        var adminToken = await _client.GetAdminTokenAsync(_factory);
        var (user, _) = await SeedOrchardOwnerAsync();

        var staleRowVersion = new byte[] { 255, 255, 255, 255 };

        var payload = new
        {
            Email = user.Email,
            FullName = "Stale Update",
            PhoneNumber = user.PhoneNumber!,
            RowVersion = staleRowVersion
        };

        using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/orchard-owners/{user.Id}")
        {
            Content = JsonContent.Create(payload)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        // Act
        var response = await _client.SendAsync(request);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.That(problem, Is.Not.Null);
        Assert.That(problem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ConcurrencyConflict"));
    }

    [Test]
    public async Task UpdateOrchardOwner_WhenStaleRowVersion_EvenOnNoOp_Returns409Conflict()
    {
        // Arrange
        var adminToken = await _client.GetAdminTokenAsync(_factory);
        var (user, _) = await SeedOrchardOwnerAsync();

        var staleRowVersion = new byte[] { 255, 255, 255, 255 };

        // Sending EXACT SAME fullName and phoneNumber (no-op values) with STALE RowVersion
        var payload = new
        {
            Email = user.Email,
            FullName = user.FullName,
            PhoneNumber = user.PhoneNumber!,
            RowVersion = staleRowVersion
        };

        using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/orchard-owners/{user.Id}")
        {
            Content = JsonContent.Create(payload)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        // Act
        var response = await _client.SendAsync(request);

        // Assert: Concurrency conflict takes precedence over no-op check
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.That(problem, Is.Not.Null);
        Assert.That(problem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ConcurrencyConflict"));
    }

    [Test]
    public async Task UpdateOrchardOwner_WhenValidNoOp_Returns200OK_AndDoesNotCreateChangeHistory()
    {
        // Arrange
        var adminToken = await _client.GetAdminTokenAsync(_factory);
        var (user, _) = await SeedOrchardOwnerAsync();

        var payload = new
        {
            Email = user.Email,
            FullName = user.FullName,
            PhoneNumber = user.PhoneNumber!,
            RowVersion = user.RowVersion
        };

        using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/orchard-owners/{user.Id}")
        {
            Content = JsonContent.Create(payload)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        // Act
        var response = await _client.SendAsync(request);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // Verify that NO change history record was created
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var audit = await db.ChangeHistories.AsNoTracking()
            .FirstOrDefaultAsync(ch => ch.EntityId == user.Id && ch.Action == "Update");

        Assert.That(audit, Is.Null, "Valid no-op update must not insert a ChangeHistory audit record.");
    }

    [Test]
    public async Task UpdateOrchardOwner_WhenUpdatingOnlyFullName_OnlyAuditsFullName()
    {
        // Arrange
        var adminToken = await _client.GetAdminTokenAsync(_factory);
        var (user, _) = await SeedOrchardOwnerAsync();

        var newFullName = "Renamed Orchard Owner Only";

        var payload = new
        {
            Email = user.Email,
            FullName = newFullName,
            PhoneNumber = user.PhoneNumber!,
            RowVersion = user.RowVersion
        };

        using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/orchard-owners/{user.Id}")
        {
            Content = JsonContent.Create(payload)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        // Act
        var response = await _client.SendAsync(request);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var audit = await db.ChangeHistories.AsNoTracking()
            .Where(ch => ch.EntityId == user.Id && ch.Action == "Update")
            .OrderByDescending(ch => ch.ChangedAt)
            .FirstOrDefaultAsync();

        Assert.That(audit, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(audit!.ChangedFields, Is.EqualTo("FullName"));
            Assert.That(audit.NewValues, Does.Contain(newFullName));
            Assert.That(audit.NewValues, Does.Not.Contain(user.PhoneNumber!));
        });
    }

    [Test]
    public async Task UpdateOrchardOwner_WhenDuplicatePhoneNumber_Returns409Conflict()
    {
        // Arrange
        var adminToken = await _client.GetAdminTokenAsync(_factory);
        var (user1, _) = await SeedOrchardOwnerAsync();
        var (user2, _) = await SeedOrchardOwnerAsync();

        var payload = new
        {
            Email = user1.Email,
            FullName = user1.FullName,
            PhoneNumber = user2.PhoneNumber!, // Duplicate of user2
            RowVersion = user1.RowVersion
        };

        using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/orchard-owners/{user1.Id}")
        {
            Content = JsonContent.Create(payload)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        // Act
        var response = await _client.SendAsync(request);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.That(problem, Is.Not.Null);
        Assert.That(problem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("User.PhoneNumberAlreadyExists"));
    }

    [Test]
    public async Task UpdateOrchardOwner_WhenUnauthenticated_Returns401Unauthorized()
    {
        // Arrange
        var payload = new
        {
            Email = "owner@example.com",
            FullName = "Unauthenticated",
            PhoneNumber = CreatePhoneNumber(),
            RowVersion = new byte[] { 1, 2, 3, 4 }
        };

        // Act
        var response = await _client.PutAsJsonAsync($"/api/orchard-owners/{Guid.NewGuid()}", payload);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.That(problem, Is.Not.Null);
        Assert.That(problem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Auth.Unauthorized"));
    }

    [Test]
    public async Task UpdateOrchardOwner_WhenCallerNotCooperativeRepresentative_Returns403Forbidden()
    {
        // Arrange
        var (normalToken, _, _, _) = await _client.CreateAndLoginCustomerAsync(_factory);
        var (user, _) = await SeedOrchardOwnerAsync();

        var payload = new
        {
            Email = user.Email,
            FullName = "Forbidden Update",
            PhoneNumber = user.PhoneNumber!,
            RowVersion = user.RowVersion
        };

        using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/orchard-owners/{user.Id}")
        {
            Content = JsonContent.Create(payload)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", normalToken);

        // Act
        var response = await _client.SendAsync(request);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.That(problem, Is.Not.Null);
        Assert.That(problem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Auth.Forbidden"));
    }

    [Test]
    public async Task UpdateOrchardOwner_WhenTargetNotFound_Returns404NotFound()
    {
        // Arrange
        var adminToken = await _client.GetAdminTokenAsync(_factory);
        var nonExistentId = Guid.NewGuid();

        var payload = new
        {
            Email = "owner@example.com",
            FullName = "Non Existent",
            PhoneNumber = CreatePhoneNumber(),
            RowVersion = new byte[] { 1, 2, 3, 4 }
        };

        using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/orchard-owners/{nonExistentId}")
        {
            Content = JsonContent.Create(payload)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        // Act
        var response = await _client.SendAsync(request);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.That(problem, Is.Not.Null);
        Assert.That(problem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("User.NotFound"));
    }
}
