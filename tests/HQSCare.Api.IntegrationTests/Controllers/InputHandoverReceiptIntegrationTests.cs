using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.InputCoordination.Contracts;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
[NonParallelizable]
public sealed class InputHandoverReceiptIntegrationTests
{
    [TestCase(true, false, false)]
    [TestCase(false, true, false)]
    [TestCase(false, false, false)]
    [TestCase(false, false, true)]
    public async Task Rf26_ConfirmHandover_UsesAuthoritativeUnitOrLegacyText(bool stockUnit, bool packageMatch, bool legacy)
    {
        await using var factory = new CustomWebApplicationFactory();
        using var client = factory.CreateClient();
        var owner = await client.CreateAndLoginUserAsync(factory, Roles.OrchardOwner);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", owner.Token);

        Guid handoverId;
        Guid lineId;
        Guid itemId;
        byte[] inventoryVersion;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var (orchard, _, _, _, _, stock) =
                await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, owner.UserId, "HORECEIPT");
            var tag = Guid.NewGuid().ToString("N")[..10];
            var billedPackage = Unit.Create($"BX{tag}", $"Package {tag}");
            var otherPackage = Unit.Create($"BY{tag}", $"Other package {tag}");
            var product = InputProduct.Create($"Handover material {tag}", "Fertilizer", "Package");
            var today = TimeProvider.System.GetVietnamToday();
            var campaign = InputCampaign.Create($"Handover campaign {tag}", InputCampaignMode.DemandCollection,
                "Supplier", today.AddDays(-1), registrationStartDate: today.AddDays(-5)).Value;
            var sourceUnitId = stockUnit ? stock.Id : billedPackage.Id;
            var campaignItem = campaign.AddItem(product.Id, sourceUnitId, 10m).Value;
            Assert.That(campaign.Publish(today.AddDays(-3)).IsSuccess, Is.True);
            var demand = InputDemand.Create(campaign.Id, campaignItem.Id, orchard.Id, 10m, today.AddDays(-2), campaign).Value;
            Assert.That(campaign.CloseRegistration(today).IsSuccess, Is.True);
            Assert.That(campaignItem.RecordPurchase(10m, 10m).IsSuccess, Is.True);
            Assert.That(campaign.ConfirmPurchase([demand]).IsSuccess, Is.True);
            var handover = InputHandover.Create(campaign.Id, orchard.Id, $"HO-{tag}", today).Value;
            var line = handover.AddLine(campaignItem.Id, 2m, 10m, 10m).Value;
            Guid? purchaseUnitId = legacy ? null : packageMatch ? billedPackage.Id : otherPackage.Id;
            var item = InventoryItem.CreateConsumableMaterial(orchard.Id, $"Inventory material {tag}", stock.Id,
                4m, product.Id, purchaseUnitId).Value;
            Assert.That(item.RecordCooperativeReceipt(4m, 8m, TimeProvider.System.GetUtcNow(), Guid.NewGuid()).IsSuccess, Is.True);
            await db.AddRangeAsync(billedPackage, otherPackage, product, campaign, demand, handover, item);

            // Legacy items persisted the unit as text. A structured item may retain the same
            // historical text, but it must not override a different structured package ID.
            if (!stockUnit && !packageMatch)
            {
                db.Entry(item).Property(candidate => candidate.PurchasePackage).CurrentValue = billedPackage.Code;
            }

            await db.SaveChangesAsync();
            handoverId = handover.Id;
            lineId = line.Id;
            itemId = item.Id;
            inventoryVersion = item.RowVersion;
        }

        using var summary = await client.GetAsync($"/api/input-handovers/{handoverId}");
        Assert.That(summary.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var payload = JsonDocument.Parse(await summary.Content.ReadAsStringAsync());
        var token = payload.RootElement.GetProperty("version").GetBytesFromBase64();
        var confirm = new ConfirmHandoverInput(token, [new ConfirmHandoverLineInput(lineId, 2m, null, itemId, inventoryVersion)]);
        var url = $"/api/input-handovers/{handoverId}/confirm";
        using var response = await client.PostAsJsonAsync(url, confirm);
        var shouldSucceed = stockUnit || packageMatch || legacy;
        var responseBody = await response.Content.ReadAsStringAsync();

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var stocks = await db.InventoryItems.AsNoTracking().Include(item => item.Movements)
                .SingleAsync(item => item.Id == itemId);
            var receipts = stocks.Movements.Where(move => move.SourceReferenceId == lineId).ToArray();
            var handover = await db.InputHandovers.AsNoTracking().SingleAsync(item => item.Id == handoverId);
            Assert.Multiple(() =>
            {
                Assert.That(response.StatusCode, Is.EqualTo(shouldSucceed ? HttpStatusCode.OK : HttpStatusCode.BadRequest), responseBody);
                Assert.That(handover.Status == HandoverStatus.Confirmed, Is.EqualTo(shouldSucceed));
                Assert.That(receipts, Has.Length.EqualTo(shouldSucceed ? 1 : 0));
                Assert.That(stocks.OnHandQuantity, Is.EqualTo(shouldSucceed ? stockUnit ? 6m : 12m : 4m));
                Assert.That(stocks.WeightedAverageCost, Is.EqualTo(shouldSucceed ? stockUnit ? 8.6667m : 4.3333m : 8m));
            });
            if (shouldSucceed)
            {
                var receipt = receipts.Single();
                Assert.Multiple(() =>
                {
                    Assert.That(receipt.Amount, Is.EqualTo(20m));
                    Assert.That(receipt.UnitPrice, Is.EqualTo(stockUnit ? 10m : 2.5m));
                    Assert.That(receipt.PackageUnitId, Is.Null);
                    Assert.That(receipt.QuantityPerPackage, Is.Null);
                });
            }
            else
            {
                Assert.That(responseBody, Does.Contain("InputHandover.IncompatibleInventoryItem"));
            }
        }

        if (shouldSucceed)
        {
            using var replay = await client.PostAsJsonAsync(url, confirm);
            Assert.That(replay.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.That(await db.Set<InventoryMovement>().AsNoTracking()
                .CountAsync(move => move.SourceReferenceId == lineId), Is.EqualTo(1));
        }
    }
}
