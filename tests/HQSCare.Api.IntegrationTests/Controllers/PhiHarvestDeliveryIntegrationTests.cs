using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
[NonParallelizable]
public sealed class PhiHarvestDeliveryIntegrationTests
{
    private CustomWebApplicationFactory _factory = null!;
    private HttpClient _client = null!;
    private readonly List<HttpClient> _clients = [];

    [SetUp]
    public void SetUp()
    {
        _factory = new CustomWebApplicationFactory();
        _client = _factory.CreateClient();
    }

    [TearDown]
    public async Task TearDownAsync()
    {
        foreach (var client in _clients)
        {
            client.Dispose();
        }

        _clients.Clear();
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    private const string InspectionCorrectionReason = "Corrected the quality control recount";

    [TestCase(0, "Compliant", null)]
    [TestCase(0, "Violation", "DeliveryLot.PhiViolation")]
    [TestCase(0, "InsufficientEvidence", "DeliveryLot.PhiEvidenceInsufficient")]
    [TestCase(4, "Compliant", null)]
    [TestCase(4, "Violation", "DeliveryLot.PhiViolation")]
    [TestCase(4, "InsufficientEvidence", "DeliveryLot.PhiEvidenceInsufficient")]
    public async Task PhiCorrection_IncreasingAcceptedQuantityHonorsTheDecisionAtHarvest(
        int initiallyAccepted, string decision, string? errorCode)
    {
        var (owner, ownerId) = await LoginAsync(Roles.OrchardOwner);
        var (representative, inspectorId) = await LoginAsync(Roles.CooperativeRepresentative);
        var fixture = await SeedAsync(ownerId);
        var harvestDate = HarvestRecordTestData.VietnamToday().AddDays(-5);
        await SeedHistoryAsync(fixture, ownerId, inspectorId, harvestDate, [(harvestDate.AddDays(-7), 7)]);
        var harvest = await RecordAsync(owner, fixture.Harvest, harvestDate);
        var delivery = await SeedLegacyDeliveryAsync(fixture, harvest.Id);
        using (var original = await ReadAsync(representative, DeliveryUrl(delivery.Id)))
        {
            AssertAssessment(original.RootElement, "Compliant", harvestDate, harvestDate);
        }

        if (initiallyAccepted > 0)
        {
            delivery = await RecordInspectionAsync(representative, delivery, initiallyAccepted);
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var season = await db.CropSeasons.SingleAsync(s => s.Id == fixture.Harvest.SeasonId);
            if (decision == "Violation")
            {
                await PhiHarvestTestData.SeedApplicationAsync(db, season, ownerId, inspectorId, harvestDate.AddDays(-2), 7);
            }
            else if (decision == "InsufficientEvidence")
            {
                await PhiHarvestTestData.SeedApplicationAsync(db, season, ownerId, inspectorId, harvestDate.AddDays(-2), null);
            }
        }

        if (initiallyAccepted == 0)
        {
            if (errorCode is not null)
            {
                using var initialPositive = await InspectAsync(representative, delivery, 1m, 9m);
                await AssertProblemAsync(initialPositive, HttpStatusCode.Conflict, errorCode);
                await AssertUnchangedAsync(delivery);
            }

            delivery = await RecordInspectionAsync(representative, delivery, 0m);
        }

        using var detail = await ReadAsync(representative, DeliveryUrl(delivery.Id));
        var safeDate = decision switch
        {
            "Violation" => harvestDate.AddDays(5),
            "Compliant" => harvestDate,
            _ => (DateOnly?)null
        };
        AssertAssessment(detail.RootElement, decision, harvestDate, safeDate);
        var before = await ReadInspectionStateAsync(fixture, delivery.Id);
        Assert.Multiple(() =>
        {
            Assert.That(before.Lot.AcceptedQuantity, Is.EqualTo(initiallyAccepted));
            Assert.That(before.Lot.Token, Is.EqualTo(delivery.Token));
            Assert.That(before.Lot.InspectedBy, Is.EqualTo(inspectorId));
        });
        using var response = await CorrectInspectionAsync(representative, delivery, 6m, 4m);
        var after = await ReadInspectionStateAsync(fixture, delivery.Id);
        await TestContext.Out.WriteLineAsync(
            $"HTTP correction={(int)response.StatusCode}, PHI GET={decision}, linked harvest={harvestDate:yyyy-MM-dd}; " +
            $"SQL accepted={before.Lot.AcceptedQuantity}->{after.Lot.AcceptedQuantity}, " +
            $"total accepted={before.TotalAccepted}->{after.TotalAccepted}, token changed={before.Lot.Token != after.Lot.Token}, " +
            $"change histories={before.HistoryCount}->{after.HistoryCount}, notifications={before.NotificationCount}->{after.NotificationCount}.");

        if (errorCode is null)
        {
            await AssertCorrectionCommittedAsync(response, representative, fixture, delivery, before, after, 6m, 4m, inspectorId, ownerId);
        }
        else
        {
            await AssertProblemAsync(response, HttpStatusCode.Conflict, errorCode);
            Assert.That(after, Is.EqualTo(before));
        }
    }

    [Test]
    public async Task PhiCorrection_HeldLegacyAcceptanceCanBeReducedOrEditedWithoutIncreasing()
    {
        var (owner, ownerId) = await LoginAsync(Roles.OrchardOwner);
        var (representative, inspectorId) = await LoginAsync(Roles.CooperativeRepresentative);
        var fixture = await SeedAsync(ownerId);
        var harvestDate = HarvestRecordTestData.VietnamToday().AddDays(-5);
        await SeedHistoryAsync(fixture, ownerId, inspectorId, harvestDate, [(harvestDate.AddDays(-7), 7)]);
        var harvest = await RecordAsync(owner, fixture.Harvest, harvestDate);
        var delivery = await SeedLegacyDeliveryAsync(fixture, harvest.Id);
        delivery = await RecordInspectionAsync(representative, delivery, 4m);
        await SeedHistoryAsync(fixture, ownerId, inspectorId, harvestDate, [(harvestDate.AddDays(-2), 7)]);
        using var held = await ReadAsync(representative, DeliveryUrl(delivery.Id));
        AssertAssessment(held.RootElement, "Violation", harvestDate, harvestDate.AddDays(5));

        foreach (var accepted in new[] { 4m, 2m, 0m })
        {
            var before = await ReadInspectionStateAsync(fixture, delivery.Id);
            using var result = await CorrectInspectionAsync(representative, delivery, accepted, 10m - accepted,
                qualityResult: $"Recount accepted {accepted.ToString(CultureInfo.InvariantCulture)}", grade: "Grade B");
            var after = await ReadInspectionStateAsync(fixture, delivery.Id);
            await AssertCorrectionCommittedAsync(result, representative, fixture, delivery, before, after, accepted, 10m - accepted, inspectorId, ownerId);
            delivery = delivery with { Token = after.Lot.Token };
        }

        var latest = await ReadInspectionStateAsync(fixture, delivery.Id);
        using var noOp = await CorrectInspectionAsync(representative, delivery, 0m, 10m,
            qualityResult: " Recount accepted 0 ", grade: " Grade B ");
        await AssertProblemAsync(noOp, HttpStatusCode.BadRequest, "DeliveryLot.NoChanges");
        Assert.That(await ReadInspectionStateAsync(fixture, delivery.Id), Is.EqualTo(latest));
    }

    [Test]
    public async Task PhiCorrection_ValidatesAuthorizationContractTokenStateAndPayloadBeforePhi()
    {
        var (owner, ownerId) = await LoginAsync(Roles.OrchardOwner);
        var (representative, _) = await LoginAsync(Roles.CooperativeRepresentative);
        var fixture = await SeedAsync(ownerId);
        var delivery = await SeedLegacyDeliveryAsync(fixture, null);
        using var held = await ReadAsync(representative, DeliveryUrl(delivery.Id));
        AssertAssessment(held.RootElement, "InsufficientEvidence", null, null);
        var delivered = await ReadInspectionStateAsync(fixture, delivery.Id);

        using var anonymous = _factory.CreateClient();
        using var unauthorized = await CorrectInspectionAsync(anonymous, delivery, 6m, 4m);
        Assert.That(unauthorized.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        using var forbidden = await CorrectInspectionAsync(owner, delivery, 6m, 4m);
        Assert.That(forbidden.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        using var missing = await CorrectInspectionAsync(representative, delivery with { Id = Guid.NewGuid() }, 6m, 4m);
        await AssertProblemAsync(missing, HttpStatusCode.NotFound, "DeliveryLot.NotFound");
        using var wrongState = await CorrectInspectionAsync(representative, delivery, 6m, 3m);
        await AssertProblemAsync(wrongState, HttpStatusCode.Conflict, "DeliveryLot.NotInspected");
        Assert.That(await ReadInspectionStateAsync(fixture, delivery.Id), Is.EqualTo(delivered));

        var inspected = await RecordInspectionAsync(representative, delivery, 0m);
        var before = await ReadInspectionStateAsync(fixture, delivery.Id);
        using var badShape = await CorrectInspectionAsync(representative, delivery, 6m, 4m, reason: " ");
        await AssertProblemAsync(badShape, HttpStatusCode.BadRequest, "Common.ValidationFailed");
        using var validation = JsonDocument.Parse(await badShape.Content.ReadAsStringAsync());
        Assert.That(validation.RootElement.GetProperty("validationErrors").EnumerateArray()
            .Select(error => error.GetProperty("code").GetString()), Does.Contain("DeliveryLot.Reason.Required"));
        using var stale = await CorrectInspectionAsync(representative, delivery, 6m, 3m);
        await AssertProblemAsync(stale, HttpStatusCode.Conflict, "Common.ConcurrencyConflict");
        using var invalidMass = await CorrectInspectionAsync(representative, inspected, 6m, 3m);
        await AssertProblemAsync(invalidMass, HttpStatusCode.BadRequest, "DeliveryLot.MassConservationViolation");
        using var missingRejectionReason = await CorrectInspectionAsync(representative, inspected, 6m, 4m, rejectionReason: null);
        await AssertProblemAsync(missingRejectionReason, HttpStatusCode.BadRequest, "DeliveryLot.RejectionReasonRequired");

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var contract = await db.OutputContracts.Include(c => c.ContractItems).SingleAsync(c => c.Id == fixture.ContractId);
            var itemId = contract.ContractItems.Single().Id;
            var closedContract = contract.CloseShort(HarvestRecordTestData.VietnamToday(), "Buyer declined the lot",
                new Dictionary<Guid, decimal> { [itemId] = 0m }, new Dictionary<Guid, decimal> { [itemId] = 0m },
                false, null, TimeProvider.System.GetUtcNow());
            Assert.That(closedContract.IsSuccess, Is.True, closedContract.Error?.Description);
            await db.SaveChangesAsync();
        }

        using var closed = await CorrectInspectionAsync(representative, delivery, 6m, 4m);
        await AssertProblemAsync(closed, HttpStatusCode.Conflict, OutputContract.NotOpenError(OutputContractStatus.ClosedShort).Code);
        Assert.That(await ReadInspectionStateAsync(fixture, delivery.Id), Is.EqualTo(before));
    }

    [Test]
    public async Task PhiCorrection_TwoRepresentativesUsingTheSameTokenCommitExactlyOneIncrease()
    {
        var (owner, ownerId) = await LoginAsync(Roles.OrchardOwner);
        var (first, firstId) = await LoginAsync(Roles.CooperativeRepresentative);
        var (second, secondId) = await LoginAsync(Roles.CooperativeRepresentative);
        var (fixture, delivery) = await SeedCompliantInspectionAsync(owner, ownerId, first, firstId);
        var before = await ReadInspectionStateAsync(fixture, delivery.Id);

        var results = await Task.WhenAll(
            CorrectInspectionAsync(first, delivery, 6m, 4m),
            CorrectInspectionAsync(second, delivery, 7m, 3m));
        using var firstResult = results[0];
        using var secondResult = results[1];
        var firstWon = firstResult.StatusCode == HttpStatusCode.OK;
        var accepted = firstWon ? 6m : 7m;
        var after = await ReadInspectionStateAsync(fixture, delivery.Id);
        await AssertCorrectionCommittedAsync(firstWon ? firstResult : secondResult, first, fixture, delivery, before, after,
            accepted, 10m - accepted, firstWon ? firstId : secondId, ownerId);
        await AssertProblemAsync(firstWon ? secondResult : firstResult, HttpStatusCode.Conflict, "Common.ConcurrencyConflict");
    }

    [Test]
    public async Task PhiCorrection_WaitsForPendingEvidenceAndLeavesThePositiveInspectionIntact()
    {
        var (owner, ownerId) = await LoginAsync(Roles.OrchardOwner);
        var (representative, inspectorId) = await LoginAsync(Roles.CooperativeRepresentative);
        var fixture = await SeedAsync(ownerId);
        var delivery = await SeedLegacyDeliveryAsync(fixture, null);
        var harvestDate = HarvestRecordTestData.VietnamToday().AddDays(-5);
        await SeedHistoryAsync(fixture, ownerId, inspectorId, harvestDate, [(harvestDate.AddDays(-7), 7)]);
        var collection = new
        {
            date = harvestDate,
            sourceReference = "Original collection sheet",
            sourceContent = "The dated sheet identifies the lot and its actual harvest date.",
            reason = "Missing original harvest record"
        };
        var evidenceUrl = $"/api/crop-seasons/{fixture.Harvest.SeasonId}/phi-evidence";
        using var created = await owner.PostAsJsonAsync(evidenceUrl,
            new { kind = "HarvestSubstitute", deliveryLotId = delivery.Id, content = collection });
        var evidenceId = (await ReadCreatedEvidenceAsync(created)).GetProperty("id").GetGuid();
        var documentUrl = $"{evidenceUrl}/{evidenceId}";
        using var verified = await ReviewEvidenceAsync(representative, documentUrl, 1);
        Assert.That(verified.StatusCode, Is.EqualTo(HttpStatusCode.OK), await verified.Content.ReadAsStringAsync());
        var evidenceToken = (await verified.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("rowVersion").GetString();
        delivery = await RecordInspectionAsync(representative, delivery, 4m);
        var before = await ReadInspectionStateAsync(fixture, delivery.Id);
        await AssertCorrectionCommitsBeforeInspectionAsync(owner, representative, documentUrl, new
        {
            rowVersion = evidenceToken,
            content = collection with { sourceReference = "Corrected collection sheet", reason = "Corrected the source reference" }
        }, delivery, ct => CorrectInspectionAsync(representative, delivery, 6m, 4m, ct: ct));
        using var held = await ReadAsync(representative, DeliveryUrl(delivery.Id));
        AssertAssessment(held.RootElement, "InsufficientEvidence", null, null);
        Assert.That(await ReadInspectionStateAsync(fixture, delivery.Id), Is.EqualTo(before));
    }

    [Test]
    public async Task PhiCorrection_FailedCommitAfterWritingLotAuditAndNotificationCanBeRetried()
    {
        var (owner, ownerId) = await LoginAsync(Roles.OrchardOwner);
        var (representative, inspectorId) = await LoginAsync(Roles.CooperativeRepresentative);
        var (fixture, delivery) = await SeedCompliantInspectionAsync(owner, ownerId, representative, inspectorId);
        var before = await ReadInspectionStateAsync(fixture, delivery.Id);
        var interceptor = _factory.PublicationInterceptor;
        interceptor.Reset();
        var staged = false;
        interceptor.OnTransactionCommittingAsync = _ =>
        {
            lock (interceptor.ExecutedCommands)
            {
                staged = ContainsWrite("UPDATE", "[DeliveryLots]") &&
                    ContainsWrite("INSERT", "[ChangeHistories]") &&
                    ContainsWrite("INSERT", "[Notifications]");
            }

            if (staged)
            {
                throw new InvalidOperationException("Injected commit failure after inspection correction writes.");
            }

            return Task.CompletedTask;
        };

        try
        {
            using var failed = await CorrectInspectionAsync(representative, delivery, 6m, 4m);
            Assert.That(staged, Is.True, "The commit hook must observe all three SQL writes.");
            await AssertProblemAsync(failed, HttpStatusCode.InternalServerError, "Common.UnexpectedError");
        }
        finally
        {
            interceptor.Reset();
        }

        Assert.That(await ReadInspectionStateAsync(fixture, delivery.Id), Is.EqualTo(before));
        using var retry = await CorrectInspectionAsync(representative, delivery, 6m, 4m);
        var after = await ReadInspectionStateAsync(fixture, delivery.Id);
        await AssertCorrectionCommittedAsync(retry, representative, fixture, delivery, before, after, 6m, 4m, inspectorId, ownerId);

        bool ContainsWrite(string verb, string table) => interceptor.ExecutedCommands.Any(command =>
            command.Contains($"{verb} {table}", StringComparison.OrdinalIgnoreCase) ||
            command.Contains($"{verb} INTO {table}", StringComparison.OrdinalIgnoreCase));
    }

    private async Task<(Fixture Fixture, LegacyDelivery Delivery)> SeedCompliantInspectionAsync(
        HttpClient owner, Guid ownerId, HttpClient representative, Guid inspectorId)
    {
        var fixture = await SeedAsync(ownerId);
        var harvestDate = HarvestRecordTestData.VietnamToday().AddDays(-5);
        await SeedHistoryAsync(fixture, ownerId, inspectorId, harvestDate, [(harvestDate.AddDays(-7), 7)]);
        var harvest = await RecordAsync(owner, fixture.Harvest, harvestDate);
        var delivery = await SeedLegacyDeliveryAsync(fixture, harvest.Id);
        return (fixture, await RecordInspectionAsync(representative, delivery, 4m));
    }

    private static async Task<LegacyDelivery> RecordInspectionAsync(HttpClient representative, LegacyDelivery delivery, decimal accepted)
    {
        using var response = await InspectAsync(representative, delivery, accepted, 10m - accepted);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync());
        var receipt = await response.Content.ReadFromJsonAsync<JsonElement>();
        return delivery with { Token = receipt.GetProperty("rowVersion").GetString()! };
    }

    private static Task<HttpResponseMessage> CorrectInspectionAsync(HttpClient representative, LegacyDelivery delivery,
        decimal accepted, decimal rejected, string reason = InspectionCorrectionReason, string qualityResult = "Inspection recount",
        string? grade = null, string? rejectionReason = "Recount disposition", CancellationToken ct = default) =>
        representative.PostAsJsonAsync($"{DeliveryUrl(delivery.Id)}/inspection-corrections", new
        {
            rowVersion = delivery.Token,
            acceptedQuantity = accepted,
            rejectedQuantity = rejected,
            reason,
            qualityResult,
            grade,
            rejectionReason,
            returnedQuantity = rejected > 0m ? rejected : (decimal?)null
        }, ct);

    private async Task<InspectionState> ReadInspectionStateAsync(Fixture fixture, Guid deliveryId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var lot = await db.DeliveryLots.AsNoTracking().SingleAsync(l => l.Id == deliveryId);
        var total = await db.DeliveryLots.Where(l => l.SupplyRequestItemId == fixture.SupplyId && l.Status == DeliveryLotStatus.Inspected)
            .SumAsync(l => l.AcceptedQuantity) ?? 0m;
        var histories = await db.ChangeHistories.AsNoTracking().Where(h => h.EntityId == deliveryId).OrderBy(h => h.Id)
            .Select(h => new { h.Id, h.Action, h.ChangedFields, h.OldValues, h.NewValues, h.Reason, h.ChangedBy, h.ChangedAt })
            .ToListAsync();
        var notifications = await db.Notifications.AsNoTracking().Where(n => n.ReferenceRecordId == deliveryId).OrderBy(n => n.Id)
            .Select(n => new { n.Id, n.UserId, n.EventType, n.Content, n.CreatedAt }).ToListAsync();
        return new InspectionState(new InspectionLot(lot.Status, lot.AcceptedQuantity, lot.RejectedQuantity, lot.QualityResult,
            lot.Grade, lot.RejectionReason, lot.InspectedBy, lot.InspectedAt, Convert.ToBase64String(lot.RowVersion)), total,
            histories.Count, JsonSerializer.Serialize(histories), notifications.Count, JsonSerializer.Serialize(notifications));
    }

    private async Task AssertCorrectionCommittedAsync(HttpResponseMessage response, HttpClient representative, Fixture fixture, LegacyDelivery delivery,
        InspectionState before, InspectionState after, decimal accepted, decimal rejected, Guid actorId, Guid ownerId)
    {
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync());
        var receipt = await response.Content.ReadFromJsonAsync<JsonElement>();
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var correction = await db.ChangeHistories.AsNoTracking().Where(h => h.EntityId == delivery.Id && h.Reason == InspectionCorrectionReason)
            .OrderByDescending(h => h.ChangedAt).FirstAsync();
        var notification = await db.Notifications.AsNoTracking().Where(n => n.ReferenceRecordId == delivery.Id &&
            n.EventType == "DeliveryInspectionCorrected").OrderByDescending(n => n.CreatedAt).FirstAsync();
        using var oldValues = JsonDocument.Parse(correction.OldValues!);
        using var newValues = JsonDocument.Parse(correction.NewValues!);
        var itemId = await db.SupplyRequestItems.Where(item => item.Id == fixture.SupplyId)
            .Select(item => item.ContractItemId).SingleAsync();
        using var summary = await ReadAsync(representative, $"/api/output-contracts/{fixture.ContractId}/fulfillment/summary?itemId={itemId}");
        Assert.Multiple(() =>
        {
            Assert.That(receipt.GetProperty("id").GetGuid(), Is.EqualTo(delivery.Id));
            Assert.That(receipt.GetProperty("acceptedQuantity").GetDecimal(), Is.EqualTo(accepted));
            Assert.That(receipt.GetProperty("rejectedQuantity").GetDecimal(), Is.EqualTo(rejected));
            Assert.That(receipt.GetProperty("rowVersion").GetString(), Is.EqualTo(after.Lot.Token));
            Assert.That(after.Lot.Token, Is.Not.EqualTo(before.Lot.Token));
            Assert.That(after.Lot.Status, Is.EqualTo(DeliveryLotStatus.Inspected));
            Assert.That(after.Lot.AcceptedQuantity, Is.EqualTo(accepted));
            Assert.That(after.Lot.RejectedQuantity, Is.EqualTo(rejected));
            Assert.That(after.Lot.InspectedBy, Is.EqualTo(actorId));
            Assert.That(after.Lot.InspectedAt, Is.EqualTo(correction.ChangedAt));
            Assert.That(after.TotalAccepted, Is.EqualTo(before.TotalAccepted - before.Lot.AcceptedQuantity + accepted));
            Assert.That(summary.RootElement.GetProperty("items")[0].GetProperty("totalAccepted").GetDecimal(), Is.EqualTo(after.TotalAccepted));
            Assert.That(after.HistoryCount, Is.EqualTo(before.HistoryCount + 1));
            Assert.That(after.NotificationCount, Is.EqualTo(before.NotificationCount + 1));
            Assert.That(correction.ChangedBy, Is.EqualTo(actorId));
            Assert.That(correction.Reason, Is.EqualTo(InspectionCorrectionReason));
            Assert.That(oldValues.RootElement.GetProperty("AcceptedQuantity").GetDecimal(), Is.EqualTo(before.Lot.AcceptedQuantity));
            Assert.That(newValues.RootElement.GetProperty("AcceptedQuantity").GetDecimal(), Is.EqualTo(accepted));
            Assert.That(newValues.RootElement.GetProperty("RejectedQuantity").GetDecimal(), Is.EqualTo(rejected));
            Assert.That(notification.UserId, Is.EqualTo(ownerId));
            Assert.That(notification.CreatedAt, Is.EqualTo(correction.ChangedAt));
        });
    }

    private sealed record InspectionLot(DeliveryLotStatus Status, decimal? AcceptedQuantity, decimal? RejectedQuantity,
        string? QualityResult, string? Grade, string? RejectionReason, Guid? InspectedBy, DateTimeOffset? InspectedAt, string Token);

    private sealed record InspectionState(InspectionLot Lot, decimal TotalAccepted, int HistoryCount, string Histories,
        int NotificationCount, string Notifications);

    [Test]
    public async Task UpdateDeliveredQuantity_WithVerifiedPhiViolation_RejectsOnlyIncrease()
    {
        var (owner, ownerId) = await LoginAsync(Roles.OrchardOwner);
        var (_, verifierId) = await LoginAsync(Roles.CooperativeRepresentative);
        var fixture = await SeedAsync(ownerId);
        var harvestDate = HarvestRecordTestData.VietnamToday().AddDays(-5);
        var safeDate = harvestDate.AddDays(1);
        await SeedHistoryAsync(fixture, ownerId, verifierId, safeDate, [(safeDate.AddDays(-7), 7)]);
        var harvest = await RecordAsync(owner, fixture.Harvest, harvestDate);
        AssertAssessment(harvest.Json, "Violation", harvestDate, safeDate);

        var delivery = await SeedLegacyDeliveryAsync(fixture, harvest.Id, received: false);
        using var detail = await ReadAsync(owner, DeliveryUrl(delivery.Id));
        AssertAssessment(detail.RootElement, "Violation", harvestDate, safeDate);

        var ct = TestContext.CurrentContext.CancellationToken;
        var before = await ReadStateAsync();
        Assert.Multiple(() =>
        {
            Assert.That(before.Status, Is.EqualTo(DeliveryLotStatus.Delivered));
            Assert.That(before.HarvestId, Is.EqualTo(harvest.Id));
            Assert.That(before.Quantity, Is.EqualTo(10m));
            Assert.That(before.Token, Is.EqualTo(delivery.Token));
        });

        using var increased = await UpdateAsync(before.Token, before.Quantity + 1m, "Different unloading point");
        await AssertProblemAsync(increased, HttpStatusCode.Conflict, "DeliveryLot.PhiViolation");
        Assert.That(await ReadStateAsync(), Is.EqualTo(before));

        const string updatedInformation = "Confirmed unloading point";
        using var held = await UpdateAsync(before.Token, before.Quantity, updatedInformation);
        Assert.That(held.StatusCode, Is.EqualTo(HttpStatusCode.OK), await held.Content.ReadAsStringAsync(ct));
        var heldBody = await held.Content.ReadFromJsonAsync<JsonElement>(ct);
        var afterHold = await ReadStateAsync();
        Assert.Multiple(() =>
        {
            Assert.That(afterHold.Status, Is.EqualTo(before.Status));
            Assert.That(afterHold.HarvestId, Is.EqualTo(before.HarvestId));
            Assert.That(afterHold.Date, Is.EqualTo(before.Date));
            Assert.That(afterHold.Trip, Is.EqualTo(before.Trip));
            Assert.That(afterHold.Quantity, Is.EqualTo(before.Quantity));
            Assert.That(afterHold.Information, Is.EqualTo(updatedInformation));
            Assert.That(afterHold.Token, Is.Not.EqualTo(before.Token));
            Assert.That(afterHold.Token, Is.EqualTo(heldBody.GetProperty("rowVersion").GetString()));
            Assert.That(afterHold.Histories, Is.EqualTo(before.Histories + 1));
            Assert.That(afterHold.Jobs, Is.EqualTo(before.Jobs + 1));
        });

        using var reduced = await UpdateAsync(afterHold.Token, before.Quantity - 1m, updatedInformation);
        Assert.That(reduced.StatusCode, Is.EqualTo(HttpStatusCode.OK), await reduced.Content.ReadAsStringAsync(ct));
        var reducedBody = await reduced.Content.ReadFromJsonAsync<JsonElement>(ct);
        var afterReduction = await ReadStateAsync();
        Assert.Multiple(() =>
        {
            Assert.That(afterReduction.Status, Is.EqualTo(before.Status));
            Assert.That(afterReduction.HarvestId, Is.EqualTo(before.HarvestId));
            Assert.That(afterReduction.Date, Is.EqualTo(before.Date));
            Assert.That(afterReduction.Trip, Is.EqualTo(before.Trip));
            Assert.That(afterReduction.Quantity, Is.EqualTo(before.Quantity - 1m));
            Assert.That(afterReduction.Information, Is.EqualTo(updatedInformation));
            Assert.That(afterReduction.Token, Is.Not.EqualTo(afterHold.Token));
            Assert.That(afterReduction.Token, Is.EqualTo(reducedBody.GetProperty("rowVersion").GetString()));
            Assert.That(afterReduction.Histories, Is.EqualTo(afterHold.Histories + 1));
            Assert.That(afterReduction.Jobs, Is.EqualTo(afterHold.Jobs + 1));
        });

        Task<HttpResponseMessage> UpdateAsync(string token, decimal quantity, string information) =>
            owner.PutAsJsonAsync(DeliveryUrl(delivery.Id), new
            {
                rowVersion = token,
                reason = "Corrected delivery records",
                deliveryDate = before.Date,
                deliveredQuantity = quantity,
                deliveryInformation = information,
                deliveryTripReference = before.Trip,
                confirmAboveAllocation = true
            }, ct);

        async Task<(DeliveryLotStatus Status, Guid? HarvestId, decimal Quantity, DateOnly Date, string Information,
            string? Trip, string Token, int Histories, int Jobs)> ReadStateAsync()
        {
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var lot = await db.DeliveryLots.AsNoTracking().SingleAsync(item => item.Id == delivery.Id, ct);
            var histories = await db.ChangeHistories.AsNoTracking()
                .CountAsync(history => history.EntityId == delivery.Id && history.Action == "Update", ct);
            var jobs = await db.Database.SqlQuery<int>(
                $"SELECT COUNT(*) AS [Value] FROM Fe02NotificationJobs WHERE TargetId={delivery.Id} AND EventKind='DeliveryChanged'").SingleAsync(ct);
            return (lot.Status, lot.HarvestRecordId, lot.DeliveredQuantity, lot.DeliveryDate, lot.DeliveryInformation,
                lot.DeliveryTripReference, Convert.ToBase64String(lot.RowVersion), histories, jobs);
        }
    }

    [Test]
    public async Task Phi1_BoundaryAllowsDeliveryAndPartialAcceptance_WhileEarlierHarvestRemainsHeld()
    {
        var (owner, ownerId) = await LoginAsync(Roles.OrchardOwner);
        var (representative, inspectorId) = await LoginAsync(Roles.CooperativeRepresentative);
        var fixture = await SeedAsync(ownerId);
        var application = HarvestRecordTestData.VietnamToday().AddDays(-12);
        var safe = application.AddDays(7);
        await SeedHistoryAsync(fixture, ownerId, inspectorId, safe, [(application, 7)]);

        var early = await RecordAsync(owner, fixture.Harvest, safe.AddDays(-1));
        var atBoundary = await RecordAsync(owner, fixture.Harvest, safe);
        AssertAssessment(early.Json, "Violation", safe.AddDays(-1), safe);
        AssertAssessment(atBoundary.Json, "Compliant", safe, safe);
        using var earlyDetail = await ReadAsync(owner, HarvestRecordTestData.HarvestUrl(fixture.Harvest.SeasonId, early.Id));
        AssertAssessment(earlyDetail.RootElement, "Violation", safe.AddDays(-1), safe);
        using var page = await ReadAsync(owner, HarvestRecordTestData.HarvestsUrl(fixture.Harvest.SeasonId) + "?pageSize=2");
        var items = page.RootElement.GetProperty("items");
        Assert.That(items.GetArrayLength(), Is.EqualTo(2));
        AssertAssessment(items[0], "Compliant", safe, safe);
        AssertAssessment(items[1], "Violation", safe.AddDays(-1), safe);

        var historical = await SeedLegacyDeliveryAsync(fixture, early.Id);
        using var lateDelivery = await owner.PostAsJsonAsync(CreateUrl(fixture), DeliveryBody(fixture, early.Id));
        await AssertProblemAsync(lateDelivery, HttpStatusCode.Conflict, "DeliveryLot.PhiViolation");
        using var fullAcceptance = await InspectAsync(representative, historical, 10m, 0m);
        await AssertProblemAsync(fullAcceptance, HttpStatusCode.Conflict, "DeliveryLot.PhiViolation");
        using var positivePartialAcceptance = await InspectAsync(representative, historical, 0.0001m, 9.9999m);
        await AssertProblemAsync(positivePartialAcceptance, HttpStatusCode.Conflict, "DeliveryLot.PhiViolation");
        await AssertUnchangedAsync(historical);

        var supplementaryId = await SeedSupplementaryQuotaAsync(fixture);
        using var exceedsQuota = await owner.PostAsJsonAsync(CreateUrl(fixture), DeliveryBody(fixture, atBoundary.Id, supplementaryId));
        await AssertProblemAsync(exceedsQuota, HttpStatusCode.BadRequest, "DeliveryLot.DeliveredQuantityExceedsSupplementaryQuota");

        using var acceptedCreate = await owner.PostAsJsonAsync(CreateUrl(fixture), DeliveryBody(fixture, atBoundary.Id));
        Assert.That(acceptedCreate.StatusCode, Is.EqualTo(HttpStatusCode.Created), await acceptedCreate.Content.ReadAsStringAsync());
        var created = await acceptedCreate.Content.ReadFromJsonAsync<JsonElement>();
        var createdId = created.GetProperty("id").GetGuid();
        using var receipt = await representative.PostAsJsonAsync($"{DeliveryUrl(createdId)}/receipt",
            new { rowVersion = created.GetProperty("rowVersion").GetString(), receivedQuantity = 10m });
        Assert.That(receipt.StatusCode, Is.EqualTo(HttpStatusCode.OK), await receipt.Content.ReadAsStringAsync());
        var received = await receipt.Content.ReadFromJsonAsync<JsonElement>();
        var safeDelivery = new LegacyDelivery(createdId, received.GetProperty("rowVersion").GetString()!);
        using var lot = await ReadAsync(representative, DeliveryUrl(safeDelivery.Id));
        AssertAssessment(lot.RootElement, "Compliant", safe, safe);
        using var inspected = await InspectAsync(representative, safeDelivery, 8m, 2m);
        Assert.That(inspected.StatusCode, Is.EqualTo(HttpStatusCode.OK), await inspected.Content.ReadAsStringAsync());

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persisted = await db.DeliveryLots.AsNoTracking().SingleAsync(l => l.Id == safeDelivery.Id);
        Assert.Multiple(() =>
        {
            Assert.That(persisted.DeliveredQuantity, Is.EqualTo(10m));
            Assert.That(persisted.AcceptedQuantity, Is.EqualTo(8m));
            Assert.That(persisted.RejectedQuantity, Is.EqualTo(2m));
            Assert.That(persisted.InspectedBy, Is.EqualTo(inspectorId));
        });
        Assert.That(await db.DeliveryLots.CountAsync(l => l.CropSeasonId == fixture.Harvest.SeasonId), Is.EqualTo(2));
        Assert.That(await db.ChangeHistories.CountAsync(h => h.EntityId == safeDelivery.Id), Is.EqualTo(3));
        Assert.That(await db.Database.SqlQuery<int>($"SELECT COUNT(*) AS [Value] FROM Fe02NotificationJobs WHERE TargetId={safeDelivery.Id}").SingleAsync(),
            Is.EqualTo(1));
    }

    [Test]
    public async Task Phi2_AllApplicationsUseTheLatestSafeDateAndLaterDeliveryStaysBlocked()
    {
        var (owner, ownerId) = await LoginAsync(Roles.OrchardOwner);
        var (representative, inspectorId) = await LoginAsync(Roles.CooperativeRepresentative);
        var fixture = await SeedAsync(ownerId);
        var first = HarvestRecordTestData.VietnamToday().AddDays(-14);
        var later = first.AddDays(4);
        var harvestDate = first.AddDays(7);
        await SeedHistoryAsync(fixture, ownerId, inspectorId, harvestDate, [(first, 10), (later, 2)]);

        var harvested = await RecordAsync(owner, fixture.Harvest, harvestDate);
        AssertAssessment(harvested.Json, "Violation", harvestDate, first.AddDays(10));
        using var detail = await ReadAsync(owner, HarvestRecordTestData.HarvestUrl(fixture.Harvest.SeasonId, harvested.Id));
        var applications = detail.RootElement.GetProperty("phiAssessment").GetProperty("applications").EnumerateArray().ToList();
        Assert.That(applications, Has.Count.EqualTo(2));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(applications.Select(a => a.GetProperty("preHarvestIntervalDays").GetInt32()), Is.EquivalentTo((int[])[2, 10]));
            Assert.That(applications.Select(a => a.GetProperty("earliestSafeHarvestDate").GetString()), Is.EquivalentTo(
                (string[])[first.AddDays(10).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), later.AddDays(2).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)]));
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var season = await db.CropSeasons.SingleAsync(s => s.Id == fixture.Harvest.SeasonId);
            await PhiHarvestTestData.SeedCoverageAsync(db, season, ownerId, inspectorId, harvestDate, nonUse: true);
        }

        using var contradictory = await ReadAsync(owner, HarvestRecordTestData.HarvestUrl(fixture.Harvest.SeasonId, harvested.Id));
        AssertAssessment(contradictory.RootElement, "Violation", harvestDate, first.AddDays(10));
        Assert.That(contradictory.RootElement.GetProperty("phiAssessment").GetProperty("reasonCodes").EnumerateArray()
            .Select(r => r.GetString()), Does.Contain("ConflictingNonUseEvidence"));

        using var create = await owner.PostAsJsonAsync(CreateUrl(fixture), DeliveryBody(fixture, harvested.Id));
        await AssertProblemAsync(create, HttpStatusCode.Conflict, "DeliveryLot.PhiViolation");
        var historical = await SeedLegacyDeliveryAsync(fixture, harvested.Id);
        using var inspect = await InspectAsync(representative, historical, 7m, 3m);
        await AssertProblemAsync(inspect, HttpStatusCode.Conflict, "DeliveryLot.PhiViolation");
        await AssertUnchangedAsync(historical);
    }

    [Test]
    public async Task Phi3_UsesTheVerifiedHistoricalLabelAndDistinguishesZeroMissingAndNonUse()
    {
        var (owner, ownerId) = await LoginAsync(Roles.OrchardOwner);
        var (missingLabelOwner, missingLabelOwnerId) = await LoginAsync(Roles.OrchardOwner);
        var (zeroIntervalOwner, zeroIntervalOwnerId) = await LoginAsync(Roles.OrchardOwner);
        var (nonUseOwner, nonUseOwnerId) = await LoginAsync(Roles.OrchardOwner);
        var (representative, inspectorId) = await LoginAsync(Roles.CooperativeRepresentative);
        var date = HarvestRecordTestData.VietnamToday().AddDays(-3);
        var historical = await HarvestRecordTestData.SeedAsync(_factory, ownerId);
        var labelMissing = await HarvestRecordTestData.SeedAsync(_factory, missingLabelOwnerId);
        var zero = await HarvestRecordTestData.SeedAsync(_factory, zeroIntervalOwnerId);
        var noUse = await HarvestRecordTestData.SeedAsync(_factory, nonUseOwnerId);
        Guid previousLabelDocumentId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Guid[] ids = [historical.SeasonId, labelMissing.SeasonId, zero.SeasonId, noUse.SeasonId];
            var seasons = await db.CropSeasons.Where(s => ids.Contains(s.Id)).ToDictionaryAsync(s => s.Id);
            var product = InputProduct.Create($"Historical pesticide {Guid.NewGuid():N}", "Pesticide", "Bottle",
                registrationCode: "FORMER-REGISTRATION", preHarvestIntervalDays: 7);
            db.InputProducts.Add(product);
            await db.SaveChangesAsync();
            var applicationId = await PhiHarvestTestData.SeedApplicationAsync(
                db, seasons[historical.SeasonId], ownerId, inspectorId, date.AddDays(-8), 7, product.Id);
            var historicalRevisionId = await db.PhiEvidenceRevisions.AsNoTracking()
                .Where(r => r.Id == applicationId).Select(r => r.LabelEvidenceRevisionId).SingleAsync();
            previousLabelDocumentId = await db.PhiEvidenceRevisions.AsNoTracking()
                .Where(r => r.Id == historicalRevisionId).Select(r => r.DocumentId).SingleAsync();
            await PhiHarvestTestData.SeedApplicationAsync(db, seasons[labelMissing.SeasonId], missingLabelOwnerId, inspectorId, date.AddDays(-8), null);
            await PhiHarvestTestData.SeedApplicationAsync(db, seasons[zero.SeasonId], zeroIntervalOwnerId, inspectorId, date, 0);
            await PhiHarvestTestData.SeedCoverageAsync(db, seasons[historical.SeasonId], ownerId, inspectorId, date);
            await PhiHarvestTestData.SeedCoverageAsync(db, seasons[labelMissing.SeasonId], missingLabelOwnerId, inspectorId, date);
            await PhiHarvestTestData.SeedCoverageAsync(db, seasons[zero.SeasonId], zeroIntervalOwnerId, inspectorId, date);
            await PhiHarvestTestData.SeedCoverageAsync(db, seasons[noUse.SeasonId], nonUseOwnerId, inspectorId, date, nonUse: true);

            product.Update(product.ProductName, product.Category, product.PurchasePackage, null, null, null,
                registrationCode: "CURRENT-REGISTRATION", preHarvestIntervalDays: 90);
            await db.SaveChangesAsync();
            Assert.That(await db.InputProducts.AsNoTracking().Where(p => p.Id == product.Id).Select(p => p.PreHarvestIntervalDays).SingleAsync(),
                Is.EqualTo(90));
        }

        var labelUrl = $"/api/crop-seasons/{historical.SeasonId}/phi-evidence/{previousLabelDocumentId}";
        using var originalLabel = await ReadAsync(owner, labelUrl);
        using var correctedLabel = await owner.PutAsJsonAsync(labelUrl, new
        {
            rowVersion = originalLabel.RootElement.GetProperty("rowVersion").GetString(),
            content = new
            {
                date = date.AddDays(-7),
                sourceReference = "Revised label valid only after the application",
                sourceContent = "Registration for a later use with a longer PHI interval",
                reason = "New registration revision",
                registrationCode = "CURRENT-REGISTRATION",
                registrationVersion = "HISTORICAL-2",
                applicationUse = "Pest control",
                applicationMethod = "Spray",
                minimumDose = 1m,
                maximumDose = 3m,
                doseUnit = "L/ha",
                preHarvestIntervalDays = 90,
                reEntryApplies = true,
                reEntryIntervalHours = 24
            }
        });
        Assert.That(correctedLabel.StatusCode, Is.EqualTo(HttpStatusCode.OK), await correctedLabel.Content.ReadAsStringAsync());
        using var verifiedLabel = await ReviewEvidenceAsync(representative, labelUrl, 2);
        Assert.That(verifiedLabel.StatusCode, Is.EqualTo(HttpStatusCode.OK), await verifiedLabel.Content.ReadAsStringAsync());

        var fromHistoricalVersion = await RecordAsync(owner, historical, date);
        AssertAssessment(fromHistoricalVersion.Json, "Compliant", date, date.AddDays(-1));
        var basis = fromHistoricalVersion.Json.GetProperty("phiAssessment").GetProperty("applications")[0];
        Assert.Multiple(() =>
        {
            Assert.That(basis.GetProperty("preHarvestIntervalDays").GetInt32(), Is.EqualTo(7));
            Assert.That(basis.GetProperty("reEntryIntervalHours").GetInt32(), Is.EqualTo(24));
            Assert.That(basis.GetProperty("actualApplicationDate").GetString(), Is.EqualTo(date.AddDays(-8).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
            Assert.That(basis.GetProperty("labelBasis").GetProperty("registrationVersion").GetString(), Is.EqualTo("HISTORICAL-1"));
            Assert.That(basis.GetProperty("labelBasis").GetProperty("registrationCode").GetString(), Is.EqualTo("FORMER-REGISTRATION"));
        });

        var fromMissingLabel = await RecordAsync(missingLabelOwner, labelMissing, date);
        AssertAssessment(fromMissingLabel.Json, "InsufficientEvidence", date, null);
        Assert.That(fromMissingLabel.Json.GetProperty("phiAssessment").GetProperty("reasonCodes").EnumerateArray()
            .Select(r => r.GetString()), Does.Contain("MissingLabelBasis"));
        AssertAssessment((await RecordAsync(zeroIntervalOwner, zero, date)).Json, "Compliant", date, date);
        var fromNonUse = await RecordAsync(nonUseOwner, noUse, date);
        AssertAssessment(fromNonUse.Json, "Compliant", date, null);
        Assert.That(fromNonUse.Json.GetProperty("phiAssessment").GetProperty("applications").GetArrayLength(), Is.Zero);
    }

    [Test]
    public async Task Phi4_LegacyFalseAndMissingHarvestRemainVisibleAndCanOnlyBeFullyRejected()
    {
        var (owner, ownerId) = await LoginAsync(Roles.OrchardOwner);
        var (representative, inspectorId) = await LoginAsync(Roles.CooperativeRepresentative);
        var fixture = await SeedAsync(ownerId);
        var date = HarvestRecordTestData.VietnamToday().AddDays(-2);
        var harvest = await RecordAsync(owner, fixture.Harvest, date);
        var linked = await SeedLegacyDeliveryAsync(fixture, harvest.Id);
        var unlinked = await SeedLegacyDeliveryAsync(fixture, null);

        AssertAssessment(harvest.Json, "InsufficientEvidence", date, null);
        using var list = await ReadAsync(owner, $"/api/delivery-lots?orchardId={fixture.Harvest.OrchardId}&pageSize=2");
        Assert.That(list.RootElement.GetProperty("items").GetArrayLength(), Is.EqualTo(2));
        foreach (var item in list.RootElement.GetProperty("items").EnumerateArray())
        {
            Assert.That(item.GetProperty("hasPhiWarning").GetBoolean(), Is.True);
            AssertAssessment(item, "InsufficientEvidence", item.GetProperty("id").GetGuid() == linked.Id ? date : null, null);
        }

        using var detail = await ReadAsync(representative, DeliveryUrl(unlinked.Id));
        Assert.That(detail.RootElement.GetProperty("phiAssessment").GetProperty("reasonCodes").EnumerateArray()
            .Select(r => r.GetString()), Does.Contain("MissingHarvestEvidence"));

        // AMENDMENT-v0.6 D6: a new lot without a harvest record is now rejected before the PHI check.
        using var rejectedCreate = await owner.PostAsJsonAsync(CreateUrl(fixture), DeliveryBody(fixture, null));
        await AssertProblemAsync(rejectedCreate, HttpStatusCode.BadRequest, "Common.ValidationFailed");
        Assert.That(await rejectedCreate.Content.ReadAsStringAsync(), Does.Contain("DeliveryLot.Field.Required"));

        using var rejectedInspect = await InspectAsync(representative, unlinked, 4m, 6m);
        await AssertProblemAsync(rejectedInspect, HttpStatusCode.Conflict, "DeliveryLot.PhiEvidenceInsufficient");
        await AssertUnchangedAsync(unlinked);

        var (foreign, _) = await LoginAsync(Roles.OrchardOwner);
        using var foreignRead = await foreign.GetAsync(DeliveryUrl(unlinked.Id));
        await AssertProblemAsync(foreignRead, HttpStatusCode.NotFound, "DeliveryLot.NotFound");
        using var ineligibleRole = await InspectAsync(owner, unlinked, 0m, 10m);
        Assert.That(ineligibleRole.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));

        using var fullRejection = await InspectAsync(representative, unlinked, 0m, 10m);
        Assert.That(fullRejection.StatusCode, Is.EqualTo(HttpStatusCode.OK), await fullRejection.Content.ReadAsStringAsync());
        using var staleVersion = await InspectAsync(representative, unlinked, 4m, 6m);
        await AssertProblemAsync(staleVersion, HttpStatusCode.Conflict, "Common.ConcurrencyConflict");

        using var sqlScope = _factory.Services.CreateScope();
        var db = sqlScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persisted = await db.DeliveryLots.AsNoTracking().SingleAsync(l => l.Id == unlinked.Id);
        var audit = await db.ChangeHistories.AsNoTracking().SingleAsync(h => h.EntityId == unlinked.Id);
        Assert.Multiple(() =>
        {
            Assert.That(persisted.AcceptedQuantity, Is.Zero);
            Assert.That(persisted.RejectedQuantity, Is.EqualTo(10m));
            Assert.That(persisted.InspectedBy, Is.EqualTo(inspectorId));
            Assert.That(audit.ChangedBy, Is.EqualTo(inspectorId));
        });
        Assert.That(await db.DeliveryLots.CountAsync(l => l.CropSeasonId == fixture.Harvest.SeasonId), Is.EqualTo(2));
        Assert.That(await db.Notifications.CountAsync(n => n.ReferenceRecordId == unlinked.Id), Is.EqualTo(1));
    }

    [Test]
    public async Task Phi4_VerifiedSubstituteReleasesOnlyItsOwnLotAndCorrectionWinsAgainstConcurrentAcceptance()
    {
        var (owner, ownerId) = await LoginAsync(Roles.OrchardOwner);
        var (representative, reviewerId) = await LoginAsync(Roles.CooperativeRepresentative);
        var (foreignOwner, _) = await LoginAsync(Roles.OrchardOwner);
        var fixture = await SeedAsync(ownerId);
        var date = HarvestRecordTestData.VietnamToday().AddDays(-3);
        var linkedHarvest = await RecordAsync(owner, fixture.Harvest, date);
        var delivery = await SeedLegacyDeliveryAsync(fixture, null);
        var otherDelivery = await SeedLegacyDeliveryAsync(fixture, null);
        var evidenceUrl = $"/api/crop-seasons/{fixture.Harvest.SeasonId}/phi-evidence";

        var nonUse = new
        {
            kind = "NonUse",
            content = new
            {
                date = fixture.Harvest.SeasonStartDate,
                endDate = date,
                sourceReference = "Owner's signed field log",
                sourceContent = "The season and zone were checked for pesticide use.",
                reason = "Historical non-use confirmation"
            }
        };
        using var submittedNonUse = await owner.PostAsJsonAsync(evidenceUrl, nonUse);
        var nonUseId = (await ReadCreatedEvidenceAsync(submittedNonUse)).GetProperty("id").GetGuid();
        using var pendingHarvest = await ReadAsync(owner, HarvestRecordTestData.HarvestUrl(fixture.Harvest.SeasonId, linkedHarvest.Id));
        AssertAssessment(pendingHarvest.RootElement, "InsufficientEvidence", date, null);
        using var verifiedNonUse = await ReviewEvidenceAsync(representative, $"{evidenceUrl}/{nonUseId}", 1);
        Assert.That(verifiedNonUse.StatusCode, Is.EqualTo(HttpStatusCode.OK), await verifiedNonUse.Content.ReadAsStringAsync());

        var corrected = new
        {
            measurementUnitId = fixture.Harvest.KgUnitId,
            enteredQuantity = 512m,
            correctionReason = "Corrected scale reading",
            rowVersion = pendingHarvest.RootElement.GetProperty("rowVersion").GetString()
        };
        using var quantityCorrection = await HarvestRecordTestData.PutAsync(owner, fixture.Harvest.SeasonId, linkedHarvest.Id, corrected);
        Assert.That(quantityCorrection.StatusCode, Is.EqualTo(HttpStatusCode.OK), await quantityCorrection.Content.ReadAsStringAsync());
        using var staleCorrection = await HarvestRecordTestData.PutAsync(owner, fixture.Harvest.SeasonId, linkedHarvest.Id, corrected);
        await AssertProblemAsync(staleCorrection, HttpStatusCode.Conflict, "Common.ConcurrencyConflict");
        using var correctedHarvest = await ReadAsync(owner, HarvestRecordTestData.HarvestUrl(fixture.Harvest.SeasonId, linkedHarvest.Id));
        AssertAssessment(correctedHarvest.RootElement, "Compliant", date, null);
        var (record, history) = await HarvestRecordTestData.ReloadAsync(_factory, linkedHarvest.Id);
        using var oldAudit = JsonDocument.Parse(history.Single(h => h.Action == "Update").OldValues!);
        using var newAudit = JsonDocument.Parse(history.Single(h => h.Action == "Update").NewValues!);
        Assert.Multiple(() =>
        {
            Assert.That(record!.HarvestDate, Is.EqualTo(date));
            Assert.That(history, Has.Count.EqualTo(2));
            Assert.That(history.Single(h => h.Action == "Update").ChangedBy, Is.EqualTo(ownerId));
            Assert.That(history.Single(h => h.Action == "Update").Reason, Is.EqualTo("Corrected scale reading"));
            Assert.That(oldAudit.RootElement.GetProperty("EnteredQuantity").GetDecimal(), Is.EqualTo(500m));
            Assert.That(newAudit.RootElement.GetProperty("EnteredQuantity").GetDecimal(), Is.EqualTo(512m));
        });

        var proof = new
        {
            date,
            sourceReference = "Collection sheet 1",
            sourceContent = "The historical collection sheet records the actual harvest day.",
            reason = "Missing harvest record"
        };
        var submit = new { kind = "HarvestSubstitute", deliveryLotId = delivery.Id, content = proof };
        using var foreignSubmit = await foreignOwner.PostAsJsonAsync(evidenceUrl, submit);
        await AssertProblemAsync(foreignSubmit, HttpStatusCode.NotFound, "CropSeason.NotFound");
        using var ownerSubmit = await owner.PostAsJsonAsync(evidenceUrl, submit);
        var evidenceId = (await ReadCreatedEvidenceAsync(ownerSubmit)).GetProperty("id").GetGuid();
        var documentUrl = $"{evidenceUrl}/{evidenceId}";
        using var ownerReview = await ReviewEvidenceAsync(owner, documentUrl, 1);
        Assert.That(ownerReview.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        using var pendingAcceptance = await InspectAsync(representative, delivery, 10m, 0m);
        await AssertProblemAsync(pendingAcceptance, HttpStatusCode.Conflict, "DeliveryLot.PhiEvidenceInsufficient");

        using var verified = await ReviewEvidenceAsync(representative, documentUrl, 1);
        Assert.That(verified.StatusCode, Is.EqualTo(HttpStatusCode.OK), await verified.Content.ReadAsStringAsync());
        var token = (await verified.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("rowVersion").GetString();
        using var verifiedLot = await ReadAsync(representative, DeliveryUrl(delivery.Id));
        AssertAssessment(verifiedLot.RootElement, "Compliant", date, null);
        using var unrelatedLot = await ReadAsync(representative, DeliveryUrl(otherDelivery.Id));
        AssertAssessment(unrelatedLot.RootElement, "InsufficientEvidence", null, null);

        var correction = new
        {
            rowVersion = token,
            content = proof with { sourceReference = "Collection sheet 2", reason = "Corrected source reference" }
        };
        await AssertCorrectionCommitsBeforeInspectionAsync(owner, representative, documentUrl, correction, delivery);
        await AssertUnchangedAsync(delivery);

        using var proofHistory = await ReadAsync(representative, documentUrl);
        var revisions = proofHistory.RootElement.GetProperty("revisions");
        Assert.Multiple(() =>
        {
            Assert.That(revisions.GetArrayLength(), Is.EqualTo(2));
            Assert.That(revisions[0].GetProperty("status").GetString(), Is.EqualTo("Verified"));
            Assert.That(revisions[0].GetProperty("submittedBy").GetGuid(), Is.EqualTo(ownerId));
            Assert.That(revisions[0].GetProperty("reviewedBy").GetGuid(), Is.EqualTo(reviewerId));
            Assert.That(revisions[0].GetProperty("sourceReference").GetString(), Is.EqualTo("Collection sheet 1"));
            Assert.That(revisions[1].GetProperty("status").GetString(), Is.EqualTo("Pending"));
            Assert.That(revisions[1].GetProperty("sourceReference").GetString(), Is.EqualTo("Collection sheet 2"));
        });
        using var verifiedCorrection = await ReviewEvidenceAsync(representative, documentUrl, 2);
        Assert.That(verifiedCorrection.StatusCode, Is.EqualTo(HttpStatusCode.OK), await verifiedCorrection.Content.ReadAsStringAsync());
        using var afterReview = await InspectAsync(representative, delivery, 4m, 6m);
        Assert.That(afterReview.StatusCode, Is.EqualTo(HttpStatusCode.OK), await afterReview.Content.ReadAsStringAsync());
        using var sqlScope = _factory.Services.CreateScope();
        var db = sqlScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var inspection = await db.DeliveryLots.AsNoTracking().SingleAsync(l => l.Id == delivery.Id);
        var audit = await db.ChangeHistories.AsNoTracking().SingleAsync(h => h.EntityId == delivery.Id);
        Assert.Multiple(() =>
        {
            Assert.That(inspection.HarvestRecordId, Is.Null);
            Assert.That(inspection.AcceptedQuantity, Is.EqualTo(4m));
            Assert.That(inspection.RejectedQuantity, Is.EqualTo(6m));
            Assert.That(audit.ChangedBy, Is.EqualTo(reviewerId));
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Phi4_RejectedSubstituteDoesNotBlockIndependentVerifiedDate(bool knownViolation)
    {
        var (owner, ownerId) = await LoginAsync(Roles.OrchardOwner);
        var (representative, reviewerId) = await LoginAsync(Roles.CooperativeRepresentative);
        var fixture = await SeedAsync(ownerId);
        var delivery = await SeedLegacyDeliveryAsync(fixture, null);
        var date = HarvestRecordTestData.VietnamToday().AddDays(-3);
        var later = date.AddDays(1);
        var safeFrom = knownViolation ? later : date;
        var evidenceUrl = $"/api/crop-seasons/{fixture.Harvest.SeasonId}/phi-evidence";
        var lotUrl = DeliveryUrl(delivery.Id);

        var rejectedUrl = await SubmitSubstituteAsync(later, "Unsigned collection draft");
        using var rejected = await ReviewEvidenceAsync(representative, rejectedUrl, 1, verified: false);
        Assert.That(rejected.StatusCode, Is.EqualTo(HttpStatusCode.OK), await rejected.Content.ReadAsStringAsync());
        using var noVerifiedDate = await ReadAsync(representative, lotUrl);
        AssertAssessment(noVerifiedDate.RootElement, "InsufficientEvidence", null, null);

        var verifiedUrl = await SubmitSubstituteAsync(date, "Signed collection sheet");
        using var verified = await ReviewEvidenceAsync(representative, verifiedUrl, 1);
        Assert.That(verified.StatusCode, Is.EqualTo(HttpStatusCode.OK), await verified.Content.ReadAsStringAsync());
        using var missingHistory = await ReadAsync(representative, lotUrl);
        AssertAssessment(missingHistory.RootElement, "InsufficientEvidence", date, null);
        Assert.That(missingHistory.RootElement.GetProperty("phiAssessment").GetProperty("reasonCodes")
            .EnumerateArray().Select(value => value.GetString()), Does.Contain("IncompleteApplicationHistory"));

        await SeedHistoryAsync(fixture, ownerId, reviewerId, later, [(safeFrom.AddDays(-7), 7)]);
        using var verifiedLot = await ReadAsync(representative, lotUrl);
        AssertAssessment(verifiedLot.RootElement, knownViolation ? "Violation" : "Compliant", date, safeFrom);
        if (knownViolation)
        {
            using var inspection = await InspectAsync(representative, delivery, 10m, 0m);
            await AssertProblemAsync(inspection, HttpStatusCode.Conflict, "DeliveryLot.PhiViolation");
        }

        var conflictingUrl = await SubmitSubstituteAsync(later, "Separate dated collection sheet");
        using var pendingLot = await ReadAsync(representative, lotUrl);
        AssertAssessment(pendingLot.RootElement, "InsufficientEvidence", null, null);

        using var verifiedConflict = await ReviewEvidenceAsync(representative, conflictingUrl, 1);
        Assert.That(verifiedConflict.StatusCode, Is.EqualTo(HttpStatusCode.OK), await verifiedConflict.Content.ReadAsStringAsync());
        using var conflictingLot = await ReadAsync(representative, lotUrl);
        AssertAssessment(conflictingLot.RootElement, "InsufficientEvidence", null, null);
        Assert.That(conflictingLot.RootElement.GetProperty("phiAssessment").GetProperty("reasonCodes")
            .EnumerateArray().Select(value => value.GetString()), Does.Contain("ConflictingHarvestEvidence"));
        using var conflictingInspection = await InspectAsync(representative, delivery, 10m, 0m);
        await AssertProblemAsync(conflictingInspection, HttpStatusCode.Conflict, "DeliveryLot.PhiEvidenceInsufficient");
        await AssertUnchangedAsync(delivery);

        async Task<string> SubmitSubstituteAsync(DateOnly harvestDate, string sourceReference)
        {
            using var response = await owner.PostAsJsonAsync(evidenceUrl, new
            {
                kind = "HarvestSubstitute",
                deliveryLotId = delivery.Id,
                content = new
                {
                    date = harvestDate,
                    sourceReference,
                    sourceContent = "Dated collection sheet for this delivery lot",
                    reason = "Missing original harvest record"
                }
            });
            var id = (await ReadCreatedEvidenceAsync(response)).GetProperty("id").GetGuid();
            return $"{evidenceUrl}/{id}";
        }
    }

    private async Task AssertCorrectionCommitsBeforeInspectionAsync(HttpClient owner, HttpClient representative,
        string documentUrl, object correction, LegacyDelivery delivery, Func<CancellationToken, Task<HttpResponseMessage>>? inspect = null)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CurrentContext.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(12));
        var committing = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var inspecting = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var interceptor = _factory.PublicationInterceptor;
        interceptor.Reset();
        interceptor.OnTransactionCommittingAsync = async transaction =>
        {
            if (transaction.Connection is SqlConnection sql && committing.TrySetResult(sql.ServerProcessId))
            {
                await release.Task.WaitAsync(timeout.Token);
            }
        };

        var correctionTask = owner.PutAsJsonAsync(documentUrl, correction, timeout.Token);
        Task<HttpResponseMessage>? inspectionTask = null;
        try
        {
            var writerSession = await committing.Task.WaitAsync(timeout.Token);
            interceptor.OnUpdLockQueryExecutingAsync = command =>
            {
                if (command.Connection is SqlConnection sql)
                {
                    inspecting.TrySetResult(sql.ServerProcessId);
                }

                return Task.CompletedTask;
            };

            inspectionTask = inspect is null ? InspectAsync(representative, delivery, 5m, 5m) : inspect(timeout.Token);
            var inspectorSession = await inspecting.Task.WaitAsync(timeout.Token);
            Assert.That(inspectorSession, Is.Not.EqualTo(writerSession));

            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(25));
            string? waitType = null;
            while (!inspectionTask.IsCompleted)
            {
                waitType = await db.Database.SqlQuery<string>($"""
                    SELECT wait_type AS [Value]
                    FROM sys.dm_exec_requests
                    WHERE session_id = {inspectorSession} AND blocking_session_id = {writerSession}
                        AND wait_type LIKE N'LCK[_]M[_]%'
                    """).FirstOrDefaultAsync(timeout.Token);
                if (waitType is not null)
                {
                    break;
                }

                await timer.WaitForNextTickAsync(timeout.Token);
            }

            Assert.That(waitType, Is.Not.Null, "SQL Server must observe inspection waiting on the evidence correction.");
            await TestContext.Out.WriteLineAsync($"Inspection SQL lock wait: {waitType}");
            release.TrySetResult();

            var changed = await correctionTask.WaitAsync(timeout.Token);
            Assert.That(changed.StatusCode, Is.EqualTo(HttpStatusCode.OK), await changed.Content.ReadAsStringAsync(timeout.Token));
            var held = await inspectionTask.WaitAsync(timeout.Token);
            await AssertProblemAsync(held, HttpStatusCode.Conflict, "DeliveryLot.PhiEvidenceInsufficient");
        }
        finally
        {
            release.TrySetResult();
            try
            {
                await Task.WhenAll(correctionTask, inspectionTask ?? Task.CompletedTask).WaitAsync(timeout.Token);
            }
            catch (OperationCanceledException) when (timeout.IsCancellationRequested)
            {
                // Preserve the original assertion failure on timeout.
            }

            if (correctionTask.IsCompletedSuccessfully)
            {
                (await correctionTask).Dispose();
            }

            if (inspectionTask is { IsCompletedSuccessfully: true })
            {
                (await inspectionTask).Dispose();
            }

            interceptor.Reset();
        }
    }

    private static async Task<JsonElement> ReadCreatedEvidenceAsync(HttpResponseMessage response)
    {
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created), await response.Content.ReadAsStringAsync());
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static Task<HttpResponseMessage> ReviewEvidenceAsync(HttpClient representative, string documentUrl, int version, bool verified = true) =>
        representative.PostAsJsonAsync($"{documentUrl}/reviews", new { version, verified, reason = "Checked the signed source" });

    private Task<(HttpClient Client, Guid UserId)> LoginAsync(string role) =>
        TaskLaborCostTestData.CreateSignedInClientAsync(_factory, _client, _clients, role);

    private async Task SeedHistoryAsync(Fixture fixture, Guid ownerId, Guid verifierId, DateOnly through,
        IReadOnlyList<(DateOnly Applied, int Interval)> applications)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var season = await db.CropSeasons.SingleAsync(s => s.Id == fixture.Harvest.SeasonId);
        foreach (var (applied, interval) in applications)
        {
            await PhiHarvestTestData.SeedApplicationAsync(db, season, ownerId, verifierId, applied, interval);
        }

        await PhiHarvestTestData.SeedCoverageAsync(db, season, ownerId, verifierId, through);
    }

    private async Task<Fixture> SeedAsync(Guid ownerId)
    {
        var harvest = await HarvestRecordTestData.SeedAsync(_factory, ownerId);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var variety = await db.Varieties.SingleAsync(v => v.Id == harvest.VarietyId);
        var date = HarvestRecordTestData.VietnamToday();
        var contract = OutputContract.Create($"PHI-{Guid.NewGuid():N}", "Test buyer", date.AddDays(-30), date.AddMonths(1)).Value;
        var item = contract.AddItem(variety.FruitTypeId, harvest.KgUnitId, "Grade A", 100m, 1000m, date.AddDays(10), variety.Id).Value;
        var request = OrchardSupplyRequest.Create(contract.Id, $"SUP-{Guid.NewGuid():N}").Value;
        var supply = request.AddItem(item.Id, 100m, "Grade A", date.AddDays(-15), date.AddDays(10)).Value;
        Assert.That(request.Publish(date.AddDays(-15)).IsSuccess, Is.True);
        var allocation = ContractAllocation.Create(harvest.OrchardId, supply.Id, 5m, date.AddDays(-15)).Value;
        await db.AddRangeAsync(contract, request, allocation);
        await db.SaveChangesAsync();
        return new Fixture(harvest, contract.Id, supply.Id, allocation.Id);
    }

    private async Task<Guid> SeedSupplementaryQuotaAsync(Fixture fixture)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var itemId = await db.SupplyRequestItems.Where(item => item.Id == fixture.SupplyId)
            .Select(item => item.ContractItemId).SingleAsync();
        var today = HarvestRecordTestData.VietnamToday();
        var supplementary = SupplementaryRequest.Create(itemId, fixture.Harvest.OrchardId, 5m, today, today.AddDays(1),
            0m, 100m, "Test supplementary delivery");
        Assert.That(supplementary.IsSuccess, Is.True, supplementary.Error?.Description);
        db.SupplementaryRequests.Add(supplementary.Value);
        await db.SaveChangesAsync();
        return supplementary.Value.Id;
    }

    private async Task<LegacyDelivery> SeedLegacyDeliveryAsync(Fixture fixture, Guid? harvestId, bool received = true)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var season = await db.CropSeasons.Include(s => s.Zone).SingleAsync(s => s.Id == fixture.Harvest.SeasonId);
        var contract = await db.OutputContracts.SingleAsync(c => c.Id == fixture.ContractId);
        var supply = await db.SupplyRequestItems.Include(i => i.ContractItem).SingleAsync(i => i.Id == fixture.SupplyId);
        var allocation = await db.ContractAllocations.SingleAsync(a => a.Id == fixture.AllocationId);
        var harvest = harvestId is null ? null : await db.HarvestRecords.SingleAsync(h => h.Id == harvestId);
        if (harvest is not null)
        {
            harvest.SetPhiAssessment(false, null);
        }

        var created = DeliveryLot.Create($"OLD-{Guid.NewGuid():N}", fixture.Harvest.OrchardId, supply.Id, season.Id,
            fixture.Harvest.ZoneId, HarvestRecordTestData.VietnamToday(), 10m, TimeProvider.System.GetUtcNow(),
            season, season.Zone!, contract, supply, supply.ContractItem!, "Historical delivery", allocation,
            harvestRecordId: harvestId, harvestRecord: harvest);
        Assert.That(created.IsSuccess, Is.True, created.Error?.Description);
        // AMENDMENT-v0.7 §A2: the lot has been weighed, so only the PHI gate decides the inspection.
        if (received)
        {
            Assert.That(created.Value.Receive(10m, null, TimeProvider.System.GetUtcNow(), Guid.NewGuid()).IsSuccess, Is.True);
        }
        db.DeliveryLots.Add(created.Value);
        await db.SaveChangesAsync();
        return new LegacyDelivery(created.Value.Id, Convert.ToBase64String(created.Value.RowVersion));
    }

    private async Task AssertUnchangedAsync(LegacyDelivery delivery)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var lot = await db.DeliveryLots.AsNoTracking().SingleAsync(l => l.Id == delivery.Id);
        Assert.Multiple(() =>
        {
            Assert.That(lot.Status, Is.EqualTo(DeliveryLotStatus.Received));
            Assert.That(lot.AcceptedQuantity, Is.Null);
            Assert.That(lot.RejectedQuantity, Is.Null);
            Assert.That(lot.InspectedAt, Is.Null);
            Assert.That(Convert.ToBase64String(lot.RowVersion), Is.EqualTo(delivery.Token));
        });
        Assert.That(await db.ChangeHistories.AnyAsync(h => h.EntityId == delivery.Id), Is.False);
        Assert.That(await db.Notifications.AnyAsync(n => n.ReferenceRecordId == delivery.Id), Is.False);
    }

    private static async Task<(Guid Id, JsonElement Json)> RecordAsync(
        HttpClient owner, HarvestRecordTestData.SeededHarvest harvest, DateOnly date)
    {
        using var response = await HarvestRecordTestData.PostAsync(owner, harvest.SeasonId, HarvestRecordTestData.RecordBody(harvest, date));
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created), await response.Content.ReadAsStringAsync());
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return (json.RootElement.GetProperty("id").GetGuid(), json.RootElement.Clone());
    }

    private static async Task<JsonDocument> ReadAsync(HttpClient caller, string url)
    {
        using var response = await caller.GetAsync(url);
        var body = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), body);
        return JsonDocument.Parse(body);
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(status), body);
        using var json = JsonDocument.Parse(body);
        Assert.That(json.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(code));
    }

    private static void AssertAssessment(JsonElement resource, string status, DateOnly? harvestDate, DateOnly? safeDate)
    {
        var assessment = resource.GetProperty("phiAssessment");
        Assert.Multiple(() =>
        {
            Assert.That(assessment.GetProperty("status").GetString(), Is.EqualTo(status));
            Assert.That(assessment.GetProperty("harvestDate").GetString(), Is.EqualTo(harvestDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
            Assert.That(assessment.GetProperty("earliestSafeHarvestDate").GetString(), Is.EqualTo(safeDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
            Assert.That(assessment.GetProperty("permitsDelivery").GetBoolean(), Is.EqualTo(status == "Compliant"));
            Assert.That(assessment.GetProperty("permitsAcceptance").GetBoolean(), Is.EqualTo(status == "Compliant"));
        });
    }

    private static string DeliveryUrl(Guid id) => $"/api/delivery-lots/{id}";

    private static string CreateUrl(Fixture fixture) => $"/api/orchards/{fixture.Harvest.OrchardId}/delivery-lots";

    private static object DeliveryBody(Fixture fixture, Guid? harvestRecordId, Guid? supplementaryRequestId = null) => new
    {
        lotCode = $"LOT-{Guid.NewGuid():N}",
        supplyRequestItemId = fixture.SupplyId,
        cropSeasonId = fixture.Harvest.SeasonId,
        fixture.Harvest.ZoneId,
        harvestRecordId,
        supplementaryRequestId,
        deliveryDate = HarvestRecordTestData.VietnamToday(),
        deliveredQuantity = 10m,
        deliveryInformation = "Orchard collection point",
        confirmAboveAllocation = true
    };

    private static Task<HttpResponseMessage> InspectAsync(HttpClient representative, LegacyDelivery delivery,
        decimal accepted, decimal rejected) => representative.PostAsJsonAsync($"{DeliveryUrl(delivery.Id)}/inspect",
        new
        {
            rowVersion = delivery.Token,
            acceptedQuantity = accepted,
            rejectedQuantity = rejected,
            qualityResult = "Inspection completed",
            rejectionReason = rejected > 0m ? "Held product" : null,
            returnedQuantity = rejected > 0m ? rejected : (decimal?)null
        });

    private sealed record Fixture(HarvestRecordTestData.SeededHarvest Harvest, Guid ContractId, Guid SupplyId, Guid AllocationId);

    private sealed record LegacyDelivery(Guid Id, string Token);
}
