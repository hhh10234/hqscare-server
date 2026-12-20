using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Features.InputCoordination.Common;
using HQSCare.Application.Features.InputCoordination.Contracts;
using HQSCare.Domain.Errors;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Persistence;

[TestFixture]
public class Fe01ReviewFollowupIntegrationTests
{
    private CustomWebApplicationFactory _factory = null!;
    private static readonly DateOnly _today = new(2026, 12, 3);

    private sealed class Actor(Guid id, string role) : ICurrentUser
    {
        public Guid Id => id;
        public Guid? IdOrNull => id;
        public Guid SessionId => Guid.Empty;
        public bool IsInRole(string value) => role == value;
    }
    private sealed class TestClientIpProvider : IClientIpProvider
    {
        public string ClientIp => "127.0.0.1";
    }

    [SetUp]
    public void SetUp() => _factory = new CustomWebApplicationFactory();

    [TearDown]
    public async Task TearDownAsync() => await _factory.DisposeAsync();

    private static InputCampaign Campaign()
    {
        var result = InputCampaign.Create("Test campaign", InputCampaignMode.DemandCollection, "Supplier", _today.AddDays(1));
        Assert.That(result.IsSuccess, Is.True);
        return result.Value;
    }

    private static User NewUser(string role = Roles.OrchardOwner) =>
        User.Create($"user_{Guid.NewGuid():N}", $"{Guid.NewGuid():N}@example.test", "Test hash", "Test User", role: role);

    [Test]
    public async Task Publication_Rollback_DoesNotPersistNotifications()
    {
        Guid campaignId;
        Guid ownerId;
        using (var scope = _factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var owner = NewUser();
            ownerId = owner.Id;
            context.Users.Add(owner);
            var orchard = MemberOrchard.Create("Test orchard", "Test address", ownerId: owner.Id);
            context.MemberOrchards.Add(orchard);
            context.Entry(orchard).SetLegacyCatalogCode("OrchardCode", $"O{Guid.NewGuid():N}"[..12]);
            var campaign = Campaign();
            campaignId = campaign.Id;
            context.InputCampaigns.Add(campaign);
            await context.SaveChangesAsync();
        }
        using (var scope = _factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await using var transaction = await context.Database.BeginTransactionAsync();
            var repository = new InputCoordinationRepository(context);
            var campaign = await repository.GetCampaignAsync(campaignId, CancellationToken.None);
            Assert.That(campaign, Is.Not.Null);
            await repository.AddPublicationNotificationsAsync(campaign!, new DateTimeOffset(2026, 12, 3, 0, 0, 0, TimeSpan.Zero), CancellationToken.None);
            await context.SaveChangesAsync();
            Assert.That(await context.Notifications.AnyAsync(n => n.ReferenceRecordId == campaignId && n.UserId == ownerId), Is.True);
            await transaction.RollbackAsync();
        }
        using (var scope = _factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.That(await context.Notifications.AnyAsync(n => n.ReferenceRecordId == campaignId), Is.False);
        }
    }

