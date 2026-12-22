using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Interfaces;
#if !NAME_KEY_DROP
using HQSCare.Application.Common.Helpers;
#endif
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.CareTasks.Contracts;
using HQSCare.Application.Features.CropSeasons.Commands.CreateCropSeason;
using HQSCare.Application.Features.CropSeasons.Contracts;
using HQSCare.Application.Features.DeliveryLots.Contracts;
using HQSCare.Application.Features.HarvestRecords.Contracts;
using HQSCare.Application.Features.ProtocolCompliance.Contracts;
using HQSCare.Application.Features.VarietyLifecycles.Commands.CreateVarietyLifecycle;
using HQSCare.Application.Features.VarietyLifecycles.Contracts;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Infrastructure.BackgroundJobs;
using HQSCare.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NetTopologySuite.Geometries;
using NUnit.Framework;
using HQSCare.Application.Features.Allocations.Common;
using HQSCare.Application.Features.Allocations.Contracts;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public sealed class CooperativeProtocolGovernanceIntegrationTests
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private static readonly GeometryFactory GeometryFactory = new(new PrecisionModel(), 4326);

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

    private async Task AssertOkWithDiagnosticsAsync(
        HttpResponseMessage response, RequestFailureDiagnostics.RequestTimeline? timeline = null)
    {
        string? diagnostics = null;
        if (response.StatusCode != HttpStatusCode.OK)
        {
            diagnostics = await _factory.Services.GetRequiredService<RequestFailureDiagnostics>()
                .DescribeResponseAsync(response);
            if (timeline is not null)
            {
                diagnostics = $"{diagnostics}{Environment.NewLine}{timeline.Describe()}";
            }
        }

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), diagnostics);
    }

    private sealed class ObservedFactory : CustomWebApplicationFactory
    {
        internal MandatoryNotificationWriteFault NotificationWriteFault { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureServices(services => services.AddSingleton<IInterceptor>(NotificationWriteFault));
            builder.ConfigureServices(services => RequestFailureDiagnostics.Register(services, static context =>
                HttpMethods.IsPost(context.Request.Method)
                && ((context.Request.Path.StartsWithSegments("/api/crop-seasons")
                        && context.Request.Path.Value?.EndsWith("/care-plan", StringComparison.Ordinal) == true)
                    || (context.Request.Path.StartsWithSegments("/api/variety-lifecycles/exceptions")
                        && context.Request.Path.Value?.EndsWith("/review", StringComparison.Ordinal) == true))));
        }
    }

    private sealed class MandatoryNotificationWriteFault : SaveChangesInterceptor
    {
        private (Guid CareId, Guid RecipientId)? _target;
        private int _remainingFailures;
        private (Guid CareId, Guid OwnerId, Action Interrupt)? _interruption;

        public int InjectedCount { get; private set; }

        public void Arm(Guid careId, Guid recipientId, int failures)
        {
            _target = (careId, recipientId);
            _remainingFailures = failures;
            InjectedCount = 0;
        }

        public void InterruptBeforeCooperativeWrite(Guid careId, Guid ownerId, Action interrupt) =>
            _interruption = (careId, ownerId, interrupt);

        public void Disarm()
        {
            _target = null;
            _interruption = null;
        }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (_remainingFailures > 0 && _target is { } target && eventData.Context!.ChangeTracker.Entries<Notification>().Any(entry =>
                entry.State == EntityState.Added && entry.Entity.ReferenceRecordId == target.CareId
                && entry.Entity.UserId == target.RecipientId))
            {
                _remainingFailures--;
                InjectedCount++;
                throw new DbUpdateException("Injected mandatory reminder write interruption.");
            }

            if (_interruption is { } interruption && eventData.Context!.ChangeTracker.Entries<Notification>().Any(entry =>
                entry.State == EntityState.Added && entry.Entity.ReferenceRecordId == interruption.CareId
                && entry.Entity.UserId != interruption.OwnerId))
            {
                _interruption = null;
                interruption.Interrupt();
                cancellationToken.ThrowIfCancellationRequested();
            }

            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }
    }

    private static Polygon Square(double x1, double y1, double x2, double y2) =>
        GeometryFactory.CreatePolygon([
            new Coordinate(x1, y1), new Coordinate(x2, y1), new Coordinate(x2, y2),
            new Coordinate(x1, y2), new Coordinate(x1, y1)
        ]);

    private async Task<(Guid OrchardId, Guid ZoneId, Guid RowId, Guid PositionId, Guid PlantId)> SeedOrchardWithExistingVarietyAsync(
        Guid ownerId,
        Guid varietyId,
        string label)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var today = TimeProvider.System.GetVietnamToday();

        var orchard = MemberOrchard.Create($"Gov {label} {suffix}", $"Addr {suffix}", ownerId: ownerId);
        orchard.UpdateBoundary(Square(106.0, 10.0, 106.5, 10.5));
        var zone = Zone.Create(orchard.Id, $"Zone {suffix}", Square(106.1, 10.1, 106.3, 10.3));
        var row = PlantingRow.Create(zone.Id, $"Row {suffix}",
            GeometryFactory.CreateLineString([new Coordinate(106.12, 10.12), new Coordinate(106.28, 10.28)]));
        var pos = PlantPosition.Create(row.Id, 1, GeometryFactory.CreatePoint(new Coordinate(106.15, 10.15)));
        var plant = Plant.Create(pos.Id, varietyId, today.AddDays(-60), today).Value;

        await db.AddRangeAsync(orchard, zone, row, pos, plant);
#if !NAME_KEY_DROP
        db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = $"GOV_{suffix}".ToUpperInvariant();
        db.Entry(zone).Property<string>("ZoneCode").CurrentValue = $"ZN_{suffix}".ToUpperInvariant();
        db.Entry(row).Property<string>("RowCode").CurrentValue = $"RW_{suffix}".ToUpperInvariant();
#endif
        await db.SaveChangesAsync();
        return (orchard.Id, zone.Id, row.Id, pos.Id, plant.Id);
    }

    private async Task<Guid> SeedVarietyAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var fruitType = FruitType.Create($"GovFruit {suffix}");
        var variety = Variety.Create(fruitType.Id, $"GovVariety {suffix}");
        await db.AddRangeAsync(fruitType, variety);
#if !NAME_KEY_DROP
        db.Entry(fruitType).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"GFT{suffix}");
        db.Entry(variety).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"GVR{suffix}");
