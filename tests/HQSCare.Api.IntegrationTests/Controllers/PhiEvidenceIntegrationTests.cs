using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Features.HarvestRecords;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public sealed class PhiEvidenceIntegrationTests
{
    private readonly List<HttpClient> _signedInClients = [];
    private CustomWebApplicationFactory _factory = null!;
    private HttpClient _registrationClient = null!;

    [OneTimeSetUp]
    public void CreateFactory() => _factory = new CustomWebApplicationFactory();

    [SetUp]
    public void CreateRegistrationClient()
    {
        _registrationClient = _factory.CreateClient();
    }

    [TearDown]
    public void DisposeClients()
    {
        _registrationClient.Dispose();
        foreach (var client in _signedInClients)
        {
            client.Dispose();
        }

        _signedInClients.Clear();
    }

    private Task<(HttpClient Client, Guid UserId)> SignInAsync(string role) =>
        TaskLaborCostTestData.CreateSignedInClientAsync(_factory, _registrationClient, _signedInClients, role);

    [OneTimeTearDown]
    public async Task DisposeFactory() => await _factory.DisposeAsync();

    [Test]
    public async Task SubmitAndReview_UsesServerActorsAndPreservesEarlierRevision()
    {
        var (owner, ownerId) = await SignInAsync(Roles.OrchardOwner);
        var (other, _) = await SignInAsync(Roles.OrchardOwner);
        var (reviewer, reviewerId) = await SignInAsync(Roles.CooperativeRepresentative);
        var context = await HarvestRecordTestData.SeedAsync(_factory, ownerId);
        var route = $"/api/crop-seasons/{context.SeasonId}/phi-evidence";
        var through = HarvestRecordTestData.VietnamToday();
        var original = new
        {
            kind = "NonUse",
            submittedBy = Guid.NewGuid(),
            content = new { date = context.SeasonStartDate, endDate = through, sourceReference = "signed field log 1", sourceContent = "Signed report confirming no pesticide use for the recorded dates.", reason = "Archived original" }
        };

        using var wrongOrchard = await other.PostAsJsonAsync(route, original);
        using var wrongRole = await reviewer.PostAsJsonAsync(route, original);
        using var submit = await owner.PostAsJsonAsync(route, original);
        Assert.That(wrongOrchard.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(wrongRole.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(submit.StatusCode, Is.EqualTo(HttpStatusCode.Created), await submit.Content.ReadAsStringAsync());
        var created = await submit.Content.ReadFromJsonAsync<JsonElement>();
        var id = created.GetProperty("id").GetGuid();

        using var foreignRead = await other.GetAsync($"{route}/{id}");
        var review = new { version = 1, verified = true, reason = "Checked the signed field log", reviewedBy = Guid.NewGuid() };
        using var forbiddenReview = await owner.PostAsJsonAsync($"{route}/{id}/reviews", review);
        using var reviewFirst = await reviewer.PostAsJsonAsync($"{route}/{id}/reviews", review);
        Assert.That(foreignRead.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(forbiddenReview.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(reviewFirst.StatusCode, Is.EqualTo(HttpStatusCode.OK), await reviewFirst.Content.ReadAsStringAsync());

        var token = (await reviewFirst.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("rowVersion").GetString();
        string[] correctionSources = ["signed field log 2A", "signed field log 2B"];
        var corrections = correctionSources
            .Select(source => owner.PutAsJsonAsync($"{route}/{id}", new
            {
                rowVersion = token,
                content = new { date = context.SeasonStartDate, endDate = through, sourceReference = source, sourceContent = "Corrected signed report covers all recorded dates.", reason = "Correct date range" }
            }));
        var writes = await Task.WhenAll(corrections);
        try
        {
            HttpStatusCode[] outcomes = [HttpStatusCode.OK, HttpStatusCode.Conflict];
            Assert.That(writes.Select(r => r.StatusCode), Is.EquivalentTo(outcomes));
        }
        finally
        {
            foreach (var response in writes)
            {
                response.Dispose();
            }
        }

        using var staleReview = await reviewer.PostAsJsonAsync($"{route}/{id}/reviews", review);
        Assert.That(staleReview.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        using var get = await reviewer.GetAsync($"{route}/{id}");
        Assert.That(get.StatusCode, Is.EqualTo(HttpStatusCode.OK), await get.Content.ReadAsStringAsync());
        var revisions = (await get.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("revisions");
        Assert.Multiple(() =>
        {
            Assert.That(revisions.GetArrayLength(), Is.EqualTo(2));
            Assert.That(revisions[0].GetProperty("status").GetString(), Is.EqualTo("Verified"));
            Assert.That(revisions[0].GetProperty("submittedBy").GetGuid(), Is.EqualTo(ownerId));
            Assert.That(revisions[0].GetProperty("reviewedBy").GetGuid(), Is.EqualTo(reviewerId));
            Assert.That(revisions[0].GetProperty("sourceReference").GetString(), Is.EqualTo("signed field log 1"));
            Assert.That(revisions[1].GetProperty("status").GetString(), Is.EqualTo("Pending"));
        });

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await db.PhiEvidenceRevisions.CountAsync(revision => revision.DocumentId == id), Is.EqualTo(2));

        var ct = TestContext.CurrentContext.CancellationToken;
        await using var rollback = await db.Database.BeginTransactionAsync(ct);
        var restriction = Assert.ThrowsAsync<SqlException>(async () =>
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM dbo.PhiEvidenceDocuments WHERE Id = {id}", ct));
        Assert.That(restriction!.Number, Is.EqualTo(547));
        await rollback.RollbackAsync(ct);
    }

    [Test]
    public async Task HarvestAssessment_UsesReviewedAtUseLabelAndRetainsKnownViolationDuringCorrection()
    {
        var (owner, ownerId) = await SignInAsync(Roles.OrchardOwner);
        var (reviewer, _) = await SignInAsync(Roles.CooperativeRepresentative);
        var context = await HarvestRecordTestData.SeedAsync(_factory, ownerId);
        var route = $"/api/crop-seasons/{context.SeasonId}/phi-evidence";
        var harvestDate = HarvestRecordTestData.VietnamToday().AddDays(-1);
        var applied = harvestDate.AddDays(-6);
        var productId = await SeedPesticideAsync();

        var (labelId, labelRevisionId, labelToken) = await SubmitAndVerifyAsync(owner, reviewer, route, new
        {
            kind = "LabelBasis",
            inputProductId = productId,
            content = LabelContent(context.SeasonStartDate, applied.AddDays(1), "Edition 1", 7)
        });

        var (applicationId, _, correctionToken) = await SubmitAndVerifyAsync(owner, reviewer, route, new
        {
            kind = "Application",
            inputProductId = productId,
            content = ApplicationContent(applied, labelRevisionId, "Foliar spray")
        });

        await SubmitAndVerifyAsync(owner, reviewer, route, new
        {
            kind = "NonUse",
            content = new
            {
                date = context.SeasonStartDate,
                endDate = harvestDate,
                sourceReference = "Conflicting field log",
                sourceContent = "The field log claims that no pesticides were applied in this zone.",
                reason = "Historical source reported non-use"
            }
        });

        await ReplaceCurrentCatalogLabelAsync(productId);
        using var create = await owner.PostAsJsonAsync(HarvestRecordTestData.HarvestsUrl(context.SeasonId),
            HarvestRecordTestData.RecordBody(context, harvestDate));
        Assert.That(create.StatusCode, Is.EqualTo(HttpStatusCode.Created), await create.Content.ReadAsStringAsync());
        var harvest = await create.Content.ReadFromJsonAsync<JsonElement>();
        var recordRoute = HarvestRecordTestData.HarvestUrl(context.SeasonId, harvest.GetProperty("id").GetGuid());
        var original = harvest.GetProperty("phiAssessment");

        Assert.Multiple(() =>
        {
            Assert.That(original.GetProperty("status").GetString(), Is.EqualTo("Violation"));
            Assert.That(original.GetProperty("reasonCodes").EnumerateArray().Select(value => value.GetString()),
                Does.Contain("ConflictingNonUseEvidence"));
            Assert.That(original.GetProperty("applications")[0].GetProperty("preHarvestIntervalDays").GetInt32(), Is.EqualTo(7));
            Assert.That(original.GetProperty("applications")[0].GetProperty("reEntryIntervalHours").GetInt32(), Is.EqualTo(12));
            Assert.That(original.GetProperty("applications")[0].GetProperty("labelBasis").GetProperty("registrationCode").GetString(),
                Is.EqualTo("VN-HIST"));
        });

        using var correction = await owner.PutAsJsonAsync($"{route}/{applicationId}", new
        {
            rowVersion = correctionToken,
            content = ApplicationContent(applied, labelRevisionId, "Plant drench")
        });
        Assert.That(correction.StatusCode, Is.EqualTo(HttpStatusCode.OK), await correction.Content.ReadAsStringAsync());

        using var supersedeLabel = await owner.PutAsJsonAsync($"{route}/{labelId}", new
        {
            rowVersion = labelToken,
            content = LabelContent(applied.AddDays(2), null, "Edition 2", 0)
        });
        Assert.That(supersedeLabel.StatusCode, Is.EqualTo(HttpStatusCode.OK), await supersedeLabel.Content.ReadAsStringAsync());
        using var reviewLabel = await reviewer.PostAsJsonAsync($"{route}/{labelId}/reviews",
            new { version = 2, verified = true, reason = "Checked the later official label effective date" });
        Assert.That(reviewLabel.StatusCode, Is.EqualTo(HttpStatusCode.OK), await reviewLabel.Content.ReadAsStringAsync());

        var pending = await ReadHarvestAssessmentAsync(owner, recordRoute);
        Assert.That(pending.GetProperty("status").GetString(), Is.EqualTo("Violation"));
        Assert.That(pending.GetProperty("reasonCodes").EnumerateArray().Select(value => value.GetString()),
            Does.Contain("UnverifiedApplicationEvidence"));

        using var reviewCorrection = await reviewer.PostAsJsonAsync($"{route}/{applicationId}/reviews",
            new { version = 2, verified = true, reason = "Confirmed the application method correction" });
        Assert.That(reviewCorrection.StatusCode, Is.EqualTo(HttpStatusCode.OK), await reviewCorrection.Content.ReadAsStringAsync());

        var corrected = await ReadHarvestAssessmentAsync(owner, recordRoute);
        Assert.Multiple(() =>
        {
            Assert.That(corrected.GetProperty("status").GetString(), Is.EqualTo("InsufficientEvidence"));
            Assert.That(corrected.GetProperty("reasonCodes").EnumerateArray().Select(value => value.GetString()),
                Does.Contain("MissingLabelBasis"));
            Assert.That(corrected.GetProperty("permitsDelivery").GetBoolean(), Is.False);
        });
    }

    [Test]
    public async Task EarliestPlannedHarvest_RequiresVerifiedCurrentEvidence()
    {
        var (owner, ownerId) = await SignInAsync(Roles.OrchardOwner);
        var (reviewer, _) = await SignInAsync(Roles.CooperativeRepresentative);
        var context = await HarvestRecordTestData.SeedAsync(_factory, ownerId);
        var route = $"/api/crop-seasons/{context.SeasonId}/phi-evidence";
        var date = HarvestRecordTestData.VietnamToday().AddDays(10);

        using var submit = await owner.PostAsJsonAsync(route, new
        {
            kind = "PlannedHarvest",
            content = new
            {
                date,
                sourceReference = "Season harvest schedule",
                sourceContent = "Horticultural supervisor records the earliest planned harvest date.",
                reason = "Season plan on file"
            }
        });
        Assert.That(submit.StatusCode, Is.EqualTo(HttpStatusCode.Created), await submit.Content.ReadAsStringAsync());
        var submission = await submit.Content.ReadFromJsonAsync<JsonElement>();
        var id = submission.GetProperty("id").GetGuid();
        using var scope = _factory.Services.CreateScope();
        var query = scope.ServiceProvider.GetRequiredService<IPhiComplianceQueries>();
        var ct = TestContext.CurrentContext.CancellationToken;
        Assert.That(await query.GetVerifiedEarliestHarvestDateAsync(context.SeasonId, context.ZoneId, ct), Is.Null);

        using var verified = await reviewer.PostAsJsonAsync($"{route}/{id}/reviews",
            new { version = 1, verified = true, reason = "Checked the dated schedule and crop season scope" });
        Assert.That(verified.StatusCode, Is.EqualTo(HttpStatusCode.OK), await verified.Content.ReadAsStringAsync());
        Assert.That(await query.GetVerifiedEarliestHarvestDateAsync(context.SeasonId, context.ZoneId, ct), Is.EqualTo(date));
        Assert.That(await query.GetVerifiedEarliestHarvestDateAsync(context.SeasonId, Guid.NewGuid(), ct), Is.Null);
    }

    [Test]
    public async Task EarliestPlannedHarvest_UsesEarliestVerifiedCurrentDate()
    {
        var (owner, ownerId) = await SignInAsync(Roles.OrchardOwner);
        var (reviewer, _) = await SignInAsync(Roles.CooperativeRepresentative);
        var context = await HarvestRecordTestData.SeedAsync(_factory, ownerId);
        var route = $"/api/crop-seasons/{context.SeasonId}/phi-evidence";
        var earliest = HarvestRecordTestData.VietnamToday().AddDays(10);
        var later = earliest.AddDays(5);

        var (laterId, _, laterToken) = await SubmitAndVerifyAsync(owner, reviewer, route, new
        {
            kind = "PlannedHarvest", content = Content(later, "Late collection schedule")
        });
        var (earliestId, _, earliestToken) = await SubmitAndVerifyAsync(owner, reviewer, route, new
        {
            kind = "PlannedHarvest", content = Content(earliest, "Early collection schedule")
        });
        using var scope = _factory.Services.CreateScope();
        var query = scope.ServiceProvider.GetRequiredService<IPhiComplianceQueries>();
        var ct = TestContext.CurrentContext.CancellationToken;
        Assert.That(await ReadEarliestAsync(), Is.EqualTo(earliest));

        using var draft = await owner.PostAsJsonAsync(route, new
        {
            kind = "PlannedHarvest", content = Content(earliest.AddDays(-1), "Unconfirmed draft schedule")
        });
        Assert.That(draft.StatusCode, Is.EqualTo(HttpStatusCode.Created), await draft.Content.ReadAsStringAsync());
        Assert.That(await ReadEarliestAsync(), Is.EqualTo(earliest));
        var draftId = (await draft.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        await ReviewAsync(draftId, 1, verified: false);
        Assert.That(await ReadEarliestAsync(), Is.EqualTo(earliest));

        var corrected = earliest.AddDays(2);
        await CorrectAsync(earliestId, earliestToken, corrected);
        Assert.That(await ReadEarliestAsync(), Is.EqualTo(later));

        await CorrectAsync(laterId, laterToken, later.AddDays(1));
        await ReviewAsync(laterId, 2, verified: false);
        Assert.That(await ReadEarliestAsync(), Is.Null);

        await ReviewAsync(earliestId, 2, verified: true);
        Assert.That(await ReadEarliestAsync(), Is.EqualTo(corrected));

        Task<DateOnly?> ReadEarliestAsync() => query.GetVerifiedEarliestHarvestDateAsync(context.SeasonId, context.ZoneId, ct);

        async Task CorrectAsync(Guid id, string token, DateOnly date)
        {
            using var response = await owner.PutAsJsonAsync($"{route}/{id}", new
            {
                rowVersion = token, content = Content(date, "Corrected collection schedule")
            });
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync());
        }

        async Task ReviewAsync(Guid id, int version, bool verified)
        {
            using var response = await reviewer.PostAsJsonAsync($"{route}/{id}/reviews",
                new { version, verified, reason = "Checked collection schedules against signed records" });
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync());
        }

        static object Content(DateOnly date, string sourceReference) => new
        {
            date, sourceReference, sourceContent = "Dated harvest schedule for this crop season", reason = "Reconcile harvest dates"
        };
    }

    private static object LabelContent(DateOnly date, DateOnly? endDate, string registrationVersion, int preHarvestIntervalDays) => new
    {
        date,
        endDate,
        sourceReference = "Archived official label VN-HIST",
        sourceContent = "The archived registration decision specifies authorized use, PHI and REI.",
        reason = "Recorded the effective edition and its authorized application",
        registrationCode = "VN-HIST",
        registrationVersion,
        applicationUse = "Fruit pest",
        applicationMethod = "Foliar spray",
        minimumDose = 0.5m,
        maximumDose = 1.5m,
        doseUnit = "ml/L",
        preHarvestIntervalDays,
        reEntryApplies = true,
        reEntryIntervalHours = 12
    };

    private static object ApplicationContent(DateOnly date, Guid labelRevisionId, string method) => new
    {
        date,
        sourceReference = "Signed pesticide use log",
        sourceContent = "The grower records an actual application and the measured dose.",
        reason = "Reconciled yard records",
        labelEvidenceRevisionId = labelRevisionId,
        applicationUse = "Fruit pest",
        applicationMethod = method,
        dose = 1m,
        doseUnit = "ml/L"
    };

    private static async Task<JsonElement> ReadHarvestAssessmentAsync(HttpClient owner, string route)
    {
        using var response = await owner.GetAsync(route);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("phiAssessment");
    }

    private static async Task<(Guid Id, Guid RevisionId, string RowVersion)> SubmitAndVerifyAsync(
        HttpClient owner, HttpClient reviewer, string route, object request)
    {
        using var response = await owner.PostAsJsonAsync(route, request);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created), await response.Content.ReadAsStringAsync());
        var submission = await response.Content.ReadFromJsonAsync<JsonElement>();
        var id = submission.GetProperty("id").GetGuid();
        using var reviewed = await reviewer.PostAsJsonAsync($"{route}/{id}/reviews",
            new { version = submission.GetProperty("version").GetInt32(), verified = true, reason = "Checked traceable evidence" });
        Assert.That(reviewed.StatusCode, Is.EqualTo(HttpStatusCode.OK), await reviewed.Content.ReadAsStringAsync());
        var decision = await reviewed.Content.ReadFromJsonAsync<JsonElement>();
        return (id, decision.GetProperty("revisionId").GetGuid(), decision.GetProperty("rowVersion").GetString()!);
    }

    private async Task<Guid> SeedPesticideAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var product = InputProduct.Create($"Historical pesticide {Guid.NewGuid():N}", "Pesticide", "Bottle",
            registrationCode: "VN-HIST", preHarvestIntervalDays: 7, reEntryIntervalHours: 12);
        await db.InputProducts.AddAsync(product, TestContext.CurrentContext.CancellationToken);
        await db.SaveChangesAsync();
        return product.Id;
    }

    private async Task ReplaceCurrentCatalogLabelAsync(Guid productId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var product = await db.InputProducts.SingleAsync(candidate => candidate.Id == productId);
        product.Update(product.ProductName, product.Category, product.PurchasePackage, product.Brand, product.Manufacturer, product.ActiveIngredient,
            registrationCode: "VN-NEW", preHarvestIntervalDays: 0, reEntryIntervalHours: 1);
        await db.SaveChangesAsync();
    }
}
