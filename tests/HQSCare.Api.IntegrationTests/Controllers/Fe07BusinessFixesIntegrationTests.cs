using System.Collections.Concurrent;
using System.Data.Common;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Dashboards.Contracts;
using HQSCare.Application.Features.Notifications.Contracts;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
[NonParallelizable]
public sealed class Fe07BusinessFixesIntegrationTests
{
    private static readonly DateOnly BusinessDate = new(2095, 1, 1);
    private static readonly DateTimeOffset EventTime = new(2095, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private CustomWebApplicationFactory _factory = null!;
    private HttpClient _client = null!;

    [OneTimeSetUp]
    public void BeforeAll() => _factory = new CustomWebApplicationFactory();

    [SetUp]
    public void BeforeEach() => _client = _factory.CreateClient();

    [TearDown]
    public void AfterEach() => _client.Dispose();

    [OneTimeTearDown]
    public void AfterAll() => _factory.Dispose();

    [TestCase(false)]
    [TestCase(true)]
    public async Task ContractProgress_PreservesItemsAndUnitsAcrossAllDashboardReads(bool differentUnits)
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (token, _, _, _, htxId) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var (orchard, zone, variety, season, _, unit) = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId, "ITEM_PROGRESS");
        var secondUnit = differentUnits ? Unit.Create($"U{Guid.NewGuid():N}"[..8], "Tonne", "TAN") : unit;
        if (differentUnits) { db.Units.Add(secondUnit); }
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var contract = OutputContract.Create($"P{suffix}", "Progress buyer", BusinessDate, BusinessDate.AddDays(40)).Value;
        var first = contract.AddItem(variety.FruitTypeId, unit.Id, "First quality", 100m, 1m, BusinessDate.AddDays(10), variety.Id).Value;
        var secondRequired = differentUnits ? 1m : 100m;
        var second = contract.AddItem(variety.FruitTypeId, secondUnit.Id, "Second quality", secondRequired, 1m, BusinessDate.AddDays(20), variety.Id).Value;
        db.OutputContracts.Add(contract);
        var request = OrchardSupplyRequest.Create(contract.Id, $"S{suffix}").Value;
        var firstRequest = request.AddItem(first.Id, 100m, "First quality", BusinessDate, first.DeliveryDeadline).Value;
        var secondRequest = request.AddItem(second.Id, secondRequired, "Second quality", BusinessDate, second.DeliveryDeadline).Value;
        Assert.That(request.Publish(BusinessDate).IsSuccess, Is.True);
        db.OrchardSupplyRequests.Add(request);
        var allocation = ContractAllocation.Create(orchard.Id, firstRequest.Id, 200m, BusinessDate).Value;
        var secondAllocation = ContractAllocation.Create(orchard.Id, secondRequest.Id, secondRequired, BusinessDate).Value;
        await db.ContractAllocations.AddRangeAsync(allocation, secondAllocation);
        var acceptedAmount = differentUnits ? 100m : 200m;
        var lot = DeliveryLot.Create($"L{suffix}", orchard.Id, firstRequest.Id, season.Id, zone.Id, BusinessDate,
            acceptedAmount, EventTime, season, zone, contract, firstRequest, first, "Delivery", allocation).Value;
        Assert.That(lot.Inspect(acceptedAmount, 0m, "Accepted", EventTime, htxId).IsSuccess, Is.True);
        var pending = DeliveryLot.Create($"N{suffix}", orchard.Id, secondRequest.Id, season.Id, zone.Id, BusinessDate,
            secondRequired, EventTime, season, zone, contract, secondRequest, second, "Pending", secondAllocation).Value;
        var cancelled = DeliveryLot.Create($"C{suffix}", orchard.Id, secondRequest.Id, season.Id, zone.Id, BusinessDate,
            secondRequired, EventTime, season, zone, contract, secondRequest, second, "Cancelled", secondAllocation).Value;
        Assert.That(cancelled.Cancel("Cancelled before inspection", EventTime).IsSuccess, Is.True);
        await db.DeliveryLots.AddRangeAsync(lot, pending, cancelled);
        await db.SaveChangesAsync();

