using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.MemberOrchards.Contracts;
using HQSCare.Application.Features.Auth.Contracts;
using HQSCare.Application.Features.Users.Contracts;
using HQSCare.Application.Features.MemberOrchards.Commands.RegisterMemberOrchard;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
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

    [Test]
    public async Task AvailableOrchards_WhenRepresentativeRequestsPages_ReturnsOnlyActiveOwnerlessOrchardsInStableOrder()
    {
        var token = await _client.GetAdminTokenAsync(_factory);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var sharedName = $"Available Orchard {suffix}";
        var firstLegacyCode = $"AV1_{suffix}".Trim().ToUpperInvariant();
        var first = MemberOrchard.Create(sharedName, "First address", 0m, "First contact");
        var secondLegacyCode = $"AV2_{suffix}".Trim().ToUpperInvariant();
        MemberOrchard second;
#if NAME_KEY_DROP || NAME_KEY_ENFORCE
        var inactiveName = $"Inactive Orchard {suffix}";
        var assignedName = $"Assigned Orchard {suffix}";
#else
        var inactiveName = sharedName;
        var assignedName = sharedName;
#endif
        var inactiveLegacyCode = $"AVI_{suffix}".Trim().ToUpperInvariant();
        var inactive = MemberOrchard.Create(inactiveName, "Inactive address");
        Assert.That(inactive.Deactivate("Unavailable for onboarding").IsSuccess, Is.True);
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory);
        var assignedLegacyCode = $"AVA_{suffix}".Trim().ToUpperInvariant();
        var assigned = MemberOrchard.Create(assignedName, "Assigned address", ownerId: ownerId);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
#if NAME_KEY_DROP || NAME_KEY_ENFORCE
            var ct = TestContext.CurrentContext.CancellationToken;
            db.MemberOrchards.Add(first);
            db.Entry(first).SetLegacyCatalogCode("OrchardCode", firstLegacyCode);
            await db.SaveChangesAsync(ct);
            var tiedName = await LegacyCatalogSeedExtensions.FindDisplayNameTieAsync(db, first, ct);
            second = MemberOrchard.Create(tiedName, "Second address");
            await db.MemberOrchards.AddRangeAsync([second, inactive, assigned], ct);
#else
            second = MemberOrchard.Create(sharedName, "Second address", null, null);
            await db.MemberOrchards.AddRangeAsync(first, second, inactive, assigned);
            db.Entry(first).SetLegacyCatalogCode("OrchardCode", firstLegacyCode);
