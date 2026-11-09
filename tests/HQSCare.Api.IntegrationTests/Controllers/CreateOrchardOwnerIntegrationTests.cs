using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.MemberOrchards.DTOs;
using HQSCare.Application.Features.Auth.DTOs;
using HQSCare.Application.Features.Users.DTOs;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public class CreateOrchardOwnerIntegrationTests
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

    private async Task<MemberOrchard> SeedUnassignedOrchardAsync(string? code = null)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var orchardCode = code ?? $"ORC_{suffix}";
        var orchard = MemberOrchard.Create(
            orchardCode,
            $"Test Orchard {suffix}",
            $"Address {suffix}",
            approximateArea: 1000m,
            contactInformation: "0912345678",
            ownerId: null);

        db.MemberOrchards.Add(orchard);
        await db.SaveChangesAsync();
        return orchard;
    }

    [Test]
    public async Task AvailableOrchards_WhenRepresentativeRequestsPages_ReturnsOnlyActiveOwnerlessOrchardsInStableOrder()
    {
        var token = await _client.GetAdminTokenAsync(_factory);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var sharedName = $"Available Orchard {suffix}";
        var first = MemberOrchard.Create($"AV1_{suffix}", sharedName, "First address", 0m, "First contact");
        var second = MemberOrchard.Create($"AV2_{suffix}", sharedName, "Second address", null, null);
        var inactive = MemberOrchard.Create($"AVI_{suffix}", sharedName, "Inactive address");
        Assert.That(inactive.Deactivate("Unavailable for onboarding").IsSuccess, Is.True);
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory);
        var assigned = MemberOrchard.Create($"AVA_{suffix}", sharedName, "Assigned address", ownerId: ownerId);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.MemberOrchards.AddRangeAsync(first, second, inactive, assigned);
            await db.SaveChangesAsync();
        }

        // Compare each page against an independent SQL projection, including the name/ID tie-break.
        using var verification = _factory.Services.CreateScope();
        var freshDb = verification.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var expected = await freshDb.MemberOrchards.AsNoTracking()
            .Where(o => o.Status == HQSCare.Domain.Enums.OrchardStatus.Active && o.OwnerId == null)
            .OrderBy(o => o.OrchardName).ThenBy(o => o.Id)
            .Select(o => new { o.Id, o.OrchardCode, o.OrchardName, o.Address, o.ApproximateArea, o.ContactInformation, o.RowVersion })
            .ToListAsync();
        const int pageSize = 100;
        var actual = new List<MemberOrchardDto>();
        var pages = (int)Math.Ceiling(expected.Count / (double)pageSize);
        for (var page = 1; page <= pages; page++)
        {
            using var response = await _client.GetAsync($"/api/member-orchards/available?PageNumber={page}&PageSize={pageSize}");
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            var body = await response.Content.ReadFromJsonAsync<PaginatedList<MemberOrchardDto>>(_jsonOptions);
            Assert.That(body, Is.Not.Null);
            Assert.Multiple(() =>
            {
                Assert.That(body!.Metadata.TotalCount, Is.EqualTo(expected.Count));
                Assert.That(body.Metadata.PageNumber, Is.EqualTo(page));
                Assert.That(body.Items.Select(o => o.Id), Is.EqualTo(expected.Skip((page - 1) * pageSize).Take(pageSize).Select(o => o.Id)));
            });
            actual.AddRange(body!.Items);
        }

        Assert.That(actual.Select(o => o.Id), Is.EqualTo(expected.Select(o => o.Id)));
        Assert.That(actual.Select(o => o.Id), Does.Not.Contain(inactive.Id).And.Not.Contain(assigned.Id));
        foreach (var seeded in new[] { first, second })
        {
            var item = actual.Single(o => o.Id == seeded.Id);
            var persisted = expected.Single(o => o.Id == seeded.Id);
            Assert.Multiple(() =>
            {
                Assert.That(item.OrchardCode, Is.EqualTo(persisted.OrchardCode));
                Assert.That(item.OrchardName, Is.EqualTo(persisted.OrchardName));
                Assert.That(item.Address, Is.EqualTo(persisted.Address));
                Assert.That(item.ApproximateArea, Is.EqualTo(persisted.ApproximateArea));
                Assert.That(item.ContactInformation, Is.EqualTo(persisted.ContactInformation));
                Assert.That(item.RowVersion, Is.EqualTo(persisted.RowVersion).And.Not.Empty);
                Assert.That(item.Status, Is.EqualTo("Active"));
                Assert.That(item.OwnerId, Is.Null);
            });
        }
    }

    [TestCase(false, HttpStatusCode.Unauthorized)]
    [TestCase(true, HttpStatusCode.Forbidden)]
    public async Task AvailableOrchards_WhenCallerIsNotRepresentative_ReturnsProblemDetails(bool authenticated, HttpStatusCode status)
    {
        if (authenticated)
        {
            var (token, _, _, _) = await _client.CreateAndLoginCustomerAsync(_factory);
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        using var response = await _client.GetAsync("/api/member-orchards/available");
        Assert.That(response.StatusCode, Is.EqualTo(status));
        Assert.That(response.Content.Headers.ContentType!.MediaType, Is.EqualTo("application/problem+json"));
    }

    [Test]
    public async Task AvailableOrchards_WhenPaginationInvalid_ReturnsFieldValidationProblem()
    {
        var token = await _client.GetAdminTokenAsync(_factory);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await _client.GetAsync("/api/member-orchards/available?PageNumber=0&PageSize=101");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.That(problem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ValidationFailed"));
        var codes = problem.RootElement.GetProperty("validationErrors").EnumerateArray()
            .Select(e => e.GetProperty("code").GetString()).ToArray();
        Assert.That(codes, Does.Contain("Common.PageNumber.OutOfRange").And.Contain("Common.PageSize.OutOfRange"));
    }

    [Test]
    public async Task CreateOrchardOwner_WhenValidRequest_CreatesUserAndAssignsOrchardAtomically_Returns201Created()
    {
        // Arrange
        var adminToken = await _client.GetAdminTokenAsync(_factory);
        var orchard = await SeedUnassignedOrchardAsync();

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var username = $"owner_{suffix}";
        var email = $"owner_{suffix}@hqscare.com";
        const string password = "StrongPassword123!";
        var phoneNumber = $"09{System.Security.Cryptography.RandomNumberGenerator.GetInt32(10000000, 100000000)}";

        var payload = new
        {
            Username = username,
            Email = email,
            FullName = "Nguyen Van Chu Vuon",
            PhoneNumber = phoneNumber,
            InitialPassword = password,
            OrchardId = orchard.Id
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/orchard-owners")
        {
            Content = JsonContent.Create(payload)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        // Act
        var response = await _client.SendAsync(request);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
            Assert.That(response.Headers.Location, Is.Not.Null);
        });

        var createdDto = await response.Content.ReadFromJsonAsync<CreateOrchardOwnerResponseDto>(_jsonOptions);
        Assert.That(createdDto, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(createdDto!.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(createdDto.Username, Is.EqualTo(username.ToLowerInvariant()));
            Assert.That(createdDto.Email, Is.EqualTo(email.ToLowerInvariant()));
            Assert.That(createdDto.FullName, Is.EqualTo("Nguyen Van Chu Vuon"));
            Assert.That(createdDto.PhoneNumber, Is.EqualTo(phoneNumber));
            Assert.That(createdDto.Role, Is.EqualTo(Roles.OrchardOwner));
            Assert.That(createdDto.OrchardId, Is.EqualTo(orchard.Id));
            Assert.That(response.Headers.Location!.ToString(), Is.EqualTo($"/api/orchard-owners/{createdDto.Id}"));
        });

        // Verify DB atomic state: User exists, Orchard owner assigned
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var userInDb = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == createdDto!.Id);
        var orchardInDb = await db.MemberOrchards.AsNoTracking().FirstOrDefaultAsync(o => o.Id == orchard.Id);

        Assert.Multiple(() =>
        {
            Assert.That(userInDb, Is.Not.Null);
            Assert.That(userInDb!.Role, Is.EqualTo(Roles.OrchardOwner));
            Assert.That(orchardInDb, Is.Not.Null);
            Assert.That(orchardInDb!.OwnerId, Is.EqualTo(createdDto!.Id));
        });
    }

    [Test]
    public async Task CreateOrchardOwner_WhenUnauthenticated_Returns401Unauthorized()
    {
        // Arrange
        var payload = new
        {
            Username = "unauth_user",
            Email = "unauth@hqscare.com",
            FullName = "Unauth User",
            PhoneNumber = $"09{System.Security.Cryptography.RandomNumberGenerator.GetInt32(10000000, 100000000)}",
            InitialPassword = "StrongPassword123!",
            OrchardId = Guid.NewGuid()
        };

        // Act
        var response = await _client.PostAsJsonAsync("/api/orchard-owners", payload);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.That(problem, Is.Not.Null);
        Assert.That(problem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Auth.Unauthorized"));
    }

    [Test]
    public async Task CreateOrchardOwner_WhenCallerIsNotCooperativeRepresentative_Returns403Forbidden()
    {
        // Arrange: Login as OrchardOwner (customer)
        var (normalToken, _, _, _) = await _client.CreateAndLoginCustomerAsync(_factory);
        var orchard = await SeedUnassignedOrchardAsync();

        var payload = new
        {
            Username = $"forbidden_{Guid.NewGuid():N}"[..15],
            Email = $"forbidden_{Guid.NewGuid():N}@hqscare.com",
            FullName = "Forbidden Test",
            PhoneNumber = $"09{System.Security.Cryptography.RandomNumberGenerator.GetInt32(10000000, 100000000)}",
            InitialPassword = "StrongPassword123!",
            OrchardId = orchard.Id
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/orchard-owners")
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
    public async Task CreateOrchardOwner_WhenValidationFails_Returns400BadRequest()
    {
        // Arrange
        var adminToken = await _client.GetAdminTokenAsync(_factory);
        var payload = new
        {
            Username = "ab", // Too short (< 3 chars)
            Email = "invalid-email",
            FullName = "", // Required
            InitialPassword = "short", // Invalid password
            OrchardId = Guid.Empty
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/orchard-owners")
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
            Assert.That(valErrors.GetArrayLength(), Is.GreaterThanOrEqualTo(4));
        });
    }

    [Test]
    public async Task CreateOrchardOwner_WhenOrchardDoesNotExist_Returns404NotFound()
    {
        // Arrange
        var adminToken = await _client.GetAdminTokenAsync(_factory);
        var nonExistentOrchardId = Guid.NewGuid();

        var payload = new
        {
            Username = $"notfound_{Guid.NewGuid():N}"[..15],
            Email = $"notfound_{Guid.NewGuid():N}@hqscare.com",
            FullName = "NotFound Test",
            PhoneNumber = $"09{System.Security.Cryptography.RandomNumberGenerator.GetInt32(10000000, 100000000)}",
            InitialPassword = "StrongPassword123!",
            OrchardId = nonExistentOrchardId
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/orchard-owners")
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
        Assert.That(problem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("MemberOrchard.NotFound"));
    }

    [Test]
    public async Task CreateOrchardOwner_WhenUsernameAlreadyExists_Returns409Conflict()
    {
        // Arrange
        var adminToken = await _client.GetAdminTokenAsync(_factory);
        var existingUsername = $"dupuser_{Guid.NewGuid():N}"[..15];
        await TestAuthHelpers.SeedUserAsync(_factory, existingUsername, $"{existingUsername}@hqscare.com", "Password123!");
        var orchard = await SeedUnassignedOrchardAsync();

        var payload = new
        {
            Username = existingUsername,
            Email = $"unique_{Guid.NewGuid():N}@hqscare.com",
            FullName = "Duplicate Username Test",
            PhoneNumber = $"09{System.Security.Cryptography.RandomNumberGenerator.GetInt32(10000000, 100000000)}",
            InitialPassword = "StrongPassword123!",
            OrchardId = orchard.Id
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/orchard-owners")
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
        Assert.That(problem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("User.UsernameAlreadyExists"));
    }

    [Test]
    public async Task CreateOrchardOwner_WhenEmailAlreadyExists_Returns409Conflict()
    {
        // Arrange
        var adminToken = await _client.GetAdminTokenAsync(_factory);
        var existingEmail = $"dupemail_{Guid.NewGuid():N}@hqscare.com";
        await TestAuthHelpers.SeedUserAsync(_factory, $"u_{Guid.NewGuid():N}"[..12], existingEmail, "Password123!");
        var orchard = await SeedUnassignedOrchardAsync();

        var payload = new
        {
            Username = $"new_user_{Guid.NewGuid():N}"[..15],
            Email = existingEmail,
            FullName = "Duplicate Email Test",
            PhoneNumber = $"09{System.Security.Cryptography.RandomNumberGenerator.GetInt32(10000000, 100000000)}",
            InitialPassword = "StrongPassword123!",
            OrchardId = orchard.Id
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/orchard-owners")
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
        Assert.That(problem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("User.EmailAlreadyExists"));
    }

    [Test]
    public async Task CreateOrchardOwner_WhenOrchardAlreadyHasOwner_Returns409Conflict()
    {
        // Arrange
        var adminToken = await _client.GetAdminTokenAsync(_factory);
        var existingOwnerId = await TestAuthHelpers.SeedUserAsync(_factory, $"owner_{Guid.NewGuid():N}"[..12], $"owner_{Guid.NewGuid():N}@hqscare.com", "Password123!");

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var assignedOrchard = MemberOrchard.Create(
            $"ASSIGNED_{Guid.NewGuid():N}"[..15],
            "Already Assigned Orchard",
            "Ben Tre",
            approximateArea: 2000m,
            ownerId: existingOwnerId);
        db.MemberOrchards.Add(assignedOrchard);
        await db.SaveChangesAsync();

        var payload = new
        {
            Username = $"new_owner_{Guid.NewGuid():N}"[..15],
            Email = $"new_owner_{Guid.NewGuid():N}@hqscare.com",
            FullName = "Already Assigned Test",
            PhoneNumber = $"09{System.Security.Cryptography.RandomNumberGenerator.GetInt32(10000000, 100000000)}",
            InitialPassword = "StrongPassword123!",
            OrchardId = assignedOrchard.Id
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/orchard-owners")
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
        Assert.That(problem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("MemberOrchard.AlreadyHasOwner"));
    }

    public sealed class ConcurrencyBarrierState
    {
        private int _totalCallCount;
        private int _arrivedCount;
        private readonly TaskCompletionSource _bothArrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly object _lock = new();

        public int TotalCallCount => _totalCallCount;
        public int ArrivedCount => _arrivedCount;
        public int ArrivedBeforeRelease { get; private set; }

        public bool ShouldWait()
        {
            return Interlocked.Increment(ref _totalCallCount) <= 2;
        }

        public async Task SignalAndWaitAsync(TimeSpan timeout, CancellationToken cancellationToken = default)
        {
            Task waitTask;
            lock (_lock)
            {
                _arrivedCount++;
                if (_arrivedCount == 2)
                {
                    ArrivedBeforeRelease = _arrivedCount;
                    _bothArrived.TrySetResult();
                }

                waitTask = _bothArrived.Task;
            }

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var completedTask = await Task.WhenAny(waitTask, Task.Delay(timeout, cts.Token));

            if (completedTask != waitTask)
            {
                throw new TimeoutException($"Barrier timed out after {timeout.TotalSeconds}s waiting for 2 concurrent requests to arrive at GetByIdAsync.");
            }

            await cts.CancelAsync();
        }
    }

    public sealed class ConcurrencyBarrierMemberOrchardRepository(
        IMemberOrchardRepository inner,
        ConcurrencyBarrierState barrierState)
        : IMemberOrchardRepository
    {
        public Task<MemberOrchard?> GetForUpdateAsync(
            Guid id, byte[] originalRowVersion, CancellationToken ct = default)
            => inner.GetForUpdateAsync(id, originalRowVersion, ct);

        public Task<MemberOrchard?> GetByCodeAsync(string normalizedCode, CancellationToken ct = default)
            => inner.GetByCodeAsync(normalizedCode, ct);

        public Task<MemberOrchard?> GetByOwnerIdAsync(Guid ownerId, CancellationToken ct = default)
            => inner.GetByOwnerIdAsync(ownerId, ct);

        public Task AddAsync(MemberOrchard orchard, CancellationToken ct = default)
            => inner.AddAsync(orchard, ct);

        public async Task<MemberOrchard?> GetByIdAsync(Guid id, CancellationToken ct = default)
        {
            var orchard = await inner.GetByIdAsync(id, ct);
            if (barrierState.ShouldWait())
            {
                await barrierState.SignalAndWaitAsync(TimeSpan.FromSeconds(5), ct);
            }

            return orchard;
        }

        public void SetOriginalRowVersion(MemberOrchard orchard, byte[] rowVersion)
        {
            inner.SetOriginalRowVersion(orchard, rowVersion);
        }

        public Task<MemberOrchard?> GetByPlantIdAsync(Guid plantId, CancellationToken ct = default) =>
            inner.GetByPlantIdAsync(plantId, ct);

        public Task<MemberOrchard?> GetByPlantPositionIdAsync(Guid plantPositionId, CancellationToken ct = default) =>
            inner.GetByPlantPositionIdAsync(plantPositionId, ct);
    }

    [Test]
    public async Task CreateOrchardOwner_ConcurrentRequests_OnlyOneWins_LoserGets409ConcurrencyConflict_NoOrphanUser()
    {
        // Arrange: Dedicated barrier state and isolated WebApplicationFactory decorating IMemberOrchardRepository
        var barrierState = new ConcurrencyBarrierState();

        using var baseFactory = new CustomWebApplicationFactory();
        using var factory = baseFactory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                var descriptor = services.FirstOrDefault(s => s.ServiceType == typeof(IMemberOrchardRepository));
                if (descriptor is not null)
                {
                    services.Remove(descriptor);
                    services.AddScoped<IMemberOrchardRepository>(sp =>
                    {
                        var inner = (IMemberOrchardRepository)ActivatorUtilities.GetServiceOrCreateInstance(sp, descriptor.ImplementationType!);
                        return new ConcurrencyBarrierMemberOrchardRepository(inner, barrierState);
                    });
                }
            });
        });

        using var client1 = factory.CreateClient();
        using var client2 = factory.CreateClient();

        // 1. Seed unassigned orchard
        Guid orchardId;
        using (var scope = baseFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var suffix = Guid.NewGuid().ToString("N")[..8];
            var orchard = MemberOrchard.Create(
                $"RACE_{suffix}",
                $"Race Orchard {suffix}",
                "Ben Tre",
                approximateArea: 5000m,
                ownerId: null);
            db.MemberOrchards.Add(orchard);
            await db.SaveChangesAsync();
            orchardId = orchard.Id;
        }

        var adminToken = await client1.GetAdminTokenAsync(baseFactory);

        // 2. Prepare 2 distinct user payloads targeting the EXACT SAME orchard
        var user1Username = $"race1_{Guid.NewGuid():N}"[..15];
        var user1Email = $"race1_{Guid.NewGuid():N}@hqscare.com";
        var payload1 = new
        {
            Username = user1Username,
            Email = user1Email,
            FullName = "Race Winner Or Loser 1",
            PhoneNumber = $"09{System.Security.Cryptography.RandomNumberGenerator.GetInt32(10000000, 100000000)}",
            InitialPassword = "StrongPassword123!",
            OrchardId = orchardId
        };

        var user2Username = $"race2_{Guid.NewGuid():N}"[..15];
        var user2Email = $"race2_{Guid.NewGuid():N}@hqscare.com";
        var payload2 = new
        {
            Username = user2Username,
            Email = user2Email,
            FullName = "Race Winner Or Loser 2",
            PhoneNumber = $"09{System.Security.Cryptography.RandomNumberGenerator.GetInt32(10000000, 100000000)}",
            InitialPassword = "StrongPassword123!",
            OrchardId = orchardId
        };

        using var req1 = new HttpRequestMessage(HttpMethod.Post, "/api/orchard-owners")
        {
            Content = JsonContent.Create(payload1)
        };
        req1.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        using var req2 = new HttpRequestMessage(HttpMethod.Post, "/api/orchard-owners")
        {
            Content = JsonContent.Create(payload2)
        };
        req2.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        // 3. Act: Send both requests in parallel
        var task1 = client1.SendAsync(req1);
        var task2 = client2.SendAsync(req2);

        var responses = await Task.WhenAll(task1, task2);

        // 4. Assert: Barrier confirms both requests arrived at barrier before release
        Assert.That(barrierState.ArrivedBeforeRelease, Is.EqualTo(2),
            "Barrier must confirm exactly 2 concurrent requests reached GetByIdAsync before opening.");

        // 5. Assert: Exactly one 201 Created and one 409 Conflict
        var statusCodes = responses.Select(r => r.StatusCode).ToList();
        Assert.Multiple(() =>
        {
            Assert.That(statusCodes, Does.Contain(HttpStatusCode.Created), "Exactly one request must succeed with 201 Created.");
            Assert.That(statusCodes, Does.Contain(HttpStatusCode.Conflict), "The concurrent request must fail with 409 Conflict.");
        });

        // 6. Assert: 409 ProblemDetails is Common.ConcurrencyConflict
        var conflictResponse = responses.First(r => r.StatusCode == HttpStatusCode.Conflict);
        var problem = await conflictResponse.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.That(problem, Is.Not.Null);
        var errorCode = problem!.RootElement.GetProperty("errorCode").GetString();
        Assert.That(errorCode, Is.EqualTo("Common.ConcurrencyConflict"),
            "Concurrency race on MemberOrchard RowVersion must return Common.ConcurrencyConflict.");

        // 7. Assert: Database integrity — exactly ONE user created, ZERO orphan users, orchard assigned to winner
        var successResponse = responses.First(r => r.StatusCode == HttpStatusCode.Created);
        var winnerDto = await successResponse.Content.ReadFromJsonAsync<CreateOrchardOwnerResponseDto>(_jsonOptions);
        Assert.That(winnerDto, Is.Not.Null);

        using (var scope = baseFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var user1 = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Username == user1Username);
            var user2 = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Username == user2Username);
            var orchardInDb = await db.MemberOrchards.AsNoTracking().FirstAsync(o => o.Id == orchardId);

            var createdUsersCount = (user1 is not null ? 1 : 0) + (user2 is not null ? 1 : 0);
            Assert.Multiple(() =>
            {
                Assert.That(createdUsersCount, Is.EqualTo(1), "Exactly one user must exist in the database (no orphan user).");
                Assert.That(orchardInDb.OwnerId, Is.EqualTo(winnerDto!.Id), "Orchard owner must match the winning user ID.");
            });
        }
    }

    [Test]
    public async Task CreateOrchardOwner_ConcurrentRequests_SameUsernameDifferentOrchards_OnlyOneWins_LoserGets409UniqueConstraintViolation_NoOrphanUser()
    {
        var barrierState = new ConcurrencyBarrierState();

        using var baseFactory = new CustomWebApplicationFactory();
        using var factory = baseFactory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                var descriptor = services.FirstOrDefault(s => s.ServiceType == typeof(IMemberOrchardRepository));
                if (descriptor is not null)
                {
                    services.Remove(descriptor);
                    services.AddScoped<IMemberOrchardRepository>(sp =>
                    {
                        var inner = (IMemberOrchardRepository)ActivatorUtilities.GetServiceOrCreateInstance(sp, descriptor.ImplementationType!);
                        return new ConcurrencyBarrierMemberOrchardRepository(inner, barrierState);
                    });
                }
            });
        });

        using var client1 = factory.CreateClient();
        using var client2 = factory.CreateClient();

        Guid orchard1Id;
        Guid orchard2Id;
        using (var scope = baseFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var suffix1 = Guid.NewGuid().ToString("N")[..8];
            var suffix2 = Guid.NewGuid().ToString("N")[..8];

            var orchard1 = MemberOrchard.Create($"UNQ1_{suffix1}", $"Unq Orchard 1 {suffix1}", "Ben Tre", 5000m, ownerId: null);
            var orchard2 = MemberOrchard.Create($"UNQ2_{suffix2}", $"Unq Orchard 2 {suffix2}", "Ben Tre", 6000m, ownerId: null);
            await db.MemberOrchards.AddRangeAsync(orchard1, orchard2);
            await db.SaveChangesAsync();

            orchard1Id = orchard1.Id;
            orchard2Id = orchard2.Id;
        }

        var adminToken = await client1.GetAdminTokenAsync(baseFactory);

        // Prepare 2 requests with the EXACT SAME USERNAME targeting TWO DIFFERENT ORCHARDS
        var sharedUsername = $"race_unq_{Guid.NewGuid():N}"[..15];
        var payload1 = new
        {
            Username = sharedUsername,
            Email = $"user1_{Guid.NewGuid():N}@hqscare.com",
            FullName = "Unique Race User 1",
            PhoneNumber = $"09{System.Security.Cryptography.RandomNumberGenerator.GetInt32(10000000, 100000000)}",
            InitialPassword = "StrongPassword123!",
            OrchardId = orchard1Id
        };

        var payload2 = new
        {
            Username = sharedUsername,
            Email = $"user2_{Guid.NewGuid():N}@hqscare.com",
            FullName = "Unique Race User 2",
            PhoneNumber = $"09{System.Security.Cryptography.RandomNumberGenerator.GetInt32(10000000, 100000000)}",
            InitialPassword = "StrongPassword123!",
            OrchardId = orchard2Id
        };

        using var req1 = new HttpRequestMessage(HttpMethod.Post, "/api/orchard-owners")
        {
            Content = JsonContent.Create(payload1)
        };
        req1.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        using var req2 = new HttpRequestMessage(HttpMethod.Post, "/api/orchard-owners")
        {
            Content = JsonContent.Create(payload2)
        };
        req2.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var task1 = client1.SendAsync(req1);
        var task2 = client2.SendAsync(req2);

        var responses = await Task.WhenAll(task1, task2);

        Assert.That(barrierState.ArrivedBeforeRelease, Is.EqualTo(2),
            "Barrier must confirm exactly 2 concurrent requests reached GetByIdAsync before release.");

        var statusCodes = responses.Select(r => r.StatusCode).ToList();
        Assert.Multiple(() =>
        {
            Assert.That(statusCodes, Does.Contain(HttpStatusCode.Created), "Exactly one request must succeed with 201 Created.");
            Assert.That(statusCodes, Does.Contain(HttpStatusCode.Conflict), "The colliding request must fail with 409 Conflict.");
        });

        var conflictResponse = responses.First(r => r.StatusCode == HttpStatusCode.Conflict);
        var problem = await conflictResponse.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.That(problem, Is.Not.Null);
        var errorCode = problem!.RootElement.GetProperty("errorCode").GetString();
        Assert.That(errorCode, Is.EqualTo("Common.UniqueConstraintViolation"),
            "Database race on duplicate Username must return Common.UniqueConstraintViolation.");

        // Assert database state: exactly ONE user exists, winning orchard assigned, losing orchard remains unassigned
        using (var scope = baseFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var users = await db.Users.AsNoTracking().Where(u => u.Username == sharedUsername).ToListAsync();
            Assert.That(users, Has.Count.EqualTo(1), "Exactly one user must exist (no orphan user from failed transaction).");

            var winnerId = users[0].Id;
            var o1 = await db.MemberOrchards.AsNoTracking().FirstAsync(o => o.Id == orchard1Id);
            var o2 = await db.MemberOrchards.AsNoTracking().FirstAsync(o => o.Id == orchard2Id);

            if (o1.OwnerId == winnerId)
            {
                Assert.That(o2.OwnerId, Is.Null, "Losing orchard 2 must remain unassigned.");
            }
            else
            {
                Assert.That(o2.OwnerId, Is.EqualTo(winnerId));
                Assert.That(o1.OwnerId, Is.Null, "Losing orchard 1 must remain unassigned.");
            }
        }
    }

    [Test]
    public async Task CreateOrchardOwner_ConcurrentRequests_SameEmailDifferentOrchards_OnlyOneWins_LoserGets409UniqueConstraintViolation_NoOrphanUser()
    {
        var barrierState = new ConcurrencyBarrierState();

        using var baseFactory = new CustomWebApplicationFactory();
        using var factory = baseFactory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                var descriptor = services.FirstOrDefault(s => s.ServiceType == typeof(IMemberOrchardRepository));
                if (descriptor is not null)
                {
                    services.Remove(descriptor);
                    services.AddScoped<IMemberOrchardRepository>(sp =>
                    {
                        var inner = (IMemberOrchardRepository)ActivatorUtilities.GetServiceOrCreateInstance(sp, descriptor.ImplementationType!);
                        return new ConcurrencyBarrierMemberOrchardRepository(inner, barrierState);
                    });
                }
            });
        });

        using var client1 = factory.CreateClient();
        using var client2 = factory.CreateClient();

        Guid orchard1Id;
        Guid orchard2Id;
        using (var scope = baseFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var suffix1 = Guid.NewGuid().ToString("N")[..8];
            var suffix2 = Guid.NewGuid().ToString("N")[..8];

            var orchard1 = MemberOrchard.Create($"UNQE1_{suffix1}", $"Unq Email Orchard 1 {suffix1}", "Ben Tre", 5000m, ownerId: null);
            var orchard2 = MemberOrchard.Create($"UNQE2_{suffix2}", $"Unq Email Orchard 2 {suffix2}", "Ben Tre", 6000m, ownerId: null);
            await db.MemberOrchards.AddRangeAsync(orchard1, orchard2);
            await db.SaveChangesAsync();

            orchard1Id = orchard1.Id;
            orchard2Id = orchard2.Id;
        }

        var adminToken = await client1.GetAdminTokenAsync(baseFactory);

        // Prepare 2 requests with the EXACT SAME EMAIL targeting TWO DIFFERENT ORCHARDS
        var sharedEmail = $"race_unq_email_{Guid.NewGuid():N}@hqscare.com";
        var payload1 = new
        {
            Username = $"u1_{Guid.NewGuid():N}"[..15],
            Email = sharedEmail,
            FullName = "Unique Email Race User 1",
            PhoneNumber = $"09{System.Security.Cryptography.RandomNumberGenerator.GetInt32(10000000, 100000000)}",
            InitialPassword = "StrongPassword123!",
            OrchardId = orchard1Id
        };

        var payload2 = new
        {
            Username = $"u2_{Guid.NewGuid():N}"[..15],
            Email = sharedEmail,
            FullName = "Unique Email Race User 2",
            PhoneNumber = $"09{System.Security.Cryptography.RandomNumberGenerator.GetInt32(10000000, 100000000)}",
            InitialPassword = "StrongPassword123!",
            OrchardId = orchard2Id
        };

        using var req1 = new HttpRequestMessage(HttpMethod.Post, "/api/orchard-owners")
        {
            Content = JsonContent.Create(payload1)
        };
        req1.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        using var req2 = new HttpRequestMessage(HttpMethod.Post, "/api/orchard-owners")
        {
            Content = JsonContent.Create(payload2)
        };
        req2.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var task1 = client1.SendAsync(req1);
        var task2 = client2.SendAsync(req2);

        var responses = await Task.WhenAll(task1, task2);

        Assert.That(barrierState.ArrivedBeforeRelease, Is.EqualTo(2),
            "Barrier must confirm exactly 2 concurrent requests reached GetByIdAsync before release.");

        var statusCodes = responses.Select(r => r.StatusCode).ToList();
        Assert.Multiple(() =>
        {
            Assert.That(statusCodes, Does.Contain(HttpStatusCode.Created), "Exactly one request must succeed with 201 Created.");
            Assert.That(statusCodes, Does.Contain(HttpStatusCode.Conflict), "The colliding request must fail with 409 Conflict.");
        });

        var conflictResponse = responses.First(r => r.StatusCode == HttpStatusCode.Conflict);
        var problem = await conflictResponse.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.That(problem, Is.Not.Null);
        var errorCode = problem!.RootElement.GetProperty("errorCode").GetString();
        Assert.That(errorCode, Is.EqualTo("Common.UniqueConstraintViolation"),
            "Database race on duplicate Email must return Common.UniqueConstraintViolation.");

        // Assert database state: exactly ONE user exists, winning orchard assigned, losing orchard remains unassigned
        using (var scope = baseFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var users = await db.Users.AsNoTracking().Where(u => u.Email == sharedEmail).ToListAsync();
            Assert.That(users, Has.Count.EqualTo(1), "Exactly one user must exist (no orphan user).");

            var winnerId = users[0].Id;
            var o1 = await db.MemberOrchards.AsNoTracking().FirstAsync(o => o.Id == orchard1Id);
            var o2 = await db.MemberOrchards.AsNoTracking().FirstAsync(o => o.Id == orchard2Id);

            if (o1.OwnerId == winnerId)
            {
                Assert.That(o2.OwnerId, Is.Null, "Losing orchard 2 must remain unassigned.");
            }
            else
            {
                Assert.That(o2.OwnerId, Is.EqualTo(winnerId));
                Assert.That(o1.OwnerId, Is.Null, "Losing orchard 1 must remain unassigned.");
            }
        }
    }

    [Test]
    public async Task CreateOrchardOwner_Success_CanLoginWithInitialPassword()
    {
        using var client = _factory.CreateClient();
        var adminToken = await client.GetAdminTokenAsync(_factory);

        var suffix = Guid.NewGuid().ToString("N")[..8];
        Guid orchardId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var orchard = MemberOrchard.Create($"INIT_{suffix}", $"Initial Pass Orchard {suffix}", "Ben Tre", 5000m, ownerId: null);
            db.MemberOrchards.Add(orchard);
            await db.SaveChangesAsync();
            orchardId = orchard.Id;
        }

        var username = $"orchard_{suffix}";
        const string initialPassword = "InitialPassword123!";

        var createPayload = new
        {
            Username = username,
            Email = $"orchard_{suffix}@hqscare.com",
            FullName = "Initial Password User",
            PhoneNumber = $"09{System.Security.Cryptography.RandomNumberGenerator.GetInt32(10000000, 100000000)}",
            InitialPassword = initialPassword,
            OrchardId = orchardId
        };

        using var createReq = new HttpRequestMessage(HttpMethod.Post, "/api/orchard-owners")
        {
            Content = JsonContent.Create(createPayload)
        };
        createReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var createRes = await client.SendAsync(createReq);
        Assert.That(createRes.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        // Act: Login with initialPassword
        var loginPayload = new
        {
            Identifier = username,
            Password = initialPassword
        };

        var loginRes = await client.PostAsJsonAsync("/api/auth/login", loginPayload);
        Assert.That(loginRes.StatusCode, Is.EqualTo(HttpStatusCode.OK),
            "User created via UC-006 must be able to log in with initialPassword.");

        var authDto = await loginRes.Content.ReadFromJsonAsync<AuthResponseDto>();
        Assert.That(authDto, Is.Not.Null);

        Assert.Multiple(() =>
        {
            Assert.That(authDto!.AccessToken, Is.Not.Null.And.Not.Empty);
            Assert.That(authDto.RefreshToken, Is.Not.Null.And.Not.Empty);
            Assert.That(authDto.Role, Is.EqualTo(Roles.OrchardOwner), "User created via UC-006 must have OrchardOwner role.");
        });
    }
}
