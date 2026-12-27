using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Features.Operations.Contracts;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
[NonParallelizable]
public sealed class VietGapSafetyIntegrationTests
{
    private sealed record Source(Guid Season, Guid Lot, string Staff, string Owner, Guid Actor, DateOnly Day, Guid Member);
    private CustomWebApplicationFactory _factory = null!;

    [SetUp]
    public void Start() => _factory = new CustomWebApplicationFactory();

    [TearDown]
    public async Task StopAsync() => await _factory.DisposeAsync();

    private async Task<Source> SeedAsync()
    {
        using var client = _factory.CreateClient();
        var (season, lot, staff, owner, actor, day, member, _) =
            await DeliveryLotsIntegrationTests.CreateTraceLotAsync(_factory, client);
        return new Source(season, lot, staff, owner, actor, day, member);
    }

    private static string PathFor(Source s) => $"/api/crop-seasons/{s.Season}/operations";

    private async Task<string> PostAsync(Source s, OperationInput op, int expected = 200)
    {
        using var client = _factory.CreateClient();
        if (s.Staff.Length > 0)
        {
            client.DefaultRequestHeaders.Authorization = new("Bearer", s.Staff);
        }
        using var response = await client.PostAsJsonAsync(PathFor(s), op);
        Assert.That((int)response.StatusCode, Is.EqualTo(expected), op.Kind);
        if (expected != 200)
        {
            Assert.That(response.Content.Headers.ContentType!.MediaType, Is.EqualTo("application/problem+json"));
            var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
            if (expected == 409)
            {
                Assert.That(problem.GetProperty("errorCode").GetString(), Is.EqualTo("SeasonOperation.Conflict"));
            }
            return string.Empty;
        }
        return (await response.Content.ReadFromJsonAsync<OperationReceipt>())!.Outcome;
    }