    [Test]
    public async Task SetAllocations_LaterReductionBelowHandover_RollsBackEarlierReductionAndSnapshot()
    {
        using var client = _factory.CreateClient();
        var (token, _, _, _, _) = await client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        Guid campaignId;
        Guid firstId;
        Guid secondId;
        byte[] originalVersion;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var firstOwner = NewUser();
            var secondOwner = NewUser();
            await db.Users.AddRangeAsync(firstOwner, secondOwner);
            var first = MemberOrchard.Create("First orchard", "First test address", ownerId: firstOwner.Id);
            var second = MemberOrchard.Create("Second orchard", "Second test address", ownerId: secondOwner.Id);
            await db.MemberOrchards.AddRangeAsync(first, second);
            db.Entry(first).SetLegacyCatalogCode("OrchardCode", $"O{Guid.NewGuid():N}"[..12]);
            db.Entry(second).SetLegacyCatalogCode("OrchardCode", $"O{Guid.NewGuid():N}"[..12]);
            var unit = Unit.Create($"U{Guid.NewGuid():N}"[..12], "Kilogram");
            var product = InputProduct.Create($"Allocation material {Guid.NewGuid():N}", "Material", "Bag");
            db.Units.Add(unit);
            db.InputProducts.Add(product);
            var campaign = Campaign();
            var item = campaign.AddItem(product.Id, unit.Id, 1m).Value;
            Assert.That(campaign.Publish(_today).IsSuccess, Is.True);
            var firstDemand = InputDemand.Create(campaign.Id, item.Id, first.Id, 8m, _today, campaign).Value;
            var secondDemand = InputDemand.Create(campaign.Id, item.Id, second.Id, 8m, _today, campaign).Value;
            Assert.That(campaign.CloseRegistration(_today.AddDays(2)).IsSuccess, Is.True);
            Assert.That(item.RecordPurchase(20m, 1m).IsSuccess, Is.True);
            Assert.That(campaign.ConfirmPurchase([firstDemand, secondDemand]).IsSuccess, Is.True);
            Assert.That(firstDemand.Allocate(8m, item, [secondDemand]).IsSuccess, Is.True);
            Assert.That(secondDemand.Allocate(8m, item, [firstDemand]).IsSuccess, Is.True);

            var handover = InputHandover.Create(campaign.Id, second.Id, $"HO-{Guid.NewGuid():N}"[..18], _today).Value;
            Assert.That(handover.AddLine(item.Id, 6m, remainingAllocation: 8m, availableStock: 20m).IsSuccess, Is.True);
            db.InputCampaigns.Add(campaign);
            await db.Set<InputDemand>().AddRangeAsync(firstDemand, secondDemand);
            db.Set<InputHandover>().Add(handover);
            await db.SaveChangesAsync();

            campaignId = campaign.Id;
            firstId = firstDemand.Id;
            secondId = secondDemand.Id;
            var revision = await new InputCoordinationRepository(db).GetAuditRevisionAsync(nameof(InputCampaign), campaign.Id, CancellationToken.None);
            originalVersion = InputCoordinationVersion.Create(campaign.Id, revision, campaign.CreatedAt, campaign.ModifiedAt);
        }

