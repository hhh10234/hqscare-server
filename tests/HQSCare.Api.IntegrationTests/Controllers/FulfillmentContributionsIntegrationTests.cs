using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Fulfillment.Contracts;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public class FulfillmentContributionsIntegrationTests
{
    // AMENDMENT-v0.8 B2: contribution rows carry an enum serialized as a string.
    private static readonly JsonSerializerOptions _json = new(TestJsonOptions.CaseInsensitive)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private static readonly string[] _envelopeFields = ["items", "metadata"];
    private static readonly string[] _ownerFields =
    [
        "contractId", "contractItemId", "unitId", "totalCommitted", "totalAllocated", "totalDelivered",
        "totalReceived", "totalShrinkage", "totalAccepted", "totalRejected", "totalShipped", "totalReturned",
        "pendingInspectionQuantity", "deliveryDeadline"
    ];
    private static readonly DateOnly _day = new(2026, 11, 16);
    private static readonly DateTimeOffset _now = new(2026, 11, 16, 8, 0, 0, TimeSpan.Zero);
    private CustomWebApplicationFactory _factory = null!;
    private HttpClient _client = null!;
    private sealed record Seed(Guid ContractId, Guid ItemId, Guid OrchardA, Guid OrchardB, Guid WithdrawnOnly, byte[] Token);

    [SetUp]
    public void SetUp()
    {
        _factory = new CustomWebApplicationFactory();
        _client = _factory.CreateClient();
    }

    [TearDown]
    public async Task TearDownAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    private async Task<Guid> LoginAsync(string role = Roles.CooperativeRepresentative)
    {
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, role);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return userId;
    }

    [Test]
    public async Task Page_AggregatesDistinctPairsAndPaginatesStably()
    {
        var actor = await LoginAsync();
        var seed = await SeedAsync(actor);
        var firstResponse = await _client.GetAsync($"/api/output-contracts/{seed.ContractId}/fulfillment?pageSize=1");
        Assert.That(firstResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var first = await firstResponse.Content.ReadFromJsonAsync<PaginatedList<ContractFulfillmentContributionResponse>>(_json);
        var second = await GetPageAsync(seed.ContractId, "pageSize=1&pageNumber=2");
        var repeated = await GetPageAsync(seed.ContractId, "pageSize=1");
        Assert.That(first, Is.Not.Null);
        var rows = first!.Items.Concat(second.Items).ToList();
        var a = rows.Single(x => x.MemberOrchardId == seed.OrchardA);
        var b = rows.Single(x => x.MemberOrchardId == seed.OrchardB);
        Assert.Multiple(() =>
        {
            Assert.That(first.Metadata.TotalCount, Is.EqualTo(2));
            Assert.That(first.Metadata.TotalPages, Is.EqualTo(2));
            Assert.That(first.Metadata.HasNextPage, Is.True);
            Assert.That(second.Metadata.HasPreviousPage, Is.True);
            Assert.That(first.Items, Has.Count.EqualTo(1));
            Assert.That(second.Items, Has.Count.EqualTo(1));
            Assert.That(first.Items[0].MemberOrchardId, Is.Not.EqualTo(second.Items[0].MemberOrchardId));
            Assert.That(repeated.Items[0], Is.EqualTo(first.Items[0]));
            Assert.That(a.ContractItemId, Is.EqualTo(seed.ItemId));
            Assert.That(a.TotalCommitted, Is.EqualTo(30m));
            Assert.That(a.TotalAllocated, Is.EqualTo(90m));
            Assert.That(a.TotalDelivered, Is.EqualTo(50m));
            Assert.That(a.TotalAccepted, Is.EqualTo(30m));
            Assert.That(a.TotalRejected, Is.EqualTo(10m));
            Assert.That(a.PendingInspectionQuantity, Is.EqualTo(10m));
            Assert.That(b.TotalAllocated, Is.Zero);
            Assert.That(b.TotalCommitted, Is.Zero);
            Assert.That(rows.Any(x => x.MemberOrchardId == seed.WithdrawnOnly), Is.False);
        });
        using var document = JsonDocument.Parse(await firstResponse.Content.ReadAsStringAsync());
        Assert.That(document.RootElement.EnumerateObject().Select(x => x.Name), Is.EquivalentTo(_envelopeFields));
        var fieldNames = document.RootElement.GetProperty("items")[0].EnumerateObject().Select(x => x.Name).ToList();
        Assert.Multiple(() =>
        {
            Assert.That(fieldNames, Does.Not.Contain("buyerName"));
            Assert.That(fieldNames, Does.Not.Contain("agreedUnitPrice"));
            Assert.That(fieldNames, Does.Not.Contain("remainingQuantity"));
        });
        using var read = _factory.Services.CreateScope();
        var db = read.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persisted = await db.OutputContracts.AsNoTracking().SingleAsync(x => x.Id == seed.ContractId);
        Assert.That(persisted.RowVersion, Is.EqualTo(seed.Token));
        Assert.That(await db.ChangeHistories.AnyAsync(x => x.EntityId == seed.ContractId), Is.False);
        Assert.That(await db.OutputCommitments.AnyAsync(x => x.MemberOrchardId == seed.WithdrawnOnly && x.DeletedAt != null), Is.True);
    }

    [Test]
    public async Task Page_FiltersBeforeCountingAndReturnsEmptyOutOfRange()
    {
        var seed = await SeedAsync(await LoginAsync());
        var filtered = await GetPageAsync(seed.ContractId, $"orchardId={seed.OrchardA}&itemId={seed.ItemId}");
        var beyond = await GetPageAsync(seed.ContractId, "pageNumber=99&pageSize=1");
        var empty = await GetPageAsync(seed.ContractId, $"orchardId={Guid.NewGuid()}");
        Assert.Multiple(() =>
        {
            Assert.That(filtered.Metadata.TotalCount, Is.EqualTo(1));
            Assert.That(filtered.Items.Single().MemberOrchardId, Is.EqualTo(seed.OrchardA));
            Assert.That(beyond.Items, Is.Empty);
            Assert.That(beyond.Metadata.TotalCount, Is.EqualTo(2));
            Assert.That(empty.Items, Is.Empty);
            Assert.That(empty.Metadata.TotalCount, Is.Zero);
        });
    }

    [Test]
    public async Task Page_MissingContractOrForeignItem_Returns404()
    {
        var seed = await SeedAsync(await LoginAsync());
        foreach (var path in new[]
        {
            $"/api/output-contracts/{Guid.NewGuid()}/fulfillment",
            $"/api/output-contracts/{seed.ContractId}/fulfillment?itemId={Guid.NewGuid()}"
        })
        {
            var response = await _client.GetAsync(path);
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(response.Content.Headers.ContentType!.MediaType, Is.EqualTo("application/problem+json"));
            var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(_json);
            Assert.Multiple(() =>
            {
                Assert.That(problem!.Extensions["errorCode"]!.ToString(), Is.EqualTo("OutputContract.NotFound"));
                Assert.That(problem.Extensions.ContainsKey("traceId"), Is.True);
            });
        }
    }

    [Test]
    public async Task Page_EnforcesAuthenticationAndRepresentativeRole()
    {
        var anonymous = await _client.GetAsync($"/api/output-contracts/{Guid.NewGuid()}/fulfillment");
        Assert.That(anonymous.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(anonymous.Content.Headers.ContentType!.MediaType, Is.EqualTo("application/problem+json"));
        var seed = await SeedAsync(await LoginAsync(Roles.OrchardOwner));
        var forbidden = await _client.GetAsync($"/api/output-contracts/{seed.ContractId}/fulfillment");
        Assert.That(forbidden.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(forbidden.Content.Headers.ContentType!.MediaType, Is.EqualTo("application/problem+json"));
    }

    [Test]
    public async Task Page_InvalidPagination_ReturnsValidationProblem()
    {
        await LoginAsync();
        var response = await _client.GetAsync($"/api/output-contracts/{Guid.NewGuid()}/fulfillment?pageSize=101");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(document.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ValidationFailed"));
        var errors = document.RootElement.GetProperty("validationErrors").EnumerateArray();
        Assert.That(errors.Any(x => x.GetProperty("field").GetString() == "pageSize" &&
            x.GetProperty("code").GetString() == "Common.PageSize.OutOfRange"), Is.True);
    }

    [Test]
    public async Task OwnerPage_ReturnsOnlyOwnedSafeContribution()
    {
        var seed = await SeedAsync(await LoginAsync(Roles.OrchardOwner));
        var response = await _client.GetAsync($"/api/orchards/{seed.OrchardA}/supply-contributions");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var page = await response.Content.ReadFromJsonAsync<PaginatedList<OrchardSupplyContributionResponse>>(_json);
        Assert.That(page, Is.Not.Null);
        var item = page!.Items.Single();
        Assert.Multiple(() =>
        {
            Assert.That(page.Metadata.TotalCount, Is.EqualTo(1));
            Assert.That(item.ContractId, Is.EqualTo(seed.ContractId));
            Assert.That(item.ContractItemId, Is.EqualTo(seed.ItemId));
            Assert.That(item.TotalCommitted, Is.EqualTo(30m));
            Assert.That(item.TotalAllocated, Is.EqualTo(90m));
            Assert.That(item.TotalDelivered, Is.EqualTo(50m));
            Assert.That(item.TotalAccepted, Is.EqualTo(30m));
            Assert.That(item.TotalRejected, Is.EqualTo(10m));
            Assert.That(item.PendingInspectionQuantity, Is.EqualTo(10m));
        });
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(json.RootElement.EnumerateObject().Select(x => x.Name), Is.EquivalentTo(_envelopeFields));
        var properties = json.RootElement.GetProperty("items")[0].EnumerateObject().Select(x => x.Name).ToList();
        Assert.That(properties, Is.EquivalentTo(_ownerFields));
    }

    // The orchard agreed to the deadline of its supply request; the contract with the buyer may allow more time after an amendment.
    [Test]
    public async Task OwnerPage_ShowsTheSupplyRequestDeadline_WhenTheContractDeadlineIsLater()
    {
        var owner = await LoginAsync(Roles.OrchardOwner);
        var seed = await SeedAsync(owner);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var item = await db.ContractItems.SingleAsync(i => i.Id == seed.ItemId);
            db.Entry(item).Property(i => i.DeliveryDeadline).CurrentValue = _day.AddDays(20);
            await db.SaveChangesAsync();
        }

        var own = await _client.GetFromJsonAsync<PaginatedList<OrchardSupplyContributionResponse>>($"/api/orchards/{seed.OrchardA}/supply-contributions", _json);
        await LoginAsync();
        var cooperative = await _client.GetFromJsonAsync<PaginatedList<ContractFulfillmentContributionResponse>>($"/api/output-contracts/{seed.ContractId}/fulfillment", _json);

        Assert.Multiple(() =>
        {
            Assert.That(own!.Items.Single().DeliveryDeadline, Is.EqualTo(_day.AddDays(5)));
            Assert.That(cooperative!.Items.Select(i => i.DeliveryDeadline), Is.All.EqualTo(_day.AddDays(20)));
        });
    }

    [Test]
    public async Task OwnerPage_ForeignOrMissingOrchard_Returns404()
    {
        var seed = await SeedAsync(await LoginAsync(Roles.OrchardOwner));
        await LoginAsync(Roles.OrchardOwner);
        foreach (var id in new[] { seed.OrchardA, Guid.NewGuid() })
        {
            var response = await _client.GetAsync($"/api/orchards/{id}/supply-contributions");
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(response.Content.Headers.ContentType!.MediaType, Is.EqualTo("application/problem+json"));
            var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(_json);
            Assert.Multiple(() =>
            {
                Assert.That(problem!.Extensions["errorCode"]!.ToString(), Is.EqualTo("MemberOrchard.NotFound"));
                Assert.That(problem.Extensions.ContainsKey("traceId"), Is.True);
            });
        }
    }

    [Test]
    public async Task OwnerPage_EnforcesRoleAndReturnsEmptyForeignItemFilter()
    {
        var anonymous = await _client.GetAsync($"/api/orchards/{Guid.NewGuid()}/supply-contributions");
        Assert.That(anonymous.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        var seed = await SeedAsync(await LoginAsync(Roles.OrchardOwner));
        var empty = await _client.GetAsync($"/api/orchards/{seed.OrchardA}/supply-contributions?itemId={Guid.NewGuid()}");
        Assert.That(empty.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var page = await empty.Content.ReadFromJsonAsync<PaginatedList<OrchardSupplyContributionResponse>>(_json);
        Assert.Multiple(() =>
        {
            Assert.That(page!.Items, Is.Empty);
            Assert.That(page.Metadata.TotalCount, Is.Zero);
        });
        await LoginAsync();
        var forbidden = await _client.GetAsync($"/api/orchards/{seed.OrchardA}/supply-contributions");
        Assert.That(forbidden.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(forbidden.Content.Headers.ContentType!.MediaType, Is.EqualTo("application/problem+json"));
    }

    [Test]
    public async Task OwnerPage_PaginatesFilteredContributions()
    {
        var seed = await SeedAsync(await LoginAsync(Roles.OrchardOwner));
        var firstResponse = await _client.GetAsync($"/api/orchards/{seed.OrchardA}/supply-contributions?itemId={seed.ItemId}&pageSize=1");
        var secondResponse = await _client.GetAsync($"/api/orchards/{seed.OrchardA}/supply-contributions?itemId={seed.ItemId}&pageSize=1&pageNumber=2");
        Assert.That(firstResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(secondResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var first = await firstResponse.Content.ReadFromJsonAsync<PaginatedList<OrchardSupplyContributionResponse>>(_json);
        var second = await secondResponse.Content.ReadFromJsonAsync<PaginatedList<OrchardSupplyContributionResponse>>(_json);
        Assert.Multiple(() =>
        {
            Assert.That(first!.Items.Single().ContractItemId, Is.EqualTo(seed.ItemId));
            Assert.That(second!.Items, Is.Empty);
            Assert.That(second.Metadata.TotalCount, Is.EqualTo(1));
        });
    }

    private async Task<PaginatedList<ContractFulfillmentContributionResponse>> GetPageAsync(Guid contractId, string query)
    {
        var response = await _client.GetAsync($"/api/output-contracts/{contractId}/fulfillment?{query}");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        return (await response.Content.ReadFromJsonAsync<PaginatedList<ContractFulfillmentContributionResponse>>(_json))!;
    }

    private async Task<Seed> SeedAsync(Guid actor)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var (orchard, zone, variety, season, _, unit) = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, actor, "PAGE");
        var suffix = Guid.NewGuid().ToString("N");
        var bLegacyCode = $"B-{suffix}".Trim().ToUpperInvariant();
        var b = MemberOrchard.Create($"Orchard B {suffix}", "Test Address");
        var cLegacyCode = $"C-{suffix}".Trim().ToUpperInvariant();
        var c = MemberOrchard.Create($"Withdrawn Only {suffix}", "Test Address");
        var created = OutputContract.Create($"P-{suffix}", "Private Buyer", _day, _day.AddMonths(1));
        Assert.That(created.IsSuccess, Is.True);
        var contract = created.Value;
        var item = contract.AddItem(variety.FruitTypeId, unit.Id, "Grade A", 100m, 10000m, _day.AddDays(5));
        Assert.That(item.IsSuccess, Is.True);
        var request = OrchardSupplyRequest.Create(contract.Id, $"PR-{suffix}");
        Assert.That(request.IsSuccess, Is.True);
        var first = request.Value.AddItem(item.Value.Id, 100m, "Grade A", _day, _day.AddDays(5));
        var second = request.Value.AddItem(item.Value.Id, 100m, "Grade A", _day, _day.AddDays(5));
        Assert.That(first.IsSuccess && second.IsSuccess, Is.True);
        var old = OutputCommitment.Create(orchard.Id, first.Value.Id, 20m, _day, _now, _day);
        var withdrawn = OutputCommitment.Create(c.Id, first.Value.Id, 20m, _day, _now, _day);
        Assert.That(old.IsSuccess && withdrawn.IsSuccess, Is.True);
        await db.AddRangeAsync(b, c, contract, request.Value, old.Value, withdrawn.Value);
        db.Entry(b).SetLegacyCatalogCode("OrchardCode", bLegacyCode);
        db.Entry(c).SetLegacyCatalogCode("OrchardCode", cLegacyCode);
        await db.SaveChangesAsync();
        db.Entry(old.Value).Property(x => x.DeletedAt).CurrentValue = _now;
        db.Entry(withdrawn.Value).Property(x => x.DeletedAt).CurrentValue = _now;
        await db.SaveChangesAsync();
        var activeFirst = OutputCommitment.Create(orchard.Id, first.Value.Id, 25m, _day, _now, _day);
        var activeSecond = OutputCommitment.Create(orchard.Id, second.Value.Id, 5m, _day, _now, _day);
        var allocation = ContractAllocation.Create(orchard.Id, first.Value.Id, 80m, _day);
        var secondAllocation = ContractAllocation.Create(orchard.Id, second.Value.Id, 10m, _day);
        var zeroAllocation = ContractAllocation.Create(b.Id, first.Value.Id, 0m, _day);
        Assert.That(activeFirst.IsSuccess && activeSecond.IsSuccess && allocation.IsSuccess && secondAllocation.IsSuccess && zeroAllocation.IsSuccess, Is.True);
        var inspected = DeliveryLot.Create($"QI-{suffix}", orchard.Id, first.Value.Id, season.Id, zone.Id, _day, 40m, _now,
            season, zone, contract, first.Value, item.Value, "Orchard collection point", allocation.Value);
        var pending = DeliveryLot.Create($"PE-{suffix}", orchard.Id, first.Value.Id, season.Id, zone.Id, _day, 10m, _now,
            season, zone, contract, first.Value, item.Value, "Orchard collection point", allocation.Value);
        Assert.That(inspected.IsSuccess && pending.IsSuccess, Is.True);
        Assert.That(inspected.Value.Receive(40m, null, _now, actor).IsSuccess, Is.True);
        Assert.That(inspected.Value.Inspect(30m, 10m, "Partial acceptance", _now, actor, rejectionReason: "Bruising",
            disposition: new RejectionDisposition(0m, 10m, 0m, null)).IsSuccess, Is.True);
        await db.AddRangeAsync(activeFirst.Value, activeSecond.Value, allocation.Value, secondAllocation.Value, zeroAllocation.Value, inspected.Value, pending.Value);
        await db.SaveChangesAsync();
        return new Seed(contract.Id, item.Value.Id, orchard.Id, b.Id, c.Id, contract.RowVersion);
    }
}
