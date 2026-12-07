using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.CropSeasons.DTOs;
using HQSCare.Application.Features.PhiEvidence;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public sealed class PhiScheduleEvidenceIntegrationTests
{
    private const decimal PlannedDose = 2m;
    private const int LabelPhiDays = 7;
    private const string ApplicationUse = "Pest control";
    private const string ApplicationMethod = "Foliar spray";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    [Test]
    public async Task Phi5_AdjustmentRequiresVerifiedApplicationScopeAndLabelAtProposedDate()
    {
        await using var factory = new CustomWebApplicationFactory();
        using var registration = factory.CreateClient();
        var ownerLogin = await registration.CreateAndLoginUserAsync(factory, Roles.OrchardOwner);
        var reviewerLogin = await registration.CreateAndLoginUserAsync(factory, Roles.CooperativeRepresentative);
        using var owner = factory.CreateClient();
        using var reviewer = factory.CreateClient();
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerLogin.Token);
        reviewer.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", reviewerLogin.Token);

        var now = TimeProvider.System.GetUtcNow();
        var today = TimeProvider.System.GetVietnamToday();
        var original = today.AddDays(1);
        var boundary = original.AddDays(1);
        var harvest = boundary.AddDays(LabelPhiDays);
        var applied = today.AddDays(-8);
        var seeded = await SeedScheduleAsync(factory, ownerLogin.UserId, reviewerLogin.UserId, now, original, applied);
        var planUrl = $"/api/crop-seasons/{seeded.SeasonId}/care-plan";
        var adjustmentUrl = $"{planUrl}/adjustments";
        var evidenceUrl = $"/api/crop-seasons/{seeded.SeasonId}/phi-evidence";
        var before = await ReadAsync<SeasonalCarePlanDetailDto>(owner, planUrl);
        Assert.That(before.ExpectedCares.Single(c => c.CareActionId == seeded.ActionId).ExpectedDate, Is.EqualTo(original));

        var request = new AdjustCarePlanRequestDto
        {
            CareActionId = seeded.ActionId,
            AdjustedRule = "Move pest control by one day",
            Reason = "Field access after rain",
            EffectiveDate = today,
            NewOneTimeDate = boundary,
            RowVersion = before.RowVersion
        };

        var plannedHarvest = await SubmitEvidenceAsync(owner, evidenceUrl, PhiEvidenceKind.PlannedHarvest, Evidence(harvest));
        await VerifyEvidenceAsync(reviewer, evidenceUrl, plannedHarvest);

        var labelContent = Evidence(applied) with
        {
            EndDate = boundary.AddDays(1),
            RegistrationCode = seeded.RegistrationCode,
            RegistrationVersion = "Edition 1",
            ApplicationUse = ApplicationUse,
            ApplicationMethod = ApplicationMethod,
            MinimumDose = PlannedDose,
            MaximumDose = PlannedDose,
            DoseUnit = seeded.StockUnit,
            PreHarvestIntervalDays = LabelPhiDays,
            ReEntryApplies = false
        };
        var label = await SubmitEvidenceAsync(owner, evidenceUrl, PhiEvidenceKind.LabelBasis, labelContent, seeded.ProductId);
        label = await VerifyEvidenceAsync(reviewer, evidenceUrl, label);

        await RejectAdjustmentAsync(owner, adjustmentUrl, request, CropSeasonErrors.PhiEvidenceInsufficient.Code,
            "Verified sources outside the action, season, zone, variety, product or planned quantity");

        var applicationContent = Evidence(applied) with
        {
            LabelEvidenceRevisionId = label.RevisionId,
            ApplicationUse = ApplicationUse.ToLowerInvariant(),
            ApplicationMethod = ApplicationMethod.ToLowerInvariant(),
            Dose = PlannedDose,
            DoseUnit = $"{seeded.StockUnit}/HA"
        };
        var application = await SubmitEvidenceAsync(owner, evidenceUrl, PhiEvidenceKind.Application, applicationContent,
            seeded.ProductId, seeded.ResourceId);
        application = await VerifyEvidenceAsync(reviewer, evidenceUrl, application);
        await RejectAdjustmentAsync(owner, adjustmentUrl, request, CropSeasonErrors.PhiEvidenceInsufficient.Code,
            "Same numerical dose in a different unit from the stock");

        applicationContent = applicationContent with { DoseUnit = seeded.StockUnit, Dose = PlannedDose + 1m };
        application = await ReplaceEvidenceAsync(owner, evidenceUrl, application, applicationContent);
        application = await VerifyEvidenceAsync(reviewer, evidenceUrl, application);
        await RejectAdjustmentAsync(owner, adjustmentUrl, request, CropSeasonErrors.PhiEvidenceInsufficient.Code,
            "Application dose differs from the verified task's actual material quantity");

        applicationContent = applicationContent with { Dose = PlannedDose };
        application = await ReplaceEvidenceAsync(owner, evidenceUrl, application, applicationContent);
        application = await VerifyEvidenceAsync(reviewer, evidenceUrl, application);
        application = await ReplaceEvidenceAsync(owner, evidenceUrl, application, applicationContent);
        await RejectAdjustmentAsync(owner, adjustmentUrl, request, CropSeasonErrors.PhiEvidenceInsufficient.Code,
            "A superseded verified application cannot replace the current pending revision");
        await VerifyEvidenceAsync(reviewer, evidenceUrl, application);

        (string Scenario, PhiEvidenceInput Content)[] wrongLabels =
        [
            ("Same numerical dose in a different label unit", labelContent with { DoseUnit = $"{seeded.StockUnit}/HA" }),
            ("Different use on label", labelContent with { ApplicationUse = "Disease control" }),
            ("Different method on label", labelContent with { ApplicationMethod = "Soil drench" }),
            ("Dose above label range", labelContent with { MinimumDose = 1m, MaximumDose = 1.9m }),
            ("Dose below label range", labelContent with { MinimumDose = 2.1m, MaximumDose = 3m }),
            ("Label expired before proposed use", labelContent with { EndDate = boundary.AddDays(-1) }),
            ("Label effective after proposed use", labelContent with { Date = boundary.AddDays(1) })
        ];
        foreach (var (scenario, content) in wrongLabels)
        {
            label = await ReplaceEvidenceAsync(owner, evidenceUrl, label, content);
            label = await VerifyEvidenceAsync(reviewer, evidenceUrl, label);
            await RejectAdjustmentAsync(owner, adjustmentUrl, request, CropSeasonErrors.PhiEvidenceInsufficient.Code, scenario);
        }

        label = await ReplaceEvidenceAsync(owner, evidenceUrl, label, labelContent with { Date = boundary });
        await VerifyEvidenceAsync(reviewer, evidenceUrl, label);
        await RejectAdjustmentAsync(owner, adjustmentUrl, request with { NewOneTimeDate = boundary.AddDays(1) },
            CropSeasonErrors.PhiShorteningForbidden.Code, "One day less than the interval on the verified label");

        var afterDenials = await ReadAsync<SeasonalCarePlanDetailDto>(owner, planUrl);
        var deniedHistory = await ReadAsync<PagedAdjustmentsDto>(owner, adjustmentUrl);
        Assert.Multiple(() =>
        {
            Assert.That(afterDenials.RowVersion, Is.EqualTo(before.RowVersion));
            Assert.That(afterDenials.ExpectedCares.Single(c => c.CareActionId == seeded.ActionId).ExpectedDate, Is.EqualTo(original));
            Assert.That(deniedHistory.Items, Is.Empty);
        });

        using var allowed = await owner.PostAsJsonAsync(adjustmentUrl, request, JsonOptions);
        var adjustment = await ReadResponseAsync<AdjustCarePlanResponseDto>(allowed, HttpStatusCode.OK);
        var updated = await ReadAsync<SeasonalCarePlanDetailDto>(owner, planUrl);
        var recorded = (await ReadAsync<PagedAdjustmentsDto>(owner, adjustmentUrl)).Items.Single();
        Assert.Multiple(() =>
        {
            Assert.That(adjustment.AppliedExpectedDate, Is.EqualTo(boundary));
            Assert.That(adjustment.PhiDecision.CanSubmit, Is.True);
            Assert.That(adjustment.PhiDecision.ReasonCodes, Is.Empty);
            Assert.That(updated.ExpectedCares.Single(c => c.CareActionId == seeded.ActionId).ExpectedDate, Is.EqualTo(boundary));
            Assert.That(recorded.AdjustmentId, Is.EqualTo(adjustment.AdjustmentId));
            Assert.That(recorded.AppliedExpectedDate, Is.EqualTo(boundary));
        });
    }

    private static async Task<SeededSchedule> SeedScheduleAsync(CustomWebApplicationFactory factory, Guid ownerId, Guid reviewerId,
        DateTimeOffset now, DateOnly original, DateOnly applied)
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var orchard = MemberOrchard.Create($"PHI orchard {suffix}", "Test address", ownerId: ownerId);
        var zone = Zone.Create(orchard.Id, $"PHI zone {suffix}", MonitoringReportingTestHelpers.CreatePolygon(106.1, 10.1, 106.2, 10.2));
        var otherZone = Zone.Create(orchard.Id, $"Other PHI zone {suffix}", MonitoringReportingTestHelpers.CreatePolygon(106.3, 10.3, 106.4, 10.4));
        var fruit = FruitType.Create($"PHI fruit {suffix}");
        var variety = Variety.Create(fruit.Id, "PHI variety");
        var otherVariety = Variety.Create(fruit.Id, "Other PHI variety");
        var unit = Unit.Create($"PHI-{suffix}", $"Stock unit {suffix}");
        var registrationCode = $"REG-{suffix}";
        var product = InputProduct.Create($"Pesticide {suffix}", "Pesticide", "Bottle",
            registrationCode: registrationCode, preHarvestIntervalDays: 3);
        var otherProduct = InputProduct.Create($"Other pesticide {suffix}", "Pesticide", "Bottle",
            registrationCode: $"OTHER-{suffix}", preHarvestIntervalDays: 3);
        var inventory = Require(InventoryItem.CreateConsumableMaterial(orchard.Id, $"Stock {suffix}", unit.Id, inputProductId: product.Id));
        RequireSuccess(inventory.RecordStockReceipt(100m, 1m, now.AddDays(-20)));

        await db.AddRangeAsync([orchard, zone, otherZone, fruit, variety, otherVariety, unit, product, otherProduct, inventory], ct);
        db.Entry(orchard).SetLegacyCatalogCode("OrchardCode", $"PO{suffix}");
        db.Entry(zone).SetLegacyCatalogCode("ZoneCode", $"PZ{suffix}");
        db.Entry(otherZone).SetLegacyCatalogCode("ZoneCode", $"QZ{suffix}");
        db.Entry(fruit).SetLegacyCatalogCode("Code", $"PF{suffix}");
        db.Entry(variety).SetLegacyCatalogCode("Code", $"PV{suffix}");
        db.Entry(otherVariety).SetLegacyCatalogCode("Code", $"QV{suffix}");

        var start = applied.AddDays(-10);
        var lifecycle = Require(VarietyLifecycle.Create(orchard.Id, variety.Id, start));
        var stage = Require(lifecycle.AddLifecycleStage(1, "Production"));
        var seasonal = Require(stage.AddSeasonalStage(1, "Fruit development"));
        var action = Require(seasonal.AddCareAction("Schedule spray", CareActionRecurrence.OneTime, null, "Pest control milestone",
            defaultInputProductId: product.Id, defaultQuantity: PlannedDose, defaultInputProduct: product,
            enforcementLevel: CareEnforcementLevel.Mandatory, vietGapCriterionCode: "TCVN-3.2.2.1", allowedToleranceDays: 2,
            preHarvestCutoffDays: 3));
        action.PinProductBasis(product);
        var otherAction = Require(seasonal.AddCareAction("Other spray", CareActionRecurrence.OneTime, null, "Other milestone"));
        var season = Require(CropSeason.Create(zone.Id, variety.Id, stage.Id, lifecycle.Id, seasonal.Id, $"PHI schedule {suffix}",
            start, original.AddDays(30), baselineLifecycle: lifecycle, zone: zone));
        var otherSeason = Require(CropSeason.Create(otherZone.Id, variety.Id, stage.Id, lifecycle.Id, seasonal.Id, $"Other schedule {suffix}",
            start, original.AddDays(30), baselineLifecycle: lifecycle, zone: otherZone));
        var dates = new Dictionary<Guid, DateOnly> { [action.Id] = original, [otherAction.Id] = original };
        Require(season.ApplyCarePlan(lifecycle, start, dates));
        await db.AddRangeAsync([lifecycle, season, otherSeason], ct);

        var taskStage = season.Stages.Single();
        var expected = taskStage.ExpectedCares.Single(c => c.CareActionId == action.Id);
        var otherExpected = taskStage.ExpectedCares.Single(c => c.CareActionId == otherAction.Id);
        var taskTime = now.AddDays(-8);
        var resourceId = AddVerifiedResource(db, ownerId, orchard, zone, season, taskStage, expected, inventory, applied, taskTime, PlannedDose);

        var applicationContent = new PhiEvidenceContent(applied, null, "Historical field log", "Signed spray entry",
            "Historical import", null, null, null, ApplicationUse, ApplicationMethod, PlannedDose, null, null, unit.Code, null, null);

        // Imported records can retain valid foreign keys without matching the action's evidence scope.
        AddHistoricalApplication(season.Id, zone.Id, variety.Id, product.Id, otherExpected, PlannedDose);
        AddHistoricalApplication(otherSeason.Id, zone.Id, variety.Id, product.Id, expected, PlannedDose);
        AddHistoricalApplication(season.Id, otherZone.Id, variety.Id, product.Id, expected, PlannedDose);
        AddHistoricalApplication(season.Id, zone.Id, otherVariety.Id, product.Id, expected, PlannedDose);
        AddHistoricalApplication(season.Id, zone.Id, variety.Id, otherProduct.Id, expected, PlannedDose);
        AddHistoricalApplication(season.Id, zone.Id, variety.Id, product.Id, expected, PlannedDose + 1m);

        await db.SaveChangesAsync(ct);
        return new SeededSchedule(season.Id, action.Id, product.Id, resourceId, unit.Code, registrationCode);

        void AddHistoricalApplication(Guid seasonId, Guid zoneId, Guid varietyId, Guid productId, ExpectedCare care, decimal plannedQuantity)
        {
            var historicalResource = AddVerifiedResource(db, ownerId, orchard, zone, season, taskStage, care, inventory, applied, taskTime, plannedQuantity);
            var source = PhiEvidenceDocument.Create(seasonId, zoneId, varietyId, PhiEvidenceKind.Application, null, productId, historicalResource);
            var revision = source.Submit(applicationContent, ownerId, now);
            RequireSuccess(source.Review(revision, true, "Checked the historical field log", reviewerId, now));
            db.AddRange(source, revision);
        }
    }

    private static Guid AddVerifiedResource(ApplicationDbContext db, Guid ownerId, MemberOrchard orchard, Zone zone,
        CropSeason season, CropSeasonStage stage, ExpectedCare expected, InventoryItem inventory,
        DateOnly applied, DateTimeOffset taskTime, decimal plannedQuantity)
    {
        var task = Require(CareTask.CreateRoutine(orchard.Id, season.Id, stage.Id, CareTaskTargetScope.Zone, applied,
            cropSeason: season, cropSeasonStage: stage, expectedCareId: expected.Id, expectedCare: expected, targetZoneId: zone.Id, targetZone: zone));
        RequireSuccess(task.AddPlannedResource(inventory, plannedQuantity, taskTime));
        RequireSuccess(task.Start(taskTime));
        RequireSuccess(task.ReportCompletion(taskTime.AddMinutes(15), [Guid.NewGuid()]));
        RequireSuccess(task.Verify(ownerId, ownerId, taskTime.AddMinutes(30),
            [TaskResourceVerificationInput.ForMaterial(inventory, PlannedDose)]));
        db.CareTasks.Add(task);
        return task.Resources.Single().Id;
    }

    private static PhiEvidenceInput Evidence(DateOnly date) => new(date, null, "Signed field record", "Checked source document",
        "Confirm schedule evidence", null, null, null, null, null, null, null, null, null, null, null, null);

    private static async Task<PhiEvidenceMutationDto> SubmitEvidenceAsync(HttpClient owner, string url, PhiEvidenceKind kind,
        PhiEvidenceInput content, Guid? inputProductId = null, Guid? taskResourceId = null)
    {
        using var response = await owner.PostAsJsonAsync(url, new { kind, content, inputProductId, taskResourceId }, JsonOptions);
        return await ReadResponseAsync<PhiEvidenceMutationDto>(response, HttpStatusCode.Created);
    }

    private static async Task<PhiEvidenceMutationDto> ReplaceEvidenceAsync(HttpClient owner, string url, PhiEvidenceMutationDto current,
        PhiEvidenceInput content)
    {
        using var response = await owner.PutAsJsonAsync($"{url}/{current.Id}", new { current.RowVersion, content }, JsonOptions);
        return await ReadResponseAsync<PhiEvidenceMutationDto>(response, HttpStatusCode.OK);
    }

    private static async Task<PhiEvidenceMutationDto> VerifyEvidenceAsync(HttpClient reviewer, string url, PhiEvidenceMutationDto current)
    {
        using var response = await reviewer.PostAsJsonAsync($"{url}/{current.Id}/reviews",
            new { current.Version, verified = true, reason = "Verified the signed source" }, JsonOptions);
        var result = await ReadResponseAsync<PhiEvidenceMutationDto>(response, HttpStatusCode.OK);
        Assert.That(result.Status, Is.EqualTo(PhiEvidenceStatus.Verified));
        return result;
    }

    private static async Task RejectAdjustmentAsync(HttpClient owner, string url, AdjustCarePlanRequestDto request, string code, string scenario)
    {
        using var response = await owner.PostAsJsonAsync(url, request, JsonOptions);
        var error = await ReadResponseAsync<JsonElement>(response, HttpStatusCode.Conflict, scenario);
        Assert.That(error.GetProperty("errorCode").GetString(), Is.EqualTo(code), scenario);
    }

    private static async Task<T> ReadAsync<T>(HttpClient client, string url) where T : class
    {
        using var response = await client.GetAsync(url);
        return await ReadResponseAsync<T>(response, HttpStatusCode.OK);
    }

    private static async Task<T> ReadResponseAsync<T>(HttpResponseMessage response, HttpStatusCode status, string? scenario = null)
    {
        Assert.That(response.StatusCode, Is.EqualTo(status), $"{scenario} {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<T>(JsonOptions))!;
    }

    private static T Require<T>(Result<T> result)
    {
        RequireSuccess(result);
        return result.Value;
    }

    private static void RequireSuccess(Result result) => Assert.That(result.IsSuccess, Is.True, result.Error.Description);

    private sealed record SeededSchedule(Guid SeasonId, Guid ActionId, Guid ProductId, Guid ResourceId, string StockUnit, string RegistrationCode);
}