#endif
            db.Entry(second).SetLegacyCatalogCode("OrchardCode", secondLegacyCode);
            db.Entry(inactive).SetLegacyCatalogCode("OrchardCode", inactiveLegacyCode);
            db.Entry(assigned).SetLegacyCatalogCode("OrchardCode", assignedLegacyCode);
            await db.SaveChangesAsync();
        }

        // Compare each page against an independent SQL projection, including the name/ID tie-break.
        using var verification = _factory.Services.CreateScope();
        var freshDb = verification.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var expected = await freshDb.MemberOrchards.AsNoTracking()
            .Where(o => o.Status == HQSCare.Domain.Enums.OrchardStatus.Active && o.OwnerId == null)
            .OrderBy(o => o.OrchardName).ThenBy(o => o.Id)
            .Select(o => new { o.Id, o.OrchardName, o.Address, o.ApproximateArea, o.ContactInformation, o.RowVersion })
            .ToListAsync();
        const int pageSize = 100;
        var actual = new List<MemberOrchardResponse>();
        var pages = (int)Math.Ceiling(expected.Count / (double)pageSize);
        for (var page = 1; page <= pages; page++)
        {
            using var response = await _client.GetAsync($"/api/member-orchards/available?PageNumber={page}&PageSize={pageSize}");
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.That(payload.RootElement.GetProperty("items").EnumerateArray()
                .All(item => !item.TryGetProperty("orchardCode", out _)), Is.True);
            var body = payload.RootElement.Deserialize<PaginatedList<MemberOrchardResponse>>(_jsonOptions);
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

    private static object CreatePayload(string username, string email, string phoneNumber) => new
    {
        Username = username,
        Email = email,
        FullName = "New Owner",
        PhoneNumber = phoneNumber,
        InitialPassword = "StrongPassword123!"
    };

    private static string UniquePhone() => "09" + Random.Shared.NextInt64(1_000_000_000_000)
        .ToString("D12", System.Globalization.CultureInfo.InvariantCulture);

    [Test]
    public async Task CreateOrchardOwner_ThenRegisterOrchard_AssignsExistingAccountAndCanLogin()
    {
        var token = await _client.GetAdminTokenAsync(_factory);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var suffix = Guid.NewGuid().ToString("N");
        using var response = await _client.PostAsJsonAsync("/api/orchard-owners",
            CreatePayload($"owner_{suffix}", $"{suffix}@example.com", UniquePhone()));
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var dto = await response.Content.ReadFromJsonAsync<CreateOrchardOwnerResponse>(_jsonOptions);
        Assert.That(dto, Is.Not.Null);
        Assert.That(dto!.OrchardId, Is.Null);
        Assert.That(response.Headers.Location?.ToString(), Is.EqualTo($"/api/orchard-owners/{dto.Id}"));
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var user = await db.Users.AsNoTracking().SingleAsync(u => u.Id == dto.Id);
        Assert.Multiple(() =>
        {
            Assert.That(user.Role, Is.EqualTo(Roles.OrchardOwner));
            Assert.That(user.MustChangePassword, Is.True);
            Assert.That(user.IsActive, Is.True);
        });
        Assert.That(await db.MemberOrchards.AnyAsync(o => o.OwnerId == dto.Id), Is.False);
        var history = await db.ChangeHistories.SingleAsync(h => h.EntityType == "User" && h.EntityId == dto.Id);
        var actor = await db.Users.SingleAsync(u => u.Username == _factory.SeedAdminUsername);
        Assert.That(history.ChangedBy, Is.EqualTo(actor.Id));
        using var login = await _client.PostAsJsonAsync("/api/auth/login", new { Identifier = dto.Username, Password = "StrongPassword123!" });
        Assert.That(login.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var auth = await login.Content.ReadFromJsonAsync<AuthResponse>(_jsonOptions);
        Assert.That(auth!.MustChangePassword, Is.True);
        using var register = await _client.PostAsJsonAsync("/api/member-orchards-register",
            new RegisterMemberOrchardCommand("New Orchard", "Address", null, null, dto.Id));
        Assert.That(register.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var assigned = await db.MemberOrchards.AsNoTracking().SingleAsync(o => o.OwnerId == dto.Id);
        var orchardHistory = await db.ChangeHistories.AsNoTracking().SingleAsync(h => h.EntityId == assigned.Id);
        Assert.That(orchardHistory.ChangedBy, Is.EqualTo(actor.Id));
    }

    [TestCase(false, HttpStatusCode.Unauthorized)]
    [TestCase(true, HttpStatusCode.Forbidden)]
    public async Task CreateOrchardOwner_WhenCallerNotRepresentative_ReturnsProblemDetails(bool authenticated, HttpStatusCode status)
    {
        if (authenticated)
        {
            var (token, _, _, _) = await _client.CreateAndLoginCustomerAsync(_factory);
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }
        using var response = await _client.PostAsJsonAsync("/api/orchard-owners", CreatePayload($"owner_{Guid.NewGuid():N}", $"{Guid.NewGuid():N}@example.com", UniquePhone()));
        Assert.That(response.StatusCode, Is.EqualTo(status));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
    }

    [TestCase("username", "User.UsernameAlreadyExists")]
    [TestCase("email", "User.EmailAlreadyExists")]
    [TestCase("phone", "User.PhoneNumberAlreadyExists")]
    public async Task CreateOrchardOwner_WhenDuplicate_RejectsWithoutCreatingUser(string field, string errorCode)
    {
        var token = await _client.GetAdminTokenAsync(_factory);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var suffix = Guid.NewGuid().ToString("N");
        var username = $"owner_{suffix}";
        var email = $"{suffix}@example.com";
        var phone = UniquePhone();
        using var first = await _client.PostAsJsonAsync("/api/orchard-owners", CreatePayload(username, email, phone));
        Assert.That(first.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        using var duplicate = await _client.PostAsJsonAsync("/api/orchard-owners", CreatePayload(
            field == "username" ? username : $"other_{Guid.NewGuid():N}",
            field == "email" ? email : $"{Guid.NewGuid():N}@example.com",
            field == "phone" ? phone : UniquePhone()));
        Assert.That(duplicate.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        using var problem = JsonDocument.Parse(await duplicate.Content.ReadAsStringAsync());
        Assert.That(problem.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(errorCode));
    }

    [Test]
    public async Task AvailableOwners_ReturnsActiveOwnersIncludingAssigned_WithStablePagination()
    {
        var token = await _client.GetAdminTokenAsync(_factory);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        Guid eligibleId;
        Guid inactiveId;
        Guid assignedId;
        Guid assignedOrchardId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var suffix = Guid.NewGuid().ToString("N");
            var eligible = User.Create($"ok_{suffix}", $"ok_{suffix}@example.com", "hash", "Eligible", UniquePhone(), Roles.OrchardOwner);
            var inactive = User.Create($"off_{suffix}", $"off_{suffix}@example.com", "hash", "Inactive", UniquePhone(), Roles.OrchardOwner);
            inactive.Deactivate(DateTimeOffset.UnixEpoch);
            var assigned = User.Create($"used_{suffix}", $"used_{suffix}@example.com", "hash", "Assigned", UniquePhone(), Roles.OrchardOwner);
            await db.Users.AddRangeAsync(eligible, inactive, assigned);
            var orchardLegacyCode = $"USED_{suffix}".Trim().ToUpperInvariant();
            var orchard = MemberOrchard.Create("Used", "Address", ownerId: assigned.Id);
            orchard.Deactivate("Closed orchard");
            db.MemberOrchards.Add(orchard);
            db.Entry(orchard).SetLegacyCatalogCode("OrchardCode", orchardLegacyCode);
            await db.SaveChangesAsync();
            eligibleId = eligible.Id;
            inactiveId = inactive.Id;
            assignedId = assigned.Id;
            assignedOrchardId = orchard.Id;
        }
        var ids = new List<Guid>();
        for (var pageNumber = 1; ; pageNumber++)
        {
            using var response = await _client.GetAsync($"/api/orchard-owners?availableOnly=true&pageNumber={pageNumber}&pageSize=2");
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var items = body.RootElement.GetProperty("items").EnumerateArray().ToArray();
            ids.AddRange(items.Select(i => i.GetProperty("id").GetGuid()));
            foreach (var item in items)
            {
                var count = item.GetProperty("orchardCount").GetInt32();
                Assert.That(item.GetProperty("orchardId").ValueKind,
                    Is.EqualTo(count == 1 ? JsonValueKind.String : JsonValueKind.Null));
                if (item.GetProperty("id").GetGuid() == assignedId)
                {
                    Assert.Multiple(() =>
                    {
                        Assert.That(count, Is.EqualTo(1));
                        Assert.That(item.GetProperty("orchardId").GetGuid(), Is.EqualTo(assignedOrchardId));
                    });
                }
            }
            if (items.Length < 2)
            {
                break;
            }
        }
        Assert.Multiple(() =>
        {
            Assert.That(ids, Does.Contain(eligibleId));
            Assert.That(ids, Does.Not.Contain(inactiveId));
            Assert.That(ids, Does.Contain(assignedId));
            Assert.That(ids.Distinct().Count(), Is.EqualTo(ids.Count));
        });
    }

    [TestCase("username")]
    [TestCase("email")]
    // The approved basic onboarding scope only pre-checks phone; it accepts concurrent duplicates.
    public async Task CreateOrchardOwner_ConcurrentDuplicate_OnlyOneUserAndHistoryCommitted(string duplicateField)
    {
        var barrier = new ConcurrencyBarrierState();
        using var factory = _factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            var descriptor = services.Single(s => s.ServiceType == typeof(IUserRepository));
            services.Replace(ServiceDescriptor.Scoped<IUserRepository>(provider =>
                new ConcurrencyBarrierUserRepository(
                    (IUserRepository)(descriptor.ImplementationFactory?.Invoke(provider)
                        ?? ActivatorUtilities.GetServiceOrCreateInstance(provider, descriptor.ImplementationType
                            ?? throw new InvalidOperationException("The user repository registration must provide a factory or implementation type."))),
                    barrier)));
        }));
        using var first = factory.CreateClient();
        using var second = factory.CreateClient();
        var token = await first.GetAdminTokenAsync(_factory);
        first.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        second.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var suffix = Guid.NewGuid().ToString("N");
        var username = $"race_{suffix}";
        var email = $"{suffix}@example.com";
        var phone = UniquePhone();
        var responses = await Task.WhenAll(
            first.PostAsJsonAsync("/api/orchard-owners", CreatePayload(username, email, phone)),
            second.PostAsJsonAsync("/api/orchard-owners", CreatePayload(
                duplicateField == "username" ? username : $"other_{suffix}",
                duplicateField == "email" ? email : $"other_{suffix}@example.com",
                UniquePhone())));
        using var firstResponse = responses[0];
        using var secondResponse = responses[1];
        Assert.That(barrier.ArrivedBeforeRelease, Is.EqualTo(2));
        HttpStatusCode[] expectedStatuses = [HttpStatusCode.Created, HttpStatusCode.Conflict];
        Assert.That(responses.Select(r => r.StatusCode), Is.EquivalentTo(expectedStatuses));
        using var problem = JsonDocument.Parse(await responses.Single(r => r.StatusCode == HttpStatusCode.Conflict).Content.ReadAsStringAsync());
        Assert.That(problem.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Common.UniqueConstraintViolation"));
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var users = await db.Users.AsNoTracking().Where(u => u.Username == username || u.Username == $"other_{suffix}").ToListAsync();
        Assert.That(users, Has.Count.EqualTo(1));
        var winner = users.Single().Id;
        Assert.That(await db.ChangeHistories.CountAsync(h => h.EntityType == "User" && h.EntityId == winner), Is.EqualTo(1));
        Assert.That(await db.ChangeHistories.CountAsync(h => h.EntityType == "User" && h.NewValues != null && h.NewValues.Contains(suffix)), Is.EqualTo(1));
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
                throw new TimeoutException($"Barrier timed out after {timeout.TotalSeconds}s waiting for 2 concurrent requests to stage their users.");
            }

            await cts.CancelAsync();
        }
    }

    public sealed class ConcurrencyBarrierUserRepository(IUserRepository inner, ConcurrencyBarrierState barrierState) : IUserRepository
    {
        public Task<User?> GetByIdAsync(Guid id, CancellationToken ct = default) => inner.GetByIdAsync(id, ct);
        public Task<User?> GetByIdAsync(Guid id, byte[]? originalRowVersion, CancellationToken ct = default) => inner.GetByIdAsync(id, originalRowVersion, ct);
        public Task<User?> GetByUsernameAsync(string username, CancellationToken ct = default) => inner.GetByUsernameAsync(username, ct);
        public Task<User?> GetByEmailAsync(string email, CancellationToken ct = default) => inner.GetByEmailAsync(email, ct);
        public Task<User?> GetByRefreshTokenHashAsync(string tokenHash, CancellationToken ct = default) => inner.GetByRefreshTokenHashAsync(tokenHash, ct);
        public Task<bool> ExistsByUsernameAsync(string username, CancellationToken ct = default) => inner.ExistsByUsernameAsync(username, ct);
        public Task<bool> ExistsByEmailAsync(string email, CancellationToken ct = default) => inner.ExistsByEmailAsync(email, ct);
        public Task<bool> ExistsByEmailAsync(string email, Guid? excludeUserId, CancellationToken ct = default) => inner.ExistsByEmailAsync(email, excludeUserId, ct);
        public Task<bool> ExistsByPhoneNumberAsync(string phoneNumber, Guid? excludeUserId = null, CancellationToken ct = default) => inner.ExistsByPhoneNumberAsync(phoneNumber, excludeUserId, ct);
        public async Task AddAsync(User user, CancellationToken ct = default)
        {
            await inner.AddAsync(user, ct);
            if (barrierState.ShouldWait())
            {
                await barrierState.SignalAndWaitAsync(TimeSpan.FromSeconds(20), ct);
            }
        }
    }
}
