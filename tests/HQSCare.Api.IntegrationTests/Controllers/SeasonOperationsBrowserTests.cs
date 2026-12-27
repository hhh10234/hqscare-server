using System.Diagnostics;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using HQSCare.Application.Features.Operations.Contracts;
using System.Text;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Time;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
[NonParallelizable]
public class SeasonOperationsBrowserTests
{
    [Test]
    [Explicit("Requires the sibling Angular workspace with its installed development tools and local Chrome.")]
    public Task OwnerSale_FromChromeThroughAngularAndSql() => VerifySaleAsync(4);

    [Test]
    [Explicit("Requires the sibling Angular workspace and local Chrome.")]
    public Task EqualPortions_FromChromeThroughAngularAndSql() => VerifySaleAsync(5);

    private static async Task VerifySaleAsync(int size)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CurrentContext.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(2));
        var ct = timeout.Token;
        await using var factory = new CustomWebApplicationFactory();
        using var client = factory.CreateClient();
        var (id, lot, staff, token, _, harvest, owner, orchard) = await DeliveryLotsIntegrationTests.CreateTraceLotAsync(factory, client);
        var (reviewer, _, _, _, verifierId) = await client.CreateAndLoginUserAsync(factory, Roles.CooperativeRepresentative);
        async Task CheckProgressAsync(int count)
        {
            using var check = factory.Services.CreateScope();
            var fresh = check.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var rows = await fresh.Set<SeasonOperation>().AsNoTracking().Where(x => x.CropSeasonId == id)
                .OrderBy(x => x.Sequence).ToListAsync(ct);
            var recall = rows.Single(x => x.Kind == "recall");
            var received = rows.Where(x => x.Kind == "receive").Select(Input).ToList();
            Assert.That(received, Has.Count.EqualTo(count));
            Assert.That(received[0].Kilograms, Is.EqualTo(1m));
            Assert.That(rows.Any(x => x.Kind == "close"), Is.False);
            await TestContext.Out.WriteLineAsync($"SQL season={id} receipts={count} kg={received.Sum(x => x.Kilograms)} close=0");
            using var api = factory.CreateClient();
            async Task CheckAsync(string actor, OperationInput input, int expected)
            {
                api.DefaultRequestHeaders.Authorization = new("Bearer", actor);
                using var response = await api.PostAsJsonAsync($"/api/crop-seasons/{id}/operations", input, ct);
                await TestContext.Out.WriteLineAsync($"API POST {input.Kind} {input.RequestId} node={input.DestinationId} kg={input.Kilograms} HTTP {(int)response.StatusCode}");
                Assert.That((int)response.StatusCode, Is.EqualTo(expected));
            }
            if (count == 1)
            {
                var one = received[0];
                await CheckAsync(staff, one with { RequestId = Guid.NewGuid(), Kilograms = 10, DestinationId = null }, 409);
                await CheckAsync(staff, one, 200);
                await CheckAsync(staff, one with { DestinationId = lot }, 409);
            }
            else
            {
                Assert.That(received.Sum(x => x.Kilograms), Is.EqualTo(size));
                await CheckAsync(reviewer, new OperationInput(Guid.NewGuid(), "close", "Early", recall.RequestId), 409);
            }
        }
        await RunAsync(client, id, TimeProvider.System.GetVietnamToday(), token, staff, reviewer, verifierId, orchard, lot, harvest,
            null, ct, size, CheckProgressAsync);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var recorded = await db.Set<SeasonOperation>().AsNoTracking().Where(row => row.CropSeasonId == id)
            .OrderBy(row => row.Sequence).ToListAsync(ct);
        Assert.That(recorded.Select(row => row.Kind), Is.EqualTo((string[])["sale", "audit", "inspect", "finding", "correct", "verify",
            "alert", "investigate", "release", "register", "authorize", "criterion", "evidence", "publish",
            "certificate", "assess", "suspend", "move", "recall", "contact", "receive", "receive", "receive", "close"]));
        var move = recorded.Single(x => x.Kind == "move");
        var parent = recorded.Single(x => x.Kind == "recall");
        var contact = recorded.Single(x => x.Kind == "contact");
        var close = recorded.Single(x => x.Kind == "close");
        Assert.That(move.RequestId, Is.Not.EqualTo(lot));
        Assert.That(Input(parent).AssignedVerifierId, Is.EqualTo(verifierId));
        Assert.That(parent.RecordedBy, Is.Not.EqualTo(verifierId));
        Assert.That(contact.RecordedBy, Is.EqualTo(parent.RecordedBy));
        Assert.That(Input(contact).SubjectId, Is.EqualTo(lot));
        Assert.That(Input(contact).ParentId, Is.EqualTo(parent.RequestId));
        Assert.That(close.RecordedBy, Is.EqualTo(verifierId));
        Assert.That(Input(close).ParentId, Is.EqualTo(parent.RequestId));
        var receipts = recorded.Where(x => x.Kind == "receive").ToList();
        Assert.That(receipts.All(x => x.RecordedBy == parent.RecordedBy && Input(x).ParentId == parent.RequestId &&
            Input(x).SubjectId == lot), Is.True);
        Assert.That(receipts.Select(x => Input(x).DestinationId), Is.EqualTo((Guid[])[move.RequestId, move.RequestId, lot]));
        Assert.That(receipts.Select(x => Input(x).Kilograms), Is.EqualTo((decimal[])[1, size - 1, 10 - size]));
        foreach (var row in receipts)
        {
            await TestContext.Out.WriteLineAsync($"SQL recall={parent.RequestId} delivery={lot} node={Input(row).DestinationId} kg={Input(row).Kilograms}");
        }
        static OperationInput Input(SeasonOperation row) => JsonSerializer.Deserialize<OperationInput>(row.Payload)!;
        var sale = await db.Set<RevenueTransaction>().SingleAsync(t => t.CropSeasonId == id, ct);
        Assert.That(sale.Amount, Is.EqualTo(72000m));
        Assert.That(await db.Set<SeasonOperation>().CountAsync(row => row.CropSeasonId == id &&
            row.Kind == "sale" && row.RecordedBy == owner, ct), Is.EqualTo(1));
        Assert.That(await db.CropSeasons.Where(s => s.Id == id).Select(s => s.Status).SingleAsync(ct),
            Is.EqualTo(HQSCare.Domain.Enums.CropSeasonStatus.Closed));
    }

    [Test]
    [Explicit("Requires the sibling Angular workspace and local Chrome.")]
    public async Task StaleMixedTransfer_RefreshesBothBranchesFromSql()
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        await using var factory = new CustomWebApplicationFactory();
        using var client = factory.CreateClient();
        var a = await DeliveryLotsIntegrationTests.CreateTraceLotAsync(factory, client);
        var b = await DeliveryLotsIntegrationTests.CreateTraceLotAsync(factory, client);
        client.DefaultRequestHeaders.Authorization = new("Bearer", a.Staff);
        var path = $"/api/crop-seasons/{a.Season}/operations";
        var first = new OperationInput(Guid.NewGuid(), "move", "Mixed batch", SubjectId: a.Lot, Kilograms: 4);
        using var split = await client.PostAsJsonAsync(path, first, ct);
        split.EnsureSuccessStatusCode();
        using var merge = await client.PostAsJsonAsync(path, first with
        {
            RequestId = Guid.NewGuid(), SubjectId = b.Lot, Kilograms = 3, DestinationId = first.RequestId
        }, ct);
        merge.EnsureSuccessStatusCode();
        async Task RecordLateApplicationAsync()
        {
            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var season = await db.CropSeasons.SingleAsync(s => s.Id == a.Season, ct);
            await PhiHarvestTestData.SeedApplicationAsync(db, season, a.OwnerId, a.StaffId, a.Harvest.AddDays(-2), 7);
        }
        await RunAsync(client, a.Season, a.Harvest.AddDays(1), a.Owner, a.Staff, null, b.StaffId,
            a.Orchard, first.RequestId, a.Harvest, RecordLateApplicationAsync, ct);
        using var verification = factory.Services.CreateScope();
        var fresh = verification.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await fresh.Set<SeasonOperation>().CountAsync(e => e.CropSeasonId == a.Season && e.Kind == "move", ct), Is.EqualTo(2));
        var current = await client.GetFromJsonAsync<SeasonWorkspace>(path, ct);
        var mixed = current!.Trace.Single(n => n.Id == first.RequestId);
        Assert.That(mixed.AvailableKg, Is.EqualTo(7m));
        Assert.That(mixed.PhiStatus, Is.EqualTo(HQSCare.Domain.Enums.PhiAssessmentStatus.Violation));
        // Repeat with a selected split, its sibling and a third independent source.
        await VerifyMultiLevelTransferAsync(factory, ct);
    }

    private static async Task VerifyMultiLevelTransferAsync(CustomWebApplicationFactory factory, CancellationToken ct)
    {
        using var client = factory.CreateClient();
        var a = await DeliveryLotsIntegrationTests.CreateTraceLotAsync(factory, client);
        var b = await DeliveryLotsIntegrationTests.CreateTraceLotAsync(factory, client);
        var other = await DeliveryLotsIntegrationTests.CreateTraceLotAsync(factory, client);
        client.DefaultRequestHeaders.Authorization = new("Bearer", a.Staff);
        var path = $"/api/crop-seasons/{a.Season}/operations";
        async Task<Guid> MoveAsync(Guid source, decimal amount, Guid? destination = null, Guid? portion = null)
        {
            var move = new OperationInput(Guid.NewGuid(), "move", "Multiple levels", SubjectId: source,
                DestinationId: destination, Kilograms: amount, SourceId: portion);
            using var result = await client.PostAsJsonAsync(path, move, ct);
            result.EnsureSuccessStatusCode();
            return move.RequestId;
        }
        var blend = await MoveAsync(a.Lot, 4);
        await MoveAsync(b.Lot, 3, blend);
        var d = await MoveAsync(blend, 4, portion: a.Lot);
        var e = await MoveAsync(blend, 3, portion: b.Lot);
        var f = await MoveAsync(d, 4);
        await MoveAsync(other.Lot, 3, f);
        async Task RecordAsync()
        {
            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var season = await db.CropSeasons.SingleAsync(s => s.Id == a.Season, ct);
            await PhiHarvestTestData.SeedApplicationAsync(db, season, a.OwnerId, a.StaffId, a.Harvest.AddDays(-2), 7);
        }
        await RunAsync(client, a.Season, a.Harvest.AddDays(1), a.Owner, a.Staff, null, b.StaffId,
            a.Orchard, f, a.Harvest, RecordAsync, ct);
        factory.PublicationInterceptor.Reset();
        var timer = Stopwatch.StartNew();
        var board = await client.GetFromJsonAsync<SeasonWorkspace>(path, ct);
        await TestContext.Out.WriteLineAsync($"Multilevel GET ms={timer.ElapsedMilliseconds} commands={factory.PublicationInterceptor.ExecutedCommands.Count}");
        foreach (var node in new[] { blend, d, e, f })
        {
            Assert.That(board!.Trace.Single(n => n.Id == node).PhiStatus, Is.EqualTo(HQSCare.Domain.Enums.PhiAssessmentStatus.Violation));
        }
        var final = board!.Trace.Single(n => n.Id == f);
        Assert.That(final.Sources, Is.EquivalentTo((Guid[])[a.Lot, b.Lot, other.Lot]));
        Assert.That(final.AvailableKg, Is.EqualTo(7m));
        var denied = new OperationInput(Guid.NewGuid(), "move", "Direct request", SubjectId: f, Kilograms: 7);
        factory.PublicationInterceptor.Reset();
        timer.Restart();
        using var refusal = await client.PostAsJsonAsync(path, denied, ct);
        await TestContext.Out.WriteLineAsync($"Multilevel POST ms={timer.ElapsedMilliseconds} commands={factory.PublicationInterceptor.ExecutedCommands.Count}");
        Assert.That(refusal.StatusCode, Is.EqualTo(System.Net.HttpStatusCode.Conflict));
        using var verification = factory.Services.CreateScope();
        var fresh = verification.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await fresh.Set<SeasonOperation>().CountAsync(x => x.CropSeasonId == a.Season && x.Kind == "move", ct), Is.EqualTo(6));
        using var clean = await client.PostAsJsonAsync($"/api/crop-seasons/{other.Season}/operations",
            denied with { RequestId = Guid.NewGuid(), SubjectId = other.Lot }, ct);
        clean.EnsureSuccessStatusCode();
    }

    internal static async Task RunAsync(HttpClient client, Guid id, DateOnly day, string token, string staff,
        string? reviewer, Guid verifierId, Guid orchard, Guid lot, DateOnly harvest, CancellationToken ct) =>
        await RunAsync(client, id, day, token, staff, reviewer, verifierId, orchard, lot, harvest, null, ct);

    private static async Task RunAsync(HttpClient client, Guid id, DateOnly day, string token, string staff,
        string? reviewer, Guid verifierId, Guid orchard, Guid lot, DateOnly harvest, Func<Task>? lateApplication, CancellationToken ct,
        int size = 4, Func<int, Task>? checkProgress = null)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromMinutes(2));
        ct = limit.Token;
        var path = $"/api/crop-seasons/{id}";
        var start = new ProcessStartInfo("node")
        {
            WorkingDirectory = Path.GetFullPath("../../../../../../code_fe", AppContext.BaseDirectory),
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        start.ArgumentList.Add("scripts/season-operations-browser.mjs");
        start.ArgumentList.Add(id.ToString());
        start.ArgumentList.Add(day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
        start.ArgumentList.Add(verifierId.ToString());
        start.ArgumentList.Add(orchard.ToString());
        start.ArgumentList.Add(lot.ToString());
        start.ArgumentList.Add(harvest.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
        start.ArgumentList.Add(lateApplication is not null ? "mixed" : reviewer is null ? "transfer" : size == 5 ? "equal" : "operations");
        using var browser = Process.Start(start)!;
        try
        {
            var accepted = 0;
            var calls = new List<string>();
            while (await browser.StandardOutput.ReadLineAsync(ct) is { } line)
            {
                using var message = JsonDocument.Parse(line);
                var method = message.RootElement.GetProperty("method").GetString()!;
                var identity = message.RootElement.GetProperty("fixture").GetString() switch
                {
                    "owner" => token,
                    "staff" => staff,
                    "reviewer" when reviewer is not null => reviewer,
                    _ => throw new InvalidOperationException()
                };
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", identity);
                var suffix = message.RootElement.GetProperty("endpoint").GetString() switch
                {
                    "operations" => "/operations",
                    "detail" when identity == token && method == "GET" => "",
                    "close" when identity == token && method == "POST" => "/close",
                    _ => throw new InvalidOperationException()
                };
                calls.Add(method);
                using var request = new HttpRequestMessage(method == "GET" ? HttpMethod.Get : HttpMethod.Post, path + suffix);
                if (method == "POST")
                {
                    request.Content = new StringContent(message.RootElement.GetProperty("body").GetString()!, Encoding.UTF8, "application/json");
                }
                var stale = method == "POST" && lateApplication is not null;
                if (stale)
                {
                    await lateApplication!();
                }
                var duplicate = method == "POST" && message.RootElement.GetProperty("body").GetString()!
                    .Contains("Duplicate attempt", StringComparison.Ordinal);
                using var result = await client.SendAsync(request, ct);
                var input = method == "POST" && suffix == "/operations"
                    ? JsonSerializer.Deserialize<OperationInput>(message.RootElement.GetProperty("body").GetString()!, JsonSerializerOptions.Web)
                    : null;
                var excess = input is { Kind: "receive", Reference: "Excess receipt" };
                await TestContext.Out.WriteLineAsync($"Chrome {method} {suffix} {input?.Kind} {input?.RequestId} HTTP {(int)result.StatusCode}");
                if (stale || duplicate || excess)
                {
                    Assert.That(result.StatusCode, Is.EqualTo(System.Net.HttpStatusCode.Conflict));
                }
                else
                {
                    Assert.That(result.IsSuccessStatusCode, Is.True, $"Browser request {calls.Count} returned {result.StatusCode}");
                }
                if (input?.Kind == "receive" && checkProgress is not null)
                {
                    if (!excess)
                    {
                        accepted++;
                    }
                    if (excess || accepted == 2)
                    {
                        await checkProgress(accepted);
                    }
                }
                var reply = JsonSerializer.Serialize(new { status = (int)result.StatusCode, body = await result.Content.ReadAsStringAsync(ct) });
                await browser.StandardInput.WriteLineAsync(reply.AsMemory(), ct);
            }
            await browser.WaitForExitAsync(ct);
            await TestContext.Out.WriteLineAsync($"Chrome POST count={calls.Count(x => x == "POST")}");
            Assert.That(browser.ExitCode, Is.Zero);
            Assert.That(calls.Take(3), Is.EqualTo((string[])["GET", "POST", "GET"]));
        }
        finally
        {
            if (!browser.HasExited)
            {
                browser.Kill(entireProcessTree: true);
            }
        }
    }
}
