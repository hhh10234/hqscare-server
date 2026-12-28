using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
#if !NAME_KEY_DROP
using HQSCare.Application.Common.Helpers;
#endif
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
[NonParallelizable]
public class SupplyRequestsIntegrationTests
{
    private sealed class FixtureClock : TimeProvider
    {
        private static readonly DateTimeOffset _now = TimeProvider.System.GetUtcNow();
        public override DateTimeOffset GetUtcNow() => _now;
    }
    private sealed class ObservedFactory() : CustomWebApplicationFactory(timeProvider: new FixtureClock())
    {
        public OutputContractFaultInterceptor Faults { get; } = new();
        protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor>(Faults);
                services.Configure<Microsoft.AspNetCore.Mvc.MvcOptions>(options => options.Filters.Add<SupplyRequestActionFailureFilter>());
                services.AddSingleton<Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor, SupplyRequestSqlFailureObserver>();
                services.Insert(0, ServiceDescriptor.Singleton<Microsoft.AspNetCore.Diagnostics.IExceptionHandler, SupplyRequestExceptionObserver>());
            });
        }
    }
    private ObservedFactory _factory = null!;
    private HttpClient _client = null!;

    [SetUp]
    public void SetUp()
    {
        _factory = new ObservedFactory();
        _client = _factory.CreateClient();
    }

    [TearDown]
    public async Task TearDownAsync()
    {
        _client?.Dispose();
        if (_factory is not null)
        {
            await _factory.DisposeAsync();
        }
    }

    [Test]
    public async Task CreateDraft_ValidContract_ReturnsCreatedLocationAndToken()
    {
        var representative = await LoginAsync(Roles.CooperativeRepresentative);
        var existing = await SeedAsync(false);
        Guid contractId;
        Guid itemId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var request = await db.OrchardSupplyRequests.Include(r => r.SupplyRequestItems).SingleAsync(r => r.Id == existing);
            contractId = request.OutputContractId;
            itemId = request.SupplyRequestItems.Single().ContractItemId;
        }
        var day = HQSCare.Application.Common.Time.VietnamTime.GetVietnamToday(new FixtureClock());
        var response = await _client.PostAsJsonAsync($"/api/output-contracts/{contractId}/supply-requests", new
        {
            requestCode = $"DC-{Guid.NewGuid():N}",
            notes = "Draft note",
            items = new[] { new { contractItemId = itemId, quantityNeeded = 50m, qualityCriteria = "Grade B",
                responseDeadline = day.AddDays(2), deliveryDeadline = day.AddDays(10), memberPurchasePrice = 9_000m } }
        });
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(document.RootElement.GetProperty("status").GetString(), Is.EqualTo("Draft"));
        Assert.That(document.RootElement.GetProperty("rowVersion").GetBytesFromBase64(), Has.Length.EqualTo(8));
        Assert.That((await _client.GetAsync(response.Headers.Location)).StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That((await _client.GetAsync($"/api/supply-requests/{Guid.NewGuid()}")).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        var draftId = document.RootElement.GetProperty("id").GetGuid();
        using (var audit = _factory.Services.CreateScope())
        {
            var history = await audit.ServiceProvider.GetRequiredService<ApplicationDbContext>().ChangeHistories.AsNoTracking().SingleAsync(h => h.EntityId == draftId);
            Assert.That((history.Action, history.ChangedBy), Is.EqualTo(("Create", (Guid?)representative)));
        }
        await LoginAsync(Roles.OrchardOwner);
        Assert.That((await _client.GetAsync(response.Headers.Location)).StatusCode, Is.EqualTo(HttpStatusCode.NotFound), "An owner never sees a draft.");
    }

    [Test]
    public async Task Publish_Draft_StoresDurableSnapshotAndRejectsStaleToken()
    {
        var owner = await LoginAsync(Roles.OrchardOwner);
        var ownerAuthorization = _client.DefaultRequestHeaders.Authorization;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var orchard = MemberOrchard.Create($"Snapshot Orchard {owner:N}", "Test Address");
            orchard.AssignOwner(owner);
            db.MemberOrchards.Add(orchard);
#if !NAME_KEY_DROP
            db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = $"SN-{Guid.NewGuid():N}".ToUpperInvariant();
#endif
            await db.SaveChangesAsync();
        }
        await LoginAsync(Roles.CooperativeRepresentative);
        var id = await SeedAsync(false);
        using var detail = JsonDocument.Parse(await _client.GetStringAsync($"/api/supply-requests/{id}"));
        var token = detail.RootElement.GetProperty("rowVersion").GetString();
        var response = await _client.PostAsJsonAsync($"/api/supply-requests/{id}/publish", new { rowVersion = token });
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync());
        using var published = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(published.RootElement.GetProperty("status").GetString(), Is.EqualTo("Published"));
        Assert.That((await _client.PostAsJsonAsync($"/api/supply-requests/{id}/publish", new { rowVersion = token })).StatusCode,
            Is.EqualTo(HttpStatusCode.Conflict));
        using var verification = _factory.Services.CreateScope();
        var verifyDb = verification.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var snapshots = await verifyDb.Database.SqlQuery<int>($"""
            SELECT COUNT(*) AS [Value] FROM Fe02NotificationRecipients r
            INNER JOIN Fe02NotificationJobs j ON j.EventId=r.EventId
            WHERE j.TargetId={id} AND r.RecipientId={owner} AND j.EventKind='SupplyRequestPublished'
            """).SingleAsync();
        Assert.That(snapshots, Is.EqualTo(1));
        Assert.That(await verifyDb.ChangeHistories.CountAsync(h => h.EntityId == id && h.Action == "StatusChange"), Is.EqualTo(1));
        using (var dispatchScope = _factory.Services.CreateScope())
        {
            var dispatcher = dispatchScope.ServiceProvider.GetRequiredService<HQSCare.Infrastructure.Services.IFe02NotificationDispatcher>();
            var eventId = await verifyDb.Database.SqlQuery<Guid>($"SELECT EventId AS [Value] FROM Fe02NotificationJobs WHERE TargetId={id}").SingleAsync();
            var leaseOwner = Guid.NewGuid();
            var remaining = snapshots;
            // The shared regression DB may contain more than one bounded batch of eligible owners.
            // Drain this event only; one Process call is not a promise that this particular owner was selected.
            var recipientCount = await verifyDb.Database.SqlQuery<int>($"SELECT COUNT(*) AS [Value] FROM Fe02NotificationRecipients WHERE EventId={eventId}").SingleAsync();
            for (var batch = 0; batch <= recipientCount / 100 && remaining > 0; batch++)
            {
                var expires = dispatchScope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow().AddMinutes(1);
                await verifyDb.Database.ExecuteSqlInterpolatedAsync($"UPDATE Fe02NotificationJobs SET Status='Processing',LeaseOwner={leaseOwner},LeaseGeneration=LeaseGeneration+1,LeaseExpiresAt={expires} WHERE EventId={eventId}");
                var generation = await verifyDb.Database.SqlQuery<long>($"SELECT LeaseGeneration AS [Value] FROM Fe02NotificationJobs WHERE EventId={eventId}").SingleAsync();
                Assert.That(await dispatcher.ProcessAsync(new HQSCare.Infrastructure.Services.Fe02NotificationLease(eventId, leaseOwner, generation), CancellationToken.None), Is.Not.Null);
                remaining = await verifyDb.Database.SqlQuery<int>($"SELECT COUNT(*) AS [Value] FROM Fe02NotificationRecipients WHERE EventId={eventId} AND Status='Pending'").SingleAsync();
            }
            Assert.That(remaining, Is.Zero);
        }
        var notificationId = await verifyDb.Notifications.Where(n => n.ReferenceRecordId == id && n.UserId == owner).Select(n => n.Id).SingleAsync();
        _client.DefaultRequestHeaders.Authorization = ownerAuthorization;
        var opened = await _client.PostAsync($"/api/notifications/{notificationId}/open", null);
        Assert.That(opened.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var openedText = await opened.Content.ReadAsStringAsync();
        Assert.That(openedText, Does.Contain("OrchardSupplyRequest").And.Not.Contain("buyerName").And.Not.Contain("agreedUnitPrice"));
        await LoginAsync(Roles.OrchardOwner);
        Assert.That((await _client.PostAsync($"/api/notifications/{notificationId}/open", null)).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task UpdateDraft_PreservesItemId_AddsItemAndRejectsStaleToken()
    {
        await LoginAsync(Roles.CooperativeRepresentative);
        var id = await SeedAsync(false);
        using var detail = JsonDocument.Parse(await _client.GetStringAsync($"/api/supply-requests/{id}"));
        var root = detail.RootElement;
        var token = root.GetProperty("rowVersion").GetString();
        var item = root.GetProperty("items")[0];
        var itemId = item.GetProperty("id").GetGuid();
        var contractItemId = item.GetProperty("contractItemId").GetGuid();
        var day = HQSCare.Application.Common.Time.VietnamTime.GetVietnamToday(new FixtureClock());
        var body = new
        {
            rowVersion = token,
            notes = "Updated draft",
            items = new[]
            {
                new { id = (Guid?)itemId, contractItemId, quantityNeeded = 75m, qualityCriteria = "Updated grade", responseDeadline = day.AddDays(3), deliveryDeadline = day.AddDays(10), memberPurchasePrice = (decimal?)9_000m },
                new { id = (Guid?)null, contractItemId, quantityNeeded = 10m, qualityCriteria = "New grade", responseDeadline = day.AddDays(3), deliveryDeadline = day.AddDays(10), memberPurchasePrice = (decimal?)9_000m }
            }
        };
        var response = await _client.PutAsJsonAsync($"/api/supply-requests/{id}", body);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var updated = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(updated.RootElement.GetProperty("items").GetArrayLength(), Is.EqualTo(2));
        Assert.That(updated.RootElement.GetProperty("items").EnumerateArray().Single(i => i.GetProperty("id").GetGuid() == itemId)
            .GetProperty("quantityNeeded").GetDecimal(), Is.EqualTo(75m));
        Assert.That(updated.RootElement.GetProperty("rowVersion").GetString(), Is.Not.EqualTo(token));
        Assert.That((await _client.PutAsJsonAsync($"/api/supply-requests/{id}", body)).StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        var currentToken = updated.RootElement.GetProperty("rowVersion").GetString();
        var patch = new { rowVersion = currentToken, notes = "Second update", items = new[] { body.items[0] with { } } };
        Assert.That((await _client.PutAsJsonAsync($"/api/supply-requests/{id}", patch)).StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var final = JsonDocument.Parse(await _client.GetStringAsync($"/api/supply-requests/{id}"));
        Assert.That(final.RootElement.GetProperty("items").GetArrayLength(), Is.EqualTo(2), "Omitted items must remain unchanged.");

        // B4 (AMENDMENT-v0.9 §8): only a listed row is deleted, and never one that is updated in the same request.
        var addedId = final.RootElement.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()).Single(i => i != itemId);
        var finalToken = final.RootElement.GetProperty("rowVersion").GetString();
        Assert.That((await _client.PutAsJsonAsync($"/api/supply-requests/{id}", new { rowVersion = finalToken, notes = "Remove", patch.items, removedItemIds = new[] { itemId } })).StatusCode,
            Is.EqualTo(HttpStatusCode.BadRequest));
        using var removed = await _client.PutAsJsonAsync($"/api/supply-requests/{id}", new { rowVersion = finalToken, notes = "Remove", patch.items, removedItemIds = new[] { addedId } });
        Assert.That(removed.StatusCode, Is.EqualTo(HttpStatusCode.OK), await removed.Content.ReadAsStringAsync());
        using var afterRemoval = JsonDocument.Parse(await _client.GetStringAsync($"/api/supply-requests/{id}"));
        Assert.That(afterRemoval.RootElement.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()), Is.EqualTo([itemId]));
    }

    [Test]
    public async Task Publish_ConcurrentSameToken_OneSuccessOneConflictAndOneJob()
    {
        await LoginAsync(Roles.CooperativeRepresentative);
        var id = await SeedAsync(false);
        using var detail = JsonDocument.Parse(await _client.GetStringAsync($"/api/supply-requests/{id}"));
        var body = new { rowVersion = detail.RootElement.GetProperty("rowVersion").GetString() };
        var responses = await Task.WhenAll(_client.PostAsJsonAsync($"/api/supply-requests/{id}/publish", body),
            _client.PostAsJsonAsync($"/api/supply-requests/{id}/publish", body));
        Assert.That(responses.Select(r => r.StatusCode), Is.EquivalentTo((HttpStatusCode[])[HttpStatusCode.OK, HttpStatusCode.Conflict]));
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await db.Database.SqlQuery<int>($"SELECT COUNT(*) AS [Value] FROM Fe02NotificationJobs WHERE TargetId={id}").SingleAsync(), Is.EqualTo(1));
        Assert.That(await db.ChangeHistories.CountAsync(h => h.EntityId == id && h.Action == "StatusChange"), Is.EqualTo(1));
    }

    [Test]
    public async Task Publish_PrecommitFailure_RollsBackStatusJobRecipientsAndAudit()
    {
        await LoginAsync(Roles.CooperativeRepresentative);
        var id = await SeedAsync(false);
        using var detail = JsonDocument.Parse(await _client.GetStringAsync($"/api/supply-requests/{id}"));
        _factory.Faults.FailSupplyRequestBeforeCommit = true;
        try
        {
            var response = await _client.PostAsJsonAsync($"/api/supply-requests/{id}/publish",
                new { rowVersion = detail.RootElement.GetProperty("rowVersion").GetString() });
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
        }
        finally
        {
            _factory.Faults.FailSupplyRequestBeforeCommit = false;
        }
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That((await db.OrchardSupplyRequests.AsNoTracking().SingleAsync(r => r.Id == id)).Status,
            Is.EqualTo(HQSCare.Domain.Enums.SupplyRequestStatus.Draft));
        Assert.That(await db.Database.SqlQuery<int>($"SELECT COUNT(*) AS [Value] FROM Fe02NotificationJobs WHERE TargetId={id}").SingleAsync(), Is.Zero);
        Assert.That(await db.ChangeHistories.CountAsync(h => h.EntityId == id && h.Action == "StatusChange"), Is.Zero);
    }

    [Test]
    public async Task Publish_SnapshotExcludesIneligibleAndDoesNotAddLaterOwners()
    {
        var eligible = await LoginAsync(Roles.OrchardOwner);
        var inactiveUser = await LoginAsync(Roles.OrchardOwner);
        var inactiveOrchardOwner = await LoginAsync(Roles.OrchardOwner);
        using (var setup = _factory.Services.CreateScope())
        {
            var db = setup.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            foreach (var ownerId in new[] { eligible, inactiveUser, inactiveOrchardOwner })
            {
                var orchard = MemberOrchard.Create($"Eligibility Orchard {ownerId:N}", "Test Address");
                orchard.AssignOwner(ownerId);
                if (ownerId == inactiveOrchardOwner)
                {
                    Assert.That(orchard.Deactivate("Test inactive orchard").IsSuccess, Is.True);
                }
                db.MemberOrchards.Add(orchard);
#if !NAME_KEY_DROP
                db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = $"EL-{Guid.NewGuid():N}".ToUpperInvariant();
#endif
            }
            await db.SaveChangesAsync();
            await db.Users.Where(u => u.Id == inactiveUser).ExecuteUpdateAsync(s => s.SetProperty(u => u.IsActive, false));
        }
        await LoginAsync(Roles.CooperativeRepresentative);
        var id = await SeedAsync(false);
        using var detail = JsonDocument.Parse(await _client.GetStringAsync($"/api/supply-requests/{id}"));
        Assert.That((await _client.PostAsJsonAsync($"/api/supply-requests/{id}/publish",
            new { rowVersion = detail.RootElement.GetProperty("rowVersion").GetString() })).StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var laterOwner = await LoginAsync(Roles.OrchardOwner);
        using var verify = _factory.Services.CreateScope();
        var verifyDb = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var laterOrchard = MemberOrchard.Create($"Later Orchard {laterOwner:N}", "Test Address");
        laterOrchard.AssignOwner(laterOwner);
        verifyDb.MemberOrchards.Add(laterOrchard);
#if !NAME_KEY_DROP
        verifyDb.Entry(laterOrchard).Property<string>("OrchardCode").CurrentValue = $"LA-{Guid.NewGuid():N}".ToUpperInvariant();
#endif
        await verifyDb.SaveChangesAsync();
        var recipients = await verifyDb.Database.SqlQuery<Guid>($"""
            SELECT r.RecipientId AS [Value] FROM Fe02NotificationRecipients r
            INNER JOIN Fe02NotificationJobs j ON j.EventId=r.EventId WHERE j.TargetId={id}
            """).ToListAsync();
        Assert.Multiple(() =>
        {
            Assert.That(recipients, Does.Contain(eligible));
            Assert.That(recipients, Does.Not.Contain(inactiveUser));
            Assert.That(recipients, Does.Not.Contain(inactiveOrchardOwner));
            Assert.That(recipients, Does.Not.Contain(laterOwner));
            Assert.That(recipients.Distinct().Count(), Is.EqualTo(recipients.Count));
        });
    }

    [Test]
    public async Task Publish_CurrentPublishedToken_Returns400AndExpiredDraftRemainsDraft()
    {
        await LoginAsync(Roles.CooperativeRepresentative);
        var publishedId = await SeedAsync(true);
        using var detail = JsonDocument.Parse(await _client.GetStringAsync($"/api/supply-requests/{publishedId}"));
        var response = await _client.PostAsJsonAsync($"/api/supply-requests/{publishedId}/publish",
            new { rowVersion = detail.RootElement.GetProperty("rowVersion").GetString() });
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain("OrchardSupplyRequest.InvalidStatusTransition"));
        var draftId = await SeedAsync(false);
        using (var setup = _factory.Services.CreateScope())
        {
            var db = setup.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var yesterday = HQSCare.Application.Common.Time.VietnamTime.GetVietnamToday(new FixtureClock()).AddDays(-1);
            await db.SupplyRequestItems.Where(i => i.OrchardSupplyRequestId == draftId)
                .ExecuteUpdateAsync(s => s.SetProperty(i => i.ResponseDeadline, yesterday));
        }
        using var draft = JsonDocument.Parse(await _client.GetStringAsync($"/api/supply-requests/{draftId}"));
        var expired = await _client.PostAsJsonAsync($"/api/supply-requests/{draftId}/publish",
            new { rowVersion = draft.RootElement.GetProperty("rowVersion").GetString() });
        Assert.That(expired.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await expired.Content.ReadAsStringAsync(), Does.Contain("OrchardSupplyRequest.ResponseDeadlineExpired"));
        using var after = _factory.Services.CreateScope();
        var stored = after.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await stored.OrchardSupplyRequests.Where(r => r.Id == draftId).Select(r => r.Status).SingleAsync(), Is.EqualTo(HQSCare.Domain.Enums.SupplyRequestStatus.Draft));
        Assert.That(await stored.Database.SqlQuery<int>($"SELECT COUNT(*) AS [Value] FROM Fe02NotificationJobs WHERE TargetId={draftId}").SingleAsync(), Is.Zero);
    }

    [TestCase(false, HttpStatusCode.Unauthorized)]
    [TestCase(true, HttpStatusCode.Forbidden)]
    public async Task Mutations_AnonymousOrOwner_AreDenied(bool owner, HttpStatusCode expected)
    {
        var id = await SeedAsync(false);
        if (owner)
        {
            await LoginAsync(Roles.OrchardOwner);
        }
        var body = new { rowVersion = Convert.ToBase64String(new byte[8]), notes = "Denied", items = Array.Empty<object>() };
        Assert.That((await _client.PostAsJsonAsync($"/api/supply-requests/{id}/publish", body)).StatusCode, Is.EqualTo(expected));
        Assert.That((await _client.PutAsJsonAsync($"/api/supply-requests/{id}", body)).StatusCode, Is.EqualTo(expected));
        Assert.That((await _client.PostAsJsonAsync($"/api/output-contracts/{Guid.NewGuid()}/supply-requests",
            new { requestCode = "DENIED", items = Array.Empty<object>() })).StatusCode, Is.EqualTo(expected));
    }

    [TestCase("empty")]
    [TestCase("price")]
    [TestCase("quantity")]
    [TestCase("deadline")]
    public async Task CreateDraft_InvalidInput_Returns400WithoutNewRequest(string variant)
    {
        await LoginAsync(Roles.CooperativeRepresentative);
        var id = await SeedAsync(false);
        Guid contractId;
        Guid itemId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var request = await db.OrchardSupplyRequests.Include(r => r.SupplyRequestItems).SingleAsync(r => r.Id == id);
            contractId = request.OutputContractId;
            itemId = request.SupplyRequestItems.Single().ContractItemId;
        }
        var code = $"INVALID-{Guid.NewGuid():N}";
        var day = HQSCare.Application.Common.Time.VietnamTime.GetVietnamToday(new FixtureClock());
        var items = new[] { new HQSCare.Application.Features.SupplyRequests.Commands.CreateSupplyRequest.CreateSupplyRequestItem(
            itemId, variant == "quantity" ? 0m : 10m, "Grade A", day.AddDays(2), variant == "deadline" ? day : day.AddDays(3), variant == "price" ? 0m : 9_000m) };
        var response = await _client.PostAsJsonAsync($"/api/output-contracts/{contractId}/supply-requests",
            new { requestCode = code, items = variant == "empty" ? [] : items });
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain("Common.ValidationFailed"));
        using var verify = _factory.Services.CreateScope();
        Assert.That(await verify.ServiceProvider.GetRequiredService<ApplicationDbContext>().OrchardSupplyRequests
            .AnyAsync(r => r.RequestCode == code), Is.False);
    }

    // UC-024 Step 4.2: a draft can be removed, with its history; a published request is closed instead.
    [Test]
    public async Task Delete_OnlyRemovesADraft_AndKeepsTheHistory()
    {
        var id = await SeedAsync(false);
        await LoginAsync(Roles.OrchardOwner);
        Assert.That((await _client.DeleteAsync($"/api/supply-requests/{id}?rowVersion=AAAAAAAAAAE%3D")).StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        var representative = await LoginAsync(Roles.CooperativeRepresentative);
        Assert.That((await _client.DeleteAsync($"/api/supply-requests/{id}")).StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That((await _client.DeleteAsync($"/api/supply-requests/{id}?rowVersion=AAAAAAAAAAE%3D")).StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        var published = await SeedAsync(true);
        var refused = await _client.DeleteAsync(await DeletePathAsync(published));
        Assert.That(refused.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await refused.Content.ReadAsStringAsync(), Does.Contain("OrchardSupplyRequest.InvalidStatusTransition"));

        var path = await DeletePathAsync(id);
        Assert.That((await _client.DeleteAsync(path)).StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        Assert.That((await _client.DeleteAsync(path)).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var history = await db.ChangeHistories.AsNoTracking().SingleAsync(h => h.EntityId == id && h.Action == "Delete");
        Assert.Multiple(() =>
        {
            Assert.That(db.OrchardSupplyRequests.Any(r => r.Id == id), Is.False);
            Assert.That(db.SupplyRequestItems.Any(i => i.OrchardSupplyRequestId == id), Is.False);
            Assert.That(db.OrchardSupplyRequests.Any(r => r.Id == published), Is.True);
            Assert.That(history.ChangedBy, Is.EqualTo((Guid?)representative));
            Assert.That(history.OldValues, Does.Contain("Grade A"));
        });
    }

    private async Task<string> DeletePathAsync(Guid id)
    {
        using var detail = JsonDocument.Parse(await _client.GetStringAsync($"/api/supply-requests/{id}"));
        return $"/api/supply-requests/{id}?rowVersion={Uri.EscapeDataString(detail.RootElement.GetProperty("rowVersion").GetString()!)}";
    }

    // UC-024 Step 5.1 (MSG-08): the form can point at the code because the answer names it.
    [Test]
    public async Task CreateDraft_UsedCode_NamesTheCode()
    {
        await LoginAsync(Roles.CooperativeRepresentative);
        var id = await SeedAsync(false);
        using var detail = JsonDocument.Parse(await _client.GetStringAsync($"/api/supply-requests/{id}"));
        using var scope = _factory.Services.CreateScope();
        var request = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().OrchardSupplyRequests.AsNoTracking().SingleAsync(r => r.Id == id);
        var day = HQSCare.Application.Common.Time.VietnamTime.GetVietnamToday(new FixtureClock());
        var response = await _client.PostAsJsonAsync($"/api/output-contracts/{request.OutputContractId}/supply-requests", new
        {
            requestCode = request.RequestCode.ToLowerInvariant(),
            items = new[] { new { contractItemId = detail.RootElement.GetProperty("items")[0].GetProperty("contractItemId").GetGuid(), quantityNeeded = 10m,
                qualityCriteria = "Grade A", responseDeadline = day.AddDays(2), deliveryDeadline = day.AddDays(3), memberPurchasePrice = 9_000m } }
        });
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain("OrchardSupplyRequest.CodeAlreadyExists"));
    }

    // GBR-122: the orchards never get a deadline that is later than the one the cooperative owes the buyer.
    [Test]
    public async Task Draft_DeliveryDeadlineAfterTheContractItem_IsRefusedEverywhere()
    {
        await LoginAsync(Roles.CooperativeRepresentative);
        var id = await SeedAsync(false);
        using var detail = JsonDocument.Parse(await _client.GetStringAsync($"/api/supply-requests/{id}"));
        var token = detail.RootElement.GetProperty("rowVersion").GetString();
        var row = detail.RootElement.GetProperty("items")[0];
        var contractItemId = row.GetProperty("contractItemId").GetGuid();
        var day = HQSCare.Application.Common.Time.VietnamTime.GetVietnamToday(new FixtureClock());
        const string code = "SupplyRequestItem.DeliveryDeadlineExceedsContract";
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var contractId = await db.OrchardSupplyRequests.Where(r => r.Id == id).Select(r => r.OutputContractId).SingleAsync();

        object Line(Guid? lineId, int days) => new { id = lineId, contractItemId, quantityNeeded = 10m, qualityCriteria = "Grade A",
            responseDeadline = day.AddDays(2), deliveryDeadline = day.AddDays(days), memberPurchasePrice = 9_000m };
        async Task RefusedAsync(HttpResponseMessage response)
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest), await response.Content.ReadAsStringAsync());
            Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain(code));
        }

        await RefusedAsync(await _client.PostAsJsonAsync($"/api/output-contracts/{contractId}/supply-requests",
            new { requestCode = $"LATE-{Guid.NewGuid():N}", items = new[] { Line(null, 11) } }));
        await RefusedAsync(await _client.PutAsJsonAsync($"/api/supply-requests/{id}", new { rowVersion = token, items = new[] { Line(row.GetProperty("id").GetGuid(), 11) } }));
        // A draft saved before this rule is stopped when it is published.
        await db.ContractItems.Where(i => i.Id == contractItemId).ExecuteUpdateAsync(u => u.SetProperty(i => i.DeliveryDeadline, day.AddDays(9)));
        await RefusedAsync(await _client.PostAsJsonAsync($"/api/supply-requests/{id}/publish", new { rowVersion = token }));
    }

    [Test]
    public async Task UpdateDraft_ForeignItemAndDuplicateIds_DoNotChangeToken()
    {
        await LoginAsync(Roles.CooperativeRepresentative);
        var id = await SeedAsync(false);
        using var detail = JsonDocument.Parse(await _client.GetStringAsync($"/api/supply-requests/{id}"));
        var root = detail.RootElement;
        var token = root.GetProperty("rowVersion").GetString();
        var row = root.GetProperty("items")[0];
        var day = HQSCare.Application.Common.Time.VietnamTime.GetVietnamToday(new FixtureClock());
        var foreign = new HQSCare.Application.Features.SupplyRequests.Commands.UpdateSupplyRequest.UpdateSupplyRequestItem(
            Guid.NewGuid(), row.GetProperty("contractItemId").GetGuid(), 10m, "Grade A", day.AddDays(2), day.AddDays(3), 9_000m);
        Assert.That((await _client.PutAsJsonAsync($"/api/supply-requests/{id}",
            new { rowVersion = token, notes = "Must not persist", items = new[] { foreign } })).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        var existing = foreign with { Id = row.GetProperty("id").GetGuid() };
        Assert.That((await _client.PutAsJsonAsync($"/api/supply-requests/{id}",
            new { rowVersion = token, notes = "Must not persist", items = new[] { existing, existing } })).StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using var unchanged = JsonDocument.Parse(await _client.GetStringAsync($"/api/supply-requests/{id}"));
        Assert.That(unchanged.RootElement.GetProperty("rowVersion").GetString(), Is.EqualTo(token));
    }

    [Test]
    public async Task Representative_DraftDetailAndPage_AreSafe()
    {
        await LoginAsync(Roles.CooperativeRepresentative);
        var id = await SeedAsync(false);
        var response = await _client.GetAsync($"/api/supply-requests/{id}");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var body = await response.Content.ReadAsStringAsync();
        using var json = JsonDocument.Parse(body);
        Assert.Multiple(() =>
        {
            Assert.That(json.RootElement.GetProperty("status").GetString(), Is.EqualTo("Draft"));
            Assert.That(json.RootElement.GetProperty("items").GetArrayLength(), Is.EqualTo(1));
            Assert.That(body, Does.Not.Contain("buyerName").And.Not.Contain("agreedUnitPrice").And.Not.Contain("Private Buyer"));
        });
        var page = await _client.GetAsync("/api/supply-requests?pageSize=1");
        Assert.That(page.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var pageJson = JsonDocument.Parse(await page.Content.ReadAsStringAsync());
        Assert.That(pageJson.RootElement.EnumerateObject().Select(p => p.Name), Is.EquivalentTo((string[])["items", "metadata"]));
    }

    [Test]
    public async Task Owner_ActiveOrchard_SeesPublishedButNotDraft()
    {
        var actor = await LoginAsync(Roles.OrchardOwner);
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var orchard = MemberOrchard.Create($"Supply Orchard {actor:N}", "Test Address");
            orchard.AssignOwner(actor);
            db.MemberOrchards.Add(orchard);
#if !NAME_KEY_DROP
            db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = $"SO-{Guid.NewGuid():N}".ToUpperInvariant();
#endif
            await db.SaveChangesAsync();
        }
        var draft = await SeedAsync(false);
        var published = await SeedAsync(true);
        Assert.That((await _client.GetAsync($"/api/supply-requests/{draft}")).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That((await _client.GetAsync($"/api/supply-requests/{published}")).StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var page = await _client.GetStringAsync("/api/supply-requests");
        Assert.That(page, Does.Not.Contain("Draft").And.Not.Contain("buyerName").And.Not.Contain("Private Buyer"));
    }

    [Test]
    public async Task Owner_NoEligibleOrchard_GetsNotFoundAndEmptyPage()
    {
        await LoginAsync(Roles.OrchardOwner);
        var id = await SeedAsync(true);
        Assert.That((await _client.GetAsync($"/api/supply-requests/{id}")).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        var page = await _client.GetFromJsonAsync<JsonElement>("/api/supply-requests");
        Assert.That(page.GetProperty("items").GetArrayLength(), Is.Zero);
    }

    [Test]
    public async Task Anonymous_ListAndDetail_Return401()
    {
        Assert.That((await _client.GetAsync("/api/supply-requests")).StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That((await _client.GetAsync($"/api/supply-requests/{Guid.NewGuid()}")).StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [TestCase("?pageNumber=0")]
    [TestCase("?pageSize=101")]
    [TestCase("?status=999")]
    public async Task List_InvalidFilters_Return400(string query)
    {
        await LoginAsync(Roles.CooperativeRepresentative);
        var response = await _client.GetAsync("/api/supply-requests" + query);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(response.Content.Headers.ContentType!.MediaType, Is.EqualTo("application/problem+json"));
    }

    [Test]
    public async Task Representative_DetailAndPage_ReturnCurrentCatalogFieldsWithoutCommercialData()
    {
        await LoginAsync(Roles.CooperativeRepresentative);
        var seeded = await SeedWithCatalogAsync(published: false, withVariety: true, grade: "A");

        var (detailItem, pageItem, body) = await ReadItemAsync(seeded.RequestId);

        foreach (var item in new[] { detailItem, pageItem })
        {
            AssertCatalog(item, seeded, expectVariety: true, expectedGrade: "A");
        }

        Assert.That(body, Does.Not.Contain("agreedUnitPrice").And.Not.Contain("requiredQuantity").And.Not.Contain("buyerName").And.Not.Contain("Private Buyer"));
    }

    [Test]
    public async Task Owner_PublishedDetailAndPage_ReturnCatalogFieldsWithoutCommercialData()
    {
        var owner = await LoginAsync(Roles.OrchardOwner);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var orchard = MemberOrchard.Create($"Catalog Orchard {owner:N}", "Test Address");
            orchard.AssignOwner(owner);
            db.MemberOrchards.Add(orchard);
#if !NAME_KEY_DROP
            db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = $"CI-{Guid.NewGuid():N}".ToUpperInvariant();
#endif
            await db.SaveChangesAsync();
        }

        var seeded = await SeedWithCatalogAsync(published: true, withVariety: true, grade: "A");

        var (detailItem, pageItem, body) = await ReadItemAsync(seeded.RequestId);

        foreach (var item in new[] { detailItem, pageItem })
        {
            AssertCatalog(item, seeded, expectVariety: true, expectedGrade: "A");
        }

        Assert.That(body, Does.Not.Contain("agreedUnitPrice").And.Not.Contain("requiredQuantity").And.Not.Contain("buyerName").And.Not.Contain("Private Buyer"));
    }

    [Test]
    public async Task Item_WithoutVarietyOrGrade_ReturnsNullsForOptionalCatalogFields()
    {
        await LoginAsync(Roles.CooperativeRepresentative);
        var seeded = await SeedWithCatalogAsync(published: false, withVariety: false, grade: null);

        var (detailItem, _, _) = await ReadItemAsync(seeded.RequestId);

        AssertCatalog(detailItem, seeded, expectVariety: false, expectedGrade: null);
    }

    [Test]
    public async Task Item_AfterCatalogRename_ReturnsCurrentNames()
    {
        await LoginAsync(Roles.CooperativeRepresentative);
        var seeded = await SeedWithCatalogAsync(published: false, withVariety: true, grade: "B");
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            (await db.FruitTypes.SingleAsync(f => f.Id == seeded.FruitTypeId)).Update("Renamed Fruit " + seeded.Suffix, null);
            (await db.Units.SingleAsync(u => u.Id == seeded.UnitId)).Update("Renamed Unit " + seeded.Suffix, null);
            (await db.Varieties.SingleAsync(v => v.Id == seeded.VarietyId)).Update("Renamed Variety " + seeded.Suffix, null);
            await db.SaveChangesAsync();
        }

        var (detailItem, _, _) = await ReadItemAsync(seeded.RequestId);

        Assert.Multiple(() =>
        {
            Assert.That(detailItem.GetProperty("fruitTypeName").GetString(), Is.EqualTo("Renamed Fruit " + seeded.Suffix));
            Assert.That(detailItem.GetProperty("unitName").GetString(), Is.EqualTo("Renamed Unit " + seeded.Suffix));
            Assert.That(detailItem.GetProperty("varietyName").GetString(), Is.EqualTo("Renamed Variety " + seeded.Suffix));
        });
    }

    [Test]
    public async Task OpenApi_SupplyRequestItemDto_DeclaresCatalogFieldsOnly()
    {
        using var doc = JsonDocument.Parse(await _client.GetStringAsync("/openapi/v1.json"));
        var schema = doc.RootElement.GetProperty("components").GetProperty("schemas").GetProperty("SupplyRequestItemResponse");
        var properties = schema.GetProperty("properties");
        var names = properties.EnumerateObject().Select(p => p.Name).ToList();

        Assert.Multiple(() =>
        {
            Assert.That(names, Is.SupersetOf(_catalogFields));
            Assert.That(names, Has.None.EqualTo("agreedUnitPrice").And.None.EqualTo("requiredQuantity"));
            foreach (var nullable in _nullableCatalogFields)
            {
                Assert.That(properties.GetProperty(nullable).GetProperty("type").ToString(), Does.Contain("null"), nullable);
            }

            foreach (var required in _requiredCatalogFields)
            {
                Assert.That(properties.GetProperty(required).GetProperty("type").ToString(), Does.Not.Contain("null"), required);
            }
        });
    }

    private static readonly string[] _nullableCatalogFields = ["varietyId", "varietyName", "grade"];
    private static readonly string[] _requiredCatalogFields = ["fruitTypeId", "fruitTypeName", "unitId", "unitName", "unitCode"];
    private static readonly string[] _catalogFields =
        ["fruitTypeId", "fruitTypeName", "varietyId", "varietyName", "unitId", "unitName", "unitCode", "grade"];

    private sealed record SeededCatalog(Guid RequestId, Guid FruitTypeId, Guid? VarietyId, Guid UnitId, string Suffix);

    private async Task<SeededCatalog> SeedWithCatalogAsync(bool published, bool withVariety, string? grade)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var suffix = Guid.NewGuid().ToString("N")[..12];
        var day = HQSCare.Application.Common.Time.VietnamTime.GetVietnamToday(new FixtureClock());
        var fruit = FruitType.Create($"Catalog Fruit {suffix}");
        var unit = Unit.Create($"CU-{suffix}", $"Catalog Unit {suffix}");
        var variety = withVariety ? Variety.Create(fruit.Id, $"Catalog Variety {suffix}") : null;
        var contract = OutputContract.Create($"CC-{suffix}", "Private Buyer", day, day.AddMonths(1)).Value;
        var item = contract.AddItem(fruit.Id, unit.Id, "Grade criteria", 100m, 1000m, day.AddDays(10), variety?.Id, grade).Value;
        var request = OrchardSupplyRequest.Create(contract.Id, $"CR-{suffix}").Value;
        request.AddItem(item.Id, 100m, "Grade criteria", day.AddDays(2), day.AddDays(10), 9_000m);
        if (published)
        {
            Assert.That(request.Publish(day).IsSuccess, Is.True);
        }

        await db.AddRangeAsync(fruit, unit, contract, request);
#if !NAME_KEY_DROP
        db.Entry(fruit).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"CF-{suffix}");
#endif
        if (variety is not null)
        {
            await db.AddAsync(variety);
#if !NAME_KEY_DROP
            db.Entry(variety).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"CV-{suffix}");
#endif
        }

        await db.SaveChangesAsync();
        return new SeededCatalog(request.Id, fruit.Id, variety?.Id, unit.Id, suffix);
    }

    private async Task<(JsonElement Detail, JsonElement Page, string Body)> ReadItemAsync(Guid requestId)
    {
        var detailBody = await _client.GetStringAsync($"/api/supply-requests/{requestId}");
        var detail = JsonElement.Parse(detailBody).GetProperty("items")[0].Clone();
        for (var page = 1; ; page++)
        {
            var pageBody = await _client.GetStringAsync($"/api/supply-requests?pageNumber={page}&pageSize=100");
            using var doc = JsonDocument.Parse(pageBody);
            foreach (var request in doc.RootElement.GetProperty("items").EnumerateArray())
            {
                if (request.GetProperty("id").GetGuid() == requestId)
                {
                    return (detail, request.GetProperty("items")[0].Clone(), detailBody + pageBody);
                }
            }

            Assert.That(doc.RootElement.GetProperty("metadata").GetProperty("hasNextPage").GetBoolean(), Is.True, "Seeded request must be listed.");
        }
    }

    private static void AssertCatalog(JsonElement item, SeededCatalog seeded, bool expectVariety, string? expectedGrade)
    {
        Assert.Multiple(() =>
        {
            Assert.That(item.GetProperty("fruitTypeId").GetGuid(), Is.EqualTo(seeded.FruitTypeId));
            Assert.That(item.GetProperty("fruitTypeName").GetString(), Is.EqualTo($"Catalog Fruit {seeded.Suffix}"));
            Assert.That(item.GetProperty("unitId").GetGuid(), Is.EqualTo(seeded.UnitId));
            Assert.That(item.GetProperty("unitName").GetString(), Is.EqualTo($"Catalog Unit {seeded.Suffix}"));
            Assert.That(item.GetProperty("unitCode").GetString(), Is.EqualTo(Unit.NormalizeCode($"CU-{seeded.Suffix}")));
            Assert.That(item.GetProperty("grade").ValueKind == JsonValueKind.Null ? null : item.GetProperty("grade").GetString(), Is.EqualTo(expectedGrade));
            if (expectVariety)
            {
                Assert.That(item.GetProperty("varietyId").GetGuid(), Is.EqualTo(seeded.VarietyId));
                Assert.That(item.GetProperty("varietyName").GetString(), Is.EqualTo($"Catalog Variety {seeded.Suffix}"));
            }
            else
            {
                Assert.That(item.GetProperty("varietyId").ValueKind, Is.EqualTo(JsonValueKind.Null));
                Assert.That(item.GetProperty("varietyName").ValueKind, Is.EqualTo(JsonValueKind.Null));
            }
        });
    }

    private async Task<Guid> LoginAsync(string role)
    {
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, role);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return userId;
    }

    private async Task<Guid> SeedAsync(bool published)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var suffix = Guid.NewGuid().ToString("N");
        var day = HQSCare.Application.Common.Time.VietnamTime.GetVietnamToday(new FixtureClock());
        var fruit = FruitType.Create($"Supply Fruit {suffix}");
        var unit = Unit.Create($"SU-{suffix}", $"Supply Unit {suffix}");
        var contract = OutputContract.Create($"SC-{suffix}", "Private Buyer", day, day.AddMonths(1)).Value;
        var item = contract.AddItem(fruit.Id, unit.Id, "Grade A", 100m, 1000m, day.AddDays(10)).Value;
        var request = OrchardSupplyRequest.Create(contract.Id, $"SR-{suffix}").Value;
        request.AddItem(item.Id, 100m, "Grade A", day.AddDays(2), day.AddDays(10), 9_000m);
        if (published)
        {
            Assert.That(request.Publish(day).IsSuccess, Is.True);
        }
        await db.AddRangeAsync(fruit, unit, contract, request);
#if !NAME_KEY_DROP
        db.Entry(fruit).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"SF-{suffix}");
#endif
        await db.SaveChangesAsync();
        return request.Id;
    }
}