    private async Task<SeasonWorkspace> BoardAsync(Source s)
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", s.Staff);
        return (await client.GetFromJsonAsync<SeasonWorkspace>(PathFor(s)))!;
    }

    private static OperationInput Move(Guid from, decimal kg, Guid? to = null, Guid? origin = null) =>
        new(Guid.NewGuid(), "move", "Trace fixture", SubjectId: from, DestinationId: to, Kilograms: kg, SourceId: origin);

    private static OperationInput Certificate(Source s) => new(Guid.NewGuid(), "certificate", "Source",
        Code: "CÉ-" + Guid.NewGuid().ToString("N"), Detail: "Issuer evidence", From: s.Day, Through: s.Day.AddDays(1));

    private async Task LateAsync(Source s, int? days = 7)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var season = await db.CropSeasons.SingleAsync(c => c.Id == s.Season);
        await PhiHarvestTestData.SeedApplicationAsync(db, season, s.Member, s.Actor, s.Day.AddDays(-2), days);
    }

    private async Task<string> StateAsync(params Source[] sources)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var seasons = sources.Select(s => s.Season).ToArray();
        var lots = sources.Select(s => s.Lot).ToArray();
        return JsonSerializer.Serialize(new
        {
            Movements = await db.Set<SeasonOperation>().Where(e => seasons.Contains(e.CropSeasonId))
                .OrderBy(e => e.Sequence).Select(e => new { e.RequestId, e.Payload, e.Snapshot }).ToListAsync(),
            Deliveries = await db.DeliveryLots.Where(l => seasons.Contains(l.CropSeasonId)).OrderBy(l => l.Id)
                .Select(l => new { l.Id, l.RowVersion, l.DeliveredQuantity, l.AcceptedQuantity, l.RejectedQuantity, l.Status }).ToListAsync(),
            Revenue = await db.Set<RevenueTransaction>().Where(e => seasons.Contains(e.CropSeasonId)).SumAsync(e => e.Amount),
            Holds = await db.Set<DeliveryHold>().CountAsync(h => seasons.Contains(h.CropSeasonId) && h.ReleasedAt == null),
            Audit = await db.ChangeHistories.CountAsync(e => lots.Contains(e.EntityId)),
            Notifications = await db.Notifications.CountAsync(e => e.ReferenceRecordId.HasValue && lots.Contains(e.ReferenceRecordId.Value))
        });
    }

    [TestCase(3, PhiAssessmentStatus.Violation)]
    [TestCase(2, PhiAssessmentStatus.Compliant)]
    [TestCase(1, PhiAssessmentStatus.Compliant)]
    public async Task HarvestDayInterval_UsesEveryApplication(int days, PhiAssessmentStatus expected)
    {
        var a = await SeedAsync();
        await LateAsync(a, days);
        await LateAsync(a, 1);
        // The delivery fixture originally declared non-use for the entire growing season.
        // An application conflicts with that declaration even if the interval has elapsed.
        var unresolved = (await BoardAsync(a)).Trace.Single(n => n.Id == a.Lot);
        Assert.That(unresolved.PhiStatus, Is.EqualTo(days > 2
            ? PhiAssessmentStatus.Violation : PhiAssessmentStatus.InsufficientEvidence));
        await PostAsync(a, Move(a.Lot, 1), 409);
        await ReconcileNonUseAsync(a);
        Assert.That((await BoardAsync(a)).Trace.Single(n => n.Id == a.Lot).PhiStatus, Is.EqualTo(expected));
        await PostAsync(a, Move(a.Lot, 1), expected == PhiAssessmentStatus.Compliant ? 200 : 409);
    }

    private async Task ReconcileNonUseAsync(Source a)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var season = await db.CropSeasons.SingleAsync(s => s.Id == a.Season);
        var doc = await db.Set<PhiEvidenceDocument>().SingleAsync(d =>
            d.CropSeasonId == a.Season && d.Kind == PhiEvidenceKind.NonUse);
        var now = TimeProvider.System.GetUtcNow();
        var revised = doc.Submit(new PhiEvidenceContent(a.Day, a.Day, "Corrected register",
            "No spray on harvest day", "Reconcile verified applications", null, null, null, null,
            null, null, null, null, null, null, null), a.Member, now);
        Assert.That(doc.Review(revised, true, "Verified", a.Actor, now).IsSuccess, Is.True);
        db.Add(revised);
        await db.SaveChangesAsync();
        await PhiHarvestTestData.SeedCoverageAsync(db, season, a.Member, a.Actor, a.Day);
        Assert.That(await db.PhiEvidenceRevisions.CountAsync(e => e.DocumentId == doc.Id), Is.EqualTo(2));
    }

    private sealed class BoundaryClock : TimeProvider
    {
        internal DateTimeOffset? Instant { get; set; }
        public override DateTimeOffset GetUtcNow() => Instant ?? System.GetUtcNow();
    }

    [Test]
    public async Task VietnamMidnight_ChangesActivePeriodButPreservesHarvestAndDeliveryChecks()
    {
        var clock = new BoundaryClock();
        await _factory.DisposeAsync();
        _factory = new CustomWebApplicationFactory(timeProvider: clock);
        var a = await SeedAsync();
        var cert = Certificate(a);
        await PostAsync(a, cert);
        await LateAsync(a);
        var midnight = HQSCare.Application.Common.Time.VietnamTime.GetStartOfVietnamDay(a.Day.AddDays(2));
        foreach (var offset in new[] { -1, 0 })
        {
            clock.Instant = midnight.AddSeconds(offset);
            var board = await BoardAsync(a);
            Assert.That(board.History.Single(row => row.Id == cert.RequestId).CertificateStatus,
                Is.EqualTo(offset < 0 ? "Active" : "Expired"));
            Assert.That(board.Trace.Single(node => node.Id == a.Lot).PhiStatus, Is.EqualTo(PhiAssessmentStatus.Violation));
            await PostAsync(a, Move(a.Lot, 1), 409);
            var assessment = new OperationInput(Guid.NewGuid(), "assess", "Historical coverage", cert.RequestId, a.Lot);
            Assert.That(MayClaim(await PostAsync(a, assessment)), Is.True);
        }
    }

    [Test]
    public async Task SameProtocol_OnlyTheAffectedSeasonLosesPermissionToMove()
    {
        var a = await SeedAsync();
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var first = await db.CropSeasons.Include(c => c.BaselineLifecycle).ThenInclude(l => l!.Stages)
            .ThenInclude(stage => stage.SeasonalStages).ThenInclude(stage => stage.CareActions)
            .SingleAsync(c => c.Id == a.Season);
        var lot = await db.DeliveryLots.SingleAsync(l => l.Id == a.Lot);
        var zone = Zone.Create(lot.MemberOrchardId, $"Second {Guid.NewGuid():N}",
            MonitoringReportingTestHelpers.CreatePolygon(106.3, 10.1, 106.4, 10.2));
        db.Zones.Add(zone);
#if !NAME_KEY_DROP
        db.Entry(zone).Property<string>("ZoneCode").CurrentValue = $"ZN_{Guid.NewGuid():N}"[..10].ToUpperInvariant();
#endif
        var second = CropSeason.Create(zone.Id, first.VarietyId, first.CurrentLifecycleStageId,
            first.BaselineLifecycleId, first.InitialSeasonalStageId, $"Second {Guid.NewGuid():N}", first.StartDate,
            baselineLifecycle: first.BaselineLifecycle, zone: zone).Value;
        second.ApplyCarePlan(first.BaselineLifecycle!, first.StartDate);
        db.CropSeasons.Add(second);
        await db.SaveChangesAsync();
        Assert.That(second.BaselineLifecycleId, Is.EqualTo(first.BaselineLifecycleId));
        var harvest = await PhiHarvestTestData.SeedDeliverableHarvestAsync(_factory, second.Id, a.Member, a.Actor, a.Day);
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", a.Owner);
        using var response = await client.PostAsJsonAsync($"/api/orchards/{lot.MemberOrchardId}/delivery-lots", new
        {
            lotCode = $"LOT-{Guid.NewGuid():N}", supplyRequestItemId = lot.SupplyRequestItemId,
            cropSeasonId = second.Id, zoneId = zone.Id, harvestRecordId = harvest,
            deliveryDate = lot.DeliveryDate, deliveredQuantity = 3m, deliveryInformation = "Second orchard zone",
            confirmAboveAllocation = true
        });
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created), await response.Content.ReadAsStringAsync());
        var id = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var b = a with { Season = second.Id, Lot = id };
        await LateAsync(a);
        await PostAsync(a, Move(a.Lot, 1), 409);
        Assert.That((await BoardAsync(b)).Trace.Single(n => n.Id == id).PhiStatus, Is.EqualTo(PhiAssessmentStatus.Compliant));
        await PostAsync(b, Move(id, 1));
    }

    [Test]
    public async Task ReleasedHold_CannotClearLaterViolationOrRecall()
    {
        var a = await SeedAsync();
        var reviewer = await SeedAsync();
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var hold = DeliveryHold.Place(a.Season, Guid.NewGuid(), "Check", a.Actor, reviewer.Actor, TimeProvider.System.GetUtcNow()).Value;
        db.Add(hold);
        await db.SaveChangesAsync();
        var held = (await BoardAsync(a)).Trace.Single(n => n.Id == a.Lot);
        Assert.That(held.Held, Is.True);
        Assert.That(held.PhiStatus, Is.EqualTo(PhiAssessmentStatus.Compliant));
        await PostAsync(a, Move(a.Lot, 1), 409);
        await LateAsync(a);
        Assert.That(hold.Release(reviewer.Actor, "Independent check", TimeProvider.System.GetUtcNow()).Value, Is.True);
        await db.SaveChangesAsync();
        var after = (await BoardAsync(a)).Trace.Single(n => n.Id == a.Lot);
        Assert.That(after.Held, Is.False);
        Assert.That(after.PhiStatus, Is.EqualTo(PhiAssessmentStatus.Violation));
        await PostAsync(a, Move(a.Lot, 1), 409);
        await PostAsync(reviewer, new OperationInput(Guid.NewGuid(), "recall", "Investigate", SubjectId: reviewer.Lot, AssignedVerifierId: a.Actor));
        await LateAsync(reviewer, 1);
        var pending = (await BoardAsync(reviewer)).Trace.Single(n => n.Id == reviewer.Lot);
        Assert.That(pending.PhiStatus, Is.EqualTo(PhiAssessmentStatus.InsufficientEvidence));
        Assert.That(pending.Held, Is.True);
        await ReconcileNonUseAsync(reviewer);
        var recalled = (await BoardAsync(reviewer)).Trace.Single(n => n.Id == reviewer.Lot);
        Assert.That(recalled.Held, Is.True);
        Assert.That(recalled.PhiStatus, Is.EqualTo(PhiAssessmentStatus.Compliant));
        await PostAsync(reviewer, Move(reviewer.Lot, 1), 409);
    }

    [Test]
    public async Task MissingInitialEdge_QuarantinesSurvivingBranchAndRejectsCycles()
    {
        var a = await SeedAsync();
        var orphan = Guid.NewGuid();
        var edge = Move(a.Lot, 2, orphan);
        var child = Move(orphan, 1);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        foreach (var move in new[] { edge, child, Move(child.RequestId, 1, orphan) })
        {
            db.Add(SeasonOperation.Record(a.Season, move.RequestId, a.Actor, TimeProvider.System.GetUtcNow(),
                move.Kind, JsonSerializer.Serialize(move), "Legacy"));
            await db.SaveChangesAsync();
        }
        var before = await StateAsync(a);
        var board = await BoardAsync(a);
        foreach (var node in new[] { orphan, child.RequestId })
        {
            Assert.That(board.Trace.Single(n => n.Id == node).PhiStatus, Is.EqualTo(PhiAssessmentStatus.InsufficientEvidence));
            await PostAsync(a, Move(node, 1), 409);
        }
        Assert.That(await StateAsync(a), Is.EqualTo(before));
    }

    [Test]
    public async Task GroupAlias_CannotBypassRestrictionAndOrchardScopeIsPrivate()
    {
        var a = await SeedAsync();
        var b = await SeedAsync();
        var cert = Certificate(a);
        await PostAsync(a, cert);
        await PostAsync(a, new OperationInput(Guid.NewGuid(), "narrow", "Decision", cert.RequestId, From: a.Day, Through: a.Day));
        var group = cert with { RequestId = Guid.NewGuid(), Kind = "group", GroupCode = "Example" };
        await PostAsync(a, group);
        var enrollment = new OperationInput(Guid.NewGuid(), "enroll", "Membership", group.RequestId,
            GroupCode: group.GroupCode, From: a.Day, Through: a.Day.AddDays(1));
        await PostAsync(a, enrollment, 409);
        var secondGroup = group with { RequestId = Guid.NewGuid(), GroupCode = "Independent" };
        await PostAsync(b, secondGroup);
        var secondEnrollment = enrollment with { RequestId = Guid.NewGuid(), ParentId = secondGroup.RequestId, GroupCode = secondGroup.GroupCode };
        await PostAsync(a, secondEnrollment, 409);
        await PostAsync(b, secondEnrollment);
        Assert.That(MayClaim(await PostAsync(b, new OperationInput(Guid.NewGuid(), "assess", "Other scope",
            secondEnrollment.RequestId, b.Lot))), Is.True);
        await PostAsync(a, new OperationInput(Guid.NewGuid(), "assess", "Other orchard", cert.RequestId, b.Lot), 409);
        await PostAsync(b, Move(a.Lot, 1), 409);
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", b.Owner);
        using var outside = await client.GetAsync(PathFor(a));
        Assert.That(outside.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        var own = await BoardAsync(a with { Staff = a.Owner });
        Assert.That(own.Trace, Is.Empty);
        Assert.That(own.History.Any(row => row.Kind is "certificate" or "narrow"), Is.False);
        await PostAsync(a, cert with { RequestId = Guid.NewGuid(), Kind = "restore" }, 409);
    }

    [TestCase(true, false)]
    [TestCase(false, true)]
    [TestCase(true, true)]
    public async Task MixedLot_RechecksEverySourceAndBothSidesOfMerge(bool left, bool right)
    {
        var a = await SeedAsync();
        var b = await SeedAsync();
        var c = Move(a.Lot, 4);
        await PostAsync(a, c);
        await PostAsync(a, Move(b.Lot, 3, c.RequestId));
        var initial = (await BoardAsync(a)).Trace.Single(n => n.Id == c.RequestId);
        Assert.That(initial.PhiStatus, Is.EqualTo(PhiAssessmentStatus.Compliant));
        if (left)
        {
            await LateAsync(a);
        }
        if (right)
        {
            await LateAsync(b);
        }

        var before = await StateAsync(a, b);
        var board = await BoardAsync(b);
        var blend = board.Trace.Single(n => n.Id == c.RequestId);
        Assert.That(blend.PhiStatus, Is.EqualTo(PhiAssessmentStatus.Violation));
        Assert.That(blend.Held, Is.False);
        Assert.That(blend.Sources, Is.EquivalentTo((Guid[])[a.Lot, b.Lot]));
        Assert.That(blend.AvailableKg, Is.EqualTo(7m));
        await PostAsync(a, Move(c.RequestId, 7), 409);
        await PostAsync(b, Move(c.RequestId, 1, origin: left ? b.Lot : a.Lot), 409);
        await PostAsync(a, Move(left ? b.Lot : a.Lot, 1, c.RequestId), 409);
        await PostAsync(left ? a : b, Move(left ? a.Lot : b.Lot, 1), 409);
        Assert.That(await StateAsync(a, b), Is.EqualTo(before));
        if (!left || !right)
        {
            var clean = left ? b : a;
            await PostAsync(clean, Move(clean.Lot, 1));
        }
    }

    [Test]
    public async Task SplitRecombine_MissingEvidenceBlocksDescendantsButNotIndependentBranches()
    {
        var a = await SeedAsync();
        var b = await SeedAsync();
        var other = await SeedAsync();
        var blend = Move(a.Lot, 4);
        await PostAsync(a, blend);
        await PostAsync(a, Move(b.Lot, 3, blend.RequestId));
        var d = Move(blend.RequestId, 2, origin: a.Lot);
        var e = Move(blend.RequestId, 3, origin: b.Lot);
        await PostAsync(a, d);
        await PostAsync(a, e);
        var next = Move(d.RequestId, 2);
        await PostAsync(a, next);
        await PostAsync(a, Move(e.RequestId, 3, next.RequestId));
        await PostAsync(a, Move(other.Lot, 1, next.RequestId));
        await LateAsync(a, null);
        var board = await BoardAsync(a);
        var merged = board.Trace.Single(n => n.Id == next.RequestId);
        Assert.That(merged.AvailableKg, Is.EqualTo(6m));
        Assert.That(merged.Sources, Is.EquivalentTo((Guid[])[a.Lot, b.Lot, other.Lot]));
        Assert.That(merged.PhiStatus, Is.EqualTo(PhiAssessmentStatus.InsufficientEvidence));
        await PostAsync(a, Move(next.RequestId, 6), 409);
        await LateAsync(a);
        foreach (var id in new[] { blend.RequestId, d.RequestId, e.RequestId, next.RequestId })
        {
            Assert.That((await BoardAsync(a)).Trace.Single(n => n.Id == id).PhiStatus, Is.EqualTo(PhiAssessmentStatus.Violation));
        }
        await PostAsync(a, Move(next.RequestId, 6), 409);
        await PostAsync(other, Move(other.Lot, 1));
    }

    [Test]
    public async Task Suspension_BlocksReentryStaleClaimsAndLegacyAliases()
    {
        var a = await SeedAsync();
        var cert = Certificate(a);
        var receipt = await PostAsync(a, cert);
        var check = new OperationInput(Guid.NewGuid(), "assess", "Check", cert.RequestId, a.Lot);
        Assert.That(MayClaim(await PostAsync(a, check)), Is.True);
        var suspend = new OperationInput(Guid.NewGuid(), "suspend", "Restriction", cert.RequestId, From: cert.From, Through: cert.Through);
        await PostAsync(a with { Staff = a.Owner }, suspend, 403);
        await PostAsync(a, suspend);
        Assert.That(await PostAsync(a, cert), Is.EqualTo(receipt));
        await PostAsync(a, check, 409);
        await PostAsync(a, cert with { Detail = "Changed" }, 409);
        var before = await StateAsync(a);
        var clone = cert with { RequestId = Guid.NewGuid() };
        foreach (var attempt in new[] { clone, clone with { Code = " " + cert.Code!.ToLowerInvariant() + " " },
            clone with { Code = cert.Code.Normalize(System.Text.NormalizationForm.FormD) },
            clone with { Detail = "Another description", Reference = "Amended" }, clone with { DestinationId = Guid.NewGuid() },
            clone with { From = a.Day.AddDays(-1) }, clone with { Through = a.Day.AddDays(5) } })
        {
            await PostAsync(a, attempt with { RequestId = Guid.NewGuid() }, 409);
        }
        Assert.That(await StateAsync(a), Is.EqualTo(before));
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.Set<SeasonOperation>().Add(SeasonOperation.Record(a.Season, clone.RequestId, a.Actor,
                TimeProvider.System.GetUtcNow(), clone.Kind, JsonSerializer.Serialize(clone), receipt));
            await db.SaveChangesAsync();
        }
        foreach (var parent in new[] { clone.RequestId, cert.RequestId })
        {
            Assert.That(MayClaim(await PostAsync(a, check with { RequestId = Guid.NewGuid(), ParentId = parent })), Is.False);
        }
        var board = await BoardAsync(a);
        Assert.That(board.History.Single(e => e.Id == check.RequestId).CurrentMayClaim, Is.False);
        Assert.That(board.History.Count(e => e.Kind == "suspend"), Is.EqualTo(1));
        Assert.That(board.History.Where(e => e.Kind == "certificate").All(e => e.CertificateStatus == "Restricted"), Is.True);
        foreach (var offset in new[] { -5, 5, 0, 0 })
        {
            var independent = Certificate(a) with { From = a.Day.AddDays(offset), Through = a.Day.AddDays(offset + 1) };
            await PostAsync(a, independent);
            Assert.That(MayClaim(await PostAsync(a, check with { RequestId = Guid.NewGuid(), ParentId = independent.RequestId })), Is.EqualTo(offset == 0));
        }
    }

    [Test]
    public async Task MixedTransfer_WaitsForUncommittedEvidenceFromOtherSeason()
    {
        var a = await SeedAsync();
        var b = await SeedAsync();
        var blend = Move(a.Lot, 4);
        await PostAsync(a, blend);
        await PostAsync(a, Move(b.Lot, 3, blend.RequestId));
        var ct = TestContext.CurrentContext.CancellationToken;
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var season = await db.CropSeasons.SingleAsync(s => s.Id == b.Season, ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT 1 FROM dbo.Zones WITH (UPDLOCK, HOLDLOCK) WHERE Id = {season.ZoneId}", ct);
        await PhiHarvestTestData.SeedApplicationAsync(db, season, b.Member, b.Actor, b.Day.AddDays(-2), 7);
        var seen = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var interceptor = _factory.PublicationInterceptor;
        interceptor.OnUpdLockQueryExecutingAsync = command =>
        {
            if (command.CommandText.Contains("dbo.Zones", StringComparison.Ordinal))
            {
                seen.TrySetResult();
            }
            return Task.CompletedTask;
        };
        try
        {
            var pending = PostAsync(a, Move(blend.RequestId, 7), 409);
            await seen.Task.WaitAsync(TimeSpan.FromSeconds(12), ct);
            Assert.That(pending.IsCompleted, Is.False);
            await transaction.CommitAsync(ct);
            await pending;
        }
        finally
        {
            interceptor.Reset();
        }
        var trace = (await BoardAsync(a)).Trace.Single(n => n.Id == blend.RequestId);
        Assert.That(trace.AvailableKg, Is.EqualTo(7m));
        Assert.That(trace.PhiStatus, Is.EqualTo(PhiAssessmentStatus.Violation));
    }

    [Test]
    public async Task ConcurrentSuspension_BlocksQueuedReentryAndAssessment()
    {
        var a = await SeedAsync();
        var reviewer = await SeedAsync();
        for (var i = 0; i < 3; i++)
        {
            var grant = Certificate(a);
            await PostAsync(a, grant);
            var suspension = new OperationInput(Guid.NewGuid(), "suspend", "Decision", grant.RequestId,
                From: grant.From, Through: grant.Through);
            var check = new OperationInput(Guid.NewGuid(), "assess", "Claim", grant.RequestId, a.Lot);
            var staged = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using var commit = new SemaphoreSlim(0, 1);
            var ct = TestContext.CurrentContext.CancellationToken;
            _factory.PublicationInterceptor.OnTransactionCommittingAsync = async _ =>
            {
                if (staged.TrySetResult())
                {
                    await commit.WaitAsync(ct);
                }
            };
            try
            {
                var pending = PostAsync(a with { Staff = reviewer.Staff }, suspension);
                await staged.Task.WaitAsync(TimeSpan.FromSeconds(10), ct);
                var reentry = PostAsync(a, grant with { RequestId = Guid.NewGuid() }, 409);
                var assessment = PostAsync(a, check);
                commit.Release();
                await Task.WhenAll(pending, reentry, assessment);
                Assert.That(MayClaim(await assessment), Is.False);
            }
            finally
            {
                _factory.PublicationInterceptor.Reset();
            }
            var board = await BoardAsync(a);
            Assert.That(board.History.Count(e => e.Kind == "suspend" && e.ParentId == grant.RequestId), Is.EqualTo(1));
            Assert.That(board.History.Single(e => e.Id == check.RequestId).CurrentMayClaim, Is.False);
        }
    }

    private static bool MayClaim(string value) => JsonSerializer.Deserialize<JsonElement>(value).GetProperty("MayClaim").GetBoolean();

    [TestCase("certificate")]
    [TestCase("move")]
    public async Task ConcurrentRegistrationsOrTransfers_CommitExactlyOnce(string kind)
    {
        var a = await SeedAsync();
        var b = await SeedAsync();
        for (var i = 0; i < 3; i++)
        {
            var source = i == 0 || kind == "certificate" ? a : await SeedAsync();
            var op = kind == "move" ? Move(source.Lot, 10) : Certificate(a);
            var racing = op with { RequestId = Guid.NewGuid() };
            using var gate = new SemaphoreSlim(0, 2);
            async Task<HttpStatusCode> SendAsync(OperationInput request, string token)
            {
                using var client = _factory.CreateClient();
                client.DefaultRequestHeaders.Authorization = new("Bearer", token);
                await gate.WaitAsync(TestContext.CurrentContext.CancellationToken);
                using var response = await client.PostAsJsonAsync(PathFor(source), request);
                return response.StatusCode;
            }
            var first = SendAsync(op, a.Staff);
            var second = SendAsync(racing, b.Staff);
            gate.Release(2);
            var statuses = await Task.WhenAll(first, second);
            Assert.That(statuses, Is.EquivalentTo((HttpStatusCode[])[HttpStatusCode.OK, HttpStatusCode.Conflict]));
            if (kind == "move")
            {
                Assert.That((await BoardAsync(source)).Trace.Single(n => n.Id == op.SubjectId).AvailableKg, Is.Zero);
            }
        }
    }

    [TestCase("certificate")]
    [TestCase("move")]
    public async Task CommitFailure_PreservesTheLedgerAndAllowsRetry(string kind)
    {
        var a = await SeedAsync();
        var op = kind == "move" ? Move(a.Lot, 3) : Certificate(a);
        var before = await StateAsync(a);
        var interceptor = _factory.PublicationInterceptor;
        interceptor.Reset();
        var staged = false;
        interceptor.OnTransactionCommittingAsync = _ =>
        {
            staged = interceptor.ExecutedCommands.Any(c => c.Contains("INSERT INTO [SeasonOperations]", StringComparison.OrdinalIgnoreCase));
            if (staged)
            {
                throw new InvalidOperationException("Injected commit failure.");
            }
            return Task.CompletedTask;
        };
        try
        {
            await PostAsync(a, op, 500);
            Assert.That(staged, Is.True);
        }
        finally
        {
            interceptor.Reset();
        }
        Assert.That(await StateAsync(a), Is.EqualTo(before));
        var receipt = await PostAsync(a, op);
        Assert.That(await PostAsync(a, op), Is.EqualTo(receipt));
        await PostAsync(a, op with { Reference = "Changed" }, 409);
        await PostAsync(a with { Staff = a.Owner }, op, 403);
        await PostAsync(a with { Staff = string.Empty }, op, 401);
    }
}
