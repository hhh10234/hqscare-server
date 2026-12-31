using HQSCare.Application.Features.CropSeasons;
using System.Data.Common;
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
using HQSCare.Application.Features.Operations.Contracts;
using HQSCare.Application.Features.HarvestRecords;
using HQSCare.Application.Features.HarvestRecords.Contracts;
using HQSCare.Application.Features.ProtocolCompliance.Contracts;
using HQSCare.Application.Features.VarietyLifecycles.Common;
using HQSCare.Application.Features.VarietyLifecycles.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Infrastructure.BackgroundJobs;
using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Persistence.Repositories;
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
        internal ProtocolVarietyLockProbe ProtocolLock { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureServices(services => services.AddSingleton<IInterceptor>(NotificationWriteFault));
            builder.ConfigureServices(services => services.AddSingleton<IInterceptor>(ProtocolLock));
            builder.ConfigureServices(services => RequestFailureDiagnostics.Register(services, static context =>
                HttpMethods.IsPost(context.Request.Method)
                && ((context.Request.Path.StartsWithSegments("/api/crop-seasons")
                        && (context.Request.Path.Value?.EndsWith("/care-plan", StringComparison.Ordinal) == true
                            || context.Request.Path.Value?.EndsWith("/operations", StringComparison.Ordinal) == true))
                    || (context.Request.Path.StartsWithSegments("/api/variety-lifecycles/exceptions")
                        && context.Request.Path.Value?.EndsWith("/review", StringComparison.Ordinal) == true))));
        }
    }

    private sealed class ProtocolVarietyLockProbe : DbCommandInterceptor
    {
        internal LockRace? Race { get; set; }

        private const string LockSql = "FROM Varieties WITH (UPDLOCK, HOLDLOCK)";

        private static bool IsTarget(DbCommand command, LockRace race) =>
            command.CommandText.Contains(LockSql, StringComparison.Ordinal)
            && command.Parameters.Cast<DbParameter>().Any(parameter => Equals(parameter.Value, race.VarietyId));

        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (Race is { } race && IsTarget(command, race) && race.FirstHasLock.Task.IsCompletedSuccessfully)
            {
                var connection = (SqlConnection)command.Connection!;
                await using var probe = connection.CreateCommand();
                probe.Transaction = (SqlTransaction)command.Transaction!;
                // Prove SQL Server would block this connection while the first transaction still owns the lock.
                probe.CommandText = "SELECT 1 FROM Varieties WITH (UPDLOCK, HOLDLOCK, NOWAIT) WHERE Id = @varietyId";
                probe.Parameters.AddWithValue("@varietyId", race.VarietyId);
                await Assert.ThatAsync(async () => { await probe.ExecuteNonQueryAsync(cancellationToken); },
                    Throws.TypeOf<SqlException>().With.Property(nameof(SqlException.Number)).EqualTo(1222));
                race.SecondAtLock.TrySetResult(connection.ServerProcessId);
            }

            return result;
        }

        public override async ValueTask<int> NonQueryExecutedAsync(
            DbCommand command, CommandExecutedEventData eventData, int result, CancellationToken cancellationToken = default)
        {
            if (Race is { } race && IsTarget(command, race)
                && race.FirstHasLock.TrySetResult(((SqlConnection)command.Connection!).ServerProcessId))
            {
                await race.ReleaseFirst.Task.WaitAsync(cancellationToken);
            }

            return result;
        }
    }

    private sealed class LockRace(Guid varietyId)
    {
        internal Guid VarietyId { get; } = varietyId;
        internal TaskCompletionSource<int> FirstHasLock { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource<int> SecondAtLock { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource ReleaseFirst { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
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
        bool oneTime = false,
        HttpClient? scopedClient = null)
    {
        var client = scopedClient ?? _client;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", coopToken);
        var request = new CreateVarietyLifecycleRequest(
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

        if (scopedClient is not null)
        {
            var token = await PreviewPublicationTokenAsync(client, new ProtocolImpactRequest(null, request, null),
                TestContext.CurrentContext.CancellationToken);
            request = request with { ImpactToken = token };
        }

        var createResp = await client.PostAsJsonAsync("/api/variety-lifecycles", request, JsonOptions);
        Assert.That(createResp.StatusCode, Is.EqualTo(HttpStatusCode.Created), await createResp.Content.ReadAsStringAsync());

        var created = await createResp.Content.ReadFromJsonAsync<CreateVarietyLifecycleResponse>(JsonOptions);
        Assert.That(created, Is.Not.Null);

        var detailResp = await client.GetAsync($"/api/variety-lifecycles/{created!.Id}");
        Assert.That(detailResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var detail = await detailResp.Content.ReadFromJsonAsync<VarietyLifecycleDetailResponse>(JsonOptions);
        Assert.That(detail, Is.Not.Null);

        var lStage = detail!.Stages.Single();
        var sStage = lStage.SeasonalStages.Single();
        var careAction = sStage.CareActions.Single();
        return (detail, lStage.Id, sStage.Id, careAction.Id);
    }

    [Test]
    public async Task SupplementalGrant_PrepareAndRejectIncompleteBatchAcrossVietnamMidnight()
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 21, 16, 59, 0, TimeSpan.Zero));
        using var factory = _factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.AddSingleton<TimeProvider>(time);
            services.AddSingleton(new OrchardProtocolRollout(true));
        }));
        using var coop = factory.CreateClient();
        var (tech, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var (_, _, _, _, aId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (_, _, _, _, bId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var variety = await SeedVarietyAsync();
        var a = await SeedOrchardWithExistingVarietyAsync(aId, variety, "Active");
        var protocol = await CreatePublishedProtocolAsync(tech, variety, time.GetVietnamToday(),
            ProtocolScopeType.DesignatedOrchards, [a.OrchardId], scopedClient: coop);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var empty = MemberOrchard.Create($"Prepare {Guid.NewGuid():N}", "Test", ownerId: bId);
        var unowned = MemberOrchard.Create($"Vacant {Guid.NewGuid():N}", "Test");
        await db.AddRangeAsync(empty, unowned);
#if !NAME_KEY_DROP
        foreach (var orchard in new[] { empty, unowned })
        {
            db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = $"GOV_{Guid.NewGuid():N}"[..12];
        }
#endif
        await db.SaveChangesAsync(ct);
        const string path = "/api/variety-lifecycles/extend";
        var batch = new ExtendProtocolCommand(protocol.Detail.Id, [empty.Id, unowned.Id], "Preparation", null);
        async Task<GrantPreview> PreviewAsync(ExtendProtocolCommand command)
        {
            using var response = await coop.PostAsJsonAsync(path, command, JsonOptions, ct);
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync(ct));
            return (await response.Content.ReadFromJsonAsync<GrantPreview>(JsonOptions, ct))!;
        }
        var (_, _, _, _, legacyOwner) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var legacy = await SeedOrchardWithExistingVarietyAsync(legacyOwner, variety, "Unmapped");
        db.ProtocolAdoptions.Add(ProtocolAdoption.Create(protocol.Detail.Id, legacy.OrchardId, time.GetUtcNow()));
        await db.SaveChangesAsync(ct);
        var mixed = batch with { OrchardIds = [legacy.OrchardId, empty.Id] };
        var mixedPreview = await PreviewAsync(mixed);
        Assert.That(mixedPreview.BlockedReason, Is.Null);
        Assert.That(mixedPreview.Options.Single(o => o.Orchard.Id == legacy.OrchardId).Decision, Is.EqualTo("Unmapped"));
        Assert.That(mixedPreview.Options.Single(o => o.Orchard.Id == empty.Id).Decision, Is.EqualTo("Prepare"));
        using var rejected = await coop.PostAsJsonAsync(path, mixed with { ImpactToken = mixedPreview.ImpactToken }, JsonOptions, ct);
        Assert.That(rejected.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        var impact = await PreviewAsync(batch);
        Assert.That(impact.BlockedReason, Is.Null);
        using var disabledFactory = _factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.AddSingleton<TimeProvider>(time);
            services.AddSingleton(new OrchardProtocolRollout(false));
        }));
        using var disabled = disabledFactory.CreateClient();
        disabled.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tech);
        var selection = batch with { OrchardIds = [a.OrchardId, empty.Id] };
        using var listing = await disabled.PostAsJsonAsync(path, selection, JsonOptions, ct);
        listing.EnsureSuccessStatusCode();
        var blocked = (await listing.Content.ReadFromJsonAsync<GrantPreview>(JsonOptions, ct))!;
        Assert.That(blocked.BlockedReason, Is.EqualTo("Disabled"));
        Assert.That(blocked.Options.Single(o => o.Orchard.Id == a.OrchardId).Decision, Is.EqualTo("Existing"));
        Assert.That(blocked.Options.Single(o => o.Orchard.Id == empty.Id).Decision, Is.EqualTo("Prepare"));
        using var denied = await disabled.PostAsJsonAsync(path, selection with { ImpactToken = blocked.ImpactToken }, JsonOptions, ct);
        Assert.That(denied.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That(impact.Options.Single(o => o.Orchard.Id == empty.Id).Decision, Is.EqualTo("Prepare"));
        Assert.That(impact.Options.Single(o => o.Orchard.Id == unowned.Id).Decision, Is.EqualTo("NoOwner"));
        using var invalid = await coop.PostAsJsonAsync(path, batch with { ImpactToken = impact.ImpactToken }, JsonOptions, ct);
        Assert.That(invalid.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        var single = batch with { OrchardIds = [empty.Id] };
        var before = await PreviewAsync(single);
        time.Advance(TimeSpan.FromMinutes(2));
        using var stale = await coop.PostAsJsonAsync(path, single with { ImpactToken = before.ImpactToken }, JsonOptions, ct);
        Assert.That(stale.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That(await db.ProtocolAdoptions.AnyAsync(a => a.MemberOrchardId == empty.Id, ct), Is.False);
        var after = await PreviewAsync(single);
        using var saved = await coop.PostAsJsonAsync(path, single with { ImpactToken = after.ImpactToken }, JsonOptions, ct);
        Assert.That(saved.StatusCode, Is.EqualTo(HttpStatusCode.OK), await saved.Content.ReadAsStringAsync(ct));
        Assert.That(await db.ProtocolOrchardScopes.CountAsync(g => g.MemberOrchardId == empty.Id
            && g.ValidFrom == after.Today, ct), Is.EqualTo(1));
        var choices = await coop.GetFromJsonAsync<TechnicalOptions>($"/api/crop-seasons/technical-options?orchardId={empty.Id}", JsonOptions, ct);
        Assert.That(choices!.Plants, Is.Empty);
    }

    [Test]
    public async Task SupplementalGrant_ReplaysAndOpensWithPendingOwnerAcknowledgment()
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 21, 16, 58, 0, TimeSpan.Zero));
        using var factory = _factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.AddSingleton<TimeProvider>(time);
            services.AddSingleton(new OrchardProtocolRollout(true));
        }));
        using var coop = factory.CreateClient();
        using var owner = factory.CreateClient();
        using var other = factory.CreateClient();
        var (tech, _, _, _, techId) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var (aToken, _, _, _, aId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (cToken, _, _, _, cId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", cToken);
        other.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", aToken);
        var variety = await SeedVarietyAsync();
        var a = await SeedOrchardWithExistingVarietyAsync(aId, variety, "First");
        var protocol = await CreatePublishedProtocolAsync(tech, variety, time.GetVietnamToday(),
            ProtocolScopeType.DesignatedOrchards, [a.OrchardId], oneTime: true, scopedClient: coop);
        time.Advance(TimeSpan.FromMinutes(4));
        var c = await SeedOrchardWithExistingVarietyAsync(cId, variety, "Late");
        var today = time.GetVietnamToday();
        var input = new ExtendProtocolCommand(protocol.Detail.Id, [c.OrchardId], "New member", null);
        const string grants = "/api/variety-lifecycles/extend";
        using var denied = await owner.PostAsJsonAsync(grants, input, JsonOptions, ct);
        Assert.That(denied.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        using var preview = await coop.PostAsJsonAsync(grants, input, JsonOptions, ct);
        Assert.That(preview.StatusCode, Is.EqualTo(HttpStatusCode.OK), await preview.Content.ReadAsStringAsync(ct));
        var impact = (await preview.Content.ReadFromJsonAsync<GrantPreview>(JsonOptions, ct))!;
        Assert.That(impact.Options.Single().Decision, Is.EqualTo("Assign"));
        using var stale = await coop.PostAsJsonAsync(grants, input with { ImpactToken = "stale" }, JsonOptions, ct);
        Assert.That(stale.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        var confirm = input with { ImpactToken = impact.ImpactToken };
        var attempts = await Task.WhenAll(coop.PostAsJsonAsync(grants, confirm, JsonOptions, ct),
            coop.PostAsJsonAsync(grants, confirm, JsonOptions, ct));
        foreach (var response in attempts)
        {
            using (response)
            {
                Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync(ct));
            }
        }

        const string seasons = "/api/crop-seasons";
        using var choices = await coop.GetAsync($"{seasons}/technical-options?orchardId={c.OrchardId}", ct);
        Assert.That(choices.StatusCode, Is.EqualTo(HttpStatusCode.OK), await choices.Content.ReadAsStringAsync(ct));
        var opening = new CreateCropSeasonRequest(c.OrchardId, c.ZoneId, variety, protocol.LifecycleStageId,
            protocol.Detail.Id, protocol.SeasonalStageId, "Technical opening", today,
            OneTimeDates: new Dictionary<Guid, DateOnly> { [protocol.MandatoryActionId] = today },
            RecipientId: cId, RequestId: Guid.NewGuid());
        using var forbidden = await owner.PostAsJsonAsync(seasons, opening, JsonOptions, ct);
        Assert.That(forbidden.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        using var invalid = await coop.PostAsJsonAsync(seasons, opening with { OneTimeDates = null }, JsonOptions, ct);
        Assert.That(invalid.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using var created = await coop.PostAsJsonAsync(seasons, opening, JsonOptions, ct);
        Assert.That(created.StatusCode, Is.EqualTo(HttpStatusCode.Created), await created.Content.ReadAsStringAsync(ct));
        var id = (await created.Content.ReadFromJsonAsync<CreateCropSeasonResponse>(JsonOptions, ct))!.Id;
        var detail = await coop.GetFromJsonAsync<VarietyLifecycleDetailResponse>(
            $"/api/variety-lifecycles/{protocol.Detail.Id}", JsonOptions, ct);
        var delivery = detail!.Adoptions.Single(row => row.MemberOrchardId == c.OrchardId);
        Assert.That(delivery.AdoptionStatus, Is.EqualTo(ProtocolAdoptionStatus.PendingAcknowledgment));
        Assert.That(delivery.ActiveSeasons.Single().SeasonId, Is.EqualTo(id));
        Assert.That(delivery.ActiveSeasons.Single().Version, Is.EqualTo(protocol.Detail.Version));
        Assert.That(detail.Adoptions.Single(row => row.MemberOrchardId == a.OrchardId).ActiveSeasons, Is.Empty);
        using var ownerList = await owner.GetAsync(seasons, ct);
        Assert.That(ownerList.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using var allSeasons = await coop.GetAsync($"{seasons}?varietyId={variety}", ct);
        allSeasons.EnsureSuccessStatusCode();
        var list = await allSeasons.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>(JsonOptions, ct);
        var listed = list.GetProperty("items").EnumerateArray().Single();
        Assert.That(listed.GetProperty("id").GetGuid(), Is.EqualTo(id));
        Assert.That(listed.GetProperty("orchardName").GetString(), Is.EqualTo(delivery.OrchardName));
        using var otherOrchard = await coop.GetAsync($"{seasons}?varietyId={variety}&memberOrchardId={a.OrchardId}", ct);
        otherOrchard.EnsureSuccessStatusCode();
        var filtered = await otherOrchard.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>(JsonOptions, ct);
        Assert.That(filtered.GetProperty("items").GetArrayLength(), Is.Zero);
        foreach (var (method, suffix) in new[]
        {
            (HttpMethod.Patch, ""), (HttpMethod.Put, ""), (HttpMethod.Put, "/expected-yield"),
            (HttpMethod.Post, "/close"), (HttpMethod.Post, "/cancel"), (HttpMethod.Post, "/care-plan"),
            (HttpMethod.Post, "/care-plan/adjustments"), (HttpMethod.Post, $"/stages/{Guid.NewGuid()}/reviews")
        })
        {
            using var request = new HttpRequestMessage(method, $"{seasons}/{id}{suffix}") { Content = JsonContent.Create(new { }) };
            using var forbiddenWrite = await owner.SendAsync(request, ct);
            Assert.That(forbiddenWrite.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden), $"{method} {suffix}");
        }
        using var timeline = await coop.GetAsync($"{seasons}/{id}/care-schedule", ct);
        Assert.That(timeline.StatusCode, Is.EqualTo(HttpStatusCode.OK), await timeline.Content.ReadAsStringAsync(ct));
        using var foreignTimeline = await other.GetAsync($"{seasons}/{id}/care-schedule", ct);
        Assert.That(foreignTimeline.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        using var privatePreview = await coop.GetAsync($"{seasons}/{id}/production-summary/preview", ct);
        Assert.That(privatePreview.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        using var replay = await coop.PostAsJsonAsync(seasons, opening, JsonOptions, ct);
        Assert.That(replay.StatusCode, Is.EqualTo(HttpStatusCode.Created), await replay.Content.ReadAsStringAsync(ct));
        Assert.That((await replay.Content.ReadFromJsonAsync<CreateCropSeasonResponse>(JsonOptions, ct))!.Id, Is.EqualTo(id));
        using var hidden = await other.GetAsync($"{seasons}/{id}", ct);
        Assert.That(hidden.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var assignment = await db.ProtocolAdoptions.AsNoTracking().SingleAsync(x => x.MemberOrchardId == c.OrchardId, ct);
        Assert.That(assignment.AcknowledgedByUserId, Is.Null);
        Assert.That(await db.Notifications.CountAsync(n => n.UserId == techId && n.EventType == "SeasonAcknowledgmentPending"
            && n.ReferenceRecordId == id, ct), Is.EqualTo(1));
        Assert.That(assignment.AssignedAt, Is.EqualTo(time.GetUtcNow()));
        Assert.That(assignment.FirstAppliedCropSeasonId, Is.EqualTo(id));
        Assert.That(await db.ProtocolOrchardScopes.CountAsync(x => x.VarietyId == variety, ct), Is.EqualTo(2));
        Assert.That(await db.VarietyLifecycles.CountAsync(x => x.VarietyId == variety, ct), Is.EqualTo(1));
        Assert.That(await db.Notifications.CountAsync(n => n.UserId == cId && n.EventType == "ProtocolPublished", ct), Is.EqualTo(1));
        Assert.That(await db.ExpectedCares.AnyAsync(e => e.AssignedOwnerUserId == cId, ct), Is.True);
        Assert.That(await db.CareTasks.CountAsync(t => t.CropSeasonId == id, ct), Is.EqualTo(1));
        Assert.That(await db.ChangeHistories.AnyAsync(h => h.EntityId == id && h.ChangedBy == techId, ct), Is.True);
        using var ack = await owner.PostAsync($"/api/variety-lifecycles/{protocol.Detail.Id}/acknowledge-adoption?memberOrchardId={c.OrchardId}", null, ct);
        Assert.That(ack.StatusCode, Is.EqualTo(HttpStatusCode.OK), await ack.Content.ReadAsStringAsync(ct));
        Assert.That(await db.ProtocolAdoptions.AnyAsync(x => x.Id == assignment.Id && x.AcknowledgedByUserId == cId, ct), Is.True);

        var path = $"{seasons}/{id}/operations";
        var state = (await owner.GetFromJsonAsync<SeasonWorkspace>(path, JsonOptions, ct))!;
        var report = new OperationInput(Guid.NewGuid(), "feedback", "Heavy rain", Code: "rain", Detail: "Field flooded", Revision: state.Revision);
        using var submitted = await owner.PostAsJsonAsync(path, report, JsonOptions, ct);
        Assert.That(submitted.StatusCode, Is.EqualTo(HttpStatusCode.OK), await submitted.Content.ReadAsStringAsync(ct));
        var responseBody = new OperationInput(Guid.NewGuid(), "decline", "Use original schedule", report.RequestId, Revision: state.Revision);
        using var decision = await coop.PostAsJsonAsync(path, responseBody, JsonOptions, ct);
        Assert.That(decision.StatusCode, Is.EqualTo(HttpStatusCode.OK), await decision.Content.ReadAsStringAsync(ct));
        using var duplicate = await coop.PostAsJsonAsync(path, responseBody with { RequestId = Guid.NewGuid() }, JsonOptions, ct);
        Assert.That(duplicate.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        var postpone = new OperationInput(Guid.NewGuid(), "reschedule", "Rain", SubjectId: protocol.MandatoryActionId,
            Detail: "Wait one day", From: today.AddDays(1), Revision: state.Revision);
        using var delayed = await owner.PostAsJsonAsync(path, postpone, JsonOptions, ct);
        Assert.That(delayed.StatusCode, Is.EqualTo(HttpStatusCode.OK), await delayed.Content.ReadAsStringAsync(ct));
        var adjustment = await db.CarePlanAdjustments.AsNoTracking().SingleAsync(x => x.CareActionId == protocol.MandatoryActionId, ct);
        Assert.That(adjustment.ApprovalStatus, Is.EqualTo(CarePlanAdjustmentApprovalStatus.PendingExceptionReview));
        var version = await db.CropSeasons.AsNoTracking().Where(x => x.Id == id).Select(x => x.RowVersion).SingleAsync(ct);
        using var approved = await coop.PostAsJsonAsync($"/api/variety-lifecycles/exceptions/{adjustment.Id}/review",
            new ReviewProtocolExceptionRequest("Approve", "Verified rain", "VG-123", Convert.ToBase64String(version)), JsonOptions, ct);
        Assert.That(approved.StatusCode, Is.EqualTo(HttpStatusCode.OK), await approved.Content.ReadAsStringAsync(ct));
        Assert.That(await db.ExpectedCares.AnyAsync(e => e.AssignedOwnerUserId == cId && e.ExpectedDate == today.AddDays(1), ct), Is.True);

        var (nextToken, _, _, _, nextId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var workspace = (await coop.GetFromJsonAsync<SeasonWorkspace>(path, JsonOptions, ct))!;
        var transfer = new OperationInput(Guid.NewGuid(), "handover", "Approved transfer", SubjectId: nextId,
            Required: true, Revision: workspace.Revision);
        using var handed = await coop.PostAsJsonAsync(path, transfer, JsonOptions, ct);
        Assert.That(handed.StatusCode, Is.EqualTo(HttpStatusCode.OK), await handed.Content.ReadAsStringAsync(ct));
        using var revoked = await owner.GetAsync($"{seasons}/{id}", ct);
        Assert.That(revoked.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", nextToken);
        using var inherited = await owner.GetAsync($"{seasons}/{id}", ct);
        Assert.That(inherited.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await db.ExpectedCares.AnyAsync(e => e.AssignedOwnerUserId == nextId, ct), Is.True);
    }

    [Test]
    public async Task SeasonOperations_PersistDecisionsAndSeparateOwnerRevenueAndSafetyReview()
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        var (staff, _, _, _, staffId) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var (reviewer, _, _, _, reviewerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var (owner, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (other, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var data = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId);
        var today = TimeProvider.System.GetVietnamToday();
        var day = data.Season.StartDate;
        var path = $"/api/crop-seasons/{data.Season.Id}/operations";
        async Task SendAsync(string token, OperationInput input, HttpStatusCode expected = HttpStatusCode.OK)
        {
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var response = await _client.PostAsJsonAsync(path, input, JsonOptions, ct);
            Assert.That(response.StatusCode, Is.EqualTo(expected), input.Kind);
        }

        async Task<SeasonWorkspace> GetAsync(string token)
        {
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return (await _client.GetFromJsonAsync<SeasonWorkspace>(path, JsonOptions, ct))!;
        }

        var sale = new OperationInput(Guid.NewGuid(), "sale", "receipt 42", Code: "Retail", From: day, Amount: 45000);
        await SendAsync(other, sale, HttpStatusCode.NotFound);
        await SendAsync(staff, sale, HttpStatusCode.Forbidden);
        await SendAsync(owner, sale);
        await SendAsync(owner, sale);
        await SendAsync(owner, sale with { Amount = 47000 }, HttpStatusCode.Conflict);
        var personal = await GetAsync(owner);
        Assert.That(personal.Revenue, Is.EqualTo(45000));
        Assert.That(personal.History.Count(h => h.Kind == "sale"), Is.EqualTo(1));
        var group = await GetAsync(staff);
        Assert.That(group.Revenue, Is.Null);
        Assert.That(group.History, Is.Empty);
        var closePath = $"/api/crop-seasons/{data.Season.Id}/close";
        var closeBody = new CloseCropSeasonRequest(today, Convert.ToBase64String(data.Season.RowVersion));
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", other);
        using var foreignClose = await _client.PostAsJsonAsync(closePath, closeBody, JsonOptions, ct);
        Assert.That(foreignClose.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", owner);
        using var ownerClose = await _client.PostAsJsonAsync(closePath, closeBody, JsonOptions, ct);
        Assert.That(ownerClose.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", staff);
        using var closed = await _client.PostAsJsonAsync(closePath, closeBody, JsonOptions, ct);
        Assert.That(closed.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        await SendAsync(owner, sale with { RequestId = Guid.NewGuid() }, HttpStatusCode.Conflict);
        await SendAsync(owner, sale);
        var alert = new OperationInput(Guid.NewGuid(), "alert", "Incident 23", Scope: "variety", AssignedVerifierId: reviewerId);
        await SendAsync(owner, alert, HttpStatusCode.Forbidden);
        await SendAsync(staff, alert with { AssignedVerifierId = staffId }, HttpStatusCode.Conflict);
        await SendAsync(staff, alert);
        var release = new OperationInput(Guid.NewGuid(), "release", "Report 25", alert.RequestId);
        await SendAsync(staff, release, HttpStatusCode.Conflict);
        Assert.That((await GetAsync(owner)).OnHold, Is.True);
        await SendAsync(reviewer, release);
        Assert.That((await GetAsync(owner)).OnHold, Is.False);
        var rule = new OperationInput(Guid.NewGuid(), "criterion", "Test source", Version: "T", Code: "C1",
            Detail: "Check sample", From: today, Required: true);
        await SendAsync(staff, rule, HttpStatusCode.Conflict);
        var source = new OperationInput(Guid.NewGuid(), "register", "Fixture source", Version: "T", Scope: "variety",
            From: today, AssignedVerifierId: reviewerId, Clauses: [new ClauseSource("C1", "Check sample", true)]);
        await SendAsync(staff, source);
        var sign = new OperationInput(Guid.NewGuid(), "authorize", "Checked fixture", source.RequestId, Version: "T");
        await SendAsync(staff, sign, HttpStatusCode.Conflict);
        await SendAsync(reviewer, sign);
        await SendAsync(staff, rule with { Code = "unknown" }, HttpStatusCode.Conflict);
        await SendAsync(staff, rule);
        var publish = new OperationInput(Guid.NewGuid(), "publish", "Review", Version: "T");
        await SendAsync(staff, publish, HttpStatusCode.Conflict);
        await SendAsync(staff, new OperationInput(Guid.NewGuid(), "evidence", "Doc", rule.RequestId,
            Scope: "internal", Version: "T", Detail: "Checked"));
        await SendAsync(staff, publish);
        await SendAsync(staff, rule with { RequestId = Guid.NewGuid(), Code = "C2" }, HttpStatusCode.Conflict);
        var audit = new OperationInput(Guid.NewGuid(), "audit", "Test cycle");
        await SendAsync(staff, audit);
        var finding = new OperationInput(Guid.NewGuid(), "finding", "Site", audit.RequestId,
            data.Zone.MemberOrchardId, AssignedVerifierId: reviewerId, Required: true, Detail: "Cause", Code: "F1", Severity: "critical");
        await SendAsync(staff, finding with { HandlerId = reviewerId }, HttpStatusCode.Conflict);
        await SendAsync(staff, finding);
        var verify = new OperationInput(Guid.NewGuid(), "verify", "Proof", finding.RequestId);
        await SendAsync(reviewer, verify, HttpStatusCode.Conflict);
        await SendAsync(staff, new OperationInput(Guid.NewGuid(), "correct", "Proof", finding.RequestId, Detail: "Resolved"));
        await SendAsync(reviewer, verify);
        Assert.That((await GetAsync(staff)).OnHold, Is.False);
        await SendAsync(reviewer, new OperationInput(Guid.NewGuid(), "reopen", "New evidence", finding.RequestId));
        Assert.That((await GetAsync(staff)).OnHold, Is.True);
    }

    [Test]
    public async Task DeliveryHolds_RequireAssignedReviewerAndClearIndependentlyOfPhi()
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        var (staffToken, _, _, _, staffId) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var (reviewToken, _, _, _, reviewerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var (ownerToken, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (foreignToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var data = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId);
        var today = TimeProvider.System.GetVietnamToday();
        var harvestId = await PhiHarvestTestData.SeedDeliverableHarvestAsync(_factory, data.Season.Id, ownerId, staffId, today);
        var path = $"/api/crop-seasons/{data.Season.Id}/delivery-holds";
        var phi = scope.ServiceProvider.GetRequiredService<IPhiComplianceQueries>();
        Task<PhiAssessmentResponse> AssessAsync() =>
            phi.AssessAsync(data.Season.Id, data.Zone.Id, harvestId, null, today, ct);
        async Task DecideAsync(string token, DeliveryHoldRequest request, HttpStatusCode expected)
        {
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var response = await _client.PostAsJsonAsync(path, request, JsonOptions, ct);
            Assert.That(response.StatusCode, Is.EqualTo(expected));
        }

        var first = new DeliveryHoldRequest(Guid.NewGuid(), reviewerId, "Input investigation", null);
        var second = first with { RequestId = Guid.NewGuid(), Reason = "Site inspection" };
        Assert.That((await AssessAsync()).PermitsDelivery, Is.True);
        await DecideAsync(ownerToken, first, HttpStatusCode.Forbidden);
        await DecideAsync(staffToken, first with { AssignedVerifierId = staffId }, HttpStatusCode.Conflict);
        await DecideAsync(staffToken, first, HttpStatusCode.OK);
        await DecideAsync(staffToken, first, HttpStatusCode.OK);
        await DecideAsync(staffToken, second, HttpStatusCode.OK);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", foreignToken);
        using var denied = await _client.GetAsync(path, ct);
        Assert.That(denied.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);
        var visible = await _client.GetFromJsonAsync<DeliveryHoldResponse[]>(path, JsonOptions, ct);
        Assert.That(visible, Has.Length.EqualTo(2));
        Assert.That(visible!.Any(h => h.CanRelease), Is.False);
        var release = new DeliveryHoldRequest(first.RequestId, null, null, "Reviewed case A");
        await DecideAsync(staffToken, release, HttpStatusCode.NotFound);
        await DecideAsync(reviewToken, release, HttpStatusCode.OK);
        await DecideAsync(reviewToken, release, HttpStatusCode.OK);
        var held = await AssessAsync();
        Assert.That(held.Status, Is.EqualTo(PhiAssessmentStatus.Compliant));
        Assert.That(held.HasActiveSafetyHold, Is.True);
        Assert.That(held.PermitsDelivery, Is.False);
        Assert.That(held.PermitsAcceptance, Is.False);
        await DecideAsync(reviewToken, release with { RequestId = second.RequestId, ReleaseReference = "Reviewed case B" }, HttpStatusCode.OK);
        Assert.That((await AssessAsync()).PermitsDelivery, Is.True);
        var ids = db.Set<DeliveryHold>().Where(h => h.CropSeasonId == data.Season.Id).Select(h => h.Id);
        Assert.That(await db.ChangeHistories.CountAsync(h => ids.Contains(h.EntityId), ct), Is.EqualTo(4));
    }

    [Test]
    public async Task ReviewedBackfill_RequiresEvidenceAndReplaysWithoutDuplicatingGrantOrAudit()
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        var (coop, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var (_, _, _, _, owner) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var varietyId = await SeedVarietyAsync();
        var orchard = await SeedOrchardWithExistingVarietyAsync(owner, varietyId, "Backfill");
        var date = TimeProvider.System.GetVietnamToday();
        var (protocol, _, _, _) = await CreatePublishedProtocolAsync(coop, varietyId, date);
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var historyId = await db.ChangeHistories.Where(h => h.EntityId == protocol.Id && h.Action == "Create")
            .Select(h => h.Id).SingleAsync(ct);
        var grantId = Guid.NewGuid();
        var path = Path.GetFullPath("../../../../../tools/VietGap/BackfillReviewedProtocolScopes.sql", AppContext.BaseDirectory);
        var sql = (await File.ReadAllTextAsync(path, ct))
            .Replace("DECLARE @Apply bit = 0;", string.Empty, StringComparison.Ordinal)
            .Replace("DECLARE @ExpectedDatabase sysname = NULL;", string.Empty, StringComparison.Ordinal)
            .Replace("DECLARE @ReviewedGrants nvarchar(max) = N'[]';", string.Empty, StringComparison.Ordinal);

        async Task<string> ReviewAsync(bool apply, Guid sourceHistoryId, bool failAfterInsert = false)
        {
            var grants = JsonSerializer.Serialize(new[]
            {
                new { id = grantId, varietyLifecycleId = protocol.Id, memberOrchardId = orchard.OrchardId,
                    validFrom = date, sourceHistoryId, reviewReason = "Reviewed fixture publication" }
            });
            await db.Database.OpenConnectionAsync(ct);
            try
            {
                var connection = db.Database.GetDbConnection();
                Assert.That(connection.Database, Does.EndWith("_IntegrationTests").IgnoreCase);
                await using var command = connection.CreateCommand();
                command.CommandText = failAfterInsert
                    ? sql.Replace("INSERT dbo.ChangeHistories", "THROW 50024, 'Fixture fault', 1; INSERT dbo.ChangeHistories", StringComparison.Ordinal)
                    : sql;
                command.Parameters.Add(new SqlParameter("@Apply", apply));
                command.Parameters.Add(new SqlParameter("@ExpectedDatabase", connection.Database));
                command.Parameters.Add(new SqlParameter("@ReviewedGrants", grants));
                await using var reader = await command.ExecuteReaderAsync(ct);
                Assert.That(await reader.ReadAsync(ct), Is.True);
                var outcome = reader.GetString(1);
                Assert.That(reader.GetInt64(2), Is.EqualTo(1));
                Assert.That(await reader.NextResultAsync(ct), Is.True);
                Assert.That(await reader.ReadAsync(ct), Is.True);
                Assert.That(await reader.NextResultAsync(ct), Is.False);
                return outcome;
            }
            finally
            {
                await db.Database.CloseConnectionAsync();
            }
        }

        Assert.That(await ReviewAsync(false, Guid.NewGuid()), Is.EqualTo("MissingReviewedEvidence"));
        Assert.That(await ReviewAsync(false, historyId), Is.EqualTo("Ready"));
        Assert.That(await db.ProtocolOrchardScopes.AnyAsync(s => s.Id == grantId, ct), Is.False);
        Assert.That(Assert.ThrowsAsync<SqlException>(async () => await ReviewAsync(true, historyId, true))!.Number, Is.EqualTo(50024));
        Assert.That(await db.ProtocolOrchardScopes.AnyAsync(s => s.Id == grantId, ct), Is.False);
        Assert.That(await ReviewAsync(true, historyId), Is.EqualTo("Ready"));
        Assert.That(await ReviewAsync(true, historyId), Is.EqualTo("AlreadyApplied"));
        Assert.That(await db.ProtocolOrchardScopes.CountAsync(s => s.VarietyLifecycleId == protocol.Id, ct), Is.EqualTo(1));
        Assert.That(await db.ChangeHistories.CountAsync(h => h.EntityId == grantId, ct), Is.EqualTo(1));
        Assert.That(await db.ProtocolAdoptions.CountAsync(a => a.VarietyLifecycleId == protocol.Id, ct), Is.EqualTo(1));

        var reconcile = (await File.ReadAllTextAsync(Path.Combine(Path.GetDirectoryName(path)!, "VerifyRestoredOperations.sql"), ct))
            .Replace("DECLARE @ExpectedDatabase sysname = NULL;", string.Empty, StringComparison.Ordinal)
            .Replace("DECLARE @ReviewedGrants nvarchar(max) = N'[]';", string.Empty, StringComparison.Ordinal);
        async Task<long> VerifyRestoredAsync(Guid evidenceId, string reason = "Reviewed fixture publication")
        {
            await db.Database.OpenConnectionAsync(ct);
            try
            {
                var connection = db.Database.GetDbConnection();
                Assert.That(connection.Database, Does.EndWith("_IntegrationTests").IgnoreCase);
                await using var command = connection.CreateCommand();
                command.CommandText = reconcile;
                command.Parameters.Add(new SqlParameter("@ExpectedDatabase", connection.Database));
                command.Parameters.Add(new SqlParameter("@ReviewedGrants", JsonSerializer.Serialize(new[]
                {
                    new { id = grantId, varietyLifecycleId = protocol.Id, memberOrchardId = orchard.OrchardId,
                        validFrom = date, sourceHistoryId = evidenceId, reviewReason = reason }
                })));
                return (long)(await command.ExecuteScalarAsync(ct))!;
            }
            finally
            {
                await db.Database.CloseConnectionAsync();
            }
        }

        Assert.That(await VerifyRestoredAsync(historyId), Is.EqualTo(1));
        Assert.That(Assert.ThrowsAsync<SqlException>(async () => await VerifyRestoredAsync(historyId, "Unexpected reason"))!.Number,
            Is.EqualTo(50031));
        Assert.That(Assert.ThrowsAsync<SqlException>(async () => await VerifyRestoredAsync(Guid.NewGuid()))!.Number,
            Is.EqualTo(50031));
    }

    [TestCase(CareEnforcementLevel.Mandatory)]
    [TestCase(CareEnforcementLevel.Recommended)]
    [TestCase(CareEnforcementLevel.Advisory)]
    public async Task Phi5_DirectProposalChecksVerifiedHarvestAtEveryEnforcementLevel(CareEnforcementLevel level)
    {
        var (coopToken, _, _, _, verifierId) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var today = TimeProvider.System.GetVietnamToday();
        var varietyId = await SeedVarietyAsync();
        var orchard = await SeedOrchardWithExistingVarietyAsync(ownerId, varietyId, "PhiReview");
        var (protocol, lifecycleStage, seasonalStage, actionId) = await CreatePublishedProtocolAsync(
            coopToken, varietyId, today, enforcementLevel: level, preHarvestCutoff: 7, oneTime: true);
        Assert.That(protocol.StandardCode, Is.EqualTo(VarietyLifecycle.CurrentStandardCode));

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", coopToken);
        var season = await LegacySeasonFixture.SeedLegacySetupAsync(_factory, new CreateCropSeasonCommand(
            orchard.OrchardId, orchard.ZoneId, varietyId, lifecycleStage, protocol.Id, seasonalStage,
            "PHI governed season", today, today.AddDays(50)));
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

    private static Task AssertPhiConflictAsync(HttpResponseMessage response, string code) =>
        AssertProblemAsync(response, HttpStatusCode.Conflict, code);

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.That(response.StatusCode, Is.EqualTo(status), await response.Content.ReadAsStringAsync());
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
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

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", coopToken);
        var season = await LegacySeasonFixture.SeedLegacySetupAsync(_factory, new CreateCropSeasonCommand(
            orchard.OrchardId, orchard.ZoneId, varietyId, lifecycleStage, protocol.Id, seasonalStage, "Race season", today));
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
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);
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
        var (coopToken, _, _, _, approverId) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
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

            var legacy = VarietyLifecycle.CreatePublished(varietyId, "VG-PHI-2017", "2017 PHI protocol",
                today.AddDays(-30), today, approverId, "Cooperative Representative",
                "Agronomist", "HTX-020", TimeProvider.System.GetUtcNow()).Value;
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
    public async Task EffectiveProtocol_UsesVietnamMidnightWithoutWorker_AndMasksForeignOrchard()
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (_, _, _, _, foreignOwnerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (_, _, _, _, approverId) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var varietyId = await SeedVarietyAsync();
        var orchard = await SeedOrchardWithExistingVarietyAsync(ownerId, varietyId, "Scheduled");
        var foreign = await SeedOrchardWithExistingVarietyAsync(foreignOwnerId, varietyId, "Foreign");
        var effectiveDate = new DateOnly(2026, 12, 22);
        var approvedAt = new DateTimeOffset(2026, 12, 21, 16, 0, 0, TimeSpan.Zero);
        var midnight = VietnamTime.GetStartOfVietnamDay(effectiveDate);
        var clock = new FakeTimeProvider(midnight.AddTicks(-1));
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var first = VarietyLifecycle.CreatePublished(varietyId, "VG-FIRST", "Original",
            effectiveDate.AddDays(-1), effectiveDate.AddDays(-1), approverId, "Cooperative Representative",
            "Agronomist", "VG-CERT-001", approvedAt, scopeType: ProtocolScopeType.DesignatedOrchards).Value;
        var second = VarietyLifecycle.CreatePublished(varietyId, "VG-NEXT", "Scheduled",
            effectiveDate, effectiveDate.AddDays(-1), approverId, "Cooperative Representative",
            "Agronomist", "VG-CERT-001", approvedAt, scopeType: ProtocolScopeType.DesignatedOrchards, version: 2).Value;
        await db.AddRangeAsync(first, second,
            ProtocolAdoption.Create(first.Id, orchard.OrchardId, approvedAt),
            ProtocolAdoption.Create(second.Id, orchard.OrchardId, approvedAt));
        await db.SaveChangesAsync();
        var states = scope.ServiceProvider.GetRequiredService<PhiAdjustmentDecisionReader>();
        var queries = new VarietyLifecycleQueries(db, states, clock);
        var repository = new VarietyLifecycleRepository(db);

        var preview = await queries.GetDetailByIdAsync(ownerId, false, second.Id, orchard.OrchardId);
        Assert.That(preview?.CanSelectForNewSeason, Is.False);
        var masked = await queries.GetDetailByIdAsync(ownerId, false, second.Id, foreign.OrchardId);
        Assert.That(masked, Is.Null);

        foreach (var expected in new[] { first, second, second })
        {
            var current = await queries.GetCurrentByVarietyAsync(ownerId, false, varietyId, orchard.OrchardId);
            Assert.That(current.IsSuccess, Is.True);
            Assert.That(current.Value.Id, Is.EqualTo(expected.Id));
            Assert.That(current.Value.CanSelectForNewSeason, Is.True);
            var list = await queries.GetPagedSummaryAsync(ownerId, false, varietyId, null, 1, 20, orchard.OrchardId);
            Assert.That(list.Value.Items.Select(item => item.Id), Is.EqualTo(new[] { expected.Id }));
            var versions = await queries.GetVersionsByLifecycleIdAsync(ownerId, false, second.Id, orchard.OrchardId);
            Assert.That(versions!.Single(item => item.IsCurrent).Id, Is.EqualTo(expected.Id));
            Assert.That((await repository.CheckCurrentForOrchardAsync(expected, orchard.OrchardId, clock.GetVietnamToday(), CancellationToken.None)).IsSuccess, Is.True);
            clock.Advance(TimeSpan.FromTicks(1));
        }

        Assert.That(second.IsCurrent, Is.False);
        for (var activation = 0; activation < 2; activation++)
        {
            first.Supersede();
            await db.SaveChangesAsync();
            second.ActivateScheduledVersion();
            await db.SaveChangesAsync();
            var current = await queries.GetCurrentByVarietyAsync(ownerId, false, varietyId, orchard.OrchardId);
            Assert.That(current.IsSuccess, Is.True);
            Assert.That(current.Value.Id, Is.EqualTo(second.Id));
        }
        Assert.That(await db.ProtocolAdoptions.CountAsync(adoption => adoption.VarietyLifecycleId == second.Id), Is.EqualTo(1));
    }

    [Test]
    public async Task ScheduledProtocol_CreateUpdateAndApplyRejectBeforeEffectiveDate()
    {
        var (coopToken, _, _, _, approverId) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (_, _, _, _, otherOwnerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var varietyId = await SeedVarietyAsync();
        var orchard = await SeedOrchardWithExistingVarietyAsync(ownerId, varietyId, "Current");
        var other = await SeedOrchardWithExistingVarietyAsync(otherOwnerId, varietyId, "Pinned");
        var now = TimeProvider.System.GetUtcNow();
        var today = now.ToVietnamDate();
        var (v1, v1Stage, v1SeasonalStage, _) = await CreatePublishedProtocolAsync(coopToken, varietyId, today.AddDays(-1));

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var future = VarietyLifecycle.CreatePublished(varietyId, "VG-FUTURE", "Scheduled protocol",
            today.AddDays(1), today, approverId, "Cooperative Representative", "Agronomist", "VG-CERT-001",
            now, version: 2).Value;
        var stage = future.AddLifecycleStage(1, "Productive").Value;
        var seasonal = stage.AddSeasonalStage(1, "Flowering").Value;
        var otherZone = await db.Zones.SingleAsync(zone => zone.Id == other.ZoneId);
        var pinned = CropSeason.Create(other.ZoneId, varietyId, stage.Id, future.Id, seasonal.Id,
            "Previously pinned season", today.AddDays(1), baselineLifecycle: future, zone: otherZone).Value;
        await db.AddRangeAsync(future, pinned,
            ProtocolAdoption.Create(future.Id, orchard.OrchardId, now),
            ProtocolAdoption.Create(future.Id, other.OrchardId, now));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", coopToken);
        var command = new CreateCropSeasonCommand(orchard.OrchardId, orchard.ZoneId, varietyId,
            stage.Id, future.Id, seasonal.Id, "Future season", today.AddDays(1), RecipientId: ownerId);
        using var earlyCreate = await _client.PostAsJsonAsync("/api/crop-seasons", command, JsonOptions);
        await AssertPhiConflictAsync(earlyCreate, CropSeasonErrors.ProtocolNotEffectiveCode);
        var season = await LegacySeasonFixture.SeedLegacySetupAsync(_factory, command with
        {
            BaselineLifecycleId = v1.Id, CurrentLifecycleStageId = v1Stage, InitialSeasonalStageId = v1SeasonalStage
        });
        using var earlyUpdate = await _client.PutAsJsonAsync($"/api/crop-seasons/{season.Id}",
            new UpdateCropSeasonRequest(orchard.ZoneId, varietyId, stage.Id, future.Id, seasonal.Id,
                "Still in setup", today.AddDays(1), null, season.RowVersion), JsonOptions);
        await AssertPhiConflictAsync(earlyUpdate, CropSeasonErrors.ProtocolNotEffectiveCode);


        using var earlyApply = await _client.PostAsJsonAsync($"/api/crop-seasons/{pinned.Id}/care-plan",
            new ApplySeasonalCarePlanRequest { RowVersion = Convert.ToBase64String(pinned.RowVersion) }, JsonOptions);
        await AssertPhiConflictAsync(earlyApply, CropSeasonErrors.ProtocolNotEffectiveCode);

        Assert.That(await db.CropSeasons.Where(item => item.Id == season.Id).Select(item => item.BaselineLifecycleId).SingleAsync(),
            Is.EqualTo(v1.Id));
        Assert.That(await db.SeasonalCarePlans.AnyAsync(plan => plan.CropSeasonId == pinned.Id), Is.False);
    }

    [TestCase(false, false, false)]
    [TestCase(true, false, false)]
    [TestCase(true, true, false)]
    [TestCase(true, true, true)]
    public async Task ScopedPublication_RevisionDraftAndPreview_ReplaceOnlySelectedOrchardAtVietnamMidnight(
        bool publishOnEffectiveDay, bool extendPlan, bool expenseOnly) =>
        await VerifyScopedTransferAsync(publishOnEffectiveDay, extendPlan, expenseOnly, false);

    [Test]
    [Explicit("Requires the sibling Angular workspace and local Chrome.")]
    public async Task SeasonOperationsBrowser_TransferWithExpenses() =>
        await VerifyScopedTransferAsync(true, true, true, true);

    private async Task VerifyScopedTransferAsync(bool publishOnEffectiveDay, bool extendPlan, bool expenseOnly, bool inChrome)
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 22, 5, 0, 0, TimeSpan.Zero));
        using var scopedFactory = _factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.AddSingleton<TimeProvider>(time);
            services.AddSingleton(new OrchardProtocolRollout(true));
        }));
        using var coop = scopedFactory.CreateClient();
        using var ownerA = scopedFactory.CreateClient();
        using var ownerB = scopedFactory.CreateClient();
        var (coopToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var (aToken, _, _, _, aId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (bToken, _, _, _, bId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        coop.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", coopToken);
        ownerA.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", aToken);
        ownerB.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", bToken);
        var varietyId = await SeedVarietyAsync();
        var a = await SeedOrchardWithExistingVarietyAsync(aId, varietyId, "A");
        var b = await SeedOrchardWithExistingVarietyAsync(bId, varietyId, "B");
        var firstDay = time.GetVietnamToday();
        var revisionDay = firstDay.AddDays(1);
        List<CreateLifecycleStageInput> stages =
        [
            new() { StageOrder = 1, StageName = "Production",
                SeasonalStages = [new CreateSeasonalStageInput { StageOrder = 1, StageName = "Starting", CareActions = [] }] },
        ];
        const string route = "/api/variety-lifecycles";
        var first = new CreateVarietyLifecycleRequest(varietyId, firstDay, stages, "VGP-SCOPED", "Garden protocol",
            ScopeType: ProtocolScopeType.DesignatedOrchards, DesignatedOrchardIds: [a.OrchardId, b.OrchardId],
            ApproverTechnicalTitle: "Agronomist", ApproverCredentialRef: "VG-SCOPED-CERT");

        async Task<ProtocolImpactResponse> PreviewAsync(ProtocolImpactRequest body)
        {
            using var response = await coop.PostAsJsonAsync(route + "/preview", body, JsonOptions, ct);
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync(ct));
            return (await response.Content.ReadFromJsonAsync<ProtocolImpactResponse>(JsonOptions, ct))!;
        }

        async Task<Guid> CurrentAsync(HttpClient client, Guid orchardId)
        {
            using var response = await client.GetAsync($"{route}/current?varietyId={varietyId}&orchardId={orchardId}", ct);
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync(ct));
            return (await response.Content.ReadFromJsonAsync<VarietyLifecycleDetailResponse>(JsonOptions, ct))!.Id;
        }

        var modePath = $"{route}/write-mode?varietyId={varietyId}";
        using var anonymous = scopedFactory.CreateClient();
        using var challenge = await anonymous.GetAsync(modePath, ct);
        using var forbiddenMode = await ownerA.GetAsync(modePath, ct);
        Assert.That(challenge.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(forbiddenMode.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(await coop.GetFromJsonAsync<ProtocolWriteModeResponse>(modePath, JsonOptions, ct),
            Is.EqualTo(new ProtocolWriteModeResponse(true, false)));
        using var legacy = _factory.CreateClient();
        legacy.DefaultRequestHeaders.Authorization = coop.DefaultRequestHeaders.Authorization;
        Assert.That(await legacy.GetFromJsonAsync<ProtocolWriteModeResponse>(modePath, JsonOptions, ct),
            Is.EqualTo(new ProtocolWriteModeResponse(false, false)));
        foreach (var client in new[] { coop, legacy })
        {
            using var changed = await client.PostAsJsonAsync(route, first with
            {
                PublishImmediately = false,
                ExpectedOrchardScopesEnabled = client == legacy
            }, JsonOptions, ct);
            await AssertProblemAsync(changed, HttpStatusCode.Conflict, VarietyLifecycleErrors.ScopeConflictCode);
        }

        using var missingPreview = await coop.PostAsJsonAsync(route, first, JsonOptions, ct);
        await AssertProblemAsync(missingPreview, HttpStatusCode.Conflict, VarietyLifecycleErrors.ImpactChanged.Code);
        var originalImpact = await PreviewAsync(new ProtocolImpactRequest(null, first, null));
        using var createdResponse = await coop.PostAsJsonAsync(route, first with { ImpactToken = originalImpact.ImpactToken }, JsonOptions, ct);
        Assert.That(createdResponse.StatusCode, Is.EqualTo(HttpStatusCode.Created), await createdResponse.Content.ReadAsStringAsync(ct));
        var v1 = (await createdResponse.Content.ReadFromJsonAsync<CreateVarietyLifecycleResponse>(JsonOptions, ct))!;
        Assert.That(await CurrentAsync(ownerA, a.OrchardId), Is.EqualTo(v1.Id));
        Assert.That(await CurrentAsync(ownerB, b.OrchardId), Is.EqualTo(v1.Id));
        var firstDetail = (await ownerA.GetFromJsonAsync<VarietyLifecycleDetailResponse>(
            $"{route}/{v1.Id}?orchardId={a.OrchardId}", JsonOptions, ct))!;
        var initialStage = firstDetail.Stages.Single();
        Guid seasonId;
        if (expenseOnly)
        {
            // Legacy season with expenses and no plan, before atomic opening was introduced.
            await using var scope = _factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zone = await db.Zones.SingleAsync(row => row.Id == a.ZoneId, ct);
            var baseline = await db.VarietyLifecycles.Include(x => x.Stages).ThenInclude(x => x.SeasonalStages)
                .SingleAsync(row => row.Id == v1.Id, ct);
            var existing = CropSeason.Create(a.ZoneId, varietyId, initialStage.Id, v1.Id,
                initialStage.SeasonalStages.Single().Id, "Pinned season", firstDay, baselineLifecycle: baseline, zone: zone).Value;
            seasonId = existing.Id;
            db.CropSeasons.Add(existing);
            db.OperationalExpenses.Add(OperationalExpense.Create(a.OrchardId, firstDay, 350000m, ExpenseCategory.Other,
                relatedCropSeasonId: seasonId, relatedCropSeason: existing).Value);
            await db.SaveChangesAsync(ct);
        }
        else
        {
            var seasonInput = new CreateCropSeasonRequest(a.OrchardId, a.ZoneId, varietyId,
                initialStage.Id, v1.Id, initialStage.SeasonalStages.Single().Id, "Pinned season", firstDay, RecipientId: aId);
            using var createdSeason = await coop.PostAsJsonAsync("/api/crop-seasons", seasonInput, JsonOptions, ct);
            Assert.That(createdSeason.StatusCode, Is.EqualTo(HttpStatusCode.Created), await createdSeason.Content.ReadAsStringAsync(ct));
            seasonId = (await createdSeason.Content.ReadFromJsonAsync<CreateCropSeasonResponse>(JsonOptions, ct))!.Id;
        }

        if (extendPlan)
        {
            var phases = stages.Single().SeasonalStages!;
            phases.Single().CareActions!.Add(new CreateCareActionInput
            {
                CareType = "New mandatory inspection",
                Recurrence = nameof(CareActionRecurrence.OneTime),
                Milestone = "Beginning of coverage",
                EnforcementLevel = CareEnforcementLevel.Mandatory,
                VietGapCriterionCode = "TEST-01",
                AllowedToleranceDays = 1
            });
            phases.Add(new CreateSeasonalStageInput { StageOrder = 2, StageName = "Next", CareActions = [] });
        }

        var revision = new UpdateVarietyLifecycleRequest(revisionDay, v1.RowVersion, "Updated production guidance",
            stages, ProtocolName: "Garden protocol revision",
            ScopeType: ProtocolScopeType.DesignatedOrchards, DesignatedOrchardIds: [a.OrchardId],
            PublishImmediately: false, ApproverTechnicalTitle: "Agronomist", ApproverCredentialRef: "VG-SCOPED-CERT",
            EffectiveTo: revisionDay);
        using var draftResponse = await coop.PutAsJsonAsync($"{route}/{v1.Id}", revision, JsonOptions, ct);
        Assert.That(draftResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK), await draftResponse.Content.ReadAsStringAsync(ct));
        var draft = (await draftResponse.Content.ReadFromJsonAsync<VarietyLifecycleDetailResponse>(JsonOptions, ct))!;
        Assert.Multiple(() =>
        {
            Assert.That(draft.Id, Is.Not.EqualTo(v1.Id));
            Assert.That(draft.BaseLifecycleId, Is.EqualTo(v1.Id));
            Assert.That(draft.Status, Is.EqualTo(ProtocolLifecycleStatus.Draft));
        });
        Assert.That(await CurrentAsync(ownerA, a.OrchardId), Is.EqualTo(v1.Id));

        var vietnamMidnight = new DateTimeOffset(revisionDay, TimeOnly.MinValue, TimeSpan.FromHours(7)).ToUniversalTime();
        if (publishOnEffectiveDay)
        {
            time.SetUtcNow(vietnamMidnight);
        }

        var publish = revision with { RowVersion = draft.RowVersion, PublishImmediately = true };
        var impact = await PreviewAsync(new ProtocolImpactRequest(draft.Id, null, publish));
        Assert.Multiple(() =>
        {
            Assert.That(impact.Orchards.Single(row => row.MemberOrchardId == a.OrchardId).ProposedVersion, Is.EqualTo(2));
            Assert.That(impact.Orchards.Single(row => row.MemberOrchardId == a.OrchardId).ActiveSeasonCount, Is.EqualTo(1));
            Assert.That(impact.Orchards.Single(row => row.MemberOrchardId == b.OrchardId).Decision, Is.EqualTo("Keep"));
        });
        using var stale = await coop.PutAsJsonAsync($"{route}/{draft.Id}",
            publish with { ImpactToken = impact.ImpactToken, ReviewOn = revisionDay }, JsonOptions, ct);
        await AssertProblemAsync(stale, HttpStatusCode.Conflict, VarietyLifecycleErrors.ImpactChanged.Code);
        var confirmed = publish with { ImpactToken = impact.ImpactToken };
        var competing = await Task.WhenAll(
            coop.PutAsJsonAsync($"{route}/{draft.Id}", confirmed, JsonOptions, ct),
            coop.PutAsJsonAsync($"{route}/{draft.Id}", confirmed, JsonOptions, ct));
        using var firstPublish = competing[0];
        using var secondPublish = competing[1];
        HttpStatusCode[] expectedStatuses = [HttpStatusCode.OK, HttpStatusCode.Conflict];
        Assert.That(competing.Select(response => response.StatusCode), Is.EquivalentTo(expectedStatuses));
        await AssertProblemAsync(competing.Single(response => response.StatusCode == HttpStatusCode.Conflict),
            HttpStatusCode.Conflict, CommonErrors.ConcurrencyConflict.Code);
        Assert.That(await CurrentAsync(ownerA, a.OrchardId), Is.EqualTo(publishOnEffectiveDay ? draft.Id : v1.Id));
        var putDetail = (await competing.Single(response => response.StatusCode == HttpStatusCode.OK)
            .Content.ReadFromJsonAsync<VarietyLifecycleDetailResponse>(JsonOptions, ct))!;
        var getDetail = (await coop.GetFromJsonAsync<VarietyLifecycleDetailResponse>($"{route}/{draft.Id}", JsonOptions, ct))!;
        using var hidden = await ownerB.GetAsync($"{route}/{draft.Id}?orchardId={b.OrchardId}", ct);
        Assert.That(hidden.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));

        time.SetUtcNow(vietnamMidnight);
        Assert.That(await CurrentAsync(ownerA, a.OrchardId), Is.EqualTo(draft.Id));
        Assert.That(await CurrentAsync(ownerB, b.OrchardId), Is.EqualTo(v1.Id));
        if (publishOnEffectiveDay && !extendPlan)
        {
            var (cToken, _, _, _, cId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
            using var ownerC = scopedFactory.CreateClient();
            ownerC.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", cToken);
            var c = await SeedOrchardWithExistingVarietyAsync(cId, varietyId, "C");
            var grant = new ExtendProtocolCommand(draft.Id, [c.OrchardId], "New grower", null);
            using var check = await coop.PostAsJsonAsync($"{route}/extend", grant, JsonOptions, ct);
            var preview = (await check.Content.ReadFromJsonAsync<GrantPreview>(JsonOptions, ct))!;
            Assert.That(preview.Options.Single().Decision, Is.EqualTo("Assign"));
            using var save = await coop.PostAsJsonAsync($"{route}/extend", grant with { ImpactToken = preview.ImpactToken }, JsonOptions, ct);
            Assert.That(save.StatusCode, Is.EqualTo(HttpStatusCode.OK), await save.Content.ReadAsStringAsync(ct));
            Assert.That(await CurrentAsync(ownerC, c.OrchardId), Is.EqualTo(draft.Id));
            using var receiptC = await ownerC.PostAsync($"{route}/{draft.Id}/acknowledge-adoption?memberOrchardId={c.OrchardId}", null, ct);
            Assert.That(receiptC.StatusCode, Is.EqualTo(HttpStatusCode.OK), await receiptC.Content.ReadAsStringAsync(ct));
            var technicalDetail = (await coop.GetFromJsonAsync<VarietyLifecycleDetailResponse>(
                $"{route}/current?varietyId={varietyId}&orchardId={c.OrchardId}", JsonOptions, ct))!;
            Assert.That(technicalDetail.Id, Is.EqualTo(draft.Id));
            Assert.That(technicalDetail.CanSelectForNewSeason, Is.True);
            Assert.That(technicalDetail.ApprovedAt, Is.EqualTo(getDetail.ApprovedAt));
            var growthC = technicalDetail.Stages.Single();
            using var openedC = await coop.PostAsJsonAsync("/api/crop-seasons", new CreateCropSeasonRequest(
                c.OrchardId, c.ZoneId, varietyId, growthC.Id, draft.Id, growthC.SeasonalStages.Single().Id,
                "New grower V2", revisionDay, RecipientId: cId, RequestId: Guid.NewGuid()), JsonOptions, ct);
            Assert.That(openedC.StatusCode, Is.EqualTo(HttpStatusCode.Created), await openedC.Content.ReadAsStringAsync(ct));
            var resultC = (await openedC.Content.ReadFromJsonAsync<CreateCropSeasonResponse>(JsonOptions, ct))!;
            Assert.That(resultC.BaselineLifecycleId, Is.EqualTo(draft.Id));
            Assert.That(await CurrentAsync(ownerA, a.OrchardId), Is.EqualTo(draft.Id));
            Assert.That(await CurrentAsync(ownerB, b.OrchardId), Is.EqualTo(v1.Id));
            await using var verify = _factory.Services.CreateAsyncScope();
            var db = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.That(await db.VarietyLifecycles.CountAsync(p => p.VarietyId == varietyId, ct), Is.EqualTo(2));
            Assert.That(await db.ProtocolAdoptions.AnyAsync(item => item.MemberOrchardId == c.OrchardId
                && item.VarietyLifecycleId == draft.Id && item.AcknowledgedByUserId == cId
                && item.FirstAppliedCropSeasonId == resultC.Id, ct), Is.True);
        }
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            if (expenseOnly)
            {
                Assert.That(await db.SeasonalCarePlans.AnyAsync(plan => plan.CropSeasonId == seasonId, ct), Is.False);
                Assert.That(await db.CropSeasons.Where(row => row.Id == seasonId).Select(row => row.BaselineLifecycleId).SingleAsync(ct), Is.EqualTo(v1.Id));
            }
            else
            {
                Assert.That(await db.SeasonalCarePlans.Where(plan => plan.CropSeasonId == seasonId)
                    .Select(plan => plan.VarietyLifecycleId).SingleAsync(ct), Is.EqualTo(v1.Id));
            }
        }
        Assert.That(await legacy.GetFromJsonAsync<ProtocolWriteModeResponse>(modePath, JsonOptions, ct),
            Is.EqualTo(new ProtocolWriteModeResponse(false, true)));
        using var staleUpdate = await legacy.PutAsJsonAsync($"{route}/{draft.Id}",
            publish with { ExpectedOrchardScopesEnabled = true }, JsonOptions, ct);
        await AssertProblemAsync(staleUpdate, HttpStatusCode.Conflict, VarietyLifecycleErrors.ScopeConflictCode);
        using var unscopedCurrent = await coop.GetAsync($"{route}/current?varietyId={varietyId}", ct);
        await AssertProblemAsync(unscopedCurrent, HttpStatusCode.Conflict, VarietyLifecycleErrors.ScopeConflictCode);
        using var acknowledged = await ownerA.PostAsync($"{route}/{draft.Id}/acknowledge-adoption?memberOrchardId={a.OrchardId}", null, ct);
        Assert.That(acknowledged.StatusCode, Is.EqualTo(HttpStatusCode.OK), await acknowledged.Content.ReadAsStringAsync(ct));
        var receipt = await acknowledged.Content.ReadFromJsonAsync<ProtocolAdoptionResponse>(JsonOptions, ct);
        Assert.That(receipt!.AcknowledgmentSource, Is.EqualTo(ProtocolAcknowledgmentSource.Explicit));

        var operationsPath = $"/api/crop-seasons/{seasonId}/operations";
        var comparison = (await ownerA.GetFromJsonAsync<SeasonWorkspace>(operationsPath, JsonOptions, ct))!;
        Assert.That(comparison.Protocols.Any(p => p.Id == draft.Id), Is.True);
        var proposal = new OperationInput(Guid.NewGuid(), "propose", "Transfer open season",
            SubjectId: draft.Id, Revision: comparison.Revision,
            Dates: extendPlan ? [new ActionDueDate(comparison.DueActions.Single().Id, revisionDay)] : null);
        using var staleProposal = await ownerA.PostAsJsonAsync(operationsPath, proposal with { Revision = "stale" }, JsonOptions, ct);
        Assert.That(staleProposal.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        if (inChrome)
        {
            using var browserClient = scopedFactory.CreateClient();
            await SeasonOperationsBrowserTests.RunAsync(browserClient, seasonId, revisionDay, aToken, coopToken,
                null, Guid.Empty, a.OrchardId, Guid.Empty, revisionDay, ct);
        }
        else
        {
            using var proposed = await ownerA.PostAsJsonAsync(operationsPath, proposal, JsonOptions, ct);
            Assert.That(proposed.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            var approval = new OperationInput(Guid.NewGuid(), "approve", "Scope verified", proposal.RequestId);
            using var approved = await coop.PostAsJsonAsync(operationsPath, approval, JsonOptions, ct);
            Assert.That(approved.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            var transfer = new OperationInput(Guid.NewGuid(), "execute", "Confirmed", approval.RequestId);
            using var executed = await ownerA.PostAsJsonAsync(operationsPath, transfer, JsonOptions, ct);
            var diagnostics = executed.StatusCode == HttpStatusCode.OK ? null :
                await scopedFactory.Services.GetRequiredService<RequestFailureDiagnostics>().DescribeResponseAsync(executed);
            Assert.That(executed.StatusCode, Is.EqualTo(HttpStatusCode.OK), diagnostics);
            using var duplicate = await ownerA.PostAsJsonAsync(operationsPath, transfer, JsonOptions, ct);
            Assert.That(duplicate.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }
        await using (var verification = _factory.Services.CreateAsyncScope())
        {
            var context = verification.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.That(await context.SeasonalCarePlans.Where(plan => plan.CropSeasonId == seasonId)
                .Select(plan => plan.VarietyLifecycleId).SingleAsync(ct), Is.EqualTo(draft.Id));
            Assert.That(await context.Set<SeasonOperation>().CountAsync(e => e.CropSeasonId == seasonId, ct), Is.EqualTo(3));
            if (expenseOnly)
            {
                Assert.That(await context.OperationalExpenses.Where(row => row.RelatedCropSeasonId == seasonId)
                    .Select(row => row.Amount).SingleAsync(ct), Is.EqualTo(350000m));
            }
            if (extendPlan)
            {
                var changed = await context.CropSeasons.Include(s => s.Stages).ThenInclude(st => st.ExpectedCares)
                    .SingleAsync(s => s.Id == seasonId, ct);
                Assert.That(changed.Stages, Has.Count.EqualTo(2));
                var obligation = changed.Stages.SelectMany(st => st.ExpectedCares).Single();
                Assert.That(obligation.EnforcementLevel, Is.EqualTo(CareEnforcementLevel.Mandatory));
                Assert.That(obligation.ExpectedDate, Is.EqualTo(revisionDay));
                Assert.That(obligation.AssignedOwnerUserId, Is.EqualTo(aId));
            }
        }

        time.Advance(TimeSpan.FromDays(1));
        using var expired = await ownerA.GetAsync($"{route}/current?varietyId={varietyId}&orchardId={a.OrchardId}", ct);
        Assert.That(expired.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(await CurrentAsync(ownerB, b.OrchardId), Is.EqualTo(v1.Id));

        Assert.Multiple(() =>
        {
            Assert.That(getDetail.IsCurrent, Is.EqualTo(publishOnEffectiveDay));
            Assert.That(putDetail.IsCurrent, Is.EqualTo(getDetail.IsCurrent));
            Assert.That(putDetail.Availability, Is.EqualTo(getDetail.Availability));
            Assert.That(putDetail.ScopeRows, Is.EqualTo(getDetail.ScopeRows));
            Assert.That(putDetail.EffectiveTo, Is.EqualTo(getDetail.EffectiveTo));
            Assert.That(putDetail.Status, Is.EqualTo(getDetail.Status));
            Assert.That(putDetail.RowVersion, Is.EqualTo(getDetail.RowVersion));
            Assert.That(putDetail.CanRevise, Is.EqualTo(getDetail.CanRevise));
        });
    }

    [Test]
    public async Task PublishRevision_RejectsSameDateAndPartialReplacementWithoutChangingOriginalScope()
    {
        var (coopToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var (_, _, _, _, ownerA) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (_, _, _, _, ownerB) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var varietyId = await SeedVarietyAsync();
        var orchardA = await SeedOrchardWithExistingVarietyAsync(ownerA, varietyId, "A");
        var orchardB = await SeedOrchardWithExistingVarietyAsync(ownerB, varietyId, "B");
        var today = TimeProvider.System.GetVietnamToday();
        var (v1, _, _, _) = await CreatePublishedProtocolAsync(coopToken, varietyId, today,
            ProtocolScopeType.DesignatedOrchards, [orchardA.OrchardId, orchardB.OrchardId]);
        var input = new UpdateVarietyLifecycleRequest(
            today, v1.RowVersion, "Revise production guidance",
            [new CreateLifecycleStageInput
            {
                StageOrder = 1, StageName = "Productive Stage",
                SeasonalStages = [new CreateSeasonalStageInput
                {
                    StageOrder = 1, StageName = "Flowering & Fruit Set",
                    CareActions = [new CreateCareActionInput
                    {
                        CareType = "Mandatory VietGAP Spray", Recurrence = "Recurring",
                        CycleIntervalDays = 10, EnforcementLevel = CareEnforcementLevel.Mandatory,
                        VietGapCriterionCode = "TCVN-3.2.2.1", AllowedToleranceDays = 2,
                        RecommendedDosage = "25ml/16L"
                    }]
                }]
            }],
            ScopeType: ProtocolScopeType.DesignatedOrchards, DesignatedOrchardIds: [orchardA.OrchardId, orchardB.OrchardId],
            ApproverTechnicalTitle: "Agronomist", ApproverCredentialRef: "VG-CERT-001");
        var route = $"/api/variety-lifecycles/{v1.Id}";

        using var sameDate = await _client.PutAsJsonAsync(route, input, JsonOptions);
        await AssertPhiConflictAsync(sameDate, VarietyLifecycleErrors.ScopeConflictCode);
        using var partial = await _client.PutAsJsonAsync(route,
            input with { EffectiveDate = today.AddDays(1), DesignatedOrchardIds = [orchardA.OrchardId] }, JsonOptions);
        await AssertPhiConflictAsync(partial, VarietyLifecycleErrors.ScopeConflictCode);

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var versions = await db.VarietyLifecycles.Where(version => version.VarietyId == varietyId)
            .Include(version => version.Adoptions).ToListAsync();
        Assert.That(versions.Select(version => version.Id), Is.EqualTo(new[] { v1.Id }));
        Guid[] expectedOrchards = [orchardA.OrchardId, orchardB.OrchardId];
        Assert.That(versions.Single().Adoptions.Select(adoption => adoption.MemberOrchardId),
            Is.EquivalentTo(expectedOrchards));
    }

    private static async Task<string> PreviewPublicationTokenAsync(HttpClient client, ProtocolImpactRequest request, CancellationToken ct)
    {
        using var response = await client.PostAsJsonAsync("/api/variety-lifecycles/preview", request, JsonOptions, ct);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync(ct));
        var preview = await response.Content.ReadFromJsonAsync<ProtocolImpactResponse>(JsonOptions, ct);
        Assert.That(preview?.ImpactToken, Is.Not.Null.And.Not.Empty);
        return preview!.ImpactToken!;
    }

    [TestCase(false, false, false)]
    [TestCase(false, true, false)]
    [TestCase(true, false, false)]
    [TestCase(true, true, false)]
    [TestCase(false, false, true)]
    [TestCase(false, true, true)]
    [TestCase(true, false, true)]
    [TestCase(true, true, true)]
    public async Task PublishRevision_RacesSeasonWrite_SerializesOnTheVariety(bool applyPlan, bool publishFirst, bool useOrchardScopes)
    {
        var now = TimeProvider.System.GetUtcNow();
        var time = new FakeTimeProvider(now.AddDays(-1));
        using var scopedFactory = useOrchardScopes ? _factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.AddSingleton<TimeProvider>(time);
            services.AddSingleton(new OrchardProtocolRollout(true));
        })) : null;
        var runtime = scopedFactory ?? _factory;
        using var coop = runtime.CreateClient();
        using var writer = runtime.CreateClient();
        var (coopToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        coop.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", coopToken);
        writer.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", coopToken);
        var varietyId = await SeedVarietyAsync();
        var orchard = await SeedOrchardWithExistingVarietyAsync(ownerId, varietyId, "Race");
        var today = now.ToVietnamDate();
        var (v1, growth, stage, action) = await CreatePublishedProtocolAsync(coopToken, varietyId, today.AddDays(-1),
            scopedClient: useOrchardScopes ? coop : null);
        time.SetUtcNow(now);
        var create = new CreateCropSeasonCommand(orchard.OrchardId, orchard.ZoneId, varietyId, growth,
            v1.Id, stage, "Season racing publication", today, RecipientId: ownerId);
        var pinned = applyPlan ? await LegacySeasonFixture.SeedLegacySetupAsync(_factory, create) : null;

        var revision = new UpdateVarietyLifecycleRequest(today, v1.RowVersion, "Revise field guidance",
            [new CreateLifecycleStageInput
            {
                StageOrder = 1, StageName = "Productive Stage",
                SeasonalStages = [new CreateSeasonalStageInput
                {
                    StageOrder = 1, StageName = "Flowering & Fruit Set",
                    CareActions = [new CreateCareActionInput
                    {
                        CareType = "Mandatory VietGAP Spray", Recurrence = "Recurring",
                        CycleIntervalDays = 10, EnforcementLevel = CareEnforcementLevel.Mandatory,
                        VietGapCriterionCode = "TCVN-3.2.2.1", AllowedToleranceDays = 2
                    }]
                }]
            }], ApproverTechnicalTitle: "Agronomist", ApproverCredentialRef: "VG-CERT-001");

        if (useOrchardScopes)
        {
            var token = await PreviewPublicationTokenAsync(coop, new ProtocolImpactRequest(v1.Id, null, revision),
                TestContext.CurrentContext.CancellationToken);
            revision = revision with { ImpactToken = token };
        }

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var ct = timeout.Token;
        Task<HttpResponseMessage> PublishAsync() =>
            coop.PutAsJsonAsync($"/api/variety-lifecycles/{v1.Id}", revision, JsonOptions, ct);
        Task<HttpResponseMessage> WriteSeasonAsync() => pinned is null
            ? writer.PostAsJsonAsync("/api/crop-seasons", create, JsonOptions, ct)
            : writer.PostAsJsonAsync($"/api/crop-seasons/{pinned.Id}/care-plan",
                new ApplySeasonalCarePlanRequest { RowVersion = pinned.RowVersion }, JsonOptions, ct);

        var race = new LockRace(varietyId);
        _factory.ProtocolLock.Race = race;
        var first = publishFirst ? PublishAsync() : WriteSeasonAsync();
        Task<HttpResponseMessage>? second = null;
        try
        {
            var firstSession = await race.FirstHasLock.Task.WaitAsync(ct);
            second = publishFirst ? WriteSeasonAsync() : PublishAsync();
            var secondSession = await race.SecondAtLock.Task.WaitAsync(ct);
            Assert.That(secondSession, Is.Not.EqualTo(firstSession));
        }
        finally
        {
            race.ReleaseFirst.TrySetResult();
            try
            {
                await Task.WhenAll(first, second ?? first);
            }
            finally
            {
                _factory.ProtocolLock.Race = null;
            }
        }

        using var publish = await (publishFirst ? first : second!);
        using var write = await (publishFirst ? second! : first);
        VarietyLifecycleDetailResponse? v2 = null;
        if (useOrchardScopes && !publishFirst)
        {
            await AssertProblemAsync(publish, HttpStatusCode.Conflict, VarietyLifecycleErrors.ImpactChanged.Code);
        }
        else
        {
            Assert.That(publish.StatusCode, Is.EqualTo(HttpStatusCode.OK), await publish.Content.ReadAsStringAsync(ct));
            v2 = await publish.Content.ReadFromJsonAsync<VarietyLifecycleDetailResponse>(JsonOptions, ct);
            Assert.That(v2, Is.Not.Null);
        }

        if (publishFirst)
        {
            if (useOrchardScopes)
            {
                await AssertPhiConflictAsync(write, CropSeasonErrors.ProtocolNotEffectiveCode);
            }
            else if (applyPlan)
            {
                await AssertPhiConflictAsync(write, CropSeasonErrors.ProtocolNotPublishedCode);
            }
            else
            {
                await AssertProblemAsync(write, HttpStatusCode.NotFound, VarietyLifecycleErrors.NotFoundCode);
            }
        }
        else
        {
            Assert.That(write.StatusCode, Is.EqualTo(applyPlan ? HttpStatusCode.OK : HttpStatusCode.Created),
                await write.Content.ReadAsStringAsync(ct));
        }

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var versions = await db.VarietyLifecycles.Where(protocol => protocol.VarietyId == varietyId)
            .Include(protocol => protocol.Adoptions).OrderBy(protocol => protocol.Version).ToListAsync(ct);
        Guid[] expectedVersions = v2 is null ? [v1.Id] : [v1.Id, v2.Id];
        Assert.That(versions.Select(protocol => protocol.Id), Is.EqualTo(expectedVersions));
        Assert.That(versions[0].Status, Is.EqualTo(useOrchardScopes
            ? ProtocolLifecycleStatus.Published : ProtocolLifecycleStatus.Superseded));
        var oldAdoption = versions[0].Adoptions.Single();
        var newAdoption = v2 is null ? null : versions[1].Adoptions.Single();
        var seasons = await db.CropSeasons.Where(season => season.ZoneId == orchard.ZoneId)
            .Include(season => season.CarePlan).Include(season => season.Stages).ThenInclude(stage => stage.ExpectedCares)
            .AsSplitQuery().ToListAsync(ct);
        var applied = !publishFirst;
        Guid[] expectedActions = applied ? [action] : [];
        var lifecycleAction = useOrchardScopes ? "Create" : "Update";
        var lifecycleAudit = await db.ChangeHistories.CountAsync(entry =>
            expectedVersions.Contains(entry.EntityId) && entry.Action == lifecycleAction, ct);
        var seasonIds = seasons.Select(season => season.Id).ToArray();
        var seasonAudit = await db.ChangeHistories.CountAsync(entry => seasonIds.Contains(entry.EntityId), ct);
        var hasDefaultMaterials = await db.CareActions.AnyAsync(care =>
            care.SeasonalStage!.LifecycleStage!.VarietyLifecycle!.VarietyId == varietyId
            && care.DefaultInputProductId != null, ct);
        if (useOrchardScopes)
        {
            var grants = await db.ProtocolOrchardScopes.Where(grant => grant.VarietyId == varietyId)
                .OrderBy(grant => grant.ValidFrom).ToListAsync(ct);
            Assert.That(grants.Select(grant => grant.VarietyLifecycleId), Is.EqualTo(expectedVersions));
            Assert.That(grants[0].ValidTo, Is.EqualTo(v2 is null ? (DateOnly?)null : today.AddDays(-1)));
        }

        Assert.Multiple(() =>
        {
            Assert.That(hasDefaultMaterials, Is.False);
            if (newAdoption is not null)
            {
                Assert.That(newAdoption.MemberOrchardId, Is.EqualTo(orchard.OrchardId));
                Assert.That(newAdoption.AdoptionStatus, Is.EqualTo(ProtocolAdoptionStatus.PendingAcknowledgment));
                Assert.That(newAdoption.FirstAppliedCropSeasonId, Is.Null);
            }
            Assert.That(oldAdoption.FirstAppliedCropSeasonId, Is.EqualTo(applied ? seasons.Single().Id : (Guid?)null));
            Assert.That(lifecycleAudit, Is.EqualTo(useOrchardScopes ? expectedVersions.Length : 1));
            Assert.That(seasons, Has.Count.EqualTo(applyPlan || !publishFirst ? 1 : 0));
            Assert.That(seasons.Select(season => season.BaselineLifecycleId), Has.All.EqualTo(v1.Id));
            Assert.That(seasons.Count(season => season.CarePlan is not null), Is.EqualTo(applied ? 1 : 0));
            Assert.That(seasons.Where(season => season.CarePlan is not null)
                .Select(season => season.CarePlan!.VarietyLifecycleId), Has.All.EqualTo(v1.Id));
            Assert.That(seasons.SelectMany(season => season.Stages).SelectMany(stage => stage.ExpectedCares)
                .Select(care => care.CareActionId), Is.EqualTo(expectedActions));
            Assert.That(seasonAudit, Is.EqualTo(applied ? 1 : 0));
        });
    }

    [Test]
    public async Task SeasonWrites_MaskVersionsOutsideTheOrchard_AndKeepConflictForVisiblePin()
    {
        using var tech = _factory.CreateClient();
        var (coopToken, _, _, _, approverId) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        tech.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", coopToken);
        var (_, _, _, _, ownerA) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (ownerToken, _, _, _, ownerB) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var variety = await SeedVarietyAsync();
        var orchardA = await SeedOrchardWithExistingVarietyAsync(ownerA, variety, "A");
        var orchardB = await SeedOrchardWithExistingVarietyAsync(ownerB, variety, "B");
        var now = TimeProvider.System.GetUtcNow();
        var today = now.ToVietnamDate();
        var (v1, v1Growth, v1Stage, _) = await CreatePublishedProtocolAsync(coopToken, variety, today.AddDays(-1),
            ProtocolScopeType.DesignatedOrchards, [orchardB.OrchardId]);
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var v2 = RequireSuccess(VarietyLifecycle.CreatePublished(variety, "VG-DESIGNATED", "A protocol",
            today, today.AddDays(-1), approverId, "Cooperative Representative", "Agronomist", "VG-CERT-001", now,
            version: 2, scopeType: ProtocolScopeType.DesignatedOrchards));
        var v2Growth = RequireSuccess(v2.AddLifecycleStage(1, "Productive"));
        var v2Stage = RequireSuccess(v2Growth.AddSeasonalStage(1, "Flowering"));
        var future = RequireSuccess(VarietyLifecycle.CreatePublished(variety, "VG-SCHEDULED", "Future A protocol",
            today.AddDays(1), today, approverId, "Cooperative Representative", "Agronomist", "VG-CERT-001", now,
            version: 3, scopeType: ProtocolScopeType.DesignatedOrchards));
        var draft = RequireSuccess(VarietyLifecycle.CreateDraft(variety, "VG-DRAFT", "Draft protocol", today.AddDays(2)));
        var futureGrowth = RequireSuccess(future.AddLifecycleStage(1, "Productive"));
        var futureStage = RequireSuccess(futureGrowth.AddSeasonalStage(1, "Flowering"));
        var draftGrowth = RequireSuccess(draft.AddLifecycleStage(1, "Productive"));
        var draftStage = RequireSuccess(draftGrowth.AddSeasonalStage(1, "Flowering"));
        var zone = await db.Zones.SingleAsync(item => item.Id == orchardB.ZoneId);
        var baseline = await db.VarietyLifecycles.Include(item => item.Stages).ThenInclude(item => item.SeasonalStages)
            .SingleAsync(item => item.Id == v1.Id);
        var season = RequireSuccess(CropSeason.Create(zone.Id, variety, v1Growth, v1.Id, v1Stage,
            "Existing B season", today, baselineLifecycle: baseline, zone: zone));
        await db.AddRangeAsync(v2, future, draft, season,
            ProtocolAdoption.Create(v2.Id, orchardA.OrchardId, now),
            ProtocolAdoption.Create(future.Id, orchardA.OrchardId, now));
        db.Entry(draft).Property(item => item.Version).CurrentValue = 4;
        await db.SaveChangesAsync();
        var rowVersion = Convert.ToBase64String(season.RowVersion);
        var auditBefore = await db.ChangeHistories.CountAsync(item => item.ChangedBy == ownerB);
        var adoptionsBefore = await db.ProtocolAdoptions.CountAsync(item => item.VarietyLifecycle!.VarietyId == variety);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);
        (Guid Id, Guid Growth, Guid Stage)[] hidden =
        [
            (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()),
            (v2.Id, v2Growth.Id, v2Stage.Id),
            (future.Id, futureGrowth.Id, futureStage.Id),
            (draft.Id, draftGrowth.Id, draftStage.Id),
        ];
        foreach (var (id, growth, stage) in hidden)
        {
            var protocolRoute = $"/api/variety-lifecycles/{id}";
            using var detail = await _client.GetAsync($"{protocolRoute}?orchardId={orchardB.OrchardId}");
            using var versions = await _client.GetAsync($"{protocolRoute}/versions?orchardId={orchardB.OrchardId}");
            using var acknowledge = await _client.PostAsync(
                $"{protocolRoute}/acknowledge-adoption?memberOrchardId={orchardB.OrchardId}", content: null);
            using var create = await tech.PostAsJsonAsync("/api/crop-seasons",
                new CreateCropSeasonCommand(orchardB.OrchardId, zone.Id, variety, growth, id, stage, "New season", today, RecipientId: ownerB),
                JsonOptions);
            using var update = await tech.PutAsJsonAsync($"/api/crop-seasons/{season.Id}",
                new UpdateCropSeasonRequest(zone.Id, variety, growth, id, stage, "Edit season", today, null, rowVersion),
                JsonOptions);
            foreach (var response in new[] { detail, versions, acknowledge, create, update })
            {
                await AssertProblemAsync(response, HttpStatusCode.NotFound, VarietyLifecycleErrors.NotFoundCode);
            }
        }

        db.ChangeTracker.Clear();
        var saved = await db.CropSeasons.SingleAsync(item => item.ZoneId == zone.Id);
        Assert.That(saved.BaselineLifecycleId, Is.EqualTo(v1.Id));
        Assert.That(saved.RowVersion, Is.EqualTo(season.RowVersion));
        Assert.That(await db.SeasonalCarePlans.AnyAsync(item => item.CropSeasonId == saved.Id), Is.False);
        Assert.That(await db.ChangeHistories.CountAsync(item => item.ChangedBy == ownerB), Is.EqualTo(auditBefore));
        Assert.That(await db.ProtocolAdoptions.CountAsync(item => item.VarietyLifecycle!.VarietyId == variety), Is.EqualTo(adoptionsBefore));

        // Existing data can grant historical visibility through a pin without granting delivery.
        db.Entry(saved).Property(item => item.BaselineLifecycleId).CurrentValue = v2.Id;
        db.Entry(saved).Property(item => item.CurrentLifecycleStageId).CurrentValue = v2Growth.Id;
        db.Entry(saved).Property(item => item.InitialSeasonalStageId).CurrentValue = v2Stage.Id;
        await db.SaveChangesAsync();
        using var pinned = await _client.GetAsync($"/api/variety-lifecycles/{v2.Id}?orchardId={orchardB.OrchardId}");
        Assert.That(pinned.StatusCode, Is.EqualTo(HttpStatusCode.OK), await pinned.Content.ReadAsStringAsync());
        using var denied = await tech.PostAsJsonAsync("/api/crop-seasons",
            new CreateCropSeasonCommand(orchardB.OrchardId, zone.Id, variety, v2Growth.Id, v2.Id, v2Stage.Id, "New season", today, RecipientId: ownerB),
            JsonOptions);
        await AssertPhiConflictAsync(denied, CropSeasonErrors.ProtocolScopeExcludedCode);
        var pinnedVersion = Convert.ToBase64String(saved.RowVersion);
        using var deniedSetup = await tech.PutAsJsonAsync($"/api/crop-seasons/{saved.Id}",
            new UpdateCropSeasonRequest(zone.Id, variety, v2Growth.Id, v2.Id, v2Stage.Id,
                "Attempt to change setup", today.AddDays(1), null, pinnedVersion), JsonOptions);
        await AssertPhiConflictAsync(deniedSetup, CropSeasonErrors.ProtocolScopeExcludedCode);
        using var deniedPlan = await tech.PostAsJsonAsync($"/api/crop-seasons/{saved.Id}/care-plan",
            new ApplySeasonalCarePlanRequest { RowVersion = pinnedVersion }, JsonOptions);
        await AssertPhiConflictAsync(deniedPlan, CropSeasonErrors.ProtocolScopeExcludedCode);
        Assert.That(await db.SeasonalCarePlans.AnyAsync(item => item.CropSeasonId == saved.Id), Is.False);
        Assert.That(await db.ChangeHistories.CountAsync(item => item.ChangedBy == ownerB), Is.EqualTo(auditBefore));
    }

    private static T RequireSuccess<T>(Result<T> result)
    {
        Assert.That(result.IsSuccess, Is.True, () => result.Error.Code + ": " + result.Error.Description);
        return result.Value;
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
        var allowedDetailResp = await _client.GetAsync($"/api/variety-lifecycles/{protocol.Id}?orchardId={allowedOrchard.OrchardId}");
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

        // Reads and writes must mask a version outside the owner's orchard.
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", excludedToken);
        var excludedDetailResp = await _client.GetAsync($"/api/variety-lifecycles/{protocol.Id}?orchardId={excludedOrchard.OrchardId}");
        Assert.That(excludedDetailResp.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", coopToken);
        var excludedSeasonResp = await _client.PostAsJsonAsync("/api/crop-seasons", new CreateCropSeasonCommand(
            excludedOrchard.OrchardId,
            excludedOrchard.ZoneId,
            varietyId,
            lStageId,
            protocol.Id,
            sStageId,
            "Excluded Season",
            today, RecipientId: excludedOwnerId), JsonOptions);

        Assert.That(excludedSeasonResp.StatusCode, Is.EqualTo(HttpStatusCode.NotFound), await excludedSeasonResp.Content.ReadAsStringAsync());
        using var notFoundJson = JsonDocument.Parse(await excludedSeasonResp.Content.ReadAsStringAsync());
        Assert.That(notFoundJson.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(VarietyLifecycleErrors.NotFound(protocol.Id).Code));

        // Concurrent application to an eligible legacy setup is still supported.
        var seasonResponse = await LegacySeasonFixture.SeedLegacySetupAsync(_factory, new CreateCropSeasonCommand(allowedOrchard.OrchardId,
            allowedOrchard.ZoneId, varietyId, lStageId, protocol.Id, sStageId, "Allowed Season", today));
        var applyRoute = $"/api/crop-seasons/{seasonResponse!.Id}/care-plan";
        var applyRequest = new ApplySeasonalCarePlanRequest
        {
            RowVersion = seasonResponse.RowVersion
        };
        var responses = await Task.WhenAll(
            _client.PostAsJsonAsync(applyRoute, applyRequest, JsonOptions),
            _client.PostAsJsonAsync(applyRoute, applyRequest, JsonOptions));
        using var attempt1 = responses[0];
        using var attempt2 = responses[1];
        HttpStatusCode[] expectedStatuses = [HttpStatusCode.OK, HttpStatusCode.Conflict];
        Assert.That(responses.Select(response => response.StatusCode),
            Is.EquivalentTo(expectedStatuses));
        await AssertPhiConflictAsync(responses.Single(response => response.StatusCode == HttpStatusCode.Conflict),
            CommonErrors.ConcurrencyConflict.Code);
        await using var verificationScope = _factory.Services.CreateAsyncScope();
        var verification = verificationScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await verification.SeasonalCarePlans.CountAsync(plan => plan.CropSeasonId == seasonResponse.Id), Is.EqualTo(1));
        Assert.That(await verification.ChangeHistories.CountAsync(history => history.EntityId == seasonResponse.Id && history.Action == "Update"),
            Is.EqualTo(1));
    }

    [Test]
    public async Task MandatoryDeviationBeyondTolerance_BlocksJob04UntilApproved_AndCancellingTaskRevertsCompliance()
    {
        var (coopToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var (ownerToken, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (_, _, _, _, rejectOwnerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);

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
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", coopToken);
        var season1 = await LegacySeasonFixture.SeedLegacySetupAsync(_factory, new CreateCropSeasonCommand(
            orchard1.OrchardId, orchard1.ZoneId, varietyId, lStageId, protocol.Id, sStageId, "Exception Approve Season", today));

        var apply1 = await _client.PostAsJsonAsync($"/api/crop-seasons/{season1.Id}/care-plan",
            new ApplySeasonalCarePlanRequest { RowVersion = season1.RowVersion }, JsonOptions);
        await AssertOkWithDiagnosticsAsync(apply1);
        var appliedPlan1 = (await apply1.Content.ReadFromJsonAsync<ApplySeasonalCarePlanResponse>(JsonOptions))!;
        var expectedCare = appliedPlan1.ActiveStage.ExpectedCares.Single();
        var expectedCareId1 = expectedCare.ExpectedCareId;
        var executionDate = today.AddDays(1);

        // GBR-124: Schedule the pending task -> TaskScheduled -> Cancel -> reverts to Planned.
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);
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
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", coopToken);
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
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", coopToken);
        var season2 = await LegacySeasonFixture.SeedLegacySetupAsync(_factory, new CreateCropSeasonCommand(
            orchard2.OrchardId, orchard2.ZoneId, varietyId, lStageId, protocol.Id, sStageId, "Exception Reject Season", today));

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
                new { decision = "Approve", rowVersion = adjDto1.NewRowVersion, reviewDecisionNote = "Approved after weather verification", reviewerCredentialRef = "AGRO-CERT-1" },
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
            new { decision = "Reject", rowVersion = adjDto2.NewRowVersion, reviewDecisionNote = "Risk of pest outbreak too high", reviewerCredentialRef = "AGRO-CERT-1" },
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

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", coopToken);
        var season = await LegacySeasonFixture.SeedLegacySetupAsync(_factory, new CreateCropSeasonCommand(
            orchard.OrchardId, orchard.ZoneId, varietyId, lStageId, protocol.Id, sStageId, "PHI Season", seasonStart));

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
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);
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
        await OfferTestData.CloseRegistrationForItemAsync(_factory.Services, supplyId);
        var previewResp = await _client.PostAsJsonAsync($"/api/output-contracts/{contractId}/allocations/preview", new { pairs }, JsonOptions);
        Assert.That(previewResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var allocPreview = (await previewResp.Content.ReadFromJsonAsync<AllocationPreviewResponse>(JsonOptions))!;

        var allocResp = await _client.PutAsJsonAsync($"/api/output-contracts/{contractId}/allocations",
            new { pairs, allocPreview.SnapshotToken, allocPreview.RowVersion, confirmBelowTarget = true, confirmAboveCommitment = true }, JsonOptions);
        Assert.That(allocResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        await OfferTestData.AcceptPendingAllocationsAsync(_factory.Services, orchard.OrchardId);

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