        var path = $"/api/input-campaigns/{campaignId}/allocations";
        var attempted = new SetAllocationsInput(originalVersion, "Adjust distribution",
            [new AllocationInput(secondId, 5m), new AllocationInput(firstId, 3m)]);
        using var failed = await client.PutAsJsonAsync(path, attempted);
        Assert.That(failed.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using var problem = JsonDocument.Parse(await failed.Content.ReadAsStringAsync());
        Assert.That(problem.RootElement.GetProperty("errorCode").GetString(),
            Is.EqualTo(InputCoordinationErrors.AllocationBelowHandedOverQuantity.Code));
        await AssertStoredAllocationsAsync(8m, 8m, 0);

        var valid = attempted with { Allocations = [new AllocationInput(secondId, 6m), new AllocationInput(firstId, 3m)] };
        using var success = await client.PutAsJsonAsync(path, valid);
        Assert.That(success.StatusCode, Is.EqualTo(HttpStatusCode.OK), await success.Content.ReadAsStringAsync());
        await AssertStoredAllocationsAsync(3m, 6m, 1);

        using var replay = await client.PutAsJsonAsync(path, valid);
        Assert.That(replay.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        await AssertStoredAllocationsAsync(3m, 6m, 1);

        async Task AssertStoredAllocationsAsync(decimal first, decimal second, int expectedRevision)
        {
            using var fresh = _factory.Services.CreateScope();
            var db = fresh.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var allocations = await db.Set<InputDemand>().AsNoTracking().Where(x => x.Id == firstId || x.Id == secondId)
                .ToDictionaryAsync(x => x.Id, x => x.AllocatedQuantity);
            var revision = await new InputCoordinationRepository(db).GetAuditRevisionAsync(nameof(InputCampaign), campaignId, CancellationToken.None);
            Assert.Multiple(() =>
            {
                Assert.That(allocations[firstId], Is.EqualTo(first));
                Assert.That(allocations[secondId], Is.EqualTo(second));
                Assert.That(revision, Is.EqualTo(expectedRevision));
            });
        }
    }

    [Test]
    public async Task Export_MoreThanOneBatch_ContainsEveryCampaignItem()
    {
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var campaign = Campaign();
        var unit = Unit.Create($"U{Guid.NewGuid():N}"[..12], "Kilogram");
        context.Units.Add(unit);
        for (var i = 0; i < 105; i++)
        {
            var product = InputProduct.Create($"Material {i}", "Material", "Bag");
            context.InputProducts.Add(product);
            Assert.That(campaign.AddItem(product.Id, unit.Id, 1m).IsSuccess, Is.True);
        }
        context.InputCampaigns.Add(campaign);
        await context.SaveChangesAsync();
        var exports = new InputCoordinationQueries(context, new Actor(Guid.NewGuid(), Roles.CooperativeRepresentative), TimeProvider.System);
        var result = await exports.ExportDemandSummaryAsync(campaign.Id, CancellationToken.None);
        Assert.That(result.IsSuccess, Is.True);
        await using var content = result.Value.Content;
        using var reader = new StreamReader(content);
        var lines = (await reader.ReadToEndAsync()).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.That(lines, Has.Length.EqualTo(106));
        Assert.That(lines.Skip(1).Select(line => line.Split(',')[0]).Distinct().Count(), Is.EqualTo(105));
    }

    [Test]
    public async Task Documents_UploadDownloadAndForeignOwner_ChecksPersistenceAndAccess()
    {
        var root = Path.Combine(Path.GetTempPath(), $"hqscare-documents-{Guid.NewGuid():N}");
        try
        {
            using var scope = _factory.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var representative = NewUser(Roles.CooperativeRepresentative);
            context.Users.Add(representative);
            var unit = Unit.Create($"U{Guid.NewGuid():N}"[..12], "Kilogram");
            var product = InputProduct.Create("Material", "Material", "Bag");
            context.Units.Add(unit);
            context.InputProducts.Add(product);
            var campaign = Campaign();
            var item = campaign.AddItem(product.Id, unit.Id, 1m);
            Assert.That(item.IsSuccess, Is.True);
            Assert.That(campaign.Publish(_today).IsSuccess, Is.True);
            Assert.That(campaign.CloseRegistration(_today.AddDays(2)).IsSuccess, Is.True);
            Assert.That(item.Value.RecordPurchase(1m, 1m).IsSuccess, Is.True);
            Assert.That(campaign.ConfirmPurchase([]).IsSuccess, Is.True);
            context.InputCampaigns.Add(campaign);
            await context.SaveChangesAsync();
            var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["CoordinationDocuments:RootPath"] = root }).Build();
            var environment = scope.ServiceProvider.GetRequiredService<IHostEnvironment>();
            var service = new CoordinationDocuments(context, new Actor(representative.Id, representative.Role), new TestClientIpProvider(), TimeProvider.System, config, environment);
            var bytes = "%PDF-1.7\nTest document"u8.ToArray();
            var uploaded = await service.UploadAsync(nameof(InputCampaign), campaign.Id, "receipt.pdf", bytes, CancellationToken.None);
            Assert.That(uploaded.IsSuccess, Is.True);
            await context.SaveChangesAsync();
            service.CompleteUpload(true);
            var downloaded = await service.DownloadAsync(nameof(InputCampaign), campaign.Id, uploaded.Value.Id, CancellationToken.None);
            Assert.That(downloaded.IsSuccess, Is.True);
            await using (var stream = downloaded.Value.Content)
            {
                using var copy = new MemoryStream();
                await stream.CopyToAsync(copy);
                Assert.That(copy.ToArray(), Is.EqualTo(bytes));
            }
            var foreign = new CoordinationDocuments(context, new Actor(Guid.NewGuid(), Roles.OrchardOwner), new TestClientIpProvider(), TimeProvider.System, config, environment);
            Assert.That((await foreign.DownloadAsync(nameof(InputCampaign), campaign.Id, uploaded.Value.Id, CancellationToken.None)).IsFailure, Is.True);
            var pending = await service.UploadAsync(nameof(InputCampaign), campaign.Id, "pending.pdf", bytes, CancellationToken.None);
            Assert.That(pending.IsSuccess, Is.True);
            service.CompleteUpload(false);
            Assert.That(Directory.GetFiles(root), Has.Length.EqualTo(1));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, true);
            }
        }
    }
}
