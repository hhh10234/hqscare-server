using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Time;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
[NonParallelizable]
public sealed class InputPublicationSnapshotIntegrationTests
{
    [Test]
    public async Task C6_GetItemsAndHandoverLines_ReturnsEachPublicationSnapshotIncludingLegacyNulls()
    {
        await using var factory = new CustomWebApplicationFactory();
        using var client = factory.CreateClient();
        var owner = await client.CreateAndLoginUserAsync(factory, Roles.OrchardOwner);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", owner.Token);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var (orchard, _, _, _, _, stock) =
            await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, owner.UserId, "C6");
        var tag = Guid.NewGuid().ToString("N")[..10];
        var package = Unit.Create($"BX{tag}", $"Package {tag}");
        var product = InputProduct.Create($"Material {tag}", "Fertilizer", "Package");
        var legacy = InputProduct.Create($"Legacy {tag}", "Fertilizer", "Package");
        var today = TimeProvider.System.GetVietnamToday();
        var campaign = Success(InputCampaign.Create($"Campaign {tag}", InputCampaignMode.DemandCollection,
            "Supplier", today.AddDays(-1), registrationStartDate: today.AddDays(-5)));
        var item = Success(campaign.AddItem(product.Id, package.Id, 10m));
        var oldItem = Success(campaign.AddItem(legacy.Id, package.Id, 12m));
        Assert.That(campaign.Publish(today.AddDays(-3),
            new Dictionary<Guid, (Guid, decimal)> { [item.Id] = (stock.Id, 25.125m) }).IsSuccess, Is.True);
        var handover = Success(InputHandover.Create(campaign.Id, orchard.Id, $"HO-{tag}", today));
        var line = Success(handover.AddLine(item.Id, 2m, 10m, 10m));
        var oldLine = Success(handover.AddLine(oldItem.Id, 3m, 10m, 10m));
        await db.AddRangeAsync(package, product, legacy, campaign, handover);
        foreach (var material in new[] { product, legacy })
        {
            db.Add(Success(InputProductUnit.Create(material.Id, stock.Id, true, false, 1m, false)));
            db.Add(Success(InputProductUnit.Create(material.Id, package.Id, false, true, 50m, true)));
        }

        await db.SaveChangesAsync();

        var items = await client.GetFromJsonAsync<JsonElement>($"/api/input-campaigns/{campaign.Id}/items");
        var lines = await client.GetFromJsonAsync<JsonElement>($"/api/input-handovers/{handover.Id}/lines");
        AssertRow(items, item.Id, product.Id, package.Id, stock.Id, 25.125m);
        AssertRow(items, oldItem.Id, legacy.Id, package.Id, null, null);
        AssertRow(lines, line.Id, product.Id, package.Id, stock.Id, 25.125m, item.Id);
        AssertRow(lines, oldLine.Id, legacy.Id, package.Id, null, null, oldItem.Id);

        var other = await client.CreateAndLoginUserAsync(factory, Roles.OrchardOwner);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", other.Token);
        using var hidden = await client.GetAsync($"/api/input-handovers/{handover.Id}/lines");
        Assert.That(hidden.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    private static T Success<T>(Result<T> result)
    {
        Assert.That(result.IsFailure, Is.False, result.Error.Description);
        return result.Value;
    }

    private static void AssertRow(JsonElement page, Guid id, Guid productId, Guid unitId,
        Guid? stockId, decimal? factor, Guid? campaignItemId = null)
    {
        var row = page.GetProperty("items").EnumerateArray().Single(x => x.GetProperty("id").GetGuid() == id);
        Assert.That(row.GetProperty("inputProductId").GetGuid(), Is.EqualTo(productId));
        Assert.That(row.GetProperty("unitId").GetGuid(), Is.EqualTo(unitId));
        Assert.That(row.GetProperty("stockUnitIdAtPublication").Deserialize<Guid?>(), Is.EqualTo(stockId));
        Assert.That(row.GetProperty("conversionFactorAtPublication").Deserialize<decimal?>(), Is.EqualTo(factor));
        if (campaignItemId.HasValue)
        {
            Assert.That(row.GetProperty("campaignItemId").GetGuid(), Is.EqualTo(campaignItemId.Value));
        }
    }
}
