using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Features.Operations.Contracts;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
[NonParallelizable]
public sealed class RecallPartsIntegrationTests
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
        await TestContext.Out.WriteLineAsync($"{s.Season} {op.Kind} {op.RequestId} {op.SubjectId} {op.DestinationId} {op.Kilograms} HTTP {(int)response.StatusCode}");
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

    [Test]
    public async Task OneDelivery_TwoBranches_RequiresAllocationButOnlyOneRecipient()
    {
        var a = await SeedAsync();
        var reviewer = await SeedAsync();
        var left = Move(a.Lot, 4);
        var right = Move(a.Lot, 6);
        await PostAsync(a, left);
        await PostAsync(a, right);
        var recall = new OperationInput(Guid.NewGuid(), "recall", "Split", SubjectId: a.Lot, AssignedVerifierId: reviewer.Actor);
        await PostAsync(a, recall);
        var contact = new OperationInput(Guid.NewGuid(), "contact", "Recipient X", recall.RequestId, a.Lot);
        await PostAsync(a, contact with { SubjectId = left.RequestId }, 409);
        await PostAsync(a, contact);
        var receipt = new OperationInput(Guid.NewGuid(), "receive", "Return", recall.RequestId, a.Lot, Kilograms: 10);
        await PostAsync(a, receipt, 409);
        await PostAsync(a, receipt with { DestinationId = left.RequestId, Kilograms = 5 }, 409);
        await PostAsync(a, receipt with { DestinationId = left.RequestId, Kilograms = 4 });
        var close = new OperationInput(Guid.NewGuid(), "close", "Evidence", recall.RequestId);
        var verify = a with { Staff = reviewer.Staff };
        await PostAsync(verify, close, 409);
        await PostAsync(a, receipt with { RequestId = Guid.NewGuid(), DestinationId = right.RequestId, Kilograms = 6 });
        await PostAsync(verify, close);
        await PostAsync(a, Move(right.RequestId, 1), 409);
    }

    [Test]
    public async Task IndependentDeliveries_CannotOffsetOrCloseForAnotherRecipient()
    {
        var a = await SeedAsync();
        var b = await SeedAsync();
        var reviewer = await SeedAsync();
        var merge = Move(a.Lot, 4);
        await PostAsync(a, merge);
        await PostAsync(a, Move(b.Lot, 6, merge.RequestId));
        var recall = new OperationInput(Guid.NewGuid(), "recall", "Mixed", SubjectId: merge.RequestId, AssignedVerifierId: reviewer.Actor);
        await PostAsync(a, recall);
        await PostAsync(a, recall with { RequestId = Guid.NewGuid(), SubjectId = a.Lot }, 409);
        var contact = new OperationInput(Guid.NewGuid(), "contact", "Recipient A", recall.RequestId, a.Lot);
        await PostAsync(b with { Staff = a.Staff }, contact, 409);
        await PostAsync(a, contact with { ParentId = Guid.NewGuid() }, 409);
        await PostAsync(a, contact);
        var first = new OperationInput(Guid.NewGuid(), "receive", "R1", recall.RequestId, a.Lot, Kilograms: 1);
        await PostAsync(a, first with { Kilograms = 10 }, 409);
        var outcome = await PostAsync(a, first);
        Assert.That(await PostAsync(a, first), Is.EqualTo(outcome));
        await PostAsync(a, first with { Kilograms = 2 }, 409);
        var next = first with { RequestId = Guid.NewGuid(), Reference = "R2", Kilograms = 3 };
        await PostAsync(a, next with { Kilograms = 4 }, 409);
        await PostAsync(a, next);
        var close = new OperationInput(Guid.NewGuid(), "close", "Evidence", recall.RequestId);
        var verify = a with { Staff = reviewer.Staff };
        await PostAsync(verify, close, 409);
        await PostAsync(a, contact with { RequestId = Guid.NewGuid(), SubjectId = b.Lot, Reference = "Recipient B" });
        var last = next with { RequestId = Guid.NewGuid(), SubjectId = b.Lot, Kilograms = 6, Reference = "R3" };
        var interceptor = _factory.PublicationInterceptor;
        interceptor.Reset();
        interceptor.OnTransactionCommittingAsync = _ => interceptor.ExecutedCommands.Any(cmd =>
            cmd.Contains("INSERT INTO [SeasonOperations]", StringComparison.OrdinalIgnoreCase))
                ? throw new InvalidOperationException("Injected before commit") : Task.CompletedTask;
        try
        {
            await PostAsync(a, last, 500);
        }
        finally
        {
            interceptor.Reset();
        }
        Assert.That((await BoardAsync(a)).History.Any(row => row.Id == last.RequestId), Is.False);
        await PostAsync(a, last);
        await PostAsync(a, close, 409);
        await PostAsync(a with { Staff = b.Staff }, close, 409);
        await PostAsync(verify, close);
        await PostAsync(a, Move(merge.RequestId, 1), 409);
        await PostAsync(a, Move(a.Lot, 1));
        var history = (await BoardAsync(a)).History.Where(row => row.ParentId == recall.RequestId).ToList();
        Assert.That(history.Count(row => row.Kind == "receive"), Is.EqualTo(3));
        Assert.That(history.Count(row => row.Kind == "contact"), Is.EqualTo(2));
        Assert.That(history.Count(row => row.Kind == "close"), Is.EqualTo(1));
    }
}