        var dashboard = await _client.GetFromJsonAsync<CooperativeCoordinationDashboardResponse>(
            "/api/dashboards/cooperative-coordination?boundedLimit=20", TestJsonOptions.CaseInsensitive);
        Assert.That(dashboard, Is.Not.Null);
        AssertProgress(dashboard!.OutputContracts.Items.Single(item => item.Id == contract.Id).Progress);
        var page = await _client.GetFromJsonAsync<PaginatedList<CooperativeIndicatorItemResponse>>(
            "/api/dashboards/cooperative-coordination/indicators/OutputContracts?pageSize=100", TestJsonOptions.CaseInsensitive);
        var row = page!.Items.Single(item => item.Id == contract.Id);
        Assert.That(row.AdditionalInfo, Is.Null);
        AssertProgress(row.ContractProgress!);
        var detail = await _client.GetFromJsonAsync<SafeRecordDetailResponse>(
            $"/api/dashboards/records/OutputContract/{contract.Id}", TestJsonOptions.CaseInsensitive);
        AssertProgress(detail!.OutputContract!.Progress);

        void AssertProgress(ContractProgressResponse progress)
        {
            var a = progress.Items.Single(item => item.ContractItemId == first.Id);
            var b = progress.Items.Single(item => item.ContractItemId == second.Id);
            Assert.Multiple(() =>
            {
                Assert.That(progress.TotalItemsCount, Is.EqualTo(2));
                Assert.That(progress.FulfilledItemsCount, Is.EqualTo(1));
                Assert.That(a.UnitId, Is.EqualTo(unit.Id));
                Assert.That(a.AcceptedQuantity, Is.EqualTo(acceptedAmount));
                Assert.That(a.ShortfallQuantity, Is.Zero);
                Assert.That(b.UnitId, Is.EqualTo(secondUnit.Id));
                Assert.That(b.UnitName, Is.EqualTo(secondUnit.Name));
                Assert.That(b.RequiredQuantity, Is.EqualTo(secondRequired));
                Assert.That(b.AcceptedQuantity, Is.Zero);
                Assert.That(b.ShortfallQuantity, Is.EqualTo(secondRequired));
                Assert.That(b.DeliveryDeadline, Is.EqualTo(second.DeliveryDeadline));
                Assert.That(b.QualityCriteria, Is.EqualTo("Second quality"));
                Assert.That(typeof(ContractItemProgressResponse).GetProperty("Grade"), Is.Null);
            });
        }
    }

    [Test]
    public async Task ContractProgress_MoreThanPreviewLimit_RetainsFullCountAndFullSummaryRead()
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var (_, _, variety, _, _, unit) = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId, "BOUNDED_PROGRESS");
        var contract = OutputContract.Create($"B{Guid.NewGuid():N}"[..12], "Bounded buyer", BusinessDate, BusinessDate.AddDays(40)).Value;
        for (var index = 0; index < 21; index++)
        {
            Assert.That(contract.AddItem(variety.FruitTypeId, unit.Id, $"Quality {index}", 1m, 1m, BusinessDate.AddDays(index)).IsSuccess, Is.True);
        }
        db.OutputContracts.Add(contract);
        await db.SaveChangesAsync();
        var detail = await _client.GetFromJsonAsync<SafeRecordDetailResponse>(
            $"/api/dashboards/records/OutputContract/{contract.Id}", TestJsonOptions.CaseInsensitive);
        Assert.Multiple(() =>
        {
            Assert.That(detail!.OutputContract!.Progress.TotalItemsCount, Is.EqualTo(21));
            Assert.That(detail.OutputContract.Progress.FulfilledItemsCount, Is.Zero);
            Assert.That(detail.OutputContract.Progress.Items, Has.Count.EqualTo(20));
        });
        var response = await _client.GetAsync($"/api/output-contracts/{contract.Id}/fulfillment/summary");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(document.RootElement.GetProperty("items").GetArrayLength(), Is.EqualTo(21));
    }

    [Test]
    public async Task Shortages_ReservedReusableToolIsExcludedButNegativeConsumableRemains()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var (orchard, _, _, _, _, unit) = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId, "TOOL_SHORTAGE");
        var tool = InventoryItem.CreateReusableTool(orchard.Id, "Reserved tool", unit.Id).Value;
        Assert.That(tool.RecordToolPurchase(4, 1m, EventTime).IsSuccess, Is.True);
        Assert.That(tool.UpdateToolStatus(ToolStatus.Available, ToolStatus.Reserved, 1, EventTime).IsSuccess, Is.True);
        var material = InventoryItem.CreateConsumableMaterial(orchard.Id, "Short material", unit.Id).Value;
        Assert.That(material.ReserveMaterial(2m).IsSuccess, Is.True);
        await db.InventoryItems.AddRangeAsync(tool, material);
        await db.SaveChangesAsync();
        var dashboard = await _client.GetFromJsonAsync<OrchardOperationalDashboardResponse>(
            "/api/dashboards/orchard-operational", TestJsonOptions.CaseInsensitive);
        var page = await _client.GetFromJsonAsync<PaginatedList<OrchardIndicatorItemResponse>>(
            "/api/dashboards/orchard-operational/indicators/InventoryShortages", TestJsonOptions.CaseInsensitive);
        Assert.Multiple(() =>
        {
            Assert.That(dashboard!.InventoryShortages.TotalCount, Is.EqualTo(1));
            Assert.That(dashboard.InventoryShortages.Items.Single().Id, Is.EqualTo(material.Id));
            Assert.That(page!.Metadata.TotalCount, Is.EqualTo(1));
            Assert.That(page.Items.Single().Id, Is.EqualTo(material.Id));
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task CampaignStart_UsesBusinessDateOrNullNeverCreatedTimestamp(bool legacyMissingDate)
    {
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        DateOnly? expected = legacyMissingDate ? null : BusinessDate;
        var campaign = InputCampaign.Create($"Start {Guid.NewGuid():N}", InputCampaignMode.DemandCollection,
            "Supplier", BusinessDate.AddDays(10), registrationStartDate: expected).Value;
        db.InputCampaigns.Add(campaign);
        // Persist an existing Open campaign directly: this regression covers read semantics, not publish validation.
        db.Entry(campaign).Property(item => item.Status).CurrentValue = InputCampaignStatus.Open;
        await db.SaveChangesAsync();
        var overview = await _client.GetFromJsonAsync<CooperativeCoordinationDashboardResponse>(
            "/api/dashboards/cooperative-coordination?boundedLimit=20", TestJsonOptions.CaseInsensitive);
        var detail = await _client.GetFromJsonAsync<SafeRecordDetailResponse>(
            $"/api/dashboards/records/InputCampaign/{campaign.Id}", TestJsonOptions.CaseInsensitive);
        Assert.Multiple(() =>
        {
            Assert.That(overview!.ActiveCampaigns.Items.Single(item => item.Id == campaign.Id).RegistrationStartDate, Is.EqualTo(expected));
            Assert.That(detail!.InputCampaign!.StartDate, Is.EqualTo(expected));
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task CommitmentNotification_HtxReadsExactActiveOrWithdrawnTargetOwnerCannot(bool withdrawn)
    {
        var (ownerToken, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (token, _, _, _, htxId) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var (orchard, _, variety, _, _, unit) = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId, "COMMIT_TARGET");
        var contract = OutputContract.Create($"T{Guid.NewGuid():N}"[..12], "Private commercial buyer", BusinessDate, BusinessDate.AddDays(40)).Value;
        var item = contract.AddItem(variety.FruitTypeId, unit.Id, "Quality", 10m, 123m, BusinessDate.AddDays(10)).Value;
        db.OutputContracts.Add(contract);
        var request = OrchardSupplyRequest.Create(contract.Id, $"R{Guid.NewGuid():N}"[..12]).Value;
        var requestItem = request.AddItem(item.Id, 10m, "Quality", BusinessDate, item.DeliveryDeadline).Value;
        db.OrchardSupplyRequests.Add(request);
        var commitment = OutputCommitment.Create(orchard.Id, requestItem.Id, 5m, BusinessDate, EventTime, BusinessDate, "Private note").Value;
        if (withdrawn) { Assert.That(commitment.Withdraw(BusinessDate, EventTime, BusinessDate).IsSuccess, Is.True); }
        db.OutputCommitments.Add(commitment);
        var notification = Notification.Create(htxId, "CommitmentChanged", "Commitment changed", EventTime, "OutputCommitment", commitment.Id);
        var missing = Notification.Create(htxId, "CommitmentChanged", "Missing commitment", EventTime, "OutputCommitment", Guid.NewGuid());
        var ownerNotification = Notification.Create(ownerId, "CommitmentChanged", "Owner cannot use HTX target", EventTime, "OutputCommitment", commitment.Id);
        await db.Notifications.AddRangeAsync(notification, missing, ownerNotification);
        await db.SaveChangesAsync();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        for (var iteration = 0; iteration < 2; iteration++)
        {
            var response = await _client.PostAsync($"/api/notifications/{notification.Id}/open", null);
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            var result = await response.Content.ReadFromJsonAsync<OpenNotificationResultResponse>(TestJsonOptions.CaseInsensitive);
            Assert.Multiple(() =>
            {
                Assert.That(result!.IsRead, Is.True);
                Assert.That(result.TargetAvailability, Is.EqualTo("Available"));
                Assert.That(result.Target!.OutputCommitment!.Id, Is.EqualTo(commitment.Id));
                Assert.That(result.Target.OutputCommitment.ContractItemId, Is.EqualTo(item.Id));
                Assert.That(result.Target.OutputCommitment.UnitId, Is.EqualTo(unit.Id));
                Assert.That(result.Target.OutputCommitment.DeletedAt.HasValue, Is.EqualTo(withdrawn));
                Assert.That(result.Target.OutputContract, Is.Null);
            });
        }
        var missingResponse = await _client.PostAsync($"/api/notifications/{missing.Id}/open", null);
        var missingResult = await missingResponse.Content.ReadFromJsonAsync<OpenNotificationResultResponse>(TestJsonOptions.CaseInsensitive);
        Assert.That(missingResult!.TargetAvailability, Is.EqualTo("Unavailable"));
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);
        var direct = await _client.GetAsync($"/api/dashboards/records/OutputCommitment/{commitment.Id}");
        Assert.That(direct.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        var ownerResponse = await _client.PostAsync($"/api/notifications/{ownerNotification.Id}/open", null);
        var ownerResult = await ownerResponse.Content.ReadFromJsonAsync<OpenNotificationResultResponse>(TestJsonOptions.CaseInsensitive);
        Assert.Multiple(() =>
        {
            Assert.That(ownerResult!.IsRead, Is.True);
            Assert.That(ownerResult.TargetAvailability, Is.EqualTo("Unavailable"));
            Assert.That(ownerResult.Target, Is.Null);
        });
    }

    [Test]
    public async Task ContractProgress_SqlUsesBoundedProjectionAndServerPagination()
    {
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var capture = new ContractSqlCapture();
        using var monitoredFactory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddSingleton<IInterceptor>(capture)));
        using var client = monitoredFactory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await client.GetAsync(
            "/api/dashboards/cooperative-coordination/indicators/OutputContracts?pageNumber=1&pageSize=2");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var statements = capture.Commands.ToArray();
        Assert.Multiple(() =>
        {
            Assert.That(statements, Is.Not.Empty);
            Assert.That(statements.Any(sql => sql.Contains("OFFSET", StringComparison.Ordinal) &&
                sql.Contains("FETCH", StringComparison.Ordinal)), Is.True);
            Assert.That(statements.Any(sql => sql.Contains("ROW_NUMBER()", StringComparison.Ordinal) ||
                sql.Contains("TOP(", StringComparison.Ordinal) || sql.Contains("TOP (", StringComparison.Ordinal)), Is.True);
            Assert.That(statements.Any(sql => sql.Contains("AcceptedQuantity", StringComparison.Ordinal) &&
                sql.Contains("COUNT(", StringComparison.Ordinal)), Is.True);
            Assert.That(statements.Any(sql => System.Text.RegularExpressions.Regex.IsMatch(sql, @"SELECT\s+\*",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase)), Is.False);
        });
        await TestContext.Progress.WriteLineAsync($"CONTRACT_SQL_SHAPE=PASS; CAPTURED={statements.Length}; PAGED=OFFSET_FETCH; PREVIEW=SERVER_BOUND; NO_SELECT_STAR=true");
    }

    private sealed class ContractSqlCapture : DbCommandInterceptor
    {
        public ConcurrentQueue<string> Commands { get; } = new();

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("FROM [OutputContracts]", StringComparison.Ordinal))
            {
                Commands.Enqueue(command.CommandText);
            }

            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    [Test]
    public async Task Comparison_EmptySeasonElement_Returns400IndexedValidationBeforeLookup()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var (_, zone, _, season, _, _) = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId, "EMPTY_ID");
        var response = await _client.GetAsync($"/api/zones/{zone.Id}/crop-seasons/compare?seasonIds={season.Id}&seasonIds={Guid.Empty}");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        var body = await response.Content.ReadAsStringAsync();
        Assert.Multiple(() =>
        {
            Assert.That(body, Does.Contain("CropSeason.SeasonId.Required"));
            Assert.That(body, Does.Contain("seasonIds[1]"));
        });
    }
}
