using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.CareTasks.Contracts;
using HQSCare.Application.Features.ProtocolCompliance.Contracts;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public sealed class ProtocolComplianceOccurrenceIntegrationTests
{
    private const string CareTasksPath = "/api/care-tasks";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private ObservedFactory _factory = null!;
    private HttpClient _client = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp() => _factory = new ObservedFactory();

    [SetUp]
    public void SetUp() => _client = _factory.CreateClient();

    [TearDown]
    public void TearDown() => _client.Dispose();

    [OneTimeTearDown]
    public async Task OneTimeTearDownAsync() => await _factory.DisposeAsync();

    private sealed class ObservedFactory : CustomWebApplicationFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureServices(services => RequestFailureDiagnostics.Register(services, static context =>
                HttpMethods.IsPost(context.Request.Method)
                && string.Equals(context.Request.Path.Value, CareTasksPath, StringComparison.Ordinal)));
        }
    }

    [Test]
    public async Task RecurringVerifications_PreserveBothDueOccurrencesAcrossScheduleRolls()
    {
        var (ownerToken, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (coopToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var today = TimeProvider.System.GetVietnamToday();
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var data = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId, "Kpi", CareEnforcementLevel.Mandatory);
        var stage = data.Season.Stages.Single();
        var expectedCare = stage.ExpectedCares.Single();
        var firstDue = today.AddDays(-15);
        var secondDue = today.AddDays(-8);

        expectedCare.UpdateDate(firstDue.AddDays(-data.CareAction.AllowedToleranceDays), data.CareAction.AllowedToleranceDays);
        await db.SaveChangesAsync();

        Authorize(ownerToken);
        var firstTask = await CreateCompletedTaskAsync(data.Season, stage, expectedCare, data.Zone.Id, firstDue);
        var duplicateTask = await CreateCompletedTaskAsync(data.Season, stage, expectedCare, data.Zone.Id, firstDue);
        await VerifyAsync(firstTask, firstDue.AddDays(-data.CareAction.AllowedToleranceDays));
        await VerifyAsync(duplicateTask, firstDue.AddDays(-data.CareAction.AllowedToleranceDays));

        Authorize(coopToken);
        var beforeSecondVerification = await ReadReportAsync(data.Orchard.Id, firstDue, secondDue);
        Assert.Multiple(() =>
        {
            Assert.That(beforeSecondVerification.Overview.DueMandatoryOccurrencesCount, Is.EqualTo(2));
            Assert.That(beforeSecondVerification.Overview.VerifiedMandatoryOccurrencesCount, Is.EqualTo(1));
            Assert.That(beforeSecondVerification.Overview.OverallMandatoryComplianceRatePercent, Is.EqualTo(50m));
        });

        Authorize(ownerToken);
        var secondTask = await CreateCompletedTaskAsync(data.Season, stage, expectedCare, data.Zone.Id, secondDue);
        await VerifyAsync(secondTask, secondDue.AddDays(-data.CareAction.AllowedToleranceDays));

        Authorize(coopToken);
        var report = await ReadReportAsync(data.Orchard.Id, firstDue, secondDue);
        var detail = await ReadDetailAsync(data.Orchard.Id, firstDue, secondDue);
        var outside = await ReadReportAsync(data.Orchard.Id, firstDue.AddDays(1), secondDue.AddDays(-1));

        DateOnly[] dueDates = [firstDue, secondDue];
        Guid?[] verifiedTaskIds = [firstTask.Id, secondTask.Id];
        Assert.Multiple(() =>
        {
            Assert.That(report.Overview.DueMandatoryOccurrencesCount, Is.EqualTo(2));
            Assert.That(report.Overview.VerifiedMandatoryOccurrencesCount, Is.EqualTo(2));
            Assert.That(report.Overview.OverallMandatoryComplianceRatePercent, Is.EqualTo(100m));
            Assert.That(report.Overview.OccurrenceHistoryComplete, Is.True);
            Assert.That(detail.Summary, Is.EqualTo(report.OrchardSummaries.Single()));
            Assert.That(detail.DueMandatoryOccurrences.Select(o => o.DueDate), Is.EqualTo(dueDates));
            Assert.That(detail.DueMandatoryOccurrences.Select(o => o.VerifiedCareTaskId),
                Is.EqualTo(verifiedTaskIds));
            Assert.That(outside.Overview.DueMandatoryOccurrencesCount, Is.Zero);
        });
    }

    [Test]
    public async Task RescheduledException_IsDueOnceOutsideTheOriginalPeriodAndNeverVerified()
    {
        var (ownerToken, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (coopToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var today = TimeProvider.System.GetVietnamToday();
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var data = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId, "Exc", CareEnforcementLevel.Mandatory);
        var (_, _, _, _, otherOwnerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var other = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, otherOwnerId, "Other", CareEnforcementLevel.Mandatory);
        var care = data.Season.Stages.Single().ExpectedCares.Single();
        var previousDue = care.DueWindowEnd;
        var revisedDue = today.AddDays(-3);

        care.UpdateDate(revisedDue, allowedToleranceDays: 0);
        care.MarkExceptionApproved();
        other.Season.Stages.Single().ExpectedCares.Single().UpdateDate(revisedDue, allowedToleranceDays: 0);
        await db.SaveChangesAsync();

        Authorize(ownerToken);
        using var forbidden = await _client.GetAsync($"/api/reports/protocol-compliance/orchards/{data.Orchard.Id}");
        Assert.That(forbidden.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));

        Authorize(coopToken);
        var oldPeriod = await ReadReportAsync(data.Orchard.Id, previousDue, previousDue);
        var revisedReport = await ReadReportAsync(data.Orchard.Id, revisedDue, revisedDue);
        var detail = await ReadDetailAsync(data.Orchard.Id, revisedDue, revisedDue);
        var otherReport = await ReadReportAsync(other.Orchard.Id, revisedDue, revisedDue);
        var filtered = await ReadReportAsync(data.Orchard.Id, revisedDue, revisedDue, $"&varietyId={other.Variety.Id}");
        var closedSeasonReport = await ReadReportAsync(data.Orchard.Id, revisedDue, revisedDue, $"&seasonStatus={CropSeasonStatus.Closed}");
        using var invalidPeriod = await _client.GetAsync(
            $"/api/reports/protocol-compliance?{Period(revisedDue, previousDue)}");

        Assert.Multiple(() =>
        {
            Assert.That(oldPeriod.Overview.DueMandatoryOccurrencesCount, Is.Zero);
            Assert.That(revisedReport.Overview.DueMandatoryOccurrencesCount, Is.EqualTo(1));
            Assert.That(revisedReport.Overview.VerifiedMandatoryOccurrencesCount, Is.Zero);
            Assert.That(revisedReport.Overview.ApprovedMandatoryOccurrenceExceptionsCount, Is.EqualTo(1));
            Assert.That(revisedReport.Overview.OverallMandatoryComplianceRatePercent, Is.Zero);
            Assert.That(detail.DueMandatoryOccurrences.Single().ComplianceStatus, Is.EqualTo(ExpectedCareComplianceStatus.ExceptionApproved));
            Assert.That(otherReport.Overview.DueMandatoryOccurrencesCount, Is.EqualTo(1));
            Assert.That(otherReport.Overview.ApprovedMandatoryOccurrenceExceptionsCount, Is.Zero);
            Assert.That(filtered.Overview.DueMandatoryOccurrencesCount, Is.Zero);
            Assert.That(closedSeasonReport.Overview.DueMandatoryOccurrencesCount, Is.Zero);
            Assert.That(invalidPeriod.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        });
    }

    [Test]
    public async Task LegacyRollingSchedule_IdentifiesMissingHistoryAndCountsTheObservedDeadline()
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (coopToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var data = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId, "Old", CareEnforcementLevel.Mandatory);
        var care = data.Season.Stages.Single().ExpectedCares.Single();
        var knownDue = TimeProvider.System.GetVietnamToday().AddDays(-2);
        care.UpdateDate(knownDue, allowedToleranceDays: 0);
        db.Entry(care).Property(c => c.HasFullOccurrenceHistory).CurrentValue = false;
        db.Entry(care).Property(c => c.OccurrenceNumber).CurrentValue = 0;
        await db.SaveChangesAsync();

        Authorize(coopToken);
        var historical = await ReadReportAsync(data.Orchard.Id, data.Season.StartDate, knownDue);
        var known = await ReadDetailAsync(data.Orchard.Id, knownDue, knownDue);

        Assert.Multiple(() =>
        {
            Assert.That(historical.Overview.DueMandatoryOccurrencesCount, Is.EqualTo(1));
            Assert.That(historical.Overview.OccurrenceHistoryComplete, Is.False);
            Assert.That(historical.Overview.OverallMandatoryComplianceRatePercent, Is.Null);
            Assert.That(known.Summary.OccurrenceHistoryComplete, Is.True);
            Assert.That(known.DueMandatoryOccurrences.Single().DueDate, Is.EqualTo(knownDue));
        });
    }

    private void Authorize(string token) =>
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

    private async Task<(Guid Id, string RowVersion)> CreateCompletedTaskAsync(
        CropSeason season, CropSeasonStage stage, ExpectedCare expectedCare, Guid zoneId, DateOnly executionDate)
    {
        // Schedule on the occurrence date. The reporting client still observes both elapsed periods.
        var clock = new FakeTimeProvider(VietnamTime.GetStartOfVietnamDay(executionDate).AddHours(8));
        using var scheduler = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddSingleton<TimeProvider>(clock)));
        using var client = scheduler.CreateClient();
        client.DefaultRequestHeaders.Authorization = _client.DefaultRequestHeaders.Authorization;
        using var response = await client.PostAsJsonAsync(CareTasksPath, new CreateRoutineCareTaskRequest
        {
            CropSeasonId = season.Id,
            CropSeasonStageId = stage.Id,
            ExpectedCareId = expectedCare.Id,
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = zoneId,
            ExecutionDate = executionDate,
            ExecutionMethod = CareTaskExecutionMethod.Personal
        }, JsonOptions);
        var diagnostics = response.StatusCode == HttpStatusCode.InternalServerError
            ? await scheduler.Services.GetRequiredService<RequestFailureDiagnostics>().DescribeResponseAsync(response)
            : null;
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created), diagnostics);
        var created = (await response.Content.ReadFromJsonAsync<CreateCareTaskResponse>(JsonOptions))!;

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var task = await db.CareTasks.SingleAsync(t => t.Id == created.Id);
        var now = clock.GetUtcNow();
        Assert.That(task.Start(now.AddMinutes(-10)).IsSuccess, Is.True);
        Assert.That(task.ReportCompletion(now.AddMinutes(-5), [Guid.NewGuid()], "Field work completed").IsSuccess, Is.True);
        await db.SaveChangesAsync();
        return (task.Id, Convert.ToBase64String(task.RowVersion));
    }

    private async Task VerifyAsync((Guid Id, string RowVersion) task, DateOnly actualVerifiedDate)
    {
        using var response = await _client.PostAsJsonAsync($"/api/care-tasks/{task.Id}/verify",
            new VerifyCareTaskRequest(null, actualVerifiedDate, null, task.RowVersion), JsonOptions);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync());
    }

    private async Task<ProtocolComplianceReportResponse> ReadReportAsync(
        Guid orchardId, DateOnly start, DateOnly end, string additionalFilters = "")
    {
        using var response = await _client.GetAsync(
            $"/api/reports/protocol-compliance?memberOrchardId={orchardId}&{Period(start, end)}{additionalFilters}");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<ProtocolComplianceReportResponse>(JsonOptions))!;
    }

    private async Task<OrchardProtocolComplianceDetailResponse> ReadDetailAsync(Guid orchardId, DateOnly start, DateOnly end)
    {
        using var response = await _client.GetAsync($"/api/reports/protocol-compliance/orchards/{orchardId}?{Period(start, end)}");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<OrchardProtocolComplianceDetailResponse>(JsonOptions))!;
    }

    private static string Period(DateOnly start, DateOnly end) => string.Create(CultureInfo.InvariantCulture,
        $"periodStart={start:yyyy-MM-dd}&periodEnd={end:yyyy-MM-dd}");
}
