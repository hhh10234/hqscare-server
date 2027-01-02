using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.Dashboards;
using HQSCare.Application.Features.Dashboards.Common;
using HQSCare.Application.Features.ProtocolCompliance;
using HQSCare.Application.Features.ProtocolCompliance.Contracts;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
[NonParallelizable]
public sealed class ProtocolDeviationDetailIntegrationTests
{
    private const string Route = "/api/reports/protocol-compliance/deviations/";
    private static readonly string[] ExpectedProperties =
    [
        "adjustmentId", "cropSeasonId", "seasonName", "memberOrchardId", "orchardName", "ownerFullName",
        "careActionId", "careType", "enforcementLevel", "baselineRuleSnapshot", "originalRule", "adjustedRule",
        "reason", "effectiveDate", "deviationClassification", "approvalStatus", "adjustmentStatus", "reviewedAt",
        "reviewerCredentialRef", "appliedAt"
    ];
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };
    private CustomWebApplicationFactory _factory = null!;
    private HttpClient _client = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp() => _factory = new CustomWebApplicationFactory();

    [SetUp]
    public void SetUp() => _client = _factory.CreateClient();

    [TearDown]
    public void TearDown() => _client.Dispose();

    [OneTimeTearDown]
    public async Task OneTimeTearDownAsync() => await _factory.DisposeAsync();

    [TestCase(CareEnforcementLevel.Recommended, 14, CarePlanDeviationClassification.MinorDeviation)]
    [TestCase(CareEnforcementLevel.Mandatory, 14, CarePlanDeviationClassification.MajorExceptionRequired)]
    public async Task Htx_ExactId_ReturnsReportProjectionWithoutWritingOrOpeningPrivateTargets(
        CareEnforcementLevel level, int interval, CarePlanDeviationClassification classification)
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (repToken, _, _, _, repId) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var data = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId, "Detail", level);
        var today = TimeProvider.System.GetVietnamToday();
        var adjustment = data.Season.AdjustCarePlan(data.CareAction.Id, "Every 7 days", $"Every {interval} days",
            "Exact identity technical deviation", today, today, TimeProvider.System.GetUtcNow(),
            newCycleIntervalDays: interval, targetStageId: data.Season.Stages.Single().Id,
            baselineLifecycle: data.Season.BaselineLifecycle).Value;
        db.CarePlanAdjustments.Add(adjustment);
        var notification = Notification.Create(repId, "ProtocolExceptionRequested", "Read-only boundary",
            TimeProvider.System.GetUtcNow(), RecordTypeWhitelist.ProtocolException, adjustment.Id);
        db.Notifications.Add(notification);
        await db.SaveChangesAsync();
        Assert.That(adjustment.DeviationClassification, Is.EqualTo(classification));
        var versionBefore = data.Season.RowVersion.ToArray();
        var statusBefore = adjustment.Status;
        var approvalBefore = adjustment.ApprovalStatus;
        var queries = scope.ServiceProvider.GetRequiredService<IProtocolComplianceQueries>();
        var report = await queries.GetComplianceReportAsync(today, today, today, 7, null, data.Orchard.Id, null);
        var expected = report.Deviations.Single(d => d.AdjustmentId == adjustment.Id);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", repToken);
        for (var read = 0; read < 2; read++)
        {
            using var response = await _client.GetAsync(Route + adjustment.Id);
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            var actual = await response.Content.ReadFromJsonAsync<ProtocolDeviationSummaryItemResponse>(JsonOptions);
            Assert.That(actual, Is.EqualTo(expected));
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.That(document.RootElement.EnumerateObject().Select(p => p.Name), Is.EquivalentTo(ExpectedProperties));
        }
        await db.Entry(data.Season).ReloadAsync();
        await db.Entry(adjustment).ReloadAsync();
        await db.Entry(notification).ReloadAsync();
        Assert.Multiple(() =>
        {
            Assert.That(data.Season.RowVersion, Is.EqualTo(versionBefore));
            Assert.That(adjustment.Status, Is.EqualTo(statusBefore));
            Assert.That(adjustment.ApprovalStatus, Is.EqualTo(approvalBefore));
            Assert.That(notification.IsRead, Is.False);
        });
        var safe = scope.ServiceProvider.GetRequiredService<IRecordDetailQueries>();
        var exception = await safe.GetRecordDetailAsync(RecordTypeWhitelist.ProtocolException, adjustment.Id, repId, true);
        Assert.That(exception is not null, Is.EqualTo(classification == CarePlanDeviationClassification.MajorExceptionRequired));
        Assert.That(await safe.GetRecordDetailAsync(RecordTypeWhitelist.CropSeason, data.Season.Id, repId, true), Is.Null);
        Assert.That(await safe.GetRecordDetailAsync(RecordTypeWhitelist.ExpectedCare,
            data.Season.Stages.Single().ExpectedCares.Single().Id, repId, true), Is.Null);
    }

    [Test]
    public async Task Htx_DetailDoesNotDependOnReportFiltersOrOpenSeasonStatus()
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var today = TimeProvider.System.GetVietnamToday();
        var first = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId, "IdentityA");
        var (_, _, _, _, secondOwnerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var second = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, secondOwnerId, "IdentityB");
        var ids = new List<Guid>();
        foreach (var data in new[] { first, second })
        {
            var adjustment = data.Season.AdjustCarePlan(data.CareAction.Id, "Every 7 days", "Every 14 days",
                "Independent exact lookup", today, today, TimeProvider.System.GetUtcNow(), newCycleIntervalDays: 14,
                targetStageId: data.Season.Stages.Single().Id, baselineLifecycle: data.Season.BaselineLifecycle).Value;
            db.CarePlanAdjustments.Add(adjustment);
            ids.Add(adjustment.Id);
        }
        db.Entry(first.Season).Property(s => s.Status).CurrentValue = CropSeasonStatus.Closed;
        await db.SaveChangesAsync();
        var filtered = await scope.ServiceProvider.GetRequiredService<IProtocolComplianceQueries>()
            .GetComplianceReportAsync(today, today, today, 7, second.Variety.Id, second.Orchard.Id, CropSeasonStatus.Active);
        Assert.That(filtered.Deviations.Select(d => d.AdjustmentId), Does.Not.Contain(ids[0]));
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await _client.GetAsync(Route + ids[0]);
        var detail = await response.Content.ReadFromJsonAsync<ProtocolDeviationSummaryItemResponse>(JsonOptions);
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(detail!.AdjustmentId, Is.EqualTo(ids[0]));
            Assert.That(detail.CropSeasonId, Is.EqualTo(first.Season.Id));
            Assert.That(detail.MemberOrchardId, Is.EqualTo(first.Orchard.Id));
            Assert.That(detail.AdjustmentId, Is.Not.EqualTo(ids[1]));
        });
    }

    [Test]
    public async Task Htx_MissingAndWithinTolerance_ReturnSameNotFoundContract()
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var data = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId, "Tolerance");
        var today = TimeProvider.System.GetVietnamToday();
        var adjustment = data.Season.AdjustCarePlan(data.CareAction.Id, "Every 7 days", "Every 8 days",
            "Within allowed tolerance", today, today, TimeProvider.System.GetUtcNow(), newCycleIntervalDays: 8,
            targetStageId: data.Season.Stages.Single().Id, baselineLifecycle: data.Season.BaselineLifecycle).Value;
        db.CarePlanAdjustments.Add(adjustment);
        await db.SaveChangesAsync();
        Assert.That(adjustment.DeviationClassification, Is.EqualTo(CarePlanDeviationClassification.WithinTolerance));
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        foreach (var id in new[] { adjustment.Id, Guid.NewGuid() })
        {
            using var response = await _client.GetAsync(Route + id);
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.That(document.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("CarePlanAdjustment.NotFound"));
            Assert.That(response.Content.Headers.ContentType!.MediaType, Is.EqualTo("application/problem+json"));
        }
    }

    [Test]
    public async Task Access_AnonymousOwnerAndEmptyId_EnforceHttpContract()
    {
        var id = Guid.NewGuid();
        using var anonymous = await _client.GetAsync(Route + id);
        Assert.That(anonymous.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        var (ownerToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);
        using var owner = await _client.GetAsync(Route + id);
        Assert.That(owner.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        var (repToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", repToken);
        using var empty = await _client.GetAsync(Route + Guid.Empty);
        Assert.That(empty.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using var document = JsonDocument.Parse(await empty.Content.ReadAsStringAsync());
        Assert.That(document.RootElement.GetProperty("validationErrors").EnumerateArray().Any(e =>
            e.GetProperty("field").GetString() == "adjustmentId"
            && e.GetProperty("code").GetString() == "CarePlanAdjustment.AdjustmentId.Required"), Is.True);
        foreach (var response in new[] { anonymous, owner, empty })
        {
            Assert.That(response.Content.Headers.ContentType!.MediaType, Is.EqualTo("application/problem+json"));
        }
    }
}
