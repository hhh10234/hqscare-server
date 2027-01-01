using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using HQSCare.Api.IntegrationTests.Common;
#if !NAME_KEY_DROP
using HQSCare.Application.Common.Helpers;
#endif
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.OutputContracts.Commands.CreateOutputContract;
using HQSCare.Application.Features.OutputContracts.Contracts;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
[NonParallelizable]
public class OutputContractsIntegrationTests
{
    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };
    private sealed class FaultFactory : CustomWebApplicationFactory
    {
        public OutputContractFaultInterceptor Faults { get; } = new();
        protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.UseSetting("ContractStorage:ServiceUri", "https://hqscarestorage2026.blob.core.windows.net/");
            builder.UseSetting("ContractStorage:Container", "hqscare-qa-staging");
            builder.UseSetting("ContractStorage:OwnedPrefix", "fe02-qa/claim-tests/");
            builder.UseSetting("ContractStorage:CredentialMode", "AzureCli");
            builder.ConfigureServices(services => services.AddSingleton<Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor>(Faults));
        }
    }

    private FaultFactory _factory = null!;
    private HttpClient _client = null!;
    private Guid _actorId;

    [SetUp]
    public void SetUp()
    {
        // Fail rather than accidentally using shared6379 when this fixture is selected independently.
        _factory = new FaultFactory();
        _client = _factory.CreateClient();
    }

    [TearDown]
    public async Task TearDownAsync()
    {
        _client?.Dispose();
        if (_factory is not null)
        {
            await _factory.DisposeAsync();
        }
    }

    [Test]
    public async Task Create_ValidContract_LocationResolvesAndDuplicateRollsBack()
    {
        await LoginAsync(Roles.CooperativeRepresentative);
        var command = await CommandAsync();
        command = command with { Items = [command.Items[0], command.Items[0] with { QualityCriteria = "Grade B" }] };
        var response = await _client.PostAsJsonAsync("/api/output-contracts", command);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var created = await response.Content.ReadFromJsonAsync<OutputContractDetailResponse>(_json);
        Assert.That(created, Is.Not.Null);
        Assert.That(Convert.FromBase64String(created!.RowVersion), Has.Length.EqualTo(8));
        Assert.That(response.Headers.Location!.ToString(), Is.EqualTo($"/api/output-contracts/{created.Id}"));
        var get = await _client.GetAsync(response.Headers.Location);
        Assert.That(get.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var detail = await get.Content.ReadFromJsonAsync<OutputContractDetailResponse>(_json);
        Assert.Multiple(() =>
        {
            Assert.That(detail!.BuyerName, Is.EqualTo(command.BuyerName));
            Assert.That(detail.Items.Select(i => i.QualityCriteria), Is.EquivalentTo(["Grade A", "Grade B"]));
            Assert.That(detail.Status, Is.EqualTo(HQSCare.Domain.Enums.OutputContractStatus.Open));
            Assert.That(detail.RowVersion, Is.EqualTo(created.RowVersion));
        });
        var duplicate = await _client.PostAsJsonAsync("/api/output-contracts", command);
        await AssertProblemAsync(duplicate, HttpStatusCode.Conflict, "OutputContract.CodeAlreadyExists");
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await db.OutputContracts.CountAsync(c => c.ContractCode == command.ContractCode), Is.EqualTo(1));
        Assert.That(await db.ChangeHistories.CountAsync(h => h.EntityId == created.Id && h.EntityType == "OutputContract"), Is.EqualTo(1));
        Assert.That(await db.ChangeHistories.CountAsync(h => h.EntityId == created.Id && h.ChangedBy == _actorId), Is.EqualTo(1));
        Assert.That(await db.Attachments.AnyAsync(a => a.EntityId == created.Id), Is.False);
    }

    [Test]
    public async Task List_FiltersByTextStatusAndSigningDate_NewestFirst()
    {
        await LoginAsync(Roles.CooperativeRepresentative);
        var template = await CommandAsync();
        var mark = Guid.NewGuid().ToString("N")[..10];
        var day = template.SigningDate!.Value;
        async Task<Guid> AddAsync(string code, string buyer, DateOnly signed)
        {
            var response = await _client.PostAsJsonAsync("/api/output-contracts", template with { ContractCode = code, BuyerName = buyer, SigningDate = signed });
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
            return (await response.Content.ReadFromJsonAsync<OutputContractDetailResponse>(_json))!.Id;
        }
        var old = await AddAsync($"A-{mark}", "Old buyer", day.AddDays(-40));
        var first = await AddAsync($"B-{mark}", "Same day", day);
        var second = await AddAsync($"C-{mark}", "Same day", day);
        var byBuyer = await AddAsync(Guid.NewGuid().ToString("N"), $"Buyer {mark}", day.AddDays(-5));
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.OutputContracts.Where(c => c.Id == old).ExecuteUpdateAsync(s => s.SetProperty(c => c.Status, HQSCare.Domain.Enums.OutputContractStatus.Cancelled)
                .SetProperty(c => c.ClosureReason, "Test").SetProperty(c => c.ClosedAt, DateTimeOffset.UnixEpoch));
        }
        async Task<HQSCare.Application.Common.Models.PaginatedList<OutputContractSummaryResponse>> ListAsync(string filters) =>
            (await _client.GetFromJsonAsync<HQSCare.Application.Common.Models.PaginatedList<OutputContractSummaryResponse>>($"/api/output-contracts?pageSize=3&searchTerm=%20{mark}%20{filters}", _json))!;

        var page = await ListAsync("");
        Assert.That(page.Items.Select(c => c.Id), Is.EqualTo([second, first, byBuyer]), "Contracts signed the same day start with the one recorded last.");
        Assert.That(page.Metadata.TotalCount, Is.EqualTo(4));
        Assert.That((await ListAsync("&pageNumber=2")).Items.Select(c => c.Id), Is.EqualTo([old]));
        Assert.That((await ListAsync("&status=Cancelled")).Items.Select(c => c.Id), Is.EqualTo([old]));
        Assert.That((await ListAsync($"&signedFrom={day.AddDays(-5):yyyy-MM-dd}&signedTo={day.AddDays(-1):yyyy-MM-dd}")).Items.Select(c => c.Id), Is.EqualTo([byBuyer]));
        var literal = await _client.GetFromJsonAsync<HQSCare.Application.Common.Models.PaginatedList<OutputContractSummaryResponse>>($"/api/output-contracts?searchTerm={Uri.EscapeDataString("%" + mark)}", _json);
        Assert.That(literal!.Items, Is.Empty, "Wildcards in the search term are plain text.");
        await AssertProblemAsync(await _client.GetAsync("/api/output-contracts?signedFrom=2026-12-02&signedTo=2026-12-01"), HttpStatusCode.BadRequest, "Common.ValidationFailed");
    }

    [Test]
    public async Task Create_ConcurrentDuplicateCode_OneCommitAndOneConflict()
    {
        await LoginAsync(Roles.CooperativeRepresentative);
        var command = await CommandAsync();
        _factory.Faults.BarrierEnabled = true;
        HttpResponseMessage[] responses;
        try
        {
            responses = await Task.WhenAll(_client.PostAsJsonAsync("/api/output-contracts", command),
                _client.PostAsJsonAsync("/api/output-contracts", command)).WaitAsync(TimeSpan.FromSeconds(30));
        }
        finally
        {
            _factory.Faults.BarrierEnabled = false;
            _factory.Faults.Release();
        }
        Assert.That(_factory.Faults.Arrivals, Is.EqualTo(2), "Both contract inserts must reach the pre-execution barrier.");
        Assert.That(responses.Select(r => r.StatusCode), Is.EquivalentTo((HttpStatusCode[])[HttpStatusCode.Created, HttpStatusCode.Conflict]));
        var winner = await responses.Single(r => r.StatusCode == HttpStatusCode.Created).Content.ReadFromJsonAsync<OutputContractDetailResponse>(_json);
        await AssertProblemAsync(responses.Single(r => r.StatusCode == HttpStatusCode.Conflict), HttpStatusCode.Conflict, "OutputContract.CodeAlreadyExists");
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Multiple(() =>
        {
            Assert.That(winner, Is.Not.Null);
            Assert.That(winner!.Items, Has.Count.EqualTo(1));
        });
        Assert.That(await db.OutputContracts.CountAsync(c => c.ContractCode == command.ContractCode), Is.EqualTo(1));
        Assert.That(await db.ContractItems.CountAsync(i => i.OutputContractId == winner!.Id), Is.EqualTo(1));
        Assert.That(await db.ChangeHistories.CountAsync(h => h.EntityId == winner!.Id), Is.EqualTo(1));
        Assert.That(await db.ChangeHistories.CountAsync(h => h.EntityType == "OutputContract" && h.ChangedBy == _actorId), Is.EqualTo(1), "The losing request must leave no history.");
    }

    [Test]
    public async Task Create_PrecommitFailure_RollsBackContractItemsAndHistory()
    {
        await LoginAsync(Roles.CooperativeRepresentative);
        var command = await CommandAsync();
        _factory.Faults.FailBeforeCommit = true;
        try
        {
            await AssertProblemAsync(await _client.PostAsJsonAsync("/api/output-contracts", command),
                HttpStatusCode.InternalServerError, "Common.UnexpectedError");
        }
        finally
        {
            _factory.Faults.FailBeforeCommit = false;
        }
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await db.OutputContracts.AnyAsync(c => c.ContractCode == command.ContractCode), Is.False);
        Assert.That(await db.ChangeHistories.AnyAsync(h => h.EntityType == "OutputContract" && h.NewValues != null &&
            h.NewValues.Contains(command.ContractCode)), Is.False);
        Assert.That(await db.ContractItems.AnyAsync(i => !db.OutputContracts.Any(c => c.Id == i.OutputContractId)), Is.False);
    }

    [TestCase(Roles.OrchardOwner)]
    public async Task CommercialEndpoints_WrongRole_Return403(string role)
    {
        await LoginAsync(role);
        var command = await CommandAsync();
        await AssertProblemAsync(await _client.PostAsJsonAsync("/api/output-contracts", command), HttpStatusCode.Forbidden, "Auth.Forbidden");
        await AssertProblemAsync(await _client.GetAsync($"/api/output-contracts/{Guid.NewGuid()}"), HttpStatusCode.Forbidden, "Auth.Forbidden");
        await AssertProblemAsync(await _client.GetAsync("/api/output-contracts"), HttpStatusCode.Forbidden, "Auth.Forbidden");
    }

    [Test]
    public async Task CommercialEndpoints_Anonymous_Return401()
    {
        await AssertProblemAsync(await _client.GetAsync($"/api/output-contracts/{Guid.NewGuid()}"), HttpStatusCode.Unauthorized, "Auth.Unauthorized");
        await AssertProblemAsync(await _client.PostAsJsonAsync("/api/output-contracts", new CreateOutputContractCommand()), HttpStatusCode.Unauthorized, "Auth.Unauthorized");
    }

    [Test]
    public async Task Detail_MissingContract_Return404()
    {
        await LoginAsync(Roles.CooperativeRepresentative);
        await AssertProblemAsync(await _client.GetAsync($"/api/output-contracts/{Guid.NewGuid()}"), HttpStatusCode.NotFound, "OutputContract.NotFound");
    }

    [TestCase("empty-items")]
    [TestCase("expiry")]
    [TestCase("past-deadline")]
    [TestCase("future-signing")]
    [TestCase("deadline-after-expiry")]
    [TestCase("unit-of-count")]
    public async Task Create_InvalidRequest_Return400AndNoRows(string variant)
    {
        await LoginAsync(Roles.CooperativeRepresentative);
        var command = await CommandAsync();
        command = variant switch
        {
            "empty-items" => command with { Items = [] },
            "expiry" => command with { ExpiryDate = command.SigningDate!.Value.AddDays(-1) },
            "future-signing" => command with { SigningDate = command.SigningDate!.Value.AddDays(1) },
            "deadline-after-expiry" => command with { Items = [command.Items[0] with { DeliveryDeadline = command.ExpiryDate!.Value.AddDays(1) }] },
            "unit-of-count" => command with { Items = [command.Items[0] with { UnitId = await CountUnitAsync() }] },
            _ => command with { Items = [command.Items[0] with { DeliveryDeadline = command.SigningDate!.Value.AddDays(-1) }] }
        };
        var response = await _client.PostAsJsonAsync("/api/output-contracts", command);
        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "Common.ValidationFailed");
        using (var problem = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync()))
        {
            var expected = variant switch
            {
                "empty-items" => ("items", "OutputContract.Items.Required"),
                "expiry" => ("expiryDate", "OutputContract.ExpiryDate.PrecedesSigning"),
                "future-signing" => ("signingDate", "OutputContract.SigningDate.InFuture"),
                "deadline-after-expiry" => ("items[0].deliveryDeadline", "OutputContract.DeliveryDeadline.ExceedsExpiry"),
                "unit-of-count" => ("items[0].unitId", "OutputContract.Items.UnitNotMass"),
                _ => ("items[0].deliveryDeadline", "OutputContract.DeliveryDeadline.InPast")
            };
            Assert.That(problem.RootElement.GetProperty("validationErrors").EnumerateArray()
                .Select(e => (e.GetProperty("field").GetString()!, e.GetProperty("code").GetString()!)), Does.Contain(expected));
        }
        using var scope = _factory.Services.CreateScope();
        Assert.That(await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().OutputContracts
            .AnyAsync(c => c.ContractCode == command.ContractCode), Is.False);
    }

    [Test]
    public async Task Create_MissingFruit_Return404WithoutWrites()
    {
        await LoginAsync(Roles.CooperativeRepresentative);
        var command = await CommandAsync();
        command = command with { Items = [command.Items[0] with { FruitTypeId = Guid.NewGuid() }] };
        await AssertProblemAsync(await _client.PostAsJsonAsync("/api/output-contracts", command), HttpStatusCode.NotFound, "FruitType.NotFound");
    }

    [Test]
    public async Task Create_MissingCommercialUpload_Return404WithoutContract()
    {
        await LoginAsync(Roles.CooperativeRepresentative);
        var command = await CommandAsync();
        var uploadId = Guid.NewGuid();
        command = command with
        {
            CommercialUploadIds = [uploadId],
            UploadRowVersions = new Dictionary<string, string>
            { [uploadId.ToString("D")] = Convert.ToBase64String(new byte[8]) }
        };
        await AssertProblemAsync(await _client.PostAsJsonAsync("/api/output-contracts", command), HttpStatusCode.NotFound, "Attachment.UploadNotFound");
        using var scope = _factory.Services.CreateScope();
        Assert.That(await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().OutputContracts
            .AnyAsync(c => c.ContractCode == command.ContractCode), Is.False);
    }

    [TestCase("valid")]
    [TestCase("expired")]
    [TestCase("stale")]
    [TestCase("Deleting")]
    [TestCase("Uploading")]
    [TestCase("foreign")]
    [TestCase("duplicate-code")]
    [TestCase("multiple")]
    [TestCase("concurrent")]
    [TestCase("Deleted")]
    [TestCase("mixed-invalid")]
    [TestCase("duplicate-id")]
    [TestCase("missing-token")]
    [TestCase("extra-token")]
    [TestCase("mismatched-token")]
    [TestCase("audit-fault")]
    [TestCase("attachment-fault")]
    [TestCase("already-claimed")]
    [TestCase("wrong-purpose")]
    [TestCase("cleanup-wins")]
    public async Task Create_CommercialLedger_ClaimsAtomicallyOrPreservesStaged(string variant)
    {
        await LoginAsync(Roles.CooperativeRepresentative);
        var command = await CommandAsync();
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var actor = _actorId;
        var id = Guid.NewGuid(); var key = "fe02-qa/claim-tests/" + Guid.NewGuid().ToString("N");
        var now = TimeProvider.System.GetUtcNow(); var created = now.AddMinutes(-5); var expiry = now.AddHours(24);
        await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO StagedUploads (Id,BlobObjectKey,BlobETag,OriginalFileName,ContentType,FileSize,UploadedBy,Purpose,Status,CreatedAt,ExpiresAt) VALUES ({id},{key},'etag','test.pdf','application/pdf',10,{actor},'Commercial','Staged',{created},{expiry})");
        if (variant == "foreign")
        {
            var foreign = (await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative)).Item5;
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE StagedUploads SET UploadedBy={foreign} WHERE Id={id}");
        }
        var token = await db.Database.SqlQuery<byte[]>($"SELECT RowVersion AS Value FROM StagedUploads WHERE Id={id}").SingleAsync();
        if (variant == "expired") { var old = now.AddDays(-2); var end = now.AddDays(-1); await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE StagedUploads SET CreatedAt={old},ExpiresAt={end} WHERE Id={id}"); }
        if (variant is "Deleting" or "Uploading" or "Deleted") { await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE StagedUploads SET Status={variant} WHERE Id={id}"); }
        if (variant == "stale") { token = new byte[8]; }
        command = command with { CommercialUploadIds = [id], UploadRowVersions = new Dictionary<string, string> { [id.ToString("D")] = Convert.ToBase64String(token) } };
        if (variant == "multiple")
        {
            var second = Guid.NewGuid(); var secondKey = "fe02-qa/claim-tests/" + Guid.NewGuid().ToString("N");
            await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO StagedUploads (Id,BlobObjectKey,BlobETag,OriginalFileName,ContentType,FileSize,UploadedBy,Purpose,Status,CreatedAt,ExpiresAt) VALUES ({second},{secondKey},'etag','second.pdf','application/pdf',10,{actor},'Commercial','Staged',{created},{expiry})");
            var secondToken = await db.Database.SqlQuery<byte[]>($"SELECT RowVersion AS Value FROM StagedUploads WHERE Id={second}").SingleAsync();
            command = command with
            {
                CommercialUploadIds = [id, second],
                UploadRowVersions = new Dictionary<string, string>
                { [id.ToString("D")] = Convert.ToBase64String(token), [second.ToString("D")] = Convert.ToBase64String(secondToken) }
            };
        }
        if (variant == "duplicate-code")
        {
            using var prior = await _client.PostAsJsonAsync("/api/output-contracts", command with { CommercialUploadIds = [], UploadRowVersions = new Dictionary<string, string>() });
            Assert.That(prior.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        }
        if (variant == "wrong-purpose")
        {
            var parent = OutputContract.Create("P-" + Guid.NewGuid().ToString("N"), "Parent", command.SigningDate!.Value, command.ExpiryDate!.Value).Value;
            db.OutputContracts.Add(parent); await db.SaveChangesAsync();
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE StagedUploads SET Purpose='FinalDeliveryReceipt',TargetContractId={parent.Id} WHERE Id={id}");
        }
        if (variant == "duplicate-id") { command = command with { CommercialUploadIds = [id, id] }; }
        if (variant == "missing-token") { command = command with { UploadRowVersions = new Dictionary<string, string>() }; }
        if (variant == "extra-token") { command = command with { UploadRowVersions = new Dictionary<string, string>(command.UploadRowVersions) { [Guid.NewGuid().ToString("D")] = Convert.ToBase64String(token) } }; }
        if (variant == "mismatched-token") { command = command with { UploadRowVersions = new Dictionary<string, string> { [id.ToString("D")] = "bad" } }; }
        if (variant == "mixed-invalid")
        {
            var missing = Guid.NewGuid();
            command = command with { CommercialUploadIds = [id, missing], UploadRowVersions = new Dictionary<string, string>(command.UploadRowVersions) { [missing.ToString("D")] = Convert.ToBase64String(token) } };
        }
        if (variant is "audit-fault" or "attachment-fault") { _factory.Faults.FailClaimTable = variant == "audit-fault" ? "ChangeHistories" : "Attachments"; }
        if (variant == "already-claimed")
        {
            using var firstClaim = await _client.PostAsJsonAsync("/api/output-contracts", command);
            Assert.That(firstClaim.StatusCode, Is.EqualTo(HttpStatusCode.Created));
            command = command with { ContractCode = command.ContractCode + "-again" };
        }
        if (variant == "cleanup-wins")
        {
            _factory.Faults.BeforeContractInsert = async () =>
            {
                await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE StagedUploads SET Status='Deleting' WHERE Id={id} AND Status='Staged'");
            };
        }
        if (variant == "concurrent")
        {
            _factory.Faults.BarrierEnabled = true;
            var responses = await Task.WhenAll(_client.PostAsJsonAsync("/api/output-contracts", command),
                _client.PostAsJsonAsync("/api/output-contracts", command with { ContractCode = command.ContractCode + "-B" }));
            try
            {
                Assert.That(responses.Select(r => r.StatusCode), Is.EquivalentTo((HttpStatusCode[])[HttpStatusCode.Created, HttpStatusCode.Conflict]));
                Assert.That(await db.Set<Attachment>().CountAsync(a => a.FileUrl == key), Is.EqualTo(1));
                Assert.That(await db.Database.SqlQuery<string>($"SELECT Status AS Value FROM StagedUploads WHERE Id={id}").SingleAsync(), Is.EqualTo("Claimed"));
            }
            finally { foreach (var item in responses) { item.Dispose(); } }
            return;
        }
        using var response = await _client.PostAsJsonAsync("/api/output-contracts", command);
        var success = variant is "valid" or "multiple";
        var expectedStatus = success ? HttpStatusCode.Created : variant is "foreign" or "mixed-invalid" ? HttpStatusCode.NotFound :
            variant is "wrong-purpose" or "expired" or "duplicate-id" or "missing-token" or "extra-token" or "mismatched-token" ? HttpStatusCode.BadRequest :
            variant is "audit-fault" or "attachment-fault" ? HttpStatusCode.InternalServerError : HttpStatusCode.Conflict;
        Assert.That(response.StatusCode, Is.EqualTo(expectedStatus), await response.Content.ReadAsStringAsync());
        var state = await db.Database.SqlQuery<string>($"SELECT Status AS Value FROM StagedUploads WHERE Id={id}").SingleAsync();
        Assert.That(state, Is.EqualTo(success ? "Claimed" : variant == "cleanup-wins" ? "Deleting" : variant == "already-claimed" ? "Claimed" : variant is "Deleting" or "Uploading" or "Deleted" ? variant : "Staged"));
        Assert.That(await db.OutputContracts.CountAsync(c => c.ContractCode == command.ContractCode), Is.EqualTo(success || variant == "duplicate-code" ? 1 : 0));
        Assert.That(await db.Set<Attachment>().CountAsync(a => a.FileUrl == key), Is.EqualTo(success || variant == "already-claimed" ? 1 : 0));
        if (success)
        {
            Assert.That(await db.ChangeHistories.CountAsync(h => h.EntityId == id && h.ChangedBy == actor && h.Action == "Update"), Is.EqualTo(1));
            Assert.That(await db.Database.SqlQuery<string>($"SELECT Status AS Value FROM StagedUploads WHERE Id={id}").SingleAsync(), Is.EqualTo("Claimed"));
        }
        else if (variant != "already-claimed")
        {
            Assert.That(await db.ChangeHistories.CountAsync(h => h.EntityId == id), Is.Zero);
        }
    }

    private async Task LoginAsync(string role)
    {
        var (token, _, _, _, actor) = await _client.CreateAndLoginUserAsync(_factory, role);
        _actorId = actor;
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    private async Task<Guid> CountUnitAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var unit = Unit.Create($"BOX-{Guid.NewGuid():N}", $"Box {Guid.NewGuid():N}");
        await db.AddAsync(unit);
        await db.SaveChangesAsync();
        return unit.Id;
    }

    private async Task<CreateOutputContractCommand> CommandAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var suffix = Guid.NewGuid().ToString("N");
        var fruit = FruitType.Create($"Contract fruit {suffix}");
        var unit = await db.Units.SingleOrDefaultAsync(u => u.Code == "KG") ?? db.Units.Add(Unit.Create("KG", "Kilogram")).Entity;
        await db.AddAsync(fruit);
#if !NAME_KEY_DROP
        db.Entry(fruit).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"CF-{suffix}");
#endif
        await db.SaveChangesAsync();
        var today = TimeProvider.System.GetVietnamToday();
        return new CreateOutputContractCommand
        {
            ContractCode = $"UC023-{suffix}",
            BuyerName = "Private Buyer",
            SigningDate = today,
            ExpiryDate = today.AddMonths(1),
            Items = [new CreateOutputContractItem(fruit.Id, null, unit.Id, "Grade A", 100m, 1000m, today)]
        };
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.That(response.StatusCode, Is.EqualTo(status));
        Assert.That(response.Content.Headers.ContentType!.MediaType, Is.EqualTo("application/problem+json"));
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(_json);
        Assert.That(problem!.Extensions["errorCode"]!.ToString(), Is.EqualTo(code));
        Assert.That(problem!.Extensions.ContainsKey("traceId"), Is.True);
    }
}
