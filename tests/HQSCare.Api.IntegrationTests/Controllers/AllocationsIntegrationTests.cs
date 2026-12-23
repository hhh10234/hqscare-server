using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using HQSCare.Api.IntegrationTests.Common;
#if !NAME_KEY_DROP
using HQSCare.Application.Common.Helpers;
#endif
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using HQSCare.Application.Features.Allocations.Common;
using HQSCare.Application.Features.Allocations.Contracts;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
[NonParallelizable]
public class AllocationsIntegrationTests
{
    private sealed class FaultFactory : CustomWebApplicationFactory
    {
        public OutputContractFaultInterceptor Faults { get; } = new();
        protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureServices(services => services.AddSingleton<Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor>(Faults));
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
    public async Task Preview_ValidPatch_ReturnsProtectedSnapshotAndWarningsWithoutWrites()
    {
        var (token, _, _, _, actor) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        Guid contractId;
        Guid supplyId;
        Guid orchardId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var suffix = Guid.NewGuid().ToString("N");
            var day = new DateOnly(2026, 11, 17);
            var orchard = MemberOrchard.Create($"Allocation Orchard {suffix}", "Test Address");
            orchard.AssignOwner(actor);
            var fruit = FruitType.Create($"Allocation Fruit {suffix}");
            var unit = Unit.Create($"AU-{suffix}", $"Allocation Unit {suffix}");
            var contract = OutputContract.Create($"AC-{suffix}", "Private Buyer", day, day.AddMonths(1)).Value;
            var item = contract.AddItem(fruit.Id, unit.Id, "Grade A", 100m, 1000m, day.AddDays(10)).Value;
            var request = OrchardSupplyRequest.Create(contract.Id, $"AR-{suffix}").Value;
            supplyId = request.AddItem(item.Id, 100m, "Grade A", day.AddDays(2), day.AddDays(10)).Value.Id;
            request.Publish(day);
            await db.AddRangeAsync(orchard, fruit, unit, contract, request);
#if !NAME_KEY_DROP
            db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = $"AP-{suffix}".Trim().ToUpperInvariant();
            db.Entry(fruit).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"AF-{suffix}");
#endif
            await db.SaveChangesAsync();
            contractId = contract.Id;
            orchardId = orchard.Id;
        }
        await OfferTestData.CloseRegistrationForItemAsync(_factory.Services, supplyId);
        var response = await _client.PostAsJsonAsync($"/api/output-contracts/{contractId}/allocations/preview",
            new { pairs = new[] { new AllocationPair(supplyId, orchardId, 60m) } });
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync());
        var preview = await response.Content.ReadFromJsonAsync<AllocationPreviewResponse>();
        Assert.That(preview, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(preview!.SnapshotToken, Is.Not.Empty);
            Assert.That(preview.RowVersion, Has.Length.EqualTo(8));
            Assert.That(preview.Pairs.Single().Quantity, Is.EqualTo(60m));
            Assert.That(preview.Warnings.Select(w => w.Code), Is.EquivalentTo((string[])["ContractAllocation.BelowTarget", "ContractAllocation.AboveCommitment"]));
        });
        using var verification = _factory.Services.CreateScope();
        var verifyDb = verification.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await verifyDb.ContractAllocations.AnyAsync(a => a.SupplyRequestItemId == supplyId), Is.False);
        Assert.That(await verifyDb.ChangeHistories.AnyAsync(h => h.EntityType == "ContractAllocation" && h.NewValues != null && h.NewValues.Contains(supplyId.ToString())), Is.False);
        var pairs = new[] { new AllocationPair(supplyId, orchardId, 60m) };
        var applyPath = $"/api/output-contracts/{contractId}/allocations";
        var unconfirmed = await _client.PutAsJsonAsync(applyPath, new
        {
            pairs,
            preview.SnapshotToken,
            preview.RowVersion,
            confirmBelowTarget = false,
            confirmAboveCommitment = false
        });
        Assert.That(unconfirmed.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That(await unconfirmed.Content.ReadAsStringAsync(), Does.Contain("ContractAllocation.ConfirmationRequired"));
        Assert.That(await verifyDb.ContractAllocations.AnyAsync(a => a.SupplyRequestItemId == supplyId), Is.False);
        var applyBody = new { pairs, preview.SnapshotToken, preview.RowVersion, confirmBelowTarget = true, confirmAboveCommitment = true };
        var tampered = await _client.PutAsJsonAsync(applyPath, applyBody with { SnapshotToken = "invalid-protected-snapshot" });
        Assert.That(tampered.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That(await tampered.Content.ReadAsStringAsync(), Does.Contain("ContractAllocation.SnapshotStale"));
        var wrongVersion = await _client.PutAsJsonAsync(applyPath, applyBody with { RowVersion = new byte[8] });
        Assert.That(wrongVersion.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That(await wrongVersion.Content.ReadAsStringAsync(), Does.Contain("Common.ConcurrencyConflict"));
        _factory.Faults.FailAllocationBeforeCommit = true;
        try
        {
            var failed = await _client.PutAsJsonAsync(applyPath, applyBody);
            Assert.That(failed.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
        }
        finally
        {
            _factory.Faults.FailAllocationBeforeCommit = false;
        }
        Assert.That(await verifyDb.ContractAllocations.AnyAsync(a => a.SupplyRequestItemId == supplyId), Is.False);
        Assert.That(await verifyDb.Notifications.AnyAsync(n => n.ReferenceRecordType == "ContractAllocation"), Is.False);
        var concurrent = await Task.WhenAll(_client.PutAsJsonAsync(applyPath, applyBody), _client.PutAsJsonAsync(applyPath, applyBody));
        Assert.That(concurrent.Select(r => r.StatusCode), Is.EquivalentTo((HttpStatusCode[])[HttpStatusCode.OK, HttpStatusCode.Conflict]));
        var applied = concurrent.Single(r => r.StatusCode == HttpStatusCode.OK);
        Assert.That(applied.StatusCode, Is.EqualTo(HttpStatusCode.OK), await applied.Content.ReadAsStringAsync());
        Assert.That(await verifyDb.ContractAllocations.CountAsync(a => a.SupplyRequestItemId == supplyId && a.AllocatedQuantity == 60m), Is.EqualTo(1));
        var stale = await _client.PutAsJsonAsync(applyPath, applyBody);
        Assert.That(stale.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That(await stale.Content.ReadAsStringAsync(), Does.Contain("ContractAllocation.SnapshotStale"));
        var refresh = await _client.PostAsJsonAsync($"{applyPath}/preview", new { pairs });
        var fresh = await refresh.Content.ReadFromJsonAsync<AllocationPreviewResponse>();
        Assert.That(fresh, Is.Not.Null);
        await verifyDb.ContractAllocations.Where(a => a.SupplyRequestItemId == supplyId)
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.AllocatedQuantity, 61m));
        await verifyDb.ContractAllocations.Where(a => a.SupplyRequestItemId == supplyId)
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.AllocatedQuantity, 60m));
        var aba = await _client.PutAsJsonAsync(applyPath, new { pairs, fresh!.SnapshotToken, fresh.RowVersion, confirmBelowTarget = true, confirmAboveCommitment = true });
        Assert.That(aba.StatusCode, Is.EqualTo(HttpStatusCode.Conflict), "A changed rowversion must invalidate the preview even when quantity returns to its prior value.");
        var renewed = await _client.PostAsJsonAsync($"{applyPath}/preview", new { pairs });
        fresh = await renewed.Content.ReadFromJsonAsync<AllocationPreviewResponse>();
        Assert.That(fresh, Is.Not.Null);
        var noOp = await _client.PutAsJsonAsync(applyPath, new { pairs, fresh!.SnapshotToken, fresh.RowVersion, confirmBelowTarget = true, confirmAboveCommitment = true });
        Assert.That(noOp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var allocationId = await verifyDb.ContractAllocations.Where(a => a.SupplyRequestItemId == supplyId).Select(a => a.Id).SingleAsync();
        Assert.That(await verifyDb.ChangeHistories.CountAsync(h => h.EntityId == allocationId), Is.EqualTo(1));
        Assert.That(await verifyDb.Notifications.CountAsync(n => n.ReferenceRecordId == allocationId), Is.EqualTo(1));
        var safe = await verification.ServiceProvider.GetRequiredService<HQSCare.Application.Features.Dashboards.IRecordDetailQueries>()
            .GetRecordDetailAsync("ContractAllocation", allocationId, actor, false, CancellationToken.None);
        Assert.That(safe?.ContractAllocation?.AllocatedQuantity, Is.EqualTo(60m));
        var foreign = await verification.ServiceProvider.GetRequiredService<HQSCare.Application.Features.Dashboards.IRecordDetailQueries>()
            .GetRecordDetailAsync("ContractAllocation", allocationId, Guid.NewGuid(), false, CancellationToken.None);
        Assert.That(foreign, Is.Null);
    }

    [Test]
    public async Task Preview_AnonymousAndOwner_AreDenied()
    {
        var path = $"/api/output-contracts/{Guid.NewGuid()}/allocations/preview";
        var body = new { pairs = Array.Empty<AllocationPair>() };
        Assert.That((await _client.PostAsJsonAsync(path, body)).StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        Assert.That((await _client.PostAsJsonAsync(path, body)).StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }
}
