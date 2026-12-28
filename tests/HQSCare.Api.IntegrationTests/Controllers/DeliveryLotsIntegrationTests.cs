using HQSCare.Application.Features.Operations.Contracts;
using Microsoft.AspNetCore.Hosting;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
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
public class DeliveryLotsIntegrationTests
{
    private sealed class OperationsFactory : CustomWebApplicationFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureServices(services => RequestFailureDiagnostics.Register(services,
                static context => context.Request.Path.Value?.EndsWith("/operations", StringComparison.Ordinal) == true));
        }
    }

    private OperationsFactory _factory = null!;
    private HttpClient _client = null!;
    [SetUp]
    public void SetUp()
    {
        _factory = new OperationsFactory();
        _client = _factory.CreateClient();
    }
    [TearDown]
    public async Task TearDownAsync()
    {
        _client?.Dispose();
        if (_factory is not null) { await _factory.DisposeAsync(); }
    }

    internal static async Task<(Guid Season, Guid Lot, string Staff, string Owner, Guid StaffId, DateOnly Harvest, Guid OwnerId, Guid Orchard)> CreateTraceLotAsync(
        CustomWebApplicationFactory factory, HttpClient client)
    {
        var (token, _, _, _, actor) = await client.CreateAndLoginUserAsync(factory, Roles.OrchardOwner);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        Guid orchardId;
        Guid zoneId;
        Guid seasonId;
        Guid supplyId;
        Guid contractId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var (orchard, zone, variety, season, _, _) = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, actor, "DELIVERY");
            var unit = await PhiHarvestTestData.KgUnitAsync(db);
            var day = HQSCare.Application.Common.Time.VietnamTime.GetVietnamToday(TimeProvider.System);
            var suffix = Guid.NewGuid().ToString("N");
            var contract = OutputContract.Create($"DL-{suffix}", "Private Buyer", day, day.AddMonths(1)).Value;
            var item = contract.AddItem(variety.FruitTypeId, unit.Id, "Grade A", 100m, 1000m, day.AddDays(10), variety.Id).Value;
            var request = OrchardSupplyRequest.Create(contract.Id, $"DR-{suffix}").Value;
            var supply = request.AddItem(item.Id, 100m, "Grade A", day, day.AddDays(10)).Value;
            request.Publish(day);
            await db.AddRangeAsync(contract, request);
            await db.SaveChangesAsync();
            orchardId = orchard.Id; zoneId = zone.Id; seasonId = season.Id; supplyId = supply.Id;
            contractId = contract.Id;
        }
        var commitmentResponse = await client.PostAsJsonAsync($"/api/orchards/{orchardId}/output-commitments",
            new { items = new[] { new { supplyRequestItemId = supplyId, quantity = 20m, notes = "Workflow commitment" } } });
        Assert.That(commitmentResponse.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        using var commitment = JsonDocument.Parse(await commitmentResponse.Content.ReadAsStringAsync());
        var (allocationActorToken, _, _, _, allocationActorId) = await client.CreateAndLoginUserAsync(factory, Roles.CooperativeRepresentative);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", allocationActorToken);
        var pairs = new[] { new AllocationPair(supplyId, orchardId, 5m) };
        await OfferTestData.CloseRegistrationForItemAsync(factory.Services, supplyId);
        var previewResponse = await client.PostAsJsonAsync($"/api/output-contracts/{contractId}/allocations/preview", new { pairs });
        Assert.That(previewResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK), await previewResponse.Content.ReadAsStringAsync());
        var preview = await previewResponse.Content.ReadFromJsonAsync<AllocationPreviewResponse>();
        Assert.That(preview, Is.Not.Null);
        var allocationResponse = await client.PutAsJsonAsync($"/api/output-contracts/{contractId}/allocations",
            new { pairs, preview!.SnapshotToken, preview.RowVersion, confirmBelowTarget = true, confirmAboveCommitment = true });
        Assert.That(allocationResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK), await allocationResponse.Content.ReadAsStringAsync());
        await OfferTestData.AcceptPendingAllocationsAsync(factory.Services, orchardId);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var harvestDate = HarvestRecordTestData.VietnamToday().AddDays(-1);
        var harvestId = await PhiHarvestTestData.SeedDeliverableHarvestAsync(factory, seasonId, actor, allocationActorId, harvestDate);
        var lotCode = $"LOT-{Guid.NewGuid():N}";
        var response = await client.PostAsJsonAsync($"/api/orchards/{orchardId}/delivery-lots", new
        {
            lotCode,
            supplyRequestItemId = supplyId,
            cropSeasonId = seasonId,
            zoneId,
            harvestRecordId = harvestId,
            deliveryDate = harvestDate.AddDays(1),
            deliveredQuantity = 10m,
            deliveryInformation = "Orchard collection point",
            confirmAboveAllocation = true
        });
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created), await response.Content.ReadAsStringAsync());
        using var created = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var lotId = created.RootElement.GetProperty("id").GetGuid();
        return (seasonId, lotId, allocationActorToken, token, allocationActorId, harvestDate, actor, orchardId);
    }

    [Test]
    public async Task SeasonOperations_ProductAlertIncludesStandaloneApplicationAndDeliveredLot()
    {
        var source = await CreateTraceLotAsync(_factory, _client);
        var (reviewer, _, _, _, reviewerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var season = await db.CropSeasons.SingleAsync(s => s.Id == source.Season);
        var revision = await PhiHarvestTestData.SeedApplicationAsync(db, season, source.OwnerId,
            source.StaffId, source.Harvest, 14);
        var product = await db.Set<PhiEvidenceRevision>().Where(e => e.Id == revision)
            .Select(e => e.Document!.InputProductId).SingleAsync();
        var path = $"/api/crop-seasons/{season.Id}/operations";
        var alert = new OperationInput(Guid.NewGuid(), "alert", "Direct evidence", SubjectId: product,
            Scope: "product", AssignedVerifierId: reviewerId);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", source.Staff);
        using var created = await _client.PostAsJsonAsync(path, alert);
        var diagnostics = created.StatusCode == HttpStatusCode.OK ? null :
            await _factory.Services.GetRequiredService<RequestFailureDiagnostics>().DescribeResponseAsync(created);
        Assert.That(created.StatusCode, Is.EqualTo(HttpStatusCode.OK), diagnostics);
        var report = (await _client.GetFromJsonAsync<SeasonWorkspace>(path))!;
        Assert.That(report.OnHold, Is.True);
        Assert.That(report.Investigations.Single(i => i.AlertId == alert.RequestId).LotId, Is.EqualTo(source.Lot));
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", reviewer);
        using var release = await _client.PostAsJsonAsync(path, new OperationInput(Guid.NewGuid(), "release", "Too early", alert.RequestId));
        Assert.That(release.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
    }

    [Test]
    public async Task SeasonOperations_LateApplicationRequiresInvestigationBeforeRelease()
    {
        var source = await CreateTraceLotAsync(_factory, _client);
        var (reviewer, _, _, _, reviewerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var season = await db.CropSeasons.SingleAsync(s => s.Id == source.Season);
        var product = InputProduct.Create($"Fixture {Guid.NewGuid():N}", "Pesticide", "Bottle",
            registrationCode: $"REG-{Guid.NewGuid():N}"[..12], preHarvestIntervalDays: 14);
        db.InputProducts.Add(product);
        await db.SaveChangesAsync();
        var path = $"/api/crop-seasons/{season.Id}/operations";
        var alert = new OperationInput(Guid.NewGuid(), "alert", "Field evidence", SubjectId: product.Id,
            Scope: "product", AssignedVerifierId: reviewerId);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", source.Staff);
        using var created = await _client.PostAsJsonAsync(path, alert);
        var diagnostics = created.StatusCode == HttpStatusCode.OK ? null :
            await _factory.Services.GetRequiredService<RequestFailureDiagnostics>().DescribeResponseAsync(created);
        Assert.That(created.StatusCode, Is.EqualTo(HttpStatusCode.OK), diagnostics);
        var before = (await _client.GetFromJsonAsync<SeasonWorkspace>(path))!;
        Assert.That(before.Investigations.Any(i => i.AlertId == alert.RequestId), Is.False);
        await PhiHarvestTestData.SeedApplicationAsync(db, season, source.OwnerId, source.StaffId, source.Harvest, 14, product.Id);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", source.Owner);
        var rowVersion = await db.DeliveryLots.Where(l => l.Id == source.Lot).Select(l => l.RowVersion).SingleAsync();
        using var cancel = await _client.PostAsJsonAsync($"/api/delivery-lots/{source.Lot}/cancel",
            new { rowVersion, reason = "Pending field evidence" });
        Assert.That(cancel.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That(await cancel.Content.ReadAsStringAsync(), Does.Contain("DeliveryLot.NotEditable"));
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", reviewer);
        var release = new OperationInput(Guid.NewGuid(), "release", "Reviewed", alert.RequestId);
        using var blocked = await _client.PostAsJsonAsync(path, release);
        Assert.That(blocked.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        var after = (await _client.GetFromJsonAsync<SeasonWorkspace>(path))!;
        Assert.That(after.Investigations.Single(i => i.AlertId == alert.RequestId).LotId, Is.EqualTo(source.Lot));
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", source.Staff);
        using var checkedLot = await _client.PostAsJsonAsync(path, new OperationInput(Guid.NewGuid(), "investigate",
            "Reviewed delivery", alert.RequestId, source.Lot, Detail: "Late evidence"));
        Assert.That(checkedLot.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", reviewer);
        using var released = await _client.PostAsJsonAsync(path, release);
        Assert.That(released.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task SeasonOperations_MixedSeasonsHoldEveryOriginAndRequireIndependentReconciliation()
    {
        var first = await CreateTraceLotAsync(_factory, _client);
        var second = await CreateTraceLotAsync(_factory, _client);
        var path = $"/api/crop-seasons/{first.Season}/operations";
        var other = $"/api/crop-seasons/{second.Season}/operations";
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", second.Owner);
        using var foreign = await _client.GetAsync(path);
        Assert.That(foreign.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        var ownerView = (await _client.GetFromJsonAsync<SeasonWorkspace>(other))!;
        Assert.That(ownerView.Harvests, Is.Not.Empty);
        Assert.That(ownerView.OtherSources, Is.Empty);
        Assert.That(ownerView.Trace, Is.Empty);

        async Task SubmitAsync(OperationInput item, bool reject = false, bool review = false)
        {
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", review ? second.Staff : first.Staff);
            using var result = await _client.PostAsJsonAsync(path, item);
            Assert.That(result.StatusCode, Is.EqualTo(reject ? HttpStatusCode.Conflict : HttpStatusCode.OK), item.Kind);
        }

        var branch = new OperationInput(Guid.NewGuid(), "move", "Branch", SubjectId: first.Lot, Kilograms: 4);
        await SubmitAsync(branch with { RequestId = second.Lot }, reject: true);
        await SubmitAsync(branch);
        var merge = new OperationInput(Guid.NewGuid(), "move", "Blend", SubjectId: second.Lot,
            DestinationId: branch.RequestId, Kilograms: 3);
        await SubmitAsync(merge);
        var view = (await _client.GetFromJsonAsync<SeasonWorkspace>(other))!;
        Assert.That(view.Harvests, Is.Empty);
        Assert.That(view.Grades, Is.Empty);
        var blend = view.Trace.Single(n => n.Id == branch.RequestId);
        Assert.That(blend.Sources, Is.EquivalentTo((Guid[])[first.Lot, second.Lot]));
        Assert.That(blend.AvailableKg, Is.EqualTo(7m));
        var alert = new OperationInput(Guid.NewGuid(), "alert", "Fixture", Scope: "season", AssignedVerifierId: second.StaffId);
        await SubmitAsync(alert);
        var another = branch with { RequestId = Guid.NewGuid(), SubjectId = second.Lot, Kilograms = 1 };
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", first.Staff);
        var held = (await _client.GetFromJsonAsync<SeasonWorkspace>(other))!;
        Assert.That(held.Trace.Single(n => n.Id == second.Lot).Held, Is.True);
        using var attempt = await _client.PostAsJsonAsync(other, another);
        Assert.That(attempt.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        var release = new OperationInput(Guid.NewGuid(), "release", "Verified", alert.RequestId);
        var investigate = new OperationInput(Guid.NewGuid(), "investigate", "Site", alert.RequestId, first.Lot, Detail: "Reviewed");
        await SubmitAsync(investigate);
        await SubmitAsync(release, reject: true, review: true);
        await SubmitAsync(investigate with { RequestId = Guid.NewGuid(), SubjectId = second.Lot });
        await SubmitAsync(release, review: true);
        using var permitted = await _client.PostAsJsonAsync(other, another);
        Assert.That(permitted.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var original = await db.CropSeasons.Include(a => a.Zone).SingleAsync(a => a.Id == first.Season);
        var legacy = alert with { RequestId = Guid.NewGuid() };
        db.Set<SeasonOperation>().Add(SeasonOperation.Record(first.Season, legacy.RequestId, first.StaffId, DateTimeOffset.UtcNow,
            "alert", JsonSerializer.Serialize(legacy), JsonSerializer.Serialize(new { Orchard = original.Zone!.MemberOrchardId, Variety = original.VarietyId })));
        await db.SaveChangesAsync();
        var reconcile = new OperationInput(Guid.NewGuid(), "reconcile", "Checked deliveries", legacy.RequestId);
        var unlock = release with { RequestId = Guid.NewGuid(), ParentId = legacy.RequestId };
        await SubmitAsync(unlock, reject: true, review: true);
        await SubmitAsync(reconcile, reject: true, review: true);
        await SubmitAsync(reconcile);
        await SubmitAsync(reconcile with { RequestId = Guid.NewGuid() }, reject: true);
        await SubmitAsync(unlock, reject: true, review: true);
        foreach (var lot in new[] { first.Lot, second.Lot })
        {
            await SubmitAsync(investigate with { RequestId = Guid.NewGuid(), ParentId = legacy.RequestId, SubjectId = lot });
        }
        await SubmitAsync(unlock, review: true);
    }

    [Test]
    public async Task SeasonOperations_VerifyCertificateAndTracePartialRecall()
    {
        var (seasonId, lotId, allocationActorToken, _, _, harvestDate, _, _) = await CreateTraceLotAsync(_factory, _client);
        var (reviewer, _, _, _, reviewerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var path = $"/api/crop-seasons/{seasonId}/operations";
        async Task<string> SendAsync(OperationInput data, bool conflict = false, bool review = false)
        {
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", review ? reviewer : allocationActorToken);
            using var result = await _client.PostAsJsonAsync(path, data);
            Assert.That(result.StatusCode, Is.EqualTo(conflict ? HttpStatusCode.Conflict : HttpStatusCode.OK), data.Kind);
            if (conflict)
            {
                return string.Empty;
            }
            return (await result.Content.ReadFromJsonAsync<OperationReceipt>())!.Outcome;
        }

        var certificate = new OperationInput(Guid.NewGuid(), "certificate", "Test certificate", Code: "C",
            Detail: "Fixture only", From: harvestDate, Through: harvestDate.AddDays(5));
        await SendAsync(certificate);
        var assessment = new OperationInput(Guid.NewGuid(), "assess", "Lot", certificate.RequestId, lotId);
        using var initial = JsonDocument.Parse(await SendAsync(assessment));
        Assert.That(initial.RootElement.GetProperty("MayClaim").GetBoolean(), Is.True);
        await SendAsync(new OperationInput(Guid.NewGuid(), "suspend", "Suspend site", certificate.RequestId,
            From: harvestDate, Through: harvestDate));
        using var suspended = JsonDocument.Parse(await SendAsync(assessment with { RequestId = Guid.NewGuid() }));
        Assert.That(suspended.RootElement.GetProperty("MayClaim").GetBoolean(), Is.False);
        var group = new OperationInput(Guid.NewGuid(), "group", "Fixture register", Code: "A",
            Detail: "Fixture issuer", From: harvestDate, Through: harvestDate.AddDays(10), GroupCode: "G");
        await SendAsync(group);
        var enrollment = new OperationInput(Guid.NewGuid(), "enroll", "Fixture site", group.RequestId, GroupCode: "G",
            From: harvestDate, Through: harvestDate.AddDays(4));
        await SendAsync(enrollment with { Through = harvestDate.AddDays(11) }, conflict: true);
        await SendAsync(enrollment);
        var covered = assessment with { RequestId = Guid.NewGuid(), ParentId = enrollment.RequestId };
        using var groupDecision = JsonDocument.Parse(await SendAsync(covered));
        Assert.That(groupDecision.RootElement.GetProperty("MayClaim").GetBoolean(), Is.True);
        var expired = certificate with { RequestId = Guid.NewGuid(), Through = harvestDate, Code = "Expired" };
        await SendAsync(expired);
        var checkExpiry = assessment with { RequestId = Guid.NewGuid(), ParentId = expired.RequestId };
        using var before = JsonDocument.Parse(await SendAsync(checkExpiry));
        Assert.That(before.RootElement.GetProperty("MayClaim").GetBoolean(), Is.False);
        var confirm = new OperationInput(Guid.NewGuid(), "confirm", "Issuer confirmation", expired.RequestId, lotId,
            Detail: "Fixture issuer", From: harvestDate.AddDays(1));
        await SendAsync(confirm, conflict: true);
        await SendAsync(confirm with { From = harvestDate }, conflict: true, review: true);
        await SendAsync(confirm, review: true);
        using var after = JsonDocument.Parse(await SendAsync(checkExpiry with { RequestId = Guid.NewGuid() }));
        Assert.That(after.RootElement.GetProperty("MayClaim").GetBoolean(), Is.True);
        await SendAsync(new OperationInput(Guid.NewGuid(), "narrow", "Local restriction", enrollment.RequestId,
            From: harvestDate, Through: harvestDate));
        using var limited = JsonDocument.Parse(await SendAsync(covered with { RequestId = Guid.NewGuid() }));
        Assert.That(limited.RootElement.GetProperty("MayClaim").GetBoolean(), Is.False);
        var alert = new OperationInput(Guid.NewGuid(), "alert", "Review", SubjectId: lotId,
            Scope: "lot", AssignedVerifierId: reviewerId);
        await SendAsync(alert);
        var release = new OperationInput(Guid.NewGuid(), "release", "Reviewed", alert.RequestId);
        await SendAsync(release, conflict: true, review: true);
        var investigation = new OperationInput(Guid.NewGuid(), "investigate", "Check", alert.RequestId, lotId, Detail: "Inspected");
        await SendAsync(investigation);
        await SendAsync(release, review: true);
        var split = new OperationInput(Guid.NewGuid(), "move", "Split", SubjectId: lotId, Kilograms: 7);
        await SendAsync(split);
        await SendAsync(split);
        await SendAsync(split with { RequestId = Guid.NewGuid() }, conflict: true);
        var recall = new OperationInput(Guid.NewGuid(), "recall", "Stop sale", SubjectId: split.RequestId, AssignedVerifierId: reviewerId);
        var quantities = JsonSerializer.Deserialize<Dictionary<Guid, decimal>>(await SendAsync(recall));
        Assert.That(quantities![lotId], Is.EqualTo(7m));
        await SendAsync(new OperationInput(Guid.NewGuid(), "contact", "Contact log", recall.RequestId, lotId));
        var receipt = new OperationInput(Guid.NewGuid(), "receive", "Returned", recall.RequestId, lotId, Kilograms: 6);
        await SendAsync(receipt);
        await SendAsync(receipt);
        var close = new OperationInput(Guid.NewGuid(), "close", "Verified", recall.RequestId);
        await SendAsync(close, conflict: true, review: true);
        await SendAsync(receipt with { RequestId = Guid.NewGuid(), Kilograms = 4 }, conflict: true);
        await SendAsync(receipt with { RequestId = Guid.NewGuid(), Kilograms = 1 });
        await SendAsync(close, conflict: true);
        await SendAsync(close, review: true);
        var remaining = recall with { RequestId = Guid.NewGuid(), SubjectId = lotId };
        var rest = JsonSerializer.Deserialize<Dictionary<Guid, decimal>>(await SendAsync(remaining));
        Assert.That(rest![lotId], Is.EqualTo(3m));
        await SendAsync(new OperationInput(Guid.NewGuid(), "contact", "Second notice", remaining.RequestId, lotId));
        await SendAsync(new OperationInput(Guid.NewGuid(), "receive", "Balance returned", remaining.RequestId, lotId, Kilograms: 3));
        await SendAsync(close with { RequestId = Guid.NewGuid(), ParentId = remaining.RequestId }, review: true);
        await SendAsync(split with { RequestId = Guid.NewGuid(), Kilograms = 1m }, conflict: true);
    }

    [Test]
    public async Task Create_AllocatedSource_RoundTripsInformationAuditAndRecipientJob()
    {
        var (token, _, _, _, actor) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        Guid orchardId;
        Guid zoneId;
        Guid seasonId;
        Guid supplyId;
        Guid contractId;
        Guid itemId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var (orchard, zone, variety, season, _, _) = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, actor, "DELIVERY");
            var day = HQSCare.Application.Common.Time.VietnamTime.GetVietnamToday(TimeProvider.System);
            var suffix = Guid.NewGuid().ToString("N");
            var contract = OutputContract.Create($"DL-{suffix}", "Private Buyer", day, day.AddMonths(1)).Value;
            var item = contract.AddItem(variety.FruitTypeId, (await PhiHarvestTestData.KgUnitAsync(db)).Id, "Grade A", 100m, 1000m, day.AddDays(10), variety.Id).Value;
            var request = OrchardSupplyRequest.Create(contract.Id, $"DR-{suffix}").Value;
            var supply = request.AddItem(item.Id, 100m, "Grade A", day, day.AddDays(10)).Value;
            request.Publish(day);
            await db.AddRangeAsync(contract, request);
            await db.SaveChangesAsync();
            orchardId = orchard.Id; zoneId = zone.Id; seasonId = season.Id; supplyId = supply.Id;
            contractId = contract.Id; itemId = item.Id;
        }
        var commitmentResponse = await _client.PostAsJsonAsync($"/api/orchards/{orchardId}/output-commitments",
            new { items = new[] { new { supplyRequestItemId = supplyId, quantity = 20m, notes = "Workflow commitment" } } });
        Assert.That(commitmentResponse.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        using var commitment = JsonDocument.Parse(await commitmentResponse.Content.ReadAsStringAsync());
        var commitmentId = commitment.RootElement.GetProperty("items")[0].GetProperty("id").GetGuid();
        var commitmentToken = commitment.RootElement.GetProperty("items")[0].GetProperty("rowVersion").GetString();
        var (allocationActorToken, _, _, _, allocationActorId) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", allocationActorToken);
        var pairs = new[] { new AllocationPair(supplyId, orchardId, 5m) };
        await OfferTestData.CloseRegistrationForItemAsync(_factory.Services, supplyId);
        var previewResponse = await _client.PostAsJsonAsync($"/api/output-contracts/{contractId}/allocations/preview", new { pairs });
        Assert.That(previewResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var preview = await previewResponse.Content.ReadFromJsonAsync<AllocationPreviewResponse>();
        Assert.That(preview, Is.Not.Null);
        var allocationResponse = await _client.PutAsJsonAsync($"/api/output-contracts/{contractId}/allocations",
            new { pairs, preview!.SnapshotToken, preview.RowVersion, confirmBelowTarget = true, confirmAboveCommitment = true });
        Assert.That(allocationResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        await OfferTestData.AcceptPendingAllocationsAsync(_factory.Services, orchardId);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var harvestDate = HarvestRecordTestData.VietnamToday().AddDays(-1);
        var harvestId = await PhiHarvestTestData.SeedDeliverableHarvestAsync(_factory, seasonId, actor, allocationActorId, harvestDate);
        var lotCode = $"LOT-{Guid.NewGuid():N}";
        var response = await _client.PostAsJsonAsync($"/api/orchards/{orchardId}/delivery-lots", new
        {
            lotCode,
            supplyRequestItemId = supplyId,
            cropSeasonId = seasonId,
            zoneId,
            harvestRecordId = harvestId,
            deliveryDate = harvestDate.AddDays(1),
            deliveredQuantity = 10m,
            deliveryInformation = "Orchard collection point",
            confirmAboveAllocation = true
        });
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created), await response.Content.ReadAsStringAsync());
        using var created = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var lotId = created.RootElement.GetProperty("id").GetGuid();
        Assert.That(created.RootElement.GetProperty("rowVersion").GetBytesFromBase64(), Has.Length.EqualTo(8));
        var detailResponse = await _client.GetAsync(response.Headers.Location);
        Assert.That(detailResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var detailText = await detailResponse.Content.ReadAsStringAsync();
        using var detail = JsonDocument.Parse(detailText);
        Assert.Multiple(() =>
        {
            Assert.That(detail.RootElement.GetProperty("lotCode").GetString(), Is.EqualTo(lotCode));
            Assert.That(detail.RootElement.GetProperty("deliveryInformation").GetString(), Is.EqualTo("Orchard collection point"));
            Assert.That(detail.RootElement.GetProperty("deliveredQuantity").GetDecimal(), Is.EqualTo(10m));
            Assert.That(detail.RootElement.GetProperty("phiAssessment").GetProperty("status").GetString(), Is.EqualTo("Compliant"));
            Assert.That(detailText, Does.Not.Contain("buyerName").And.Not.Contain("agreedUnitPrice").And.Not.Contain("Private Buyer"));
        });
        using var verification = _factory.Services.CreateScope();
        var verifyDb = verification.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await verifyDb.ChangeHistories.CountAsync(h => h.EntityId == lotId && h.Action == "Create"), Is.EqualTo(1));
        Assert.That(await verifyDb.HarvestRecords.Where(h => h.Id == harvestId).Select(h => h.TotalHarvestedQuantity).SingleAsync(), Is.EqualTo(100m), "A delivery never changes the harvest.");
        Assert.That(await verifyDb.Database.SqlQuery<int>($"SELECT COUNT(*) AS [Value] FROM Fe02NotificationJobs WHERE TargetId={lotId} AND EventKind='DeliveryRecorded'").SingleAsync(), Is.EqualTo(1));
        var listResponse = await _client.GetAsync($"/api/delivery-lots?orchardId={orchardId}&pageSize=1");
        Assert.That(listResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var page = JsonDocument.Parse(await listResponse.Content.ReadAsStringAsync());
        Assert.That(page.RootElement.GetProperty("items").GetArrayLength(), Is.EqualTo(1));
        var tokenBeforeInspection = detail.RootElement.GetProperty("rowVersion").GetString();
        var inspectBody = new
        {
            rowVersion = tokenBeforeInspection,
            acceptedQuantity = 8m,
            rejectedQuantity = 2m,
            qualityResult = "Partial acceptance",
            rejectionReason = "Bruising",
            returnedQuantity = 2m
        };
        Assert.That((await _client.PostAsJsonAsync($"/api/delivery-lots/{lotId}/inspect", inspectBody)).StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        var (foreignToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", foreignToken);
        Assert.That((await _client.GetAsync($"/api/delivery-lots/{lotId}")).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        using (var foreignPage = JsonDocument.Parse(await _client.GetStringAsync($"/api/delivery-lots?orchardId={orchardId}")))
        {
            Assert.That(foreignPage.RootElement.GetProperty("items").GetArrayLength(), Is.Zero);
        }
        var (htxToken, _, _, _, inspector) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", htxToken);
        var receipt = await _client.PostAsJsonAsync($"/api/delivery-lots/{lotId}/receipt", new { rowVersion = tokenBeforeInspection, receivedQuantity = 10m });
        Assert.That(receipt.StatusCode, Is.EqualTo(HttpStatusCode.OK), await receipt.Content.ReadAsStringAsync());
        using (var receiptJson = JsonDocument.Parse(await receipt.Content.ReadAsStringAsync()))
        {
            inspectBody = inspectBody with { rowVersion = receiptJson.RootElement.GetProperty("rowVersion").GetString() };
        }
        var inspectionResponses = await Task.WhenAll(_client.PostAsJsonAsync($"/api/delivery-lots/{lotId}/inspect", inspectBody),
            _client.PostAsJsonAsync($"/api/delivery-lots/{lotId}/inspect", inspectBody));
        Assert.That(inspectionResponses.Select(r => r.StatusCode), Is.EquivalentTo((HttpStatusCode[])[HttpStatusCode.OK, HttpStatusCode.Conflict]));
        var inspectedResponse = inspectionResponses.Single(r => r.StatusCode == HttpStatusCode.OK);
        Assert.That(inspectedResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK), await inspectedResponse.Content.ReadAsStringAsync());
        using var inspected = JsonDocument.Parse(await inspectedResponse.Content.ReadAsStringAsync());
        Assert.That(inspected.RootElement.GetProperty("acceptedQuantity").GetDecimal(), Is.EqualTo(8m));
        Assert.That((await _client.PostAsJsonAsync($"/api/delivery-lots/{lotId}/inspect", inspectBody)).StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        var reinspect = await _client.PostAsJsonAsync($"/api/delivery-lots/{lotId}/inspect", inspectBody with
        { rowVersion = inspected.RootElement.GetProperty("rowVersion").GetString() });
        Assert.That(reinspect.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await reinspect.Content.ReadAsStringAsync(), Does.Contain("DeliveryLot.InvalidStatusForInspection"));
        var persisted = await verifyDb.DeliveryLots.AsNoTracking().SingleAsync(l => l.Id == lotId);
        Assert.That(persisted.InspectedBy, Is.EqualTo(inspector));
        Assert.That(persisted.AcceptedQuantity + persisted.RejectedQuantity, Is.EqualTo(persisted.DeliveredQuantity));
        Assert.That(await verifyDb.Notifications.CountAsync(n => n.ReferenceRecordId == lotId && n.EventType == "DeliveryInspected"), Is.EqualTo(1));
        Assert.That(await verifyDb.ChangeHistories.CountAsync(h => h.EntityId == lotId), Is.EqualTo(3));
        using var fulfillment = JsonDocument.Parse(await _client.GetStringAsync($"/api/output-contracts/{contractId}/fulfillment/summary?itemId={itemId}"));
        var totals = fulfillment.RootElement.GetProperty("items")[0];
        Assert.Multiple(() =>
        {
            Assert.That(totals.GetProperty("totalDelivered").GetDecimal(), Is.EqualTo(10m));
            Assert.That(totals.GetProperty("totalAccepted").GetDecimal(), Is.EqualTo(8m));
            Assert.That(totals.GetProperty("totalRejected").GetDecimal(), Is.EqualTo(2m));
            Assert.That(totals.GetProperty("pendingInspectionQuantity").GetDecimal(), Is.Zero);
            Assert.That(totals.GetProperty("remainingQuantity").GetDecimal(), Is.EqualTo(92m));
        });
        var today = HQSCare.Application.Common.Time.VietnamTime.GetVietnamToday(TimeProvider.System);
        Guid pendingId;
        using (var reservationScope = _factory.Services.CreateScope())
        {
            var reservationDb = reservationScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var supplementary = SupplementaryRequest.Create(itemId, orchardId, 92m, today, today.AddDays(-1), 8m, 100m,
                "Expired request with pending QC").Value;
            reservationDb.SupplementaryRequests.Add(supplementary);
            await reservationDb.SaveChangesAsync();
            var source = await reservationScope.ServiceProvider.GetRequiredService<HQSCare.Application.Features.DeliveryLots.IDeliveryMutationContext>()
                .LoadSourceAsync(orchardId, supplyId, seasonId, zoneId, null, supplementary.Id, actor, contractId, CancellationToken.None);
            Assert.That(source.IsSuccess, Is.True);
            var s = source.Value;
            var pending = DeliveryLot.Create($"PENDING-{Guid.NewGuid():N}", orchardId, supplyId, seasonId, zoneId, today,
                92m, TimeProvider.System.GetUtcNow(), s.Season, s.Zone, s.Contract, s.SupplyItem, s.ContractItem,
                "Pending supplementary delivery", s.Allocation, supplementary.Id, supplementary).Value;
            reservationDb.DeliveryLots.Add(pending);
            await reservationDb.SaveChangesAsync();
            pendingId = pending.Id;
        }
        var supplementaryPath = $"/api/output-contracts/{contractId}/items/{itemId}/supplementary-requests";
        var supplementBody = new
        {
            recipients = new[] { new { memberOrchardId = orchardId, additionalQuantity = 1m } },
            deliveryDeadline = today.AddDays(1),
            responseInformation = "Replacement request",
            notes = (string?)null
        };
        var reserved = await _client.PostAsJsonAsync(supplementaryPath, supplementBody);
        Assert.That(reserved.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await reserved.Content.ReadAsStringAsync(), Does.Contain("SupplementaryRequest.QuantityExceedsRemaining"));
        using (var rejectionScope = _factory.Services.CreateScope())
        {
            var rejectionDb = rejectionScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var pending = await rejectionDb.DeliveryLots.SingleAsync(l => l.Id == pendingId);
            Assert.That(pending.Receive(92m, "Test weighing", TimeProvider.System.GetUtcNow(), inspector).IsSuccess, Is.True);
            Assert.That(pending.Inspect(0m, 92m, "Rejected", TimeProvider.System.GetUtcNow(), inspector,
                rejectionReason: "Quality failure", disposition: new RejectionDisposition(0m, 92m, 0m, null)).IsSuccess, Is.True);
            await rejectionDb.SaveChangesAsync();
        }
        var released = await _client.PostAsJsonAsync(supplementaryPath, supplementBody);
        Assert.That(released.StatusCode, Is.EqualTo(HttpStatusCode.Created), "Only finished QC may release the pending reservation.");
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var contributionsText = await _client.GetStringAsync($"/api/orchards/{orchardId}/supply-contributions?itemId={itemId}");
        using var contributions = JsonDocument.Parse(contributionsText);
        Assert.That(contributions.RootElement.GetProperty("items")[0].GetProperty("totalAccepted").GetDecimal(), Is.EqualTo(8m));
        Assert.That(contributionsText, Does.Not.Contain("buyerName").And.Not.Contain("agreedUnitPrice"));
        // AMENDMENT-v0.8 F6: once the allocation is accepted the commitment can no longer be withdrawn.
        var withdraw = await _client.PostAsJsonAsync($"/api/orchards/{orchardId}/output-commitments/{commitmentId}/withdraw",
            new { rowVersion = commitmentToken, reason = "Workflow withdrawal" });
        Assert.That(withdraw.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That(await withdraw.Content.ReadAsStringAsync(), Does.Contain("OutputCommitment.AllocationAccepted"));
        using var withdrawnContributions = JsonDocument.Parse(await _client.GetStringAsync($"/api/orchards/{orchardId}/supply-contributions?itemId={itemId}"));
        var ownerTotals = withdrawnContributions.RootElement.GetProperty("items")[0];
        Assert.Multiple(() =>
        {
            Assert.That(ownerTotals.GetProperty("totalCommitted").GetDecimal(), Is.EqualTo(20m));
            Assert.That(ownerTotals.GetProperty("totalAllocated").GetDecimal(), Is.EqualTo(5m));
            Assert.That(ownerTotals.GetProperty("totalDelivered").GetDecimal(), Is.EqualTo(102m));
            Assert.That(ownerTotals.GetProperty("totalAccepted").GetDecimal(), Is.EqualTo(8m));
            Assert.That(ownerTotals.GetProperty("totalRejected").GetDecimal(), Is.EqualTo(94m));
            Assert.That(ownerTotals.GetProperty("pendingInspectionQuantity").GetDecimal(), Is.Zero);
        });
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", htxToken);
        using var htxContributions = JsonDocument.Parse(await _client.GetStringAsync($"/api/output-contracts/{contractId}/fulfillment?itemId={itemId}&orchardId={orchardId}"));
        var htxTotals = htxContributions.RootElement.GetProperty("items")[0];
        Assert.That(htxTotals.GetProperty("totalCommitted").GetDecimal(), Is.EqualTo(20m));
        Assert.That(htxTotals.GetProperty("totalAccepted").GetDecimal(), Is.EqualTo(8m));
        using var finalSummary = JsonDocument.Parse(await _client.GetStringAsync($"/api/output-contracts/{contractId}/fulfillment/summary?itemId={itemId}"));
        Assert.That(finalSummary.RootElement.GetProperty("items")[0].GetProperty("remainingQuantity").GetDecimal(), Is.EqualTo(92m));
    }

    [Test]
    public async Task Create_AnonymousOrRepresentative_IsDenied()
    {
        var path = $"/api/orchards/{Guid.NewGuid()}/delivery-lots";
        Assert.That((await _client.PostAsJsonAsync(path, new { })).StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        Assert.That((await _client.PostAsJsonAsync(path, new { })).StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }
}
