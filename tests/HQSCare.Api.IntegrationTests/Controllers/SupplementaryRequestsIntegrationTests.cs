using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
#if !NAME_KEY_DROP
using HQSCare.Application.Common.Helpers;
#endif
using HQSCare.Application.Common.Time;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
[NonParallelizable]
public class SupplementaryRequestsIntegrationTests
{
    private sealed class FaultFactory : CustomWebApplicationFactory
    {
        public OutputContractFaultInterceptor Faults { get; } = new();
        public SupplementaryPrelockBarrier Barrier { get; } = new();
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
        if (_factory is not null) { await _factory.DisposeAsync(); }
    }

    [Test]
    public async Task Create_ReservationCap_PersistsSeparateInformationAndScopedReads()
    {
        var (ownerToken, _, _, _, owner) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (htxToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        Guid orchardId;
        Guid contractId;
        Guid itemId;
        using (var setup = _factory.Services.CreateScope())
        {
            var db = setup.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var suffix = Guid.NewGuid().ToString("N");
            var day = TimeProvider.System.GetVietnamToday();
            var orchard = MemberOrchard.Create($"Supplement Orchard {suffix}", "Test Address");
            orchard.AssignOwner(owner);
            var fruit = FruitType.Create($"Supplement Fruit {suffix}");
            var unit = Unit.Create($"SU-{suffix}", $"Supplement Unit {suffix}");
            var contract = OutputContract.Create($"SC-{suffix}", "Private Buyer", day, day.AddMonths(1)).Value;
            var item = contract.AddItem(fruit.Id, unit.Id, "Grade A", 100m, 1000m, day.AddDays(10)).Value;
            await db.AddRangeAsync(orchard, fruit, unit, contract);
#if !NAME_KEY_DROP
            db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = $"SUP-{suffix}".Trim().ToUpperInvariant();
            db.Entry(fruit).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"SF-{suffix}");
#endif
            await db.SaveChangesAsync();
            orchardId = orchard.Id; contractId = contract.Id; itemId = item.Id;
        }
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", htxToken);
        var path = $"/api/output-contracts/{contractId}/items/{itemId}/supplementary-requests";
        var body = new
        {
            recipients = new[] { new { memberOrchardId = orchardId, additionalQuantity = 60m } },
            deliveryDeadline = TimeProvider.System.GetVietnamToday().AddDays(2),
            responseInformation = "Arrange replacement delivery",
            notes = "Separate internal note"
        };
        var mixed = await _client.PostAsJsonAsync(path, body with
        {
            recipients = [body.recipients[0] with { additionalQuantity = 10m }, new { memberOrchardId = Guid.NewGuid(), additionalQuantity = 10m }]
        });
        Assert.That(mixed.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        var foreignItem = await _client.PostAsJsonAsync($"/api/output-contracts/{contractId}/items/{Guid.NewGuid()}/supplementary-requests", body);
        Assert.That(foreignItem.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        var afterContract = await _client.PostAsJsonAsync(path, body with { deliveryDeadline = TimeProvider.System.GetVietnamToday().AddMonths(1).AddDays(1) });
        Assert.That(afterContract.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await afterContract.Content.ReadAsStringAsync(), Does.Contain("SupplementaryRequest.DeliveryDeadline.ExceedsExpiry"));
        _factory.Faults.FailSupplementaryBeforeCommit = true;
        try
        {
            Assert.That((await _client.PostAsJsonAsync(path, body)).StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
        }
        finally
        {
            _factory.Faults.FailSupplementaryBeforeCommit = false;
        }
        using (var rollbackScope = _factory.Services.CreateScope())
        {
            var rollbackDb = rollbackScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.That(await rollbackDb.SupplementaryRequests.AnyAsync(r => r.ContractItemId == itemId), Is.False);
            Assert.That(await rollbackDb.Notifications.AnyAsync(n => n.ReferenceRecordType == "SupplementaryRequest" && n.UserId == owner), Is.False);
        }
        _factory.Barrier.Enabled = true;
        HttpResponseMessage[] concurrent;
        try
        {
            concurrent = await Task.WhenAll(_client.PostAsJsonAsync(path, body), _client.PostAsJsonAsync(path, body)).WaitAsync(TimeSpan.FromSeconds(30));
        }
        finally
        {
            _factory.Barrier.Enabled = false;
            _factory.Barrier.Release();
        }
        Assert.That(_factory.Barrier.Arrivals, Is.EqualTo(2), "Both transactions must arrive before contract lock acquisition.");
        Assert.That(concurrent.Select(r => r.StatusCode), Is.EquivalentTo((HttpStatusCode[])[HttpStatusCode.Created, HttpStatusCode.BadRequest]));
        var response = concurrent.Single(r => r.StatusCode == HttpStatusCode.Created);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created), await response.Content.ReadAsStringAsync());
        using var created = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var id = created.RootElement.GetProperty("items")[0].GetProperty("id").GetGuid();
        Assert.That((await _client.GetAsync(response.Headers.Location)).StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var tooMuch = await _client.PostAsJsonAsync(path, body);
        Assert.That(tooMuch.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await tooMuch.Content.ReadAsStringAsync(), Does.Contain("SupplementaryRequest.QuantityExceedsRemaining"));
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);
        var detailResponse = await _client.GetAsync($"/api/supplementary-requests/{id}");
        Assert.That(detailResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var text = await detailResponse.Content.ReadAsStringAsync();
        using var detail = JsonDocument.Parse(text);
        Assert.Multiple(() =>
        {
            Assert.That(detail.RootElement.GetProperty("responseInformation").GetString(), Is.EqualTo("Arrange replacement delivery"));
            Assert.That(detail.RootElement.GetProperty("notes").GetString(), Is.EqualTo("Separate internal note"));
            Assert.That(text, Does.Not.Contain("buyerName").And.Not.Contain("agreedUnitPrice").And.Not.Contain("Private Buyer"));
        });
        Assert.That((await _client.PostAsJsonAsync(path, body)).StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        var (foreignToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", foreignToken);
        Assert.That((await _client.GetAsync($"/api/supplementary-requests/{id}")).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        using var verify = _factory.Services.CreateScope();
        var verifyDb = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await verifyDb.SupplementaryRequests.CountAsync(r => r.ContractItemId == itemId), Is.EqualTo(1));
        Assert.That(await verifyDb.ChangeHistories.CountAsync(h => h.EntityId == id), Is.EqualTo(1));
        Assert.That(await verifyDb.Notifications.CountAsync(n => n.ReferenceRecordId == id), Is.EqualTo(1));
        Assert.That((await verifyDb.ContractItems.SingleAsync(i => i.Id == itemId)).RequiredQuantity, Is.EqualTo(100m));
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", htxToken);
        await verifyDb.SupplementaryRequests.Where(r => r.Id == id).ExecuteUpdateAsync(s => s.SetProperty(r => r.DeliveryDeadline,
            TimeProvider.System.GetVietnamToday().AddDays(-1)));
        var afterExpiry = await _client.PostAsJsonAsync(path, body);
        Assert.That(afterExpiry.StatusCode, Is.EqualTo(HttpStatusCode.Created), "Expired undelivered reservations must release capacity.");
        Assert.That(await verifyDb.SupplementaryRequests.CountAsync(r => r.ContractItemId == itemId), Is.EqualTo(2));
        await verifyDb.OutputContracts.Where(c => c.Id == contractId).ExecuteUpdateAsync(s => s.SetProperty(c => c.Status,
            HQSCare.Domain.Enums.OutputContractStatus.Completed));
        var completed = await _client.PostAsJsonAsync(path, body);
        Assert.That(completed.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That(await completed.Content.ReadAsStringAsync(), Does.Contain("OutputContract.ContractAlreadyCompleted"));
    }

    [Test]
    public async Task Anonymous_ReadAndCreate_AreDenied()
    {
        Assert.That((await _client.GetAsync("/api/supplementary-requests")).StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That((await _client.PostAsJsonAsync($"/api/output-contracts/{Guid.NewGuid()}/items/{Guid.NewGuid()}/supplementary-requests", new { })).StatusCode,
            Is.EqualTo(HttpStatusCode.Unauthorized));
    }
}
