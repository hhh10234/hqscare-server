using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
#if !NAME_KEY_DROP
using HQSCare.Application.Common.Helpers;
#endif
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
[NonParallelizable]
public class CommitmentsIntegrationTests
{
    private sealed class FixtureClock : TimeProvider
    {
        private static readonly DateTimeOffset _now = TimeProvider.System.GetUtcNow();
        public override DateTimeOffset GetUtcNow() => _now;
    }
    private sealed class FaultFactory() : CustomWebApplicationFactory(timeProvider: new FixtureClock())
    {
        public OutputContractFaultInterceptor Faults { get; } = new();
        public CommitmentResolutionBarrier Barrier { get; } = new();
        protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor>(Faults);
                services.AddSingleton<Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor>(Barrier);
            });
        }
    }
    private FaultFactory _factory = null!;
    private HttpClient _client = null!;

    [SetUp]
    public void SetUp()
    {
        _factory = new FaultFactory();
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
    public async Task Owner_ListActiveOnly_DetailPreservesWithdrawnHistory()
    {
        var owner = await LoginAsync(Roles.OrchardOwner);
        var (orchard, active, withdrawn) = await SeedAsync(owner);
        var path = $"/api/orchards/{orchard}/output-commitments";
        using var list = JsonDocument.Parse(await _client.GetStringAsync(path));
        Assert.That(list.RootElement.GetProperty("items").GetArrayLength(), Is.EqualTo(1));
        Assert.That(list.RootElement.GetProperty("items")[0].GetProperty("id").GetGuid(), Is.EqualTo(active));
        var historical = await _client.GetAsync($"{path}/{withdrawn}");
        Assert.That(historical.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var body = await historical.Content.ReadAsStringAsync();
        using var detail = JsonDocument.Parse(body);
        Assert.Multiple(() =>
        {
            Assert.That(detail.RootElement.GetProperty("deletedAt").ValueKind, Is.EqualTo(JsonValueKind.String));
            Assert.That(detail.RootElement.GetProperty("committedQuantity").GetDecimal(), Is.EqualTo(20m));
            Assert.That(detail.RootElement.GetProperty("rowVersion").GetBytesFromBase64(), Has.Length.EqualTo(8));
            Assert.That(body, Does.Not.Contain("buyerName").And.Not.Contain("agreedUnitPrice").And.Not.Contain("Private Buyer"));
        });
    }

    [Test]
    public async Task ForeignOrchard_AndMissingCommitment_Return404()
    {
        var owner = await LoginAsync(Roles.OrchardOwner);
        var seeded = await SeedAsync(owner);
        Assert.That((await _client.GetAsync($"/api/orchards/{seeded.Orchard}/output-commitments/{Guid.NewGuid()}")).StatusCode,
            Is.EqualTo(HttpStatusCode.NotFound));
        await LoginAsync(Roles.OrchardOwner);
        Assert.That((await _client.GetAsync($"/api/orchards/{seeded.Orchard}/output-commitments")).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That((await _client.GetAsync($"/api/orchards/{seeded.Orchard}/output-commitments/{seeded.Active}")).StatusCode,
            Is.EqualTo(HttpStatusCode.NotFound));
    }

    [TestCase("?pageNumber=0")]
    [TestCase("?pageSize=101")]
    [TestCase("?supplyRequestItemId=00000000-0000-0000-0000-000000000000")]
    public async Task InvalidQuery_Returns400(string query)
    {
        await LoginAsync(Roles.OrchardOwner);
        var response = await _client.GetAsync($"/api/orchards/{Guid.NewGuid()}/output-commitments{query}");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(response.Content.Headers.ContentType!.MediaType, Is.EqualTo("application/problem+json"));
    }

    [Test]
    public async Task AnonymousAndRepresentative_AreDenied()
    {
        var path = $"/api/orchards/{Guid.NewGuid()}/output-commitments";
        Assert.That((await _client.GetAsync(path)).StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        await LoginAsync(Roles.CooperativeRepresentative);
        Assert.That((await _client.GetAsync(path)).StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That((await _client.GetAsync($"{path}/{Guid.NewGuid()}")).StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task Submit_ValidNewActiveAfterWithdrawal_ThenDuplicateReturns409()
    {
        var owner = await LoginAsync(Roles.OrchardOwner);
        var seeded = await SeedAsync(owner);
        Guid supplyId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var old = await db.OutputCommitments.Include(c => c.SupplyRequestItem).ThenInclude(i => i!.OrchardSupplyRequest)
                .SingleAsync(c => c.Id == seeded.Withdrawn);
            supplyId = old.SupplyRequestItemId;
            old.SupplyRequestItem!.OrchardSupplyRequest!.Publish(HQSCare.Application.Common.Time.VietnamTime.GetVietnamToday(new FixtureClock()));
            await db.SaveChangesAsync();
        }
        var path = $"/api/orchards/{seeded.Orchard}/output-commitments";
        var body = new { items = new[] { new { supplyRequestItemId = supplyId, quantity = 30m, notes = "New submission" } } };
        var response = await _client.PostAsJsonAsync(path, body);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created), await response.Content.ReadAsStringAsync());
        using var created = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var row = created.RootElement.GetProperty("items")[0];
        Assert.That(row.GetProperty("id").GetGuid(), Is.Not.EqualTo(seeded.Withdrawn));
        Assert.That(row.GetProperty("rowVersion").GetBytesFromBase64(), Has.Length.EqualTo(8));
        var duplicate = await _client.PostAsJsonAsync(path, body);
        Assert.That(duplicate.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That(await duplicate.Content.ReadAsStringAsync(), Does.Contain("OutputCommitment.AlreadyCommitted"));
        using var verify = _factory.Services.CreateScope();
        var verifyDb = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await verifyDb.OutputCommitments.CountAsync(c => c.MemberOrchardId == seeded.Orchard && c.SupplyRequestItemId == supplyId), Is.EqualTo(2));
        Assert.That(await verifyDb.OutputCommitments.CountAsync(c => c.MemberOrchardId == seeded.Orchard && c.SupplyRequestItemId == supplyId && c.DeletedAt == null), Is.EqualTo(1));
        Assert.That(await verifyDb.ChangeHistories.CountAsync(h => h.EntityId == row.GetProperty("id").GetGuid()), Is.EqualTo(1));
    }

    [TestCase(0)]
    [TestCase(-1)]
    [TestCase(1.12345)]
    public async Task Submit_InvalidQuantity_Returns400BeforeWrites(decimal quantity)
    {
        await LoginAsync(Roles.OrchardOwner);
        var response = await _client.PostAsJsonAsync($"/api/orchards/{Guid.NewGuid()}/output-commitments",
            new { items = new[] { new { supplyRequestItemId = Guid.NewGuid(), quantity } } });
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain("Common.ValidationFailed"));
    }

    [Test]
    public async Task Submit_UnpublishedOrForeignOrchard_Return404WithoutWrites()
    {
        var owner = await LoginAsync(Roles.OrchardOwner);
        var seeded = await SeedAsync(owner);
        Guid supplyId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            supplyId = await db.OutputCommitments.Where(c => c.Id == seeded.Withdrawn).Select(c => c.SupplyRequestItemId).SingleAsync();
        }
        var body = new { items = new[] { new { supplyRequestItemId = supplyId, quantity = 30m } } };
        var path = $"/api/orchards/{seeded.Orchard}/output-commitments";
        Assert.That((await _client.PostAsJsonAsync(path, body)).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        await LoginAsync(Roles.OrchardOwner);
        Assert.That((await _client.PostAsJsonAsync(path, body)).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        using var verify = _factory.Services.CreateScope();
        Assert.That(await verify.ServiceProvider.GetRequiredService<ApplicationDbContext>().OutputCommitments
            .CountAsync(c => c.MemberOrchardId == seeded.Orchard), Is.EqualTo(2));
    }

    [Test]
    public async Task Submit_InvalidSecondItem_DoesNotInsertValidFirstItem()
    {
        var owner = await LoginAsync(Roles.OrchardOwner);
        var seeded = await SeedAsync(owner);
        Guid supplyId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var old = await db.OutputCommitments.Include(c => c.SupplyRequestItem).ThenInclude(i => i!.OrchardSupplyRequest)
                .SingleAsync(c => c.Id == seeded.Withdrawn);
            supplyId = old.SupplyRequestItemId;
            old.SupplyRequestItem!.OrchardSupplyRequest!.Publish(HQSCare.Application.Common.Time.VietnamTime.GetVietnamToday(new FixtureClock()));
            await db.SaveChangesAsync();
        }
        var response = await _client.PostAsJsonAsync($"/api/orchards/{seeded.Orchard}/output-commitments",
            new { items = new[] { new { supplyRequestItemId = supplyId, quantity = 30m }, new { supplyRequestItemId = Guid.NewGuid(), quantity = 20m } } });
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        using var verify = _factory.Services.CreateScope();
        Assert.That(await verify.ServiceProvider.GetRequiredService<ApplicationDbContext>().OutputCommitments
            .CountAsync(c => c.MemberOrchardId == seeded.Orchard), Is.EqualTo(2));
    }

    [Test]
    public async Task ReviseThenWithdraw_PreservesHistoryAndRejectsStaleOrWithdrawnUpdates()
    {
        var owner = await LoginAsync(Roles.OrchardOwner);
        var seeded = await SeedAsync(owner);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var commitment = await db.OutputCommitments.Include(c => c.SupplyRequestItem).ThenInclude(i => i!.OrchardSupplyRequest)
                .SingleAsync(c => c.Id == seeded.Active);
            commitment.SupplyRequestItem!.OrchardSupplyRequest!.Publish(HQSCare.Application.Common.Time.VietnamTime.GetVietnamToday(new FixtureClock()));
            await db.SaveChangesAsync();
        }
        var path = $"/api/orchards/{seeded.Orchard}/output-commitments/{seeded.Active}";
        using var original = JsonDocument.Parse(await _client.GetStringAsync(path));
        var oldToken = original.RootElement.GetProperty("rowVersion").GetString();
        var revise = await _client.PutAsJsonAsync(path, new { quantity = 35m, notes = "Revised", reason = "Supply estimate", rowVersion = oldToken });
        Assert.That(revise.StatusCode, Is.EqualTo(HttpStatusCode.OK), await revise.Content.ReadAsStringAsync());
        using var revised = JsonDocument.Parse(await revise.Content.ReadAsStringAsync());
        var newToken = revised.RootElement.GetProperty("rowVersion").GetString();
        Assert.That(newToken, Is.Not.EqualTo(oldToken));
        Assert.That((await _client.PutAsJsonAsync(path, new { quantity = 50m, rowVersion = oldToken })).StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        var withdraw = await _client.PostAsJsonAsync(path + "/withdraw", new { rowVersion = newToken, reason = "Unable to supply" });
        Assert.That(withdraw.StatusCode, Is.EqualTo(HttpStatusCode.OK), await withdraw.Content.ReadAsStringAsync());
        using var withdrawn = JsonDocument.Parse(await withdraw.Content.ReadAsStringAsync());
        var finalToken = withdrawn.RootElement.GetProperty("rowVersion").GetString();
        var repeat = await _client.PostAsJsonAsync(path + "/withdraw", new { rowVersion = finalToken });
        Assert.That(repeat.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await repeat.Content.ReadAsStringAsync(), Does.Contain("OutputCommitment.AlreadyWithdrawn"));
        Assert.That((await _client.PutAsJsonAsync(path, new { quantity = 50m, rowVersion = finalToken })).StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using var historical = JsonDocument.Parse(await _client.GetStringAsync(path));
        Assert.That(historical.RootElement.GetProperty("committedQuantity").GetDecimal(), Is.EqualTo(35m));
        Assert.That(historical.RootElement.GetProperty("deletedAt").ValueKind, Is.EqualTo(JsonValueKind.String));
        using var list = JsonDocument.Parse(await _client.GetStringAsync($"/api/orchards/{seeded.Orchard}/output-commitments"));
        Assert.That(list.RootElement.GetProperty("items").GetArrayLength(), Is.Zero);
        using var verification = _factory.Services.CreateScope();
        Assert.That(await verification.ServiceProvider.GetRequiredService<ApplicationDbContext>().ChangeHistories
            .CountAsync(h => h.EntityId == seeded.Active), Is.EqualTo(2));
    }

    [Test]
    public async Task Htx_ListAndSummary_ExcludeWithdrawnAndComputeShortage()
    {
        var owner = await LoginAsync(Roles.OrchardOwner);
        var seeded = await SeedAsync(owner);
        Guid contractId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            contractId = await db.OutputCommitments.Where(c => c.Id == seeded.Active)
                .Select(c => c.SupplyRequestItem!.ContractItem!.OutputContractId).SingleAsync();
        }
        Assert.That((await _client.GetAsync($"/api/output-contracts/{contractId}/commitments/summary")).StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        await LoginAsync(Roles.CooperativeRepresentative);
        var summaryResponse = await _client.GetAsync($"/api/output-contracts/{contractId}/commitments/summary");
        Assert.That(summaryResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK), await summaryResponse.Content.ReadAsStringAsync());
        using var summary = JsonDocument.Parse(await summaryResponse.Content.ReadAsStringAsync());
        var row = summary.RootElement.GetProperty("items")[0];
        Assert.Multiple(() =>
        {
            Assert.That(row.GetProperty("totalCommitted").GetDecimal(), Is.EqualTo(10m));
            Assert.That(row.GetProperty("shortage").GetDecimal(), Is.EqualTo(90m));
            Assert.That(row.GetProperty("surplus").GetDecimal(), Is.Zero);
        });
        using var list = JsonDocument.Parse(await _client.GetStringAsync($"/api/output-contracts/{contractId}/commitments?orchardId={seeded.Orchard}"));
        Assert.That(list.RootElement.GetProperty("items").GetArrayLength(), Is.EqualTo(1));
        Assert.That(list.RootElement.EnumerateObject().Select(p => p.Name), Is.EquivalentTo((string[])["items", "metadata"]));
        Assert.That((await _client.GetAsync($"/api/output-contracts/{contractId}/commitments/summary?itemId={Guid.NewGuid()}")).StatusCode,
            Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That((await _client.GetAsync($"/api/output-contracts/{Guid.NewGuid()}/commitments")).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task Submit_PrecommitFault_RollsBackCommitmentAndAudit()
    {
        var owner = await LoginAsync(Roles.OrchardOwner);
        var seeded = await SeedAsync(owner);
        Guid supplyId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var old = await db.OutputCommitments.Include(c => c.SupplyRequestItem).ThenInclude(i => i!.OrchardSupplyRequest)
                .SingleAsync(c => c.Id == seeded.Withdrawn);
            supplyId = old.SupplyRequestItemId;
            old.SupplyRequestItem!.OrchardSupplyRequest!.Publish(HQSCare.Application.Common.Time.VietnamTime.GetVietnamToday(new FixtureClock()));
            await db.SaveChangesAsync();
        }
        _factory.Faults.FailCommitmentBeforeCommit = true;
        try
        {
            var response = await _client.PostAsJsonAsync($"/api/orchards/{seeded.Orchard}/output-commitments",
                new { items = new[] { new { supplyRequestItemId = supplyId, quantity = 30m } } });
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
        }
        finally
        {
            _factory.Faults.FailCommitmentBeforeCommit = false;
        }
        using var verify = _factory.Services.CreateScope();
        var dbVerify = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await dbVerify.OutputCommitments.CountAsync(c => c.MemberOrchardId == seeded.Orchard), Is.EqualTo(2));
        Assert.That(await dbVerify.ChangeHistories.AnyAsync(h => h.EntityType == "OutputCommitment" && h.NewValues != null &&
            h.NewValues.Contains(seeded.Orchard.ToString())), Is.False);
    }

    [Test]
    public async Task Submit_ConcurrentSamePair_OneCreatedOneConflict()
    {
        var owner = await LoginAsync(Roles.OrchardOwner);
        var seeded = await SeedAsync(owner);
        Guid supplyId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var old = await db.OutputCommitments.Include(c => c.SupplyRequestItem).ThenInclude(i => i!.OrchardSupplyRequest)
                .SingleAsync(c => c.Id == seeded.Withdrawn);
            supplyId = old.SupplyRequestItemId;
            old.SupplyRequestItem!.OrchardSupplyRequest!.Publish(HQSCare.Application.Common.Time.VietnamTime.GetVietnamToday(new FixtureClock()));
            await db.SaveChangesAsync();
        }
        var path = $"/api/orchards/{seeded.Orchard}/output-commitments";
        var body = new { items = new[] { new { supplyRequestItemId = supplyId, quantity = 30m } } };
        _factory.Barrier.Enabled = true;
        HttpResponseMessage[] responses;
        try
        {
            responses = await Task.WhenAll(_client.PostAsJsonAsync(path, body), _client.PostAsJsonAsync(path, body))
                .WaitAsync(TimeSpan.FromSeconds(30));
        }
        finally
        {
            _factory.Barrier.Enabled = false;
            _factory.Barrier.Release();
        }
        Assert.That(_factory.Barrier.Arrivals, Is.EqualTo(2), "Both requests must resolve their candidate parent before acquiring the contract lock.");
        Assert.That(responses.Select(r => r.StatusCode), Is.EquivalentTo((HttpStatusCode[])[HttpStatusCode.Created, HttpStatusCode.Conflict]));
        using var verify = _factory.Services.CreateScope();
        Assert.That(await verify.ServiceProvider.GetRequiredService<ApplicationDbContext>().OutputCommitments
            .CountAsync(c => c.MemberOrchardId == seeded.Orchard && c.SupplyRequestItemId == supplyId && c.DeletedAt == null), Is.EqualTo(1));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task ReviseOrWithdraw_PrecommitFault_PreservesQuantityTokenAndAudit(bool withdraw)
    {
        var owner = await LoginAsync(Roles.OrchardOwner);
        var seeded = await SeedAsync(owner);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var commitment = await db.OutputCommitments.Include(c => c.SupplyRequestItem).ThenInclude(i => i!.OrchardSupplyRequest)
                .SingleAsync(c => c.Id == seeded.Active);
            commitment.SupplyRequestItem!.OrchardSupplyRequest!.Publish(HQSCare.Application.Common.Time.VietnamTime.GetVietnamToday(new FixtureClock()));
            await db.SaveChangesAsync();
        }
        var path = $"/api/orchards/{seeded.Orchard}/output-commitments/{seeded.Active}";
        using var before = JsonDocument.Parse(await _client.GetStringAsync(path));
        var token = before.RootElement.GetProperty("rowVersion").GetString();
        _factory.Faults.FailCommitmentBeforeCommit = true;
        try
        {
            var response = withdraw
                ? await _client.PostAsJsonAsync(path + "/withdraw", new { rowVersion = token })
                : await _client.PutAsJsonAsync(path, new { quantity = 55m, notes = "Must rollback", rowVersion = token });
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
        }
        finally
        {
            _factory.Faults.FailCommitmentBeforeCommit = false;
        }
        using var after = JsonDocument.Parse(await _client.GetStringAsync(path));
        Assert.Multiple(() =>
        {
            Assert.That(after.RootElement.GetProperty("committedQuantity").GetDecimal(), Is.EqualTo(10m));
            Assert.That(after.RootElement.GetProperty("deletedAt").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(after.RootElement.GetProperty("rowVersion").GetString(), Is.EqualTo(token));
        });
        using var verify = _factory.Services.CreateScope();
        Assert.That(await verify.ServiceProvider.GetRequiredService<ApplicationDbContext>().ChangeHistories.AnyAsync(h => h.EntityId == seeded.Active), Is.False);
    }

    [Test]
    public async Task Submit_MixedContracts_Return400WithoutPartialWrites()
    {
        var owner = await LoginAsync(Roles.OrchardOwner);
        var seeded = await SeedAsync(owner);
        Guid firstId;
        Guid secondId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var old = await db.OutputCommitments.Include(c => c.SupplyRequestItem).ThenInclude(i => i!.OrchardSupplyRequest)
                .SingleAsync(c => c.Id == seeded.Withdrawn);
            firstId = old.SupplyRequestItemId;
            old.SupplyRequestItem!.OrchardSupplyRequest!.Publish(HQSCare.Application.Common.Time.VietnamTime.GetVietnamToday(new FixtureClock()));
            var day = HQSCare.Application.Common.Time.VietnamTime.GetVietnamToday(new FixtureClock());
            var suffix = Guid.NewGuid().ToString("N");
            var unit = await db.Units.FirstAsync();
            var fruit = await db.FruitTypes.FirstAsync();
            var contract = OutputContract.Create($"MIX-{suffix}", "Second Buyer", day, day.AddMonths(1)).Value;
            var item = contract.AddItem(fruit.Id, unit.Id, "Grade A", 100m, 1m, day.AddDays(10)).Value;
            var request = OrchardSupplyRequest.Create(contract.Id, $"MX-{suffix}").Value;
            secondId = request.AddItem(item.Id, 100m, "Grade A", day, day.AddDays(10)).Value.Id;
            request.Publish(day);
            await db.AddRangeAsync(contract, request);
            await db.SaveChangesAsync();
        }
        var response = await _client.PostAsJsonAsync($"/api/orchards/{seeded.Orchard}/output-commitments",
            new { items = new[] { new { supplyRequestItemId = firstId, quantity = 10m }, new { supplyRequestItemId = secondId, quantity = 20m } } });
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain("OutputCommitment.Items.InvalidValue"));
        using var verify = _factory.Services.CreateScope();
        Assert.That(await verify.ServiceProvider.GetRequiredService<ApplicationDbContext>().OutputCommitments
            .CountAsync(c => c.MemberOrchardId == seeded.Orchard), Is.EqualTo(2));
    }

    [Test]
    public async Task Submit_ExpiredDeadline_Return400AndPreserveHistory()
    {
        var owner = await LoginAsync(Roles.OrchardOwner);
        var seeded = await SeedAsync(owner);
        Guid supplyId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var old = await db.OutputCommitments.Include(c => c.SupplyRequestItem).ThenInclude(i => i!.OrchardSupplyRequest)
                .SingleAsync(c => c.Id == seeded.Withdrawn);
            supplyId = old.SupplyRequestItemId;
            old.SupplyRequestItem!.OrchardSupplyRequest!.Publish(HQSCare.Application.Common.Time.VietnamTime.GetVietnamToday(new FixtureClock()));
            await db.SaveChangesAsync();
            var yesterday = HQSCare.Application.Common.Time.VietnamTime.GetVietnamToday(new FixtureClock()).AddDays(-1);
            await db.SupplyRequestItems.Where(i => i.Id == supplyId).ExecuteUpdateAsync(s => s.SetProperty(i => i.ResponseDeadline, yesterday));
        }
        var response = await _client.PostAsJsonAsync($"/api/orchards/{seeded.Orchard}/output-commitments",
            new { items = new[] { new { supplyRequestItemId = supplyId, quantity = 10m } } });
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain("OutputCommitment.ResponseDeadlineExpired"));
        using var after = _factory.Services.CreateScope();
        var stored = after.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await stored.OutputCommitments.CountAsync(c => c.SupplyRequestItemId == supplyId && c.DeletedAt == null), Is.Zero);
        Assert.That(await stored.ChangeHistories.AnyAsync(h => h.EntityType == "OutputCommitment" && h.ChangedBy == owner), Is.False);
    }

    [Test]
    public async Task HtxSummary_MultipleSupplyItems_ActiveOnlyAndProvisional()
    {
        var owner = await LoginAsync(Roles.OrchardOwner);
        var seeded = await SeedAsync(owner);
        Guid contractId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var old = await db.OutputCommitments.Include(c => c.SupplyRequestItem).ThenInclude(i => i!.OrchardSupplyRequest)
                .SingleAsync(c => c.Id == seeded.Withdrawn);
            contractId = old.SupplyRequestItem!.OrchardSupplyRequest!.OutputContractId;
            old.SupplyRequestItem.OrchardSupplyRequest.Publish(HQSCare.Application.Common.Time.VietnamTime.GetVietnamToday(new FixtureClock()));
            var day = HQSCare.Application.Common.Time.VietnamTime.GetVietnamToday(new FixtureClock());
            db.OutputCommitments.Add(OutputCommitment.Create(seeded.Orchard, old.SupplyRequestItemId, 120m, day,
                new FixtureClock().GetUtcNow(), day).Value);
            await db.SaveChangesAsync();
            await db.SupplyRequestItems.Where(i => i.OrchardSupplyRequest!.OutputContractId == contractId)
                .ExecuteUpdateAsync(s => s.SetProperty(i => i.ResponseDeadline, day));
        }
        await LoginAsync(Roles.CooperativeRepresentative);
        using var summary = JsonDocument.Parse(await _client.GetStringAsync($"/api/output-contracts/{contractId}/commitments/summary"));
        var item = summary.RootElement.GetProperty("items")[0];
        Assert.Multiple(() =>
        {
            Assert.That(item.GetProperty("totalCommitted").GetDecimal(), Is.EqualTo(130m));
            Assert.That(item.GetProperty("shortage").GetDecimal(), Is.Zero);
            Assert.That(item.GetProperty("surplus").GetDecimal(), Is.EqualTo(30m));
            Assert.That(item.GetProperty("isProvisional").GetBoolean(), Is.True);
        });
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var yesterday = HQSCare.Application.Common.Time.VietnamTime.GetVietnamToday(new FixtureClock()).AddDays(-1);
            await db.SupplyRequestItems.Where(i => i.OrchardSupplyRequest!.OutputContractId == contractId)
                .ExecuteUpdateAsync(s => s.SetProperty(i => i.ResponseDeadline, yesterday));
        }
        using var closed = JsonDocument.Parse(await _client.GetStringAsync($"/api/output-contracts/{contractId}/commitments/summary"));
        Assert.That(closed.RootElement.GetProperty("items")[0].GetProperty("isProvisional").GetBoolean(), Is.False);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task MutationEndpoints_AnonymousAndRepresentative_AreDenied(bool representative)
    {
        if (representative)
        {
            await LoginAsync(Roles.CooperativeRepresentative);
        }
        var expected = representative ? HttpStatusCode.Forbidden : HttpStatusCode.Unauthorized;
        var path = $"/api/orchards/{Guid.NewGuid()}/output-commitments";
        Assert.That((await _client.PostAsJsonAsync(path, new { items = Array.Empty<object>() })).StatusCode, Is.EqualTo(expected));
        Assert.That((await _client.PutAsJsonAsync(path + $"/{Guid.NewGuid()}", new { quantity = 10m, rowVersion = "AAAAAAAAAAA=" })).StatusCode, Is.EqualTo(expected));
        Assert.That((await _client.PostAsJsonAsync(path + $"/{Guid.NewGuid()}/withdraw", new { rowVersion = "AAAAAAAAAAA=" })).StatusCode, Is.EqualTo(expected));
    }

    [Test]
    public async Task CompletedContract_AllCommitmentMutations_Return409()
    {
        var owner = await LoginAsync(Roles.OrchardOwner);
        var seeded = await SeedAsync(owner);
        Guid supplyId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var commitment = await db.OutputCommitments.Include(c => c.SupplyRequestItem).ThenInclude(i => i!.OrchardSupplyRequest)
                .SingleAsync(c => c.Id == seeded.Active);
            supplyId = commitment.SupplyRequestItemId;
            commitment.SupplyRequestItem!.OrchardSupplyRequest!.Publish(HQSCare.Application.Common.Time.VietnamTime.GetVietnamToday(new FixtureClock()));
            await db.SaveChangesAsync();
            var contractId = commitment.SupplyRequestItem.OrchardSupplyRequest.OutputContractId;
            await db.OutputContracts.Where(c => c.Id == contractId).ExecuteUpdateAsync(s => s.SetProperty(c => c.Status,
                HQSCare.Domain.Enums.OutputContractStatus.Completed));
        }
        var path = $"/api/orchards/{seeded.Orchard}/output-commitments";
        using var detail = JsonDocument.Parse(await _client.GetStringAsync(path + $"/{seeded.Active}"));
        var token = detail.RootElement.GetProperty("rowVersion").GetString();
        var submit = await _client.PostAsJsonAsync(path, new { items = new[] { new { supplyRequestItemId = supplyId, quantity = 10m } } });
        var revise = await _client.PutAsJsonAsync(path + $"/{seeded.Active}", new { quantity = 30m, rowVersion = token });
        var withdraw = await _client.PostAsJsonAsync(path + $"/{seeded.Active}/withdraw", new { rowVersion = token });
        foreach (var response in new[] { submit, revise, withdraw })
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain("OutputContract.ContractAlreadyCompleted"));
        }
    }

    private async Task<Guid> LoginAsync(string role)
    {
        var (token, _, _, _, id) = await _client.CreateAndLoginUserAsync(_factory, role);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return id;
    }

    private async Task<(Guid Orchard, Guid Active, Guid Withdrawn)> SeedAsync(Guid owner)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var suffix = Guid.NewGuid().ToString("N");
        var day = HQSCare.Application.Common.Time.VietnamTime.GetVietnamToday(new FixtureClock());
        var orchard = MemberOrchard.Create($"Commitment Orchard {suffix}", "Test Address");
        orchard.AssignOwner(owner);
        var fruit = FruitType.Create($"Commitment Fruit {suffix}");
        var unit = Unit.Create($"CU-{suffix}", $"Commitment Unit {suffix}");
        var contract = OutputContract.Create($"CC-{suffix}", "Private Buyer", day, day.AddMonths(1)).Value;
        var item = contract.AddItem(fruit.Id, unit.Id, "Grade A", 100m, 1000m, day.AddDays(10)).Value;
        var request = OrchardSupplyRequest.Create(contract.Id, $"CR-{suffix}").Value;
        var first = request.AddItem(item.Id, 100m, "Grade A", day, day.AddDays(10)).Value;
        var second = request.AddItem(item.Id, 100m, "Grade B", day, day.AddDays(10)).Value;
        var now = new DateTimeOffset(2026, 11, 17, 8, 0, 0, TimeSpan.Zero);
        var active = OutputCommitment.Create(orchard.Id, first.Id, 10m, day, now, day).Value;
        var withdrawn = OutputCommitment.Create(orchard.Id, second.Id, 20m, day, now, day).Value;
        await db.AddRangeAsync(orchard, fruit, unit, contract, request, active, withdrawn);
#if !NAME_KEY_DROP
        db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = $"CO-{suffix}".Trim().ToUpperInvariant();
        db.Entry(fruit).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"CF-{suffix}");
#endif
        await db.SaveChangesAsync();
        db.Entry(withdrawn).Property(c => c.DeletedAt).CurrentValue = now;
        await db.SaveChangesAsync();
        return (orchard.Id, active.Id, withdrawn.Id);
    }
}