#endif
        await db.SaveChangesAsync();
        return variety.Id;
    }

    private async Task<(VarietyLifecycleDetailResponse Detail, Guid LifecycleStageId, Guid SeasonalStageId, Guid MandatoryActionId)> CreatePublishedProtocolAsync(
        string coopToken,
        Guid varietyId,
        DateOnly effectiveDate,
        ProtocolScopeType scopeType = ProtocolScopeType.AllVarietyOrchards,
        List<Guid>? designatedOrchardIds = null,
        Guid? defaultInputProductId = null,
        int allowedToleranceDays = 2,
        CareEnforcementLevel enforcementLevel = CareEnforcementLevel.Mandatory,
        int? preHarvestCutoff = null,
        bool oneTime = false)
    {
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", coopToken);
        var cmd = new CreateVarietyLifecycleCommand(
            varietyId,
            effectiveDate,
            [
                new CreateLifecycleStageInput
                {
                    StageOrder = 1,
                    StageName = "Productive Stage",
                    TechnicalGuidance = "Standard VietGAP cultivation",
                    VietGapClauseRef = "TCVN-3.2",
                    SeasonalStages =
                    [
                        new CreateSeasonalStageInput
                        {
                            StageOrder = 1,
                            StageName = "Flowering & Fruit Set",
                            ExpectedDurationDays = 45,
                            VietGapClauseRef = "TCVN-3.2.2",
                            CareActions =
                            [
                                new CreateCareActionInput
                                {
                                    CareType = "Mandatory VietGAP Spray",
                                    Recurrence = oneTime ? nameof(CareActionRecurrence.OneTime) : nameof(CareActionRecurrence.Recurring),
                                    CycleIntervalDays = oneTime ? null : 10,
                                    Milestone = oneTime ? "Pre-harvest pest control" : null,
                                    Instructions = "Apply within tolerance window",
                                    DefaultInputProductId = defaultInputProductId,
                                    DefaultQuantity = defaultInputProductId.HasValue ? 2m : null,
                                    EnforcementLevel = enforcementLevel,
                                    VietGapCriterionCode = "TCVN-3.2.2.1",
                                    AllowedToleranceDays = allowedToleranceDays,
                                    RecommendedDosage = "25ml/16L",
                                    PreHarvestCutoffDays = preHarvestCutoff ?? (defaultInputProductId.HasValue ? 14 : null)
                                }
                            ]
                        }
                    ]
                }
            ],
            ProtocolCode: $"VG-{Guid.NewGuid():N}"[..16].ToUpperInvariant(),
            ProtocolName: "Cooperative Mango VietGAP Protocol",
            StandardCode: "TCVN 11892-1:2017",
            StandardVersion: "2017",
            TechnicalReference: "TCVN 11892-1:2017 §3.2",
            ScopeType: scopeType,
            DesignatedOrchardIds: designatedOrchardIds,
            PublishImmediately: true,
            ApproverTechnicalTitle: "Chief Agronomist",
            ApproverCredentialRef: "CERT-VG-2026");

        var createResp = await _client.PostAsJsonAsync("/api/variety-lifecycles", cmd, JsonOptions);
        Assert.That(createResp.StatusCode, Is.EqualTo(HttpStatusCode.Created), await createResp.Content.ReadAsStringAsync());

        var created = await createResp.Content.ReadFromJsonAsync<CreateVarietyLifecycleResponse>(JsonOptions);
        Assert.That(created, Is.Not.Null);

        var detailResp = await _client.GetAsync($"/api/variety-lifecycles/{created!.Id}");
        Assert.That(detailResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var detail = await detailResp.Content.ReadFromJsonAsync<VarietyLifecycleDetailResponse>(JsonOptions);
        Assert.That(detail, Is.Not.Null);

        var lStage = detail!.Stages.Single();
        var sStage = lStage.SeasonalStages.Single();
        var careAction = sStage.CareActions.Single();
        return (detail, lStage.Id, sStage.Id, careAction.Id);
    }

    [TestCase(CareEnforcementLevel.Mandatory)]
    [TestCase(CareEnforcementLevel.Recommended)]
    [TestCase(CareEnforcementLevel.Advisory)]
    public async Task Phi5_DirectProposalChecksVerifiedHarvestAtEveryEnforcementLevel(CareEnforcementLevel level)
    {
        var (coopToken, _, _, _, verifierId) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var (ownerToken, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var today = TimeProvider.System.GetVietnamToday();
        var varietyId = await SeedVarietyAsync();
        var orchard = await SeedOrchardWithExistingVarietyAsync(ownerId, varietyId, "PhiReview");
        var (protocol, lifecycleStage, seasonalStage, actionId) = await CreatePublishedProtocolAsync(
            coopToken, varietyId, today, enforcementLevel: level, preHarvestCutoff: 7, oneTime: true);
        Assert.That(protocol.StandardCode, Is.EqualTo(VarietyLifecycle.CurrentStandardCode));

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);
        using var create = await _client.PostAsJsonAsync("/api/crop-seasons", new CreateCropSeasonCommand(
            orchard.OrchardId, orchard.ZoneId, varietyId, lifecycleStage, protocol.Id, seasonalStage,
            "PHI governed season", today, today.AddDays(50)), JsonOptions);
        Assert.That(create.StatusCode, Is.EqualTo(HttpStatusCode.Created), await create.Content.ReadAsStringAsync());
        var season = (await create.Content.ReadFromJsonAsync<CreateCropSeasonResponse>(JsonOptions))!;
        var original = today.AddDays(1);
        using var apply = await _client.PostAsJsonAsync($"/api/crop-seasons/{season.Id}/care-plan",
            new ApplySeasonalCarePlanRequest { RowVersion = season.RowVersion, OneTimeDates = new Dictionary<Guid, DateOnly> { [actionId] = original } }, JsonOptions);
        await AssertOkWithDiagnosticsAsync(apply);
        var applied = (await apply.Content.ReadFromJsonAsync<ApplySeasonalCarePlanResponse>(JsonOptions))!;
        var request = new AdjustCarePlanRequest
        {
            CareActionId = actionId, AdjustedRule = "Move pest control", Reason = "Change of weather",
            EffectiveDate = today, NewOneTimeDate = original.AddDays(2), RowVersion = applied.RowVersion
        };
        var url = $"/api/crop-seasons/{season.Id}/care-plan/adjustments";
        using var missing = await _client.PostAsJsonAsync(url, request, JsonOptions);
        await AssertPhiConflictAsync(missing, CropSeasonErrors.PhiEvidenceInsufficient.Code);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var entity = await db.CropSeasons.SingleAsync(s => s.Id == season.Id);
            await WritePlannedHarvestAsync(db, entity, ownerId, verifierId, original.AddDays(8));
        }

        using var unsafeDate = await _client.PostAsJsonAsync(url, request, JsonOptions);
        await AssertPhiConflictAsync(unsafeDate, CropSeasonErrors.PhiShorteningForbidden.Code);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.That(await db.ExpectedCares.Where(c => c.Id == applied.ActiveStage.ExpectedCares.Single().ExpectedCareId)
                .Select(c => c.ExpectedDate).SingleAsync(), Is.EqualTo(original));
            Assert.That(await db.ChangeHistories.CountAsync(h => h.EntityId == season.Id && h.ChangedFields == "PhiDecision"), Is.EqualTo(2));
        }

        using var boundary = await _client.PostAsJsonAsync(url, request with { NewOneTimeDate = original.AddDays(1) }, JsonOptions);
        Assert.That(boundary.StatusCode, Is.EqualTo(HttpStatusCode.OK), await boundary.Content.ReadAsStringAsync());
        var result = (await boundary.Content.ReadFromJsonAsync<AdjustCarePlanResponse>(JsonOptions))!;
        Assert.Multiple(() =>
        {
            Assert.That(result.AppliedExpectedDate, Is.EqualTo(original.AddDays(1)));
            Assert.That(result.PhiDecision.CanSubmit, Is.True);
            Assert.That(result.PhiDecision.ReasonCodes, Is.Empty);
        });
    }

    private static async Task AssertPhiConflictAsync(HttpResponseMessage response, string code)
    {
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict), await response.Content.ReadAsStringAsync());
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.That(body.GetProperty("errorCode").GetString(), Is.EqualTo(code));
    }

    private async Task<CreateCareTaskResponse> SchedulePendingCareTaskAsync(
        Guid? pendingTaskId,
        ScheduleCareTaskRequest request)
    {
        Assert.That(pendingTaskId, Is.Not.Null);
        var url = $"/api/care-tasks/{pendingTaskId}";
        using var detail = await _client.GetAsync(url);
        Assert.That(detail.StatusCode, Is.EqualTo(HttpStatusCode.OK), await detail.Content.ReadAsStringAsync());
        var pending = (await detail.Content.ReadFromJsonAsync<CareTaskDetailResponse>(JsonOptions))!;
        Assert.That(pending.Status, Is.EqualTo(CareTaskStatus.PendingScheduling));

        using var schedule = await _client.PutAsJsonAsync($"{url}/schedule", request with { RowVersion = pending.RowVersion }, JsonOptions);
        Assert.That(schedule.StatusCode, Is.EqualTo(HttpStatusCode.OK), await schedule.Content.ReadAsStringAsync());
        var scheduled = (await schedule.Content.ReadFromJsonAsync<CreateCareTaskResponse>(JsonOptions))!;
        Assert.Multiple(() =>
        {
            Assert.That(scheduled.Id, Is.EqualTo(pendingTaskId));
            Assert.That(scheduled.Status, Is.EqualTo(CareTaskStatus.Scheduled));
            Assert.That(scheduled.RowVersion, Is.Not.Empty.And.Not.EqualTo(pending.RowVersion));
        });
        return scheduled;
    }

    [Test]
    public async Task Phi6_ManualReviewAndJobReauthorizeAfterIndependentSeasonWriterAndJobHoldIsIdempotent()
    {
        var (coopToken, _, _, _, verifierId) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var (ownerToken, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var today = TimeProvider.System.GetVietnamToday();
        var varietyId = await SeedVarietyAsync();
        var orchard = await SeedOrchardWithExistingVarietyAsync(ownerId, varietyId, "PhiRace");
        var (protocol, lifecycleStage, seasonalStage, actionId) = await CreatePublishedProtocolAsync(
            coopToken, varietyId, today, allowedToleranceDays: 0, preHarvestCutoff: 7, oneTime: true);
        Assert.That(protocol.Stages.Single().SeasonalStages.Single().CareActions.Single().AllowedToleranceDays, Is.Zero);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);
        using var create = await _client.PostAsJsonAsync("/api/crop-seasons", new CreateCropSeasonCommand(
            orchard.OrchardId, orchard.ZoneId, varietyId, lifecycleStage, protocol.Id, seasonalStage, "Race season", today), JsonOptions);
        Assert.That(create.StatusCode, Is.EqualTo(HttpStatusCode.Created), await create.Content.ReadAsStringAsync());
        var season = (await create.Content.ReadFromJsonAsync<CreateCropSeasonResponse>(JsonOptions))!;
        using var apply = await _client.PostAsJsonAsync($"/api/crop-seasons/{season.Id}/care-plan", new ApplySeasonalCarePlanRequest
        {
            RowVersion = season.RowVersion,
            OneTimeDates = new Dictionary<Guid, DateOnly> { [actionId] = today.AddDays(2) }
        }, JsonOptions);
        await AssertOkWithDiagnosticsAsync(apply);
        var applied = (await apply.Content.ReadFromJsonAsync<ApplySeasonalCarePlanResponse>(JsonOptions))!;
        var scopeFactory = _factory.Services.GetRequiredService<IServiceScopeFactory>();
        await WriteCommittedPlannedHarvestAsync(scopeFactory, season.Id, ownerId, verifierId, today.AddDays(15), CancellationToken.None);

        using var proposal = await _client.PostAsJsonAsync($"/api/crop-seasons/{season.Id}/care-plan/adjustments", new AdjustCarePlanRequest
        {
            CareActionId = actionId, AdjustedRule = "Reschedule pest control", Reason = "Agronomist visit",
            NewOneTimeDate = today.AddDays(5), RowVersion = applied.RowVersion
        }, JsonOptions);
        Assert.That(proposal.StatusCode, Is.EqualTo(HttpStatusCode.OK), await proposal.Content.ReadAsStringAsync());
        var proposed = (await proposal.Content.ReadFromJsonAsync<AdjustCarePlanResponse>(JsonOptions))!;
        Assert.Multiple(() =>
        {
            Assert.That(proposed.Status, Is.EqualTo(nameof(CarePlanAdjustmentStatus.Pending)));
            Assert.That(proposed.DeviationClassification, Is.EqualTo(CarePlanDeviationClassification.MajorExceptionRequired));
            Assert.That(proposed.ApprovalStatus, Is.EqualTo(CarePlanAdjustmentApprovalStatus.PendingExceptionReview));
            Assert.That(proposed.PhiDecision.CanApprove, Is.True);
        });

        Assert.That(proposed.EffectiveDate, Is.EqualTo(today));
        // Exercise the deferred PHI job with an existing legacy request. The owner API
        // can no longer create a future effective date.
        using (var legacyScope = scopeFactory.CreateScope())
        {
            var legacyDb = legacyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var changed = await legacyDb.CarePlanAdjustments
                .Where(a => a.Id == proposed.AdjustmentId && a.ApprovalStatus == CarePlanAdjustmentApprovalStatus.PendingExceptionReview)
                .ExecuteUpdateAsync(update => update.SetProperty(a => a.EffectiveDate, today.AddDays(1)));
            Assert.That(changed, Is.EqualTo(1));
        }

        var reviewUrl = $"/api/variety-lifecycles/exceptions/{proposed.AdjustmentId}/review";
        var review = new { decision = "Approve", reviewDecisionNote = "Checked work schedule", reviewerCredentialRef = "HTX-019", rowVersion = proposed.NewRowVersion };
        using var ownerReview = await _client.PostAsJsonAsync(reviewUrl, review, JsonOptions);
        Assert.That(ownerReview.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden), await ownerReview.Content.ReadAsStringAsync());

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", coopToken);
        var queueUrl = $"/api/variety-lifecycles/exceptions?approvalStatus=PendingExceptionReview&varietyId={varietyId}";
        var safe = await ReadPendingExceptionAsync();
        Assert.Multiple(() =>
        {
            Assert.That(safe.SeasonRowVersion, Is.EqualTo(proposed.NewRowVersion));
            Assert.That(safe.PhiDecision.CanApprove, Is.True);
            Assert.That(safe.PhiDecision.ReasonCodes, Is.Empty);
        });

        var diagnostics = _factory.Services.GetRequiredService<RequestFailureDiagnostics>();
        using var reviewRequest = new HttpRequestMessage(HttpMethod.Post, reviewUrl)
        {
            Content = JsonContent.Create(review, options: JsonOptions)
        };
        using var timeline = diagnostics.TrackRequest(reviewRequest);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CurrentContext.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        timeline.Mark("Race budget started (15000 ms).");
        var readerSession = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var interceptor = _factory.PublicationInterceptor;
        interceptor.Reset();
        var dmvPolls = 0;
        try
        {
            await using var writerScope = scopeFactory.CreateAsyncScope();
            var writer = writerScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var manager = writerScope.ServiceProvider.GetRequiredService<IPublicationTransactionManager>();
            await using var writerTransaction = await manager.BeginPhiScopeAsync(season.Id, timeout.Token);
            var writerSession = ((SqlConnection)writer.Database.GetDbConnection()).ServerProcessId;
            timeline.Mark($"Writer session {writerSession} acquired the season lock.");
            var writerSeason = await writer.CropSeasons.SingleAsync(s => s.Id == season.Id, timeout.Token);
            await WritePlannedHarvestAsync(writer, writerSeason, ownerId, verifierId, today.AddDays(11));
            interceptor.OnUpdLockQueryExecutingAsync = command =>
            {
                if (command.Connection is SqlConnection connection)
                {
                    readerSession.TrySetResult(connection.ServerProcessId);
                }
                return Task.CompletedTask;
            };

            timeline.Mark("Review request sent with the race token.");
            var pendingReview = _client.SendAsync(reviewRequest, timeout.Token);
            var reader = await readerSession.Task.WaitAsync(timeout.Token);
            timeline.Mark($"Reader session {reader} entered the season lock command.");
            Assert.That(reader, Is.Not.EqualTo(writerSession));
            using var observerScope = scopeFactory.CreateScope();
            var observer = observerScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(25));
            string? waitType = null;
            while (!pendingReview.IsCompleted && waitType is null)
            {
                dmvPolls++;
                waitType = await observer.Database.SqlQuery<string>($"""
                    SELECT wait_type AS [Value] FROM sys.dm_exec_requests
                    WHERE session_id = {reader} AND blocking_session_id = {writerSession}
                        AND wait_type LIKE N'LCK[_]M[_]%'
                    """).FirstOrDefaultAsync(timeout.Token);
                if (waitType is null)
                {
                    await timer.WaitForNextTickAsync(timeout.Token);
                }
            }

            timeline.Mark($"DMV wait: {waitType ?? "not observed"}; polls: {dmvPolls}.");
            Assert.That(waitType, Is.Not.Null);
            timeline.Mark("Writer commit started.");
            await writerTransaction.CommitAsync(timeout.Token);
            timeline.Mark("Writer commit completed; awaiting the review response.");
            using var denied = await pendingReview.WaitAsync(timeout.Token);
            timeline.Mark($"Review response HTTP {(int)denied.StatusCode}.");
            if (denied.StatusCode != HttpStatusCode.Conflict)
            {
                timeline.Mark(await diagnostics.DescribeResponseAsync(denied));
            }
            await AssertPhiConflictAsync(denied, CropSeasonErrors.PhiShorteningForbidden.Code);
        }
        catch (Exception exception)
        {
            timeline.Mark($"Race failed with {exception.GetType().Name}; token canceled: {timeout.IsCancellationRequested}; DMV polls: {dmvPolls}.");
            await TestContext.Out.WriteLineAsync(timeline.Describe());
            throw;
        }
        finally
        {
            interceptor.Reset();
        }

        var blocked = await ReadPendingExceptionAsync();
        Assert.Multiple(() =>
        {
            Assert.That(blocked.SeasonRowVersion, Is.EqualTo(proposed.NewRowVersion));
            Assert.That(blocked.PhiDecision.CanApprove, Is.False);
            Assert.That(blocked.PhiDecision.ReasonCodes.Single(), Is.EqualTo(PhiDecisionReasonCode.PhiShorteningForbidden));
        });

        await WriteCommittedPlannedHarvestAsync(scopeFactory, season.Id, ownerId, verifierId, today.AddDays(15), CancellationToken.None);
        using var approved = await _client.PostAsJsonAsync(reviewUrl, review, JsonOptions);
        await AssertOkWithDiagnosticsAsync(approved);
        var approvedResponse = (await approved.Content.ReadFromJsonAsync<ProtocolExceptionReviewResponse>(JsonOptions))!;
        Assert.That(approvedResponse.AdjustmentStatus, Is.EqualTo(CarePlanAdjustmentStatus.Pending));
        using var stale = await _client.PostAsJsonAsync(reviewUrl, review, JsonOptions);
        await AssertPhiConflictAsync(stale, "Common.ConcurrencyConflict");

        var hook = new PlannedHarvestRaceHook(proposed.AdjustmentId, ct =>
            WriteCommittedPlannedHarvestAsync(scopeFactory, season.Id, ownerId, verifierId, today.AddDays(11), ct));
        var jobTime = new FakeTimeProvider(VietnamTime.GetStartOfVietnamDay(today.AddDays(1)).AddHours(1));
        var job = new SeasonalCarePlanAdjustmentCycleExecutor(scopeFactory, jobTime, NullLogger<SeasonalCarePlanAdjustmentCycleExecutor>.Instance, hook);
        await job.ExecuteCycleAsync(Guid.Empty, CancellationToken.None);
        await job.ExecuteCycleAsync(Guid.Empty, CancellationToken.None);

        using var persistedScope = scopeFactory.CreateScope();
        var db = persistedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persistedAdjustment = await db.CarePlanAdjustments.AsNoTracking().SingleAsync(a => a.Id == proposed.AdjustmentId);
        var expectedDate = await db.ExpectedCares.Where(c => c.Id == applied.ActiveStage.ExpectedCares.Single().ExpectedCareId)
            .Select(c => c.ExpectedDate).SingleAsync();
        var audits = await db.ChangeHistories.CountAsync(h => h.EntityId == season.Id && h.ActorType == ActorType.BackgroundJob
            && h.Reason == CropSeasonErrors.PhiShorteningForbidden.Code);
        Assert.Multiple(() =>
        {
            Assert.That(hook.Executions, Is.EqualTo(1));
            Assert.That(persistedAdjustment.Status, Is.EqualTo(CarePlanAdjustmentStatus.Superseded));
            Assert.That(persistedAdjustment.ApprovalStatus, Is.EqualTo(CarePlanAdjustmentApprovalStatus.ApprovedException));
            Assert.That(persistedAdjustment.ReviewedByUserId, Is.EqualTo(verifierId));
            Assert.That(persistedAdjustment.AppliedAt, Is.Null);
            Assert.That(expectedDate, Is.EqualTo(today.AddDays(2)));
            Assert.That(audits, Is.EqualTo(1));
        });

        async Task<ProtocolExceptionItemResponse> ReadPendingExceptionAsync()
        {
            using var response = await _client.GetAsync(queueUrl);
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync());
            var queue = await response.Content.ReadFromJsonAsync<JsonElement>();
            var item = queue.GetProperty("items").EnumerateArray()
                .Single(entry => entry.GetProperty("adjustmentId").GetGuid() == proposed.AdjustmentId);
            return item.Deserialize<ProtocolExceptionItemResponse>(JsonOptions)!;
        }
    }

    private sealed class PlannedHarvestRaceHook(Guid targetId, Func<CancellationToken, Task> updateEvidence) : ISeasonalCarePlanAdjustmentExecutionHook
    {
        public int Executions { get; private set; }

        public Task BeforeSaveAdjustmentAsync(Guid adjustmentId, Guid cropSeasonId, CancellationToken ct)
        {
            if (adjustmentId != targetId)
            {
                return Task.CompletedTask;
            }

            Executions++;
            return updateEvidence(ct);
        }
    }

    private static async Task WriteCommittedPlannedHarvestAsync(IServiceScopeFactory scopeFactory, Guid seasonId,
        Guid ownerId, Guid verifierId, DateOnly date, CancellationToken ct)
    {
        await using var writerScope = scopeFactory.CreateAsyncScope();
        var manager = writerScope.ServiceProvider.GetRequiredService<IPublicationTransactionManager>();
        await using var scope = await manager.BeginPhiScopeAsync(seasonId, ct);
        var db = writerScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var season = await db.CropSeasons.SingleAsync(s => s.Id == seasonId, ct);
        await WritePlannedHarvestAsync(db, season, ownerId, verifierId, date);
        await scope.CommitAsync(ct);
    }

    [Test]
    public async Task Phi6_VersionedProtocolKeepsPinned2017BasisAndValidatesTyped2026Changes()
    {
        var (coopToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var varietyId = await SeedVarietyAsync();
        var today = TimeProvider.System.GetVietnamToday();
        Guid legacyId;
        Guid productId;
        Guid replacementId;
        string legacyRowVersion;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var product = InputProduct.Create($"Registered spray {Guid.NewGuid():N}", "Pesticide", "Bottle",
                registrationCode: "PHI-2017", preHarvestIntervalDays: 7, reEntryIntervalHours: 24);
            var replacement = InputProduct.Create($"Replacement spray {Guid.NewGuid():N}", "Pesticide", "Bottle",
                registrationCode: "PHI-NEW", preHarvestIntervalDays: 8, reEntryIntervalHours: 24);
            await db.InputProducts.AddRangeAsync(product, replacement);
            await db.SaveChangesAsync();

            var legacy = VarietyLifecycle.Create(Guid.Empty, varietyId, today.AddDays(-30)).Value;
            var seasonal = legacy.AddLifecycleStage(1, "Production").Value.AddSeasonalStage(1, "Preharvest").Value;
            var action = seasonal.AddCareAction("Spray", CareActionRecurrence.OneTime, null, "Pest inspection",
                defaultInputProductId: product.Id, defaultQuantity: 2m, defaultInputProduct: product,
                enforcementLevel: CareEnforcementLevel.Mandatory, preHarvestCutoffDays: 8).Value;
            action.PinProductBasis(product);
            db.VarietyLifecycles.Add(legacy);
            await db.SaveChangesAsync();
            legacyId = legacy.Id;
            productId = product.Id;
            replacementId = replacement.Id;
            legacyRowVersion = Convert.ToBase64String(legacy.RowVersion);
        }

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", coopToken);
        var url = $"/api/variety-lifecycles/{legacyId}";
        using var shortCutoff = await _client.PutAsJsonAsync(url, Changes(productId, 2m, 6), JsonOptions);
        await AssertPhiConflictAsync(shortCutoff, CropSeasonErrors.PhiShorteningForbidden.Code);
        using var highDose = await _client.PutAsJsonAsync(url, Changes(productId, 3m, 8), JsonOptions);
        await AssertPhiConflictAsync(highDose, CropSeasonErrors.PhiEvidenceInsufficient.Code);
        using var lowDose = await _client.PutAsJsonAsync(url, Changes(productId, 1m, 8), JsonOptions);
        await AssertPhiConflictAsync(lowDose, CropSeasonErrors.PhiEvidenceInsufficient.Code);
        using var newMaterial = await _client.PutAsJsonAsync(url, Changes(replacementId, 2m, 8), JsonOptions);
        await AssertPhiConflictAsync(newMaterial, CropSeasonErrors.PhiEvidenceInsufficient.Code);
        using var downgrade = await _client.PutAsJsonAsync(url, Changes(productId, 2m, 8, CareEnforcementLevel.Advisory), JsonOptions);
        await AssertPhiConflictAsync(downgrade, CropSeasonErrors.PhiEvidenceInsufficient.Code);
        using var accepted = await _client.PutAsJsonAsync(url, Changes(productId, 2m, 9), JsonOptions);
        Assert.That(accepted.StatusCode, Is.EqualTo(HttpStatusCode.OK), await accepted.Content.ReadAsStringAsync());
        var current = (await accepted.Content.ReadFromJsonAsync<VarietyLifecycleDetailResponse>(JsonOptions))!;
        var currentAction = current.Stages.Single().SeasonalStages.Single().CareActions.Single();
        Assert.Multiple(() =>
        {
            Assert.That(current.Id, Is.Not.EqualTo(legacyId));
            Assert.That(current.Version, Is.EqualTo(2));
            Assert.That(current.StandardCode, Is.EqualTo(VarietyLifecycle.CurrentStandardCode));
            Assert.That(current.StandardVersion, Is.EqualTo(VarietyLifecycle.CurrentStandardVersion));
            Assert.That(currentAction.DefaultInputProductId, Is.EqualTo(productId));
            Assert.That(currentAction.DefaultInputProductRegistrationCode, Is.EqualTo("PHI-2017"));
            Assert.That(currentAction.PreHarvestIntervalDays, Is.EqualTo(7));
            Assert.That(currentAction.DefaultQuantity, Is.EqualTo(2m));
            Assert.That(currentAction.EnforcementLevel, Is.EqualTo(CareEnforcementLevel.Mandatory));
            Assert.That(currentAction.PreHarvestCutoffDays, Is.EqualTo(9));
        });

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var product = await db.InputProducts.SingleAsync(value => value.Id == productId);
            product.Update(product.ProductName, product.Category, product.PurchasePackage, null, null, null,
                registrationCode: "PHI-CATALOG-REVISION", preHarvestIntervalDays: 18);
            await db.SaveChangesAsync();
        }

        using var history = await _client.GetAsync(url);
        Assert.That(history.StatusCode, Is.EqualTo(HttpStatusCode.OK), await history.Content.ReadAsStringAsync());
        var historic = (await history.Content.ReadFromJsonAsync<VarietyLifecycleDetailResponse>(JsonOptions))!;
        var historicAction = historic.Stages.Single().SeasonalStages.Single().CareActions.Single();
        Assert.Multiple(() =>
        {
            Assert.That(historic.Id, Is.EqualTo(legacyId));
            Assert.That(historic.Version, Is.EqualTo(1));
            Assert.That(historic.StandardVersion, Is.EqualTo("2017"));
            Assert.That(historicAction.DefaultInputProductRegistrationCode, Is.EqualTo("PHI-2017"));
            Assert.That(historicAction.PreHarvestIntervalDays, Is.EqualTo(7));
            Assert.That(historicAction.DefaultQuantity, Is.EqualTo(2m));
            Assert.That(historicAction.EnforcementLevel, Is.EqualTo(CareEnforcementLevel.Mandatory));
            Assert.That(historicAction.PreHarvestCutoffDays, Is.EqualTo(8));
        });

        object Changes(Guid material, decimal quantity, int cutoff, CareEnforcementLevel level = CareEnforcementLevel.Mandatory) => new
        {
            effectiveDate = today,
            rowVersion = legacyRowVersion,
            reason = "Update action while preserving the interval",
            standardCode = "TCVN 11892-1:2017",
            standardVersion = "2017",
            approverTechnicalTitle = "Agronomist",
            approverCredentialRef = "HTX-020",
            stages = new[]
            {
                new CreateLifecycleStageInput
                {
                    StageOrder = 1, StageName = "Production",
                    SeasonalStages =
                    [
                        new CreateSeasonalStageInput
                        {
                            StageOrder = 1, StageName = "Preharvest",
                            CareActions =
                            [
                                new CreateCareActionInput
                                {
                                    CareType = "Spray", Recurrence = "OneTime", Milestone = "Pest inspection",
                                    DefaultInputProductId = material, DefaultQuantity = quantity, PreHarvestCutoffDays = cutoff,
                                    EnforcementLevel = level
                                }
                            ]
                        }
                    ]
                }
            }
        };
    }

    private static async Task WritePlannedHarvestAsync(ApplicationDbContext db, CropSeason season,
        Guid ownerId, Guid verifierId, DateOnly date)
    {
        var doc = await db.PhiEvidenceDocuments.SingleOrDefaultAsync(d => d.CropSeasonId == season.Id && d.Kind == PhiEvidenceKind.PlannedHarvest);
        if (doc is null)
        {
            doc = PhiEvidenceDocument.Create(season.Id, season.ZoneId, season.VarietyId, PhiEvidenceKind.PlannedHarvest, null, null, null);
            db.PhiEvidenceDocuments.Add(doc);
        }

        var now = TimeProvider.System.GetUtcNow();
        var revision = doc.Submit(new PhiEvidenceContent(date, null, "Field schedule", "Signed planned harvest date", "Reviewed schedule",
            null, null, null, null, null, null, null, null, null, null, null), ownerId, now);
        Assert.That(doc.Review(revision, true, "Verified signed schedule", verifierId, now).IsSuccess, Is.True);
        db.PhiEvidenceRevisions.Add(revision);
        await db.SaveChangesAsync();
    }

    [Test]
    public async Task ProtocolPublish_DesignatedScopeAndAcknowledgeAdoption_EnforcesScopeAndTracksAdoption()
    {
        var (coopToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var (allowedToken, _, _, _, allowedOwnerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (excludedToken, _, _, _, excludedOwnerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);

        var varietyId = await SeedVarietyAsync();
        var allowedOrchard = await SeedOrchardWithExistingVarietyAsync(allowedOwnerId, varietyId, "Allowed");
        var excludedOrchard = await SeedOrchardWithExistingVarietyAsync(excludedOwnerId, varietyId, "Excluded");
        var today = TimeProvider.System.GetVietnamToday();

        var (protocol, lStageId, sStageId, _) = await CreatePublishedProtocolAsync(
            coopToken,
            varietyId,
            today,
            ProtocolScopeType.DesignatedOrchards,
            [allowedOrchard.OrchardId]);

        // Allowed owner can view protocol and acknowledge adoption
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", allowedToken);
        var allowedDetailResp = await _client.GetAsync($"/api/variety-lifecycles/{protocol.Id}?memberOrchardId={allowedOrchard.OrchardId}");
        Assert.That(allowedDetailResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var ackResp = await _client.PostAsync(
            $"/api/variety-lifecycles/{protocol.Id}/acknowledge-adoption?memberOrchardId={allowedOrchard.OrchardId}",
            content: null);
        Assert.That(ackResp.StatusCode, Is.EqualTo(HttpStatusCode.OK), await ackResp.Content.ReadAsStringAsync());

        var adoptionResponse = await ackResp.Content.ReadFromJsonAsync<ProtocolAdoptionResponse>(JsonOptions);
        Assert.Multiple(() =>
        {
            Assert.That(adoptionResponse, Is.Not.Null);
            Assert.That(adoptionResponse!.AdoptionStatus, Is.EqualTo(ProtocolAdoptionStatus.Adopted));
            Assert.That(adoptionResponse.MemberOrchardId, Is.EqualTo(allowedOrchard.OrchardId));
            Assert.That(adoptionResponse.AcknowledgedAt, Is.Not.Null);
        });

        // Excluded owner cannot view designated protocol (404) or start crop season with it (409 ProtocolScopeExcluded)
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", excludedToken);
        var excludedDetailResp = await _client.GetAsync($"/api/variety-lifecycles/{protocol.Id}?memberOrchardId={excludedOrchard.OrchardId}");
        Assert.That(excludedDetailResp.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));

        var excludedSeasonResp = await _client.PostAsJsonAsync("/api/crop-seasons", new CreateCropSeasonCommand(
            excludedOrchard.OrchardId,
            excludedOrchard.ZoneId,
            varietyId,
            lStageId,
            protocol.Id,
            sStageId,
            "Excluded Season",
            today), JsonOptions);

        Assert.That(excludedSeasonResp.StatusCode, Is.EqualTo(HttpStatusCode.Conflict), await excludedSeasonResp.Content.ReadAsStringAsync());
        using var conflictJson = JsonDocument.Parse(await excludedSeasonResp.Content.ReadAsStringAsync());
        Assert.That(conflictJson.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(CropSeasonErrors.ProtocolScopeExcludedCode));

        // Allowed owner can create crop season and apply the care plan
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", allowedToken);
        var allowedSeasonResp = await _client.PostAsJsonAsync("/api/crop-seasons", new CreateCropSeasonCommand(
            allowedOrchard.OrchardId,
            allowedOrchard.ZoneId,
            varietyId,
            lStageId,
            protocol.Id,
            sStageId,
            "Allowed Season",
            today), JsonOptions);
        Assert.That(allowedSeasonResp.StatusCode, Is.EqualTo(HttpStatusCode.Created), await allowedSeasonResp.Content.ReadAsStringAsync());
        var seasonResponse = await allowedSeasonResp.Content.ReadFromJsonAsync<CreateCropSeasonResponse>(JsonOptions);
        Assert.That(seasonResponse, Is.Not.Null);

        var applyResp = await _client.PostAsJsonAsync($"/api/crop-seasons/{seasonResponse!.Id}/care-plan", new ApplySeasonalCarePlanRequest
        {
            RowVersion = seasonResponse.RowVersion
        }, JsonOptions);
        await AssertOkWithDiagnosticsAsync(applyResp);
    }

    [Test]
    public async Task MandatoryDeviationBeyondTolerance_BlocksJob04UntilApproved_AndCancellingTaskRevertsCompliance()
    {
        var (coopToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var (ownerToken, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (rejectOwnerToken, _, _, _, rejectOwnerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);

        var varietyId = await SeedVarietyAsync();
        var orchard1 = await SeedOrchardWithExistingVarietyAsync(ownerId, varietyId, "ExcApprove");
        var orchard2 = await SeedOrchardWithExistingVarietyAsync(rejectOwnerId, varietyId, "ExcReject");
        var today = TimeProvider.System.GetVietnamToday();

        var (protocol, lStageId, sStageId, mandatoryActionId) = await CreatePublishedProtocolAsync(
            coopToken,
            varietyId,
            today,
            ProtocolScopeType.AllVarietyOrchards,
            allowedToleranceDays: 2);

        // Create & apply season 1 (approve path)
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);
        var season1Create = await _client.PostAsJsonAsync("/api/crop-seasons", new CreateCropSeasonCommand(
            orchard1.OrchardId, orchard1.ZoneId, varietyId, lStageId, protocol.Id, sStageId, "Exception Approve Season", today), JsonOptions);
        Assert.That(season1Create.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var season1 = (await season1Create.Content.ReadFromJsonAsync<CreateCropSeasonResponse>(JsonOptions))!;

        var apply1 = await _client.PostAsJsonAsync($"/api/crop-seasons/{season1.Id}/care-plan",
            new ApplySeasonalCarePlanRequest { RowVersion = season1.RowVersion }, JsonOptions);
        await AssertOkWithDiagnosticsAsync(apply1);
        var appliedPlan1 = (await apply1.Content.ReadFromJsonAsync<ApplySeasonalCarePlanResponse>(JsonOptions))!;
        var expectedCare = appliedPlan1.ActiveStage.ExpectedCares.Single();
        var expectedCareId1 = expectedCare.ExpectedCareId;
        var executionDate = today.AddDays(1);

        // GBR-124: Schedule the pending task -> TaskScheduled -> Cancel -> reverts to Planned.
        var scheduledTask = await SchedulePendingCareTaskAsync(expectedCare.PendingCareTaskId, new ScheduleCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = orchard1.ZoneId,
            ExecutionDate = executionDate,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            WorkInstructions = "Scheduled mandatory spray"
        });

        using (var checkScope = _factory.Services.CreateScope())
        {
            var db = checkScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var ec = await db.ExpectedCares.AsNoTracking().SingleAsync(x => x.Id == expectedCareId1);
            var task = await db.CareTasks.AsNoTracking().SingleAsync(x => x.Id == scheduledTask.Id);
            Assert.Multiple(() =>
            {
                Assert.That(ec.ComplianceStatus, Is.EqualTo(ExpectedCareComplianceStatus.TaskScheduled));
                Assert.That(task.ExpectedCareId, Is.EqualTo(expectedCareId1));
                Assert.That(task.ExecutionDate, Is.EqualTo(executionDate));
            });
        }

        var cancelResp = await _client.PostAsJsonAsync($"/api/care-tasks/{scheduledTask.Id}/cancel",
            new CancelCareTaskRequest { CancellationReason = "Rescheduling window", RowVersion = scheduledTask.RowVersion }, JsonOptions);
        Assert.That(cancelResp.StatusCode, Is.EqualTo(HttpStatusCode.OK), await cancelResp.Content.ReadAsStringAsync());

        using (var checkScope = _factory.Services.CreateScope())
        {
            var db = checkScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var ec = await db.ExpectedCares.AsNoTracking().SingleAsync(x => x.Id == expectedCareId1);
            Assert.That(ec.ComplianceStatus, Is.EqualTo(ExpectedCareComplianceStatus.Planned));
        }

        // Submit MajorExceptionRequired adjustment (10d -> 20d with tolerance 2d, due today)
        var adjResp1 = await _client.PostAsJsonAsync($"/api/crop-seasons/{season1.Id}/care-plan/adjustments", new AdjustCarePlanRequest
        {
            CareActionId = mandatoryActionId,
            AdjustedRule = "Every 20 days",
            Reason = "Extended monsoon storm",
            EffectiveDate = today,
            NewCycleIntervalDays = 20,
            RowVersion = appliedPlan1.RowVersion
        }, JsonOptions);
        Assert.That(adjResp1.StatusCode, Is.EqualTo(HttpStatusCode.OK), await adjResp1.Content.ReadAsStringAsync());
        var adjDto1 = (await adjResp1.Content.ReadFromJsonAsync<AdjustCarePlanResponse>(JsonOptions))!;

        Assert.Multiple(() =>
        {
            Assert.That(adjDto1.DeviationClassification, Is.EqualTo(CarePlanDeviationClassification.MajorExceptionRequired));
            Assert.That(adjDto1.ApprovalStatus, Is.EqualTo(CarePlanAdjustmentApprovalStatus.PendingExceptionReview));
            Assert.That(adjDto1.Status, Is.EqualTo(nameof(CarePlanAdjustmentStatus.Pending)));
        });

        // Create & apply season 2 (reject path)
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", rejectOwnerToken);
        var season2Create = await _client.PostAsJsonAsync("/api/crop-seasons", new CreateCropSeasonCommand(
            orchard2.OrchardId, orchard2.ZoneId, varietyId, lStageId, protocol.Id, sStageId, "Exception Reject Season", today), JsonOptions);
        Assert.That(season2Create.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var season2 = (await season2Create.Content.ReadFromJsonAsync<CreateCropSeasonResponse>(JsonOptions))!;

        var apply2 = await _client.PostAsJsonAsync($"/api/crop-seasons/{season2.Id}/care-plan",
            new ApplySeasonalCarePlanRequest { RowVersion = season2.RowVersion }, JsonOptions);
        await AssertOkWithDiagnosticsAsync(apply2);
        var appliedPlan2 = (await apply2.Content.ReadFromJsonAsync<ApplySeasonalCarePlanResponse>(JsonOptions))!;

        var adjResp2 = await _client.PostAsJsonAsync($"/api/crop-seasons/{season2.Id}/care-plan/adjustments", new AdjustCarePlanRequest
        {
            CareActionId = mandatoryActionId,
            AdjustedRule = "Every 25 days",
            Reason = "Attempting delay",
            EffectiveDate = today,
            NewCycleIntervalDays = 25,
            RowVersion = appliedPlan2.RowVersion
        }, JsonOptions);
        Assert.That(adjResp2.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var adjDto2 = (await adjResp2.Content.ReadFromJsonAsync<AdjustCarePlanResponse>(JsonOptions))!;

        // JOB-04 must NOT apply adjustments while PendingExceptionReview
        await using (var jobScope = _factory.Services.CreateAsyncScope())
        {
            var job4 = jobScope.ServiceProvider.GetRequiredService<ISeasonalCarePlanAdjustmentCycleExecutor>();
            await job4.ExecuteCycleAsync(Guid.Empty, CancellationToken.None);
            var db = jobScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var pendingAdj = await db.CarePlanAdjustments.AsNoTracking().SingleAsync(a => a.Id == adjDto1.AdjustmentId);
            Assert.That(pendingAdj.Status, Is.EqualTo(CarePlanAdjustmentStatus.Pending));
            Assert.That(pendingAdj.ApprovalStatus, Is.EqualTo(CarePlanAdjustmentApprovalStatus.PendingExceptionReview));
        }

        // Cooperative Representative lists & reviews exceptions (UC-088)
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", coopToken);
        var exceptionsResp = await _client.GetAsync($"/api/variety-lifecycles/exceptions?pageSize=50");
        Assert.That(exceptionsResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using (var excDoc = JsonDocument.Parse(await exceptionsResp.Content.ReadAsStringAsync()))
        {
            var ids = excDoc.RootElement.GetProperty("items").EnumerateArray()
                .Select(e => e.GetProperty("adjustmentId").GetGuid())
                .ToList();
            Assert.That(ids, Does.Contain(adjDto1.AdjustmentId));
            Assert.That(ids, Does.Contain(adjDto2.AdjustmentId));
        }

        using var approveRequest = new HttpRequestMessage(HttpMethod.Post,
            $"/api/variety-lifecycles/exceptions/{adjDto1.AdjustmentId}/review")
        {
            Content = JsonContent.Create(
                new { decision = "Approve", reviewDecisionNote = "Approved after weather verification", reviewerCredentialRef = "AGRO-CERT-1" },
                options: JsonOptions)
        };
        using var approvalTimeline = _factory.Services.GetRequiredService<RequestFailureDiagnostics>().TrackRequest(approveRequest);
        approvalTimeline.Mark("Approve request sent.");
        using var approveResp = await _client.SendAsync(approveRequest);
        approvalTimeline.Mark($"Approve response HTTP {(int)approveResp.StatusCode}.");
        await AssertOkWithDiagnosticsAsync(approveResp, approvalTimeline);
        var approved = (await approveResp.Content.ReadFromJsonAsync<ProtocolExceptionReviewResponse>(JsonOptions))!;
        Assert.That(approved.ApprovalStatus, Is.EqualTo(CarePlanAdjustmentApprovalStatus.ApprovedException));

        using (var verifyScope = _factory.Services.CreateScope())
        {
            var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var ec = await db.ExpectedCares.AsNoTracking().SingleAsync(x => x.Id == expectedCareId1);
            Assert.That(ec.ComplianceStatus, Is.EqualTo(ExpectedCareComplianceStatus.ExceptionApproved));
        }

        var rejectResp = await _client.PostAsJsonAsync(
            $"/api/variety-lifecycles/exceptions/{adjDto2.AdjustmentId}/review",
            new { decision = "Reject", reviewDecisionNote = "Risk of pest outbreak too high", reviewerCredentialRef = "AGRO-CERT-1" },
            JsonOptions);
        await AssertOkWithDiagnosticsAsync(rejectResp);
        var rejected = (await rejectResp.Content.ReadFromJsonAsync<ProtocolExceptionReviewResponse>(JsonOptions))!;
        Assert.Multiple(() =>
        {
            Assert.That(rejected.ApprovalStatus, Is.EqualTo(CarePlanAdjustmentApprovalStatus.Rejected));
            Assert.That(rejected.AdjustmentStatus, Is.EqualTo(CarePlanAdjustmentStatus.Superseded));
        });
    }

    [Test]
    public async Task VerifiedChemicalTaskAfterHarvest_UsesActualApplicationAndKeepsComplianceReportsPrivate()
    {
        var (coopToken, _, _, _, verifierId) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var (ownerToken, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);

        var varietyId = await SeedVarietyAsync();
        var orchard = await SeedOrchardWithExistingVarietyAsync(ownerId, varietyId, "PhiAndReport");
        var today = TimeProvider.System.GetVietnamToday();
        var nowUtc = TimeProvider.System.GetUtcNow();
        var actualHarvestDate = today.AddDays(-1);
        var seasonStart = today.AddDays(-2);

        Guid phiProductId;
        Guid materialItemId;
        Guid kgUnitId;
        Guid gradeAId;
        Guid supplyId;
        Guid contractId;

        using (var seedScope = _factory.Services.CreateScope())
        {
            var db = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var suffix = Guid.NewGuid().ToString("N")[..8];
            var kgCode = Unit.NormalizeCode("KG");
            var kgUnit = await db.Units.FirstOrDefaultAsync(u => u.Code == kgCode);
            if (kgUnit is null)
            {
                kgUnit = Unit.Create("KG", "Kilogram", "KG");
                db.Units.Add(kgUnit);
            }
            var phiProduct = InputProduct.Create(
                $"Abamectin {suffix}",
                "Pesticide",
                "Bottle 500ml",
                registrationCode: "VN-PHI-14",
                vietGapPermittedStatus: VietGapPermittedStatus.Restricted,
                preHarvestIntervalDays: 14,
                reEntryIntervalHours: 24);
            var materialItem = InventoryItem.CreateConsumableMaterial(
                orchard.OrchardId, $"Abamectin Stock {suffix}", kgUnit.Id, inputProductId: phiProduct.Id).Value;
            materialItem.RecordStockReceipt(20m, 120000m, nowUtc);

            var gradeA = HarvestGrade.Create(orchard.OrchardId, varietyId, "Grade A", 1).Value;

            var contract = OutputContract.Create($"CT-PHI-{suffix}", "Private Export Buyer", today, today.AddMonths(1)).Value;
            var variety = await db.Varieties.SingleAsync(v => v.Id == varietyId);
            var cItem = contract.AddItem(variety.FruitTypeId, kgUnit.Id, "Grade A", 100m, 45000m, today.AddDays(10), varietyId).Value;
            var supplyReq = OrchardSupplyRequest.Create(contract.Id, $"SR-PHI-{suffix}").Value;
            var sItem = supplyReq.AddItem(cItem.Id, 100m, "Grade A", today, today.AddDays(10)).Value;
            supplyReq.Publish(today);

            await db.AddRangeAsync(phiProduct, materialItem, gradeA, contract, supplyReq);
            await db.SaveChangesAsync();

            phiProductId = phiProduct.Id;
            materialItemId = materialItem.Id;
            kgUnitId = kgUnit.Id;
            gradeAId = gradeA.Id;
            supplyId = sItem.Id;
            contractId = contract.Id;
        }

        // Publish protocol + adopt + create season + apply care plan
        var (protocol, lStageId, sStageId, actionId) = await CreatePublishedProtocolAsync(
            coopToken, varietyId, seasonStart, ProtocolScopeType.AllVarietyOrchards, defaultInputProductId: phiProductId, oneTime: true);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);
        await _client.PostAsync($"/api/variety-lifecycles/{protocol.Id}/acknowledge-adoption?memberOrchardId={orchard.OrchardId}", null);

        var seasonCreate = await _client.PostAsJsonAsync("/api/crop-seasons", new CreateCropSeasonCommand(
            orchard.OrchardId, orchard.ZoneId, varietyId, lStageId, protocol.Id, sStageId, "PHI Season", seasonStart), JsonOptions);
        Assert.That(seasonCreate.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var season = (await seasonCreate.Content.ReadFromJsonAsync<CreateCropSeasonResponse>(JsonOptions))!;

        var applyResp = await _client.PostAsJsonAsync($"/api/crop-seasons/{season.Id}/care-plan",
            new ApplySeasonalCarePlanRequest
            {
                RowVersion = season.RowVersion,
                OneTimeDates = new Dictionary<Guid, DateOnly> { [actionId] = today }
            }, JsonOptions);
        await AssertOkWithDiagnosticsAsync(applyResp);
        var plan = (await applyResp.Content.ReadFromJsonAsync<ApplySeasonalCarePlanResponse>(JsonOptions))!;
        var expectedCare = plan.ActiveStage.ExpectedCares.Single();
        Assert.That(expectedCare.ExpectedDate, Is.EqualTo(today));

        // Arrange the planned pesticide use, mark started/completed in DB, then verify via HTTP.
        var scheduledTask = await SchedulePendingCareTaskAsync(expectedCare.PendingCareTaskId, new ScheduleCareTaskRequest
        {
            TargetScope = CareTaskTargetScope.Zone,
            TargetZoneId = orchard.ZoneId,
            ExecutionDate = today,
            ExecutionMethod = CareTaskExecutionMethod.Personal,
            WorkInstructions = "Apply pesticide strictly per label",
            PlannedResources = [new PlannedResourceInput { InventoryItemId = materialItemId, PlannedQuantity = 2m }]
        });

        string rowVersionBeforeVerify;
        Guid resourceId;
        using (var prepScope = _factory.Services.CreateScope())
        {
            var db = prepScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbTask = await db.CareTasks.Include(t => t.Resources).SingleAsync(t => t.Id == scheduledTask.Id);
            Assert.That(dbTask.ExecutionDate, Is.EqualTo(today));
            Assert.That(dbTask.Start(nowUtc.AddDays(-2)).IsSuccess, Is.True);
            Assert.That(dbTask.ReportCompletion(nowUtc.AddDays(-1), [Guid.NewGuid()], "Sprayed zone").IsSuccess, Is.True);
            await db.SaveChangesAsync();
            rowVersionBeforeVerify = Convert.ToBase64String(dbTask.RowVersion);
            resourceId = dbTask.Resources.Single().Id;
        }

        var verifyResp = await _client.PostAsJsonAsync($"/api/care-tasks/{scheduledTask.Id}/verify", new VerifyCareTaskRequest(
            ResourceVerifications: [new ResourceVerificationItem(materialItemId, ActualQuantityUsed: 2m)],
            ActualVerifiedDate: today,
            TotalLaborCost: 200000m,
            RowVersion: rowVersionBeforeVerify), JsonOptions);
        Assert.That(verifyResp.StatusCode, Is.EqualTo(HttpStatusCode.OK), await verifyResp.Content.ReadAsStringAsync());

        using (var evidenceScope = _factory.Services.CreateScope())
        {
            var db = evidenceScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var persistedTask = await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == scheduledTask.Id);
            Assert.That(persistedTask.VerifiedAt?.ToVietnamDate(), Is.EqualTo(today));
            var persistedSeason = await db.CropSeasons.SingleAsync(s => s.Id == season.Id);
            await PhiHarvestTestData.SeedApplicationAsync(db, persistedSeason, ownerId, verifierId, actualHarvestDate, 14,
                phiProductId, resourceId);
            await PhiHarvestTestData.SeedCoverageAsync(db, persistedSeason, ownerId, verifierId, actualHarvestDate);
        }

        // Harvest on the day of use, followed by a separate task acceptance the next day.
        var harvestResp = await _client.PostAsJsonAsync($"/api/crop-seasons/{season.Id}/harvests", new
        {
            harvestDate = actualHarvestDate,
            measurementUnitId = kgUnitId,
            enteredQuantity = 50m,
            estimatedDiscardedQuantityKg = 0m,
            gradeQuantities = new[] { new { harvestGradeId = gradeAId, quantityKg = 50m } }
        }, JsonOptions);
        Assert.That(harvestResp.StatusCode, Is.EqualTo(HttpStatusCode.Created), await harvestResp.Content.ReadAsStringAsync());
        var harvestResponse = (await harvestResp.Content.ReadFromJsonAsync<RecordHarvestResponse>(JsonOptions))!;

        Assert.Multiple(() =>
        {
            Assert.That(harvestResponse.HasPhiWarning, Is.True);
            Assert.That(harvestResponse.PhiWarningDetails, Is.Not.Null);
            Assert.That(harvestResponse.PhiAssessment.Status, Is.EqualTo(PhiAssessmentStatus.Violation));
            Assert.That(harvestResponse.PhiAssessment.Applications.Single().ActualApplicationDate, Is.EqualTo(actualHarvestDate));
            Assert.That(harvestResponse.PhiAssessment.Applications.Single().CareTaskId, Is.EqualTo(scheduledTask.Id));
        });

        // Verify the delivery conflict after commitment and allocation.
        var commitResp = await _client.PostAsJsonAsync($"/api/orchards/{orchard.OrchardId}/output-commitments",
            new { items = new[] { new { supplyRequestItemId = supplyId, quantity = 20m, notes = "PHI lot commitment" } } }, JsonOptions);
        Assert.That(commitResp.StatusCode, Is.EqualTo(HttpStatusCode.Created), await commitResp.Content.ReadAsStringAsync());

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", coopToken);
        var pairs = new[] { new AllocationPair(supplyId, orchard.OrchardId, 10m) };
        await Fe02OfferTestData.CloseRegistrationForItemAsync(_factory.Services, supplyId);
        var previewResp = await _client.PostAsJsonAsync($"/api/output-contracts/{contractId}/allocations/preview", new { pairs }, JsonOptions);
        Assert.That(previewResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var allocPreview = (await previewResp.Content.ReadFromJsonAsync<AllocationPreviewResponse>(JsonOptions))!;

        var allocResp = await _client.PutAsJsonAsync($"/api/output-contracts/{contractId}/allocations",
            new { pairs, allocPreview.SnapshotToken, allocPreview.RowVersion, confirmBelowTarget = true, confirmAboveCommitment = true }, JsonOptions);
        Assert.That(allocResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        await Fe02OfferTestData.AcceptPendingAllocationsAsync(_factory.Services, orchard.OrchardId);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);
        var lotResp = await _client.PostAsJsonAsync($"/api/orchards/{orchard.OrchardId}/delivery-lots", new
        {
            lotCode = $"PHI-LOT-{Guid.NewGuid():N}"[..16],
            supplyRequestItemId = supplyId,
            cropSeasonId = season.Id,
            zoneId = orchard.ZoneId,
            harvestRecordId = harvestResponse.Id,
            deliveryDate = today,
            deliveredQuantity = 10m,
            deliveryInformation = "Collection bay 1"
        }, JsonOptions);
        Assert.That(lotResp.StatusCode, Is.EqualTo(HttpStatusCode.Conflict), await lotResp.Content.ReadAsStringAsync());
        using (var conflict = JsonDocument.Parse(await lotResp.Content.ReadAsStringAsync()))
        {
            Assert.That(conflict.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("DeliveryLot.PhiViolation"));
        }

        Guid legacyLotId;
        using (var historicScope = _factory.Services.CreateScope())
        {
            var db = historicScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.That(await db.DeliveryLots.AnyAsync(l => l.CropSeasonId == season.Id), Is.False);
            var source = await historicScope.ServiceProvider.GetRequiredService<HQSCare.Application.Features.DeliveryLots.IDeliveryMutationContext>()
                .LoadSourceAsync(orchard.OrchardId, supplyId, season.Id, orchard.ZoneId, harvestResponse.Id, null, ownerId, contractId, CancellationToken.None);
            Assert.That(source.IsSuccess, Is.True, source.Error?.Description);
            var s = source.Value;
            var legacy = DeliveryLot.Create($"LEGACY-{Guid.NewGuid():N}", orchard.OrchardId, supplyId, season.Id, orchard.ZoneId, today, 10m,
                nowUtc, s.Season, s.Zone, s.Contract, s.SupplyItem, s.ContractItem, "Historical collection", s.Allocation,
                harvestRecordId: harvestResponse.Id, harvestRecord: s.Harvest).Value;
            db.DeliveryLots.Add(legacy);
            await db.SaveChangesAsync();
            legacyLotId = legacy.Id;
        }

        var lotDetailResp = await _client.GetAsync($"/api/delivery-lots/{legacyLotId}");
        Assert.That(lotDetailResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var lotDetail = (await lotDetailResp.Content.ReadFromJsonAsync<DeliveryLotDetailResponse>(JsonOptions))!;
        Assert.Multiple(() =>
        {
            Assert.That(lotDetail.HasPhiWarning, Is.True);
            Assert.That(lotDetail.PhiWarningDetails, Is.Not.Null);
            Assert.That(lotDetail.PhiAssessment.Status, Is.EqualTo(PhiAssessmentStatus.Violation));
            Assert.That(lotDetail.PhiAssessment.Applications.Single().LabelBasis!.RegistrationCode, Is.EqualTo("VN-PHI-14"));
        });

        // UC-089 Protocol Compliance Reports + Strict Privacy Isolation (owner forbidden; coop sees metrics without financials)
        var forbiddenReport = await _client.GetAsync("/api/reports/protocol-compliance");
        Assert.That(forbiddenReport.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        var forbiddenDetail = await _client.GetAsync($"/api/reports/protocol-compliance/orchards/{orchard.OrchardId}");
        Assert.That(forbiddenDetail.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", coopToken);
        var reportResp = await _client.GetAsync($"/api/reports/protocol-compliance?memberOrchardId={orchard.OrchardId}");
        Assert.That(reportResp.StatusCode, Is.EqualTo(HttpStatusCode.OK), await reportResp.Content.ReadAsStringAsync());
        var reportJson = await reportResp.Content.ReadAsStringAsync();
        var reportResponse = JsonSerializer.Deserialize<ProtocolComplianceReportResponse>(reportJson, JsonOptions)!;

        var orchardDetailResp = await _client.GetAsync($"/api/reports/protocol-compliance/orchards/{orchard.OrchardId}");
        Assert.That(orchardDetailResp.StatusCode, Is.EqualTo(HttpStatusCode.OK), await orchardDetailResp.Content.ReadAsStringAsync());
        var orchardDetailJson = await orchardDetailResp.Content.ReadAsStringAsync();
        var orchardDetailResponse = JsonSerializer.Deserialize<OrchardProtocolComplianceDetailResponse>(orchardDetailJson, JsonOptions)!;

        string[] forbiddenFinancialOrInventoryKeys =
        [
            "unitPrice", "totalCost", "laborCost", "totalLaborCost",
            "operationalExpense", "expenseAmount", "revenue",
            "agreedUnitPrice", "stockQuantity", "availableQuantity"
        ];

        Assert.Multiple(() =>
        {
            Assert.That(reportResponse.Overview.PublishedProtocolsCount, Is.GreaterThanOrEqualTo(1));
            Assert.That(reportResponse.Overview.AdoptedCount, Is.GreaterThanOrEqualTo(1));
            Assert.That(reportResponse.Overview.PhiWarningsCount, Is.EqualTo(1));
            Assert.That(reportResponse.Overview.OverallMandatoryComplianceRatePercent, Is.EqualTo(100m));
            Assert.That(orchardDetailResponse.MemberOrchardId, Is.EqualTo(orchard.OrchardId));
            Assert.That(orchardDetailResponse.PhiWarnings, Has.Count.EqualTo(1));
            foreach (var forbiddenKey in forbiddenFinancialOrInventoryKeys)
            {
                Assert.That(reportJson, Does.Not.Contain($"\"{forbiddenKey}\"").IgnoreCase);
                Assert.That(orchardDetailJson, Does.Not.Contain($"\"{forbiddenKey}\"").IgnoreCase);
            }
        });
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    public async Task MonitorMandatoryProtocolDeadlinesJob_WithTwoWorkSlots_ContinuesAndRecoversInterruptedRecipients(int injectedFailures)
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2020, 4, 20, 12, 0, 0, TimeSpan.Zero));
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var (_, repA, _, orderedCareIds, recipientIds) = await SeedMandatoryReminderGroupsAsync(db, clock);
        var options = new HQSCare.Infrastructure.Options.ReminderJobsOptions { MaxNotificationsPerCycle = 2, BatchSize = 3 };
        MandatoryProtocolComplianceCycleExecutor CreateExecutor() => new(
            _factory.Services.GetRequiredService<IServiceScopeFactory>(), clock,
            Microsoft.Extensions.Options.Options.Create(options),
            NullLogger<MandatoryProtocolComplianceCycleExecutor>.Instance);

        Task<List<Notification>> ReadNotificationsAsync() => db.Notifications.AsNoTracking()
            .Where(notification => notification.ReferenceRecordId.HasValue && orderedCareIds.Contains(notification.ReferenceRecordId.Value))
            .ToListAsync();

        var executor = CreateExecutor();
        _factory.NotificationWriteFault.Arm(orderedCareIds[0], repA, injectedFailures);
        try
        {
            var first = await executor.ExecuteCycleAsync(Guid.Empty, CancellationToken.None);
            _factory.NotificationWriteFault.Disarm();
            var firstRows = await ReadNotificationsAsync();
            var missedOnFirstSweep = injectedFailures == 2 ? 1 : 0;
            var firstGroupRecipients = missedOnFirstSweep == 0 ? recipientIds : recipientIds.Where(id => id != repA);
            Assert.Multiple(() =>
            {
                Assert.That(_factory.NotificationWriteFault.InjectedCount, Is.EqualTo(injectedFailures));
                Assert.That(first.FailedCount, Is.EqualTo(missedOnFirstSweep));
                Assert.That(first.EvaluatedCount, Is.EqualTo(2));
                Assert.That(first.CreatedCount, Is.EqualTo(2 * recipientIds.Length - missedOnFirstSweep));
                Assert.That(first.NextCursorId, Is.EqualTo(orderedCareIds[1]));
                Assert.That(first.ContinuationPending, Is.True);
                Assert.That(firstRows.Where(row => row.ReferenceRecordId == orderedCareIds[0]).Select(row => row.UserId),
                    Is.EquivalentTo(firstGroupRecipients));
                Assert.That(firstRows.Where(row => row.ReferenceRecordId == orderedCareIds[1]).Select(row => row.UserId),
                    Is.EquivalentTo(recipientIds));
                Assert.That(firstRows.Any(row => row.ReferenceRecordId == orderedCareIds[2]), Is.False);
            });

            options.MaxNotificationsPerCycle = 1;
            var final = await executor.ExecuteCycleAsync(first.NextCursorId, CancellationToken.None);
            var replay = await CreateExecutor().ExecuteCycleAsync(Guid.Empty, CancellationToken.None);
            var finalRows = await ReadNotificationsAsync();
            Assert.Multiple(() =>
            {
                Assert.That(final.EvaluatedCount, Is.EqualTo(1));
                Assert.That(final.CreatedCount, Is.EqualTo(recipientIds.Length));
                Assert.That(final.NextCursorId, Is.EqualTo(Guid.Empty));
                Assert.That(final.ContinuationPending, Is.False);
                Assert.That(replay.EvaluatedCount, Is.EqualTo(1));
                Assert.That(replay.CreatedCount, Is.EqualTo(missedOnFirstSweep));
                Assert.That(replay.DeduplicatedCount, Is.EqualTo(recipientIds.Length - missedOnFirstSweep));
                foreach (var id in orderedCareIds)
                {
                    Assert.That(finalRows.Where(row => row.ReferenceRecordId == id).Select(row => row.UserId),
                        Is.EquivalentTo(recipientIds));
                }

                Assert.That(finalRows.Select(row => row.DeduplicationKey), Is.Unique);
                Assert.That(finalRows, Has.Count.EqualTo(3 * recipientIds.Length));
            });
        }
        finally
        {
            _factory.NotificationWriteFault.Disarm();
            await db.ExpectedCares.Where(care => orderedCareIds.Contains(care.Id))
                .ExecuteUpdateAsync(setters => setters.SetProperty(care => care.ComplianceStatus, ExpectedCareComplianceStatus.ExceptionApproved));
        }
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task MonitorMandatoryProtocolDeadlinesJob_WhenInterruptedMidGroup_ResumesWithoutDuplicates(bool stopExecutor)
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2020, 4, 20, 12, 0, 0, TimeSpan.Zero));
        await using var seedScope = _factory.Services.CreateAsyncScope();
        var seedDb = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var (ownerId, repA, repB, careIds, recipientIds) = await SeedMandatoryReminderGroupsAsync(seedDb, clock);
        var options = new HQSCare.Infrastructure.Options.ReminderJobsOptions
        {
            BatchSize = 2,
            MaxNotificationsPerCycle = 3,
            MaxCycleRunTime = TimeSpan.FromMinutes(1)
        };
        MandatoryProtocolComplianceCycleExecutor CreateExecutor() => new(
            _factory.Services.GetRequiredService<IServiceScopeFactory>(), clock,
            Microsoft.Extensions.Options.Options.Create(options),
            NullLogger<MandatoryProtocolComplianceCycleExecutor>.Instance);

        async Task<List<Notification>> ReadCommittedNotificationsAsync(CancellationToken ct)
        {
            await using var readScope = _factory.Services.CreateAsyncScope();
            var readDb = readScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            return await readDb.Notifications.AsNoTracking()
                .Where(row => row.ReferenceRecordId.HasValue && careIds.Contains(row.ReferenceRecordId.Value))
                .ToListAsync(ct);
        }

        var testToken = TestContext.CurrentContext.CancellationToken;
        using var stopping = CancellationTokenSource.CreateLinkedTokenSource(testToken);
        var resumeCursor = Guid.Empty;
        var executor = CreateExecutor();
        Action interrupt = stopExecutor ? () => stopping.Cancel() : () => clock.Advance(options.MaxCycleRunTime);
        _factory.NotificationWriteFault.InterruptBeforeCooperativeWrite(careIds[1], ownerId, interrupt);
        try
        {
            if (stopExecutor)
            {
                Assert.That(async () => await executor.ExecuteCycleAsync(Guid.Empty, stopping.Token),
                    Throws.InstanceOf<OperationCanceledException>());
                Assert.That(stopping.IsCancellationRequested, Is.True);
            }
            else
            {
                var yielded = await executor.ExecuteCycleAsync(Guid.Empty, stopping.Token);
                Assert.Multiple(() =>
                {
                    Assert.That(stopping.IsCancellationRequested, Is.False);
                    Assert.That(yielded.ContinuationPending, Is.True);
                    Assert.That(yielded.NextCursorId, Is.EqualTo(careIds[0]));
                    Assert.That(yielded.EvaluatedCount, Is.EqualTo(2));
                    Assert.That(yielded.CreatedCount, Is.EqualTo(recipientIds.Length + 1));
                    Assert.That(yielded.FailedCount, Is.Zero);
                });
                resumeCursor = yielded.NextCursorId;
            }

            var interruptedRows = await ReadCommittedNotificationsAsync(testToken);
            Assert.Multiple(() =>
            {
                Assert.That(interruptedRows.Where(row => row.ReferenceRecordId == careIds[0]).Select(row => row.UserId),
                    Is.EquivalentTo(recipientIds));
                Assert.That(interruptedRows.Where(row => row.ReferenceRecordId == careIds[1]).Select(row => row.UserId),
                    Is.EqualTo(new[] { ownerId }));
                Assert.That(interruptedRows.Any(row => row.ReferenceRecordId == careIds[2]), Is.False);
            });

            var resumed = await CreateExecutor().ExecuteCycleAsync(resumeCursor, testToken);
            var finalRows = await ReadCommittedNotificationsAsync(testToken);
            Assert.Multiple(() =>
            {
                Assert.That(resumed.EvaluatedCount, Is.EqualTo(stopExecutor ? 3 : 2));
                Assert.That(resumed.CreatedCount, Is.EqualTo(2 * recipientIds.Length - 1));
                Assert.That(resumed.DeduplicatedCount, Is.EqualTo(stopExecutor ? recipientIds.Length + 1 : 1));
                Assert.That(resumed.FailedCount, Is.Zero);
                Assert.That(resumed.NextCursorId, Is.EqualTo(Guid.Empty));
                Assert.That(resumed.ContinuationPending, Is.False);
                foreach (var careId in careIds)
                {
                    Assert.That(finalRows.Where(row => row.ReferenceRecordId == careId).Select(row => row.UserId),
                        Is.EquivalentTo(recipientIds));
                }

                Assert.That(finalRows.Select(row => row.DeduplicationKey), Is.Unique);
                Assert.That(finalRows, Has.Count.EqualTo(careIds.Length * recipientIds.Length));
            });
        }
        finally
        {
            _factory.NotificationWriteFault.Disarm();
            await seedDb.ExpectedCares.Where(care => careIds.Contains(care.Id))
                .ExecuteUpdateAsync(setters => setters.SetProperty(care => care.ComplianceStatus, ExpectedCareComplianceStatus.ExceptionApproved));
            await seedDb.Notifications
                .Where(row => row.ReferenceRecordId.HasValue && careIds.Contains(row.ReferenceRecordId.Value))
                .ExecuteDeleteAsync();
            await seedDb.Users.Where(user => user.Id == ownerId || user.Id == repA || user.Id == repB)
                .ExecuteUpdateAsync(setters => setters.SetProperty(user => user.IsActive, false));
        }
    }

    private async Task<(Guid OwnerId, Guid FirstRepresentativeId, Guid SecondRepresentativeId, Guid[] OrderedCareIds, Guid[] RecipientIds)>
        SeedMandatoryReminderGroupsAsync(ApplicationDbContext db, FakeTimeProvider clock)
    {
        var (_, _, _, _, repA) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var (_, _, _, _, repB) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var varietyId = await SeedVarietyAsync();
        var orchard = await SeedOrchardWithExistingVarietyAsync(ownerId, varietyId, "Job05 cap");
        var today = clock.GetVietnamToday();
        var pastStart = today.AddDays(-10);
        var protocol = VarietyLifecycle.CreatePublished(varietyId, $"CAP-{Guid.NewGuid():N}"[..16],
            "JOB05 work cap", pastStart, today, repA, "Rep", "Agronomist", "CERT-CAP", clock.GetUtcNow()).Value;
        var lifecycleStage = protocol.AddLifecycleStage(1, "Bearing").Value;
        var seasonalStage = lifecycleStage.AddSeasonalStage(1, "Flowering").Value;
        foreach (var careType in new[] { "Prune", "Inspect", "Irrigate" })
        {
            var action = seasonalStage.AddCareAction(careType, CareActionRecurrence.Recurring, 14, null,
                enforcementLevel: CareEnforcementLevel.Mandatory, vietGapCriterionCode: "TCVN-3.2.2",
                allowedToleranceDays: 1);
            Assert.That(action.IsSuccess, Is.True);
        }

        var zone = await db.Zones.SingleAsync(z => z.Id == orchard.ZoneId);
        var season = CropSeason.Create(zone.Id, varietyId, lifecycleStage.Id, protocol.Id, seasonalStage.Id,
            $"Cap {Guid.NewGuid():N}"[..24], pastStart, today.AddDays(60), protocol, zone).Value;
        var application = season.ApplyCarePlan(protocol, pastStart, assignedOwnerUserId: ownerId);
        Assert.That(application.IsSuccess, Is.True);
        await db.AddRangeAsync(protocol, season);
        await db.SaveChangesAsync();

        var careIds = season.Stages.Single().ExpectedCares.Select(care => care.Id).ToArray();
        Assert.That(careIds, Has.Length.EqualTo(3));
        var orderedCareIds = await db.ExpectedCares.AsNoTracking().Where(care => careIds.Contains(care.Id))
            .OrderBy(care => care.Id).Select(care => care.Id).ToArrayAsync();
        var eligibleReps = await db.Users.AsNoTracking()
            .Where(user => user.Role == Roles.CooperativeRepresentative && user.IsActive && !user.IsDeleted)
            .Select(user => user.Id).ToArrayAsync();
        Assert.That(eligibleReps, Does.Contain(repA).And.Contain(repB));
        var recipientIds = eligibleReps.Append(ownerId).ToArray();
        return (ownerId, repA, repB, orderedCareIds, recipientIds);
    }

    [Test]
    public async Task MonitorMandatoryProtocolDeadlinesJob_DispatchesOverdueAlerts_AndDeduplicates()
    {
        var (_, _, _, _, coopRepId) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var varietyId = await SeedVarietyAsync();
        var orchard = await SeedOrchardWithExistingVarietyAsync(ownerId, varietyId, "Job05");
        var today = TimeProvider.System.GetVietnamToday();
        var pastStart = today.AddDays(-10);

        Guid overdueExpectedCareId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var protocol = VarietyLifecycle.CreatePublished(
                varietyId,
                $"JOB05-{Guid.NewGuid():N}"[..16],
                "JOB05 Escalation Protocol",
                pastStart,
                today,
                coopRepId,
                "Rep",
                "Agronomist",
                "CERT-05",
                DateTimeOffset.UtcNow).Value;
            var lStage = protocol.AddLifecycleStage(1, "Bearing").Value;
            var sStage = lStage.AddSeasonalStage(1, "Flowering").Value;
            sStage.AddCareAction(
                "Mandatory IPM Spray",
                CareActionRecurrence.Recurring,
                14,
                null,
                enforcementLevel: CareEnforcementLevel.Mandatory,
                vietGapCriterionCode: "TCVN-3.2.2",
                allowedToleranceDays: 1);

            var zone = await db.Zones.SingleAsync(z => z.Id == orchard.ZoneId);
            var season = CropSeason.Create(zone.Id, varietyId, lStage.Id, protocol.Id, sStage.Id,
                $"JOB05 Season {Guid.NewGuid():N}"[..24], pastStart, today.AddDays(60), protocol, zone).Value;
            season.ApplyCarePlan(protocol, pastStart, assignedOwnerUserId: ownerId);
            overdueExpectedCareId = season.Stages.Single().ExpectedCares.Single().Id;

            await db.AddRangeAsync(protocol, season);
            await db.SaveChangesAsync();
        }

        await using (var jobScope = _factory.Services.CreateAsyncScope())
        {
            var job5 = jobScope.ServiceProvider.GetRequiredService<IMandatoryProtocolComplianceCycleExecutor>();
            var db = jobScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var coopBefore = await db.Notifications
                .AsNoTracking()
                .CountAsync(n => n.UserId == coopRepId
                         && n.EventType == MandatoryProtocolComplianceCycleExecutor.CooperativeEscalationEventType);

            var cycle1 = await job5.ExecuteCycleAsync(Guid.Empty, CancellationToken.None);
            var coopAfterCycle1 = await db.Notifications
                .AsNoTracking()
                .CountAsync(n => n.UserId == coopRepId
                         && n.EventType == MandatoryProtocolComplianceCycleExecutor.CooperativeEscalationEventType);

            var cycle2 = await job5.ExecuteCycleAsync(Guid.Empty, CancellationToken.None);
            var coopAfterCycle2 = await db.Notifications
                .AsNoTracking()
                .CountAsync(n => n.UserId == coopRepId
                         && n.EventType == MandatoryProtocolComplianceCycleExecutor.CooperativeEscalationEventType);

            var ownerNotifs = await db.Notifications
                .AsNoTracking()
                .Where(n => n.UserId == ownerId && n.EventType == MandatoryProtocolComplianceCycleExecutor.OwnerOverdueEventType)
                .ToListAsync();

            Assert.Multiple(() =>
            {
                Assert.That(overdueExpectedCareId, Is.Not.EqualTo(Guid.Empty));
                Assert.That(cycle1.CreatedCount, Is.GreaterThanOrEqualTo(2));
                Assert.That(cycle2.CreatedCount, Is.EqualTo(0), "Second run must deduplicate overdue notifications.");
                Assert.That(ownerNotifs, Has.Count.EqualTo(1));
                Assert.That(coopAfterCycle1, Is.GreaterThan(coopBefore));
                Assert.That(coopAfterCycle2, Is.EqualTo(coopAfterCycle1));
            });
        }
    }
}
