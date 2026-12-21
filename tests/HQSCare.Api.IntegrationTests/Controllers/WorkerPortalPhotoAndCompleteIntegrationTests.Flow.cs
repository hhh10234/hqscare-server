using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Features.WorkerPortal;
using HQSCare.Application.Features.WorkerPortal.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

public sealed partial class WorkerPortalPhotoAndCompleteIntegrationTests
{
    private bool _simulatePublicationFault;
    private int _injectedFaults;

    private sealed class ProjectionFault(IWorkerReworkProjection inner, Func<bool> fail) : IWorkerReworkProjection
    {
        public async Task<Result> PublishReworkAsync(CareTask task, DateTimeOffset now, CancellationToken ct)
        {
            var result = await inner.PublishReworkAsync(task, now, ct);
            if (result.IsSuccess && fail())
            {
                await TestContext.Out.WriteLineAsync("Fault after real history publication, before commit");
                return Result.Failure(WorkerPortalErrors.ProjectionUnavailable);
            }
            return result;
        }
    }

    private HttpClient AsActor(string token)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static async Task<JsonElement> ReadFlowAsync(HttpResponseMessage response, int status, string stage)
    {
        var body = await response.Content.ReadAsStringAsync();
        var json = JsonSerializer.Deserialize<JsonElement>(body);
        string? error = json.ValueKind == JsonValueKind.Object && json.TryGetProperty("errorCode", out var code) ? code.GetString() : null;
        Assert.That((int)response.StatusCode, Is.EqualTo(status), $"{stage} {error}");
        await TestContext.Out.WriteLineAsync($"{stage} {status} {error}");
        return json;
    }

    [Test]
    public async Task CareFlow_ConcurrentJoin_Rework_Recovery_Resubmit_Verify()
    {
        var (_, _, ownerToken, task, initial) = await SeedOpenTaskAsync(false);
        using var owner = AsActor(ownerToken);
        using var anon = _factory.CreateClient();
        var url = $"/api/care-tasks/{task}";
        var portal = $"/api/worker-portal/tasks/{task}";
        const string reason = "Repeat the north row and attach the new image";
        const string duplicate = "WorkerPortal.TaskAlreadyAssigned";
        static string Value(JsonElement item, string key) => item.GetProperty(key).GetString()!;
        static string Version(JsonElement item) => Value(item, "rowVersion");
        async Task<string> Invite(string rowVersion)
        {
            using var reply = await owner.PostAsJsonAsync(url + "/worker-invitation", new { rowVersion });
            Assert.That(reply.StatusCode, Is.AnyOf(HttpStatusCode.Created, HttpStatusCode.OK), "Issue invitation");
            var invitation = (await reply.Content.ReadFromJsonAsync<WorkerInvitationResponse>(TestJsonOptions.CaseInsensitive))!;
            Assert.That(invitation.InvitationActive, Is.True);
            return Uri.UnescapeDataString(invitation.InvitationUrl.Split("token=", 2)[1].Split('&')[0]);
        }
        async Task<HttpClient> Bootstrap(string invitationToken)
        {
            var result = await ReadFlowAsync(await anon.PostAsJsonAsync("/api/worker-portal/bootstrap", new { invitationToken }), 200, "bootstrap");
            return AsActor(Value(result,"accessToken"));
        }
        async Task CheckOwnerPhoto(Guid id, byte[] expected)
        {
            using var image = await owner.GetAsync($"{url}/photos/{id}");
            Assert.That((int)image.StatusCode, Is.EqualTo(200), "owner photo");
            var bytes = await image.Content.ReadAsByteArrayAsync();
            Assert.That(bytes.AsSpan().SequenceEqual(expected), Is.True, "owner image bytes");
        }

        var original = await Invite(initial);
        using var left = await Bootstrap(original);
        using var right = await Bootstrap(original);
        HttpClient[] attempts = [left, right];
        var claims = new[] {new {name="First Picker", phoneNumber="0907516021"}, new {name="Other Picker", phoneNumber="0907516022"}};
        int[] expectedStatuses = [201,409];
        var results = await Task.WhenAll(attempts.Select((client,i) => client.PostAsJsonAsync(portal + "/join", claims[i])));
        Assert.That(results.Select(r => (int)r.StatusCode).ToArray(), Is.EquivalentTo(expectedStatuses), "parallel joins");
        var winner = Array.FindIndex(results,r => r.StatusCode == HttpStatusCode.Created);
        var first = await ReadFlowAsync(results[winner],201,"first worker");
        var refused = await ReadFlowAsync(results[1-winner],409,"different worker");
        Assert.That(Value(refused,"errorCode"), Is.EqualTo(duplicate));
        var replay = await ReadFlowAsync(await attempts[winner].PostAsJsonAsync(portal + "/join", claims[winner]),200,"replay join");
        Assert.That(Value(replay,"participantId"),Is.EqualTo(Value(first,"participantId")));
        var workerId = first.GetProperty("workerId").GetGuid();
        var token = Value(first,"accessToken");
        using var worker = AsActor(token);
        using var bystander = await Bootstrap(original);
        var outsider = await ReadFlowAsync(await bystander.PostAsJsonAsync(portal + "/rejoin-requests", claims[1-winner]),409,"outsider rejoin");
        Assert.That(Value(outsider,"errorCode"), Is.EqualTo(duplicate));
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        async Task<int> ParticipantCount() => await db.Set<CareTaskWorker>().AsNoTracking().CountAsync(t=>t.CareTaskId==task);
        Assert.That(await ParticipantCount(), Is.EqualTo(1));
        var before = await ReadFlowAsync(await worker.GetAsync(portal),200,"worker detail");
        var progress = await ReadFlowAsync(await worker.PostAsJsonAsync(portal+"/progress-updates",new { note="Working on the north row",issueFlag="None",rowVersion=Version(before)}),201,"started");
        var feed = await ReadFlowAsync(await owner.GetAsync(url+"/progress-updates"),200,"owner progress");
        Assert.That(feed.GetProperty("items").GetArrayLength(),Is.EqualTo(1));
        var png = CreateValidStaticPngBytes();
        var one = await UploadWorkerPhotoSuccessfullyAsync(task, token, png, "first.png", "image/png");
        var done = await ReadFlowAsync(await worker.PostAsJsonAsync(portal+"/complete",new CompleteWorkerTaskRequest([one.Id],"First pass",Version(progress))),200,"first report");
        Assert.That(Value(done,"status"),Is.EqualTo("Completed"));
        Assert.That((int)(await worker.GetAsync(portal)).StatusCode,Is.EqualTo(401));
        var detail = await ReadFlowAsync(await owner.GetAsync(url),200,"owner review");
        Assert.That(detail.GetProperty("currentCompletion").GetProperty("photos").GetArrayLength(),Is.EqualTo(1));
        await CheckOwnerPhoto(one.Id,png);
        var data = new { reworkReason=reason,rowVersion=Version(detail) };
        _injectedFaults = 0;
        var publishedBefore = await db.CareTaskCompletionDatasets.AsNoTracking().CountAsync();
        _simulatePublicationFault = true;
        try
        {
            var failure = await ReadFlowAsync(await owner.PostAsJsonAsync(url+"/rework",data),503,"publication unavailable");
            Assert.That(Value(failure,"errorCode"),Is.EqualTo("WorkerPortal.ProjectionUnavailable"));
        }
        finally { _simulatePublicationFault = false; }
        Assert.That(_injectedFaults,Is.EqualTo(1));
        Assert.That(await db.CareTaskCompletionDatasets.AsNoTracking().CountAsync(),Is.EqualTo(publishedBefore));
        var kept = await ReadFlowAsync(await owner.GetAsync(url),200,"owner after rollback");
        Assert.That(Version(kept), Is.EqualTo(Version(detail)));
        Assert.That(Value(kept,"status"), Is.EqualTo("Completed"));
        Assert.That(kept.GetProperty("currentCompletion").GetProperty("photos").GetArrayLength(),Is.EqualTo(1));
        var returned = await ReadFlowAsync(await owner.PostAsJsonAsync(url+"/rework",data),200,"rework");
        await ReadFlowAsync(await owner.PostAsJsonAsync(url+"/rework",data),409,"stale rework");
        var second = await Invite(Version(returned));
        using var rejoin = await Bootstrap(second);
        var receipt = await ReadFlowAsync(await rejoin.PostAsJsonAsync(portal+"/join",claims[winner]),202,"known worker");
        var requestId = receipt.GetProperty("requestId").GetGuid();
        var poll = $"{portal}/rejoin-requests/{requestId}";
        using var recovery = AsActor(Value(receipt,"accessToken"));
        var pending = await ReadFlowAsync(await recovery.GetAsync(poll),200,"pending");
        Assert.That(Value(pending,"status"),Is.EqualTo("Pending"));
        var queue = await ReadFlowAsync(await owner.GetAsync(url+"/worker-rejoin-requests"),200,"owner queue");
        var entry = queue.GetProperty("items").EnumerateArray().Single(r=>r.GetProperty("requestId").GetGuid()==requestId);
        var approve = $"{url}/worker-rejoin-requests/{requestId}/approve";
        object Approve(Guid selectedWorkerId) => new {requestRowVersion=Value(entry,"requestRowVersion"),taskRowVersion=Value(entry,"taskRowVersion"),selectedWorkerId};
        var wrong = await ReadFlowAsync(await owner.PostAsJsonAsync(approve,Approve(Guid.NewGuid())),409,"reject wrong worker");
        Assert.That(Value(wrong,"errorCode"),Is.EqualTo(duplicate));
        await ReadFlowAsync(await owner.PostAsJsonAsync(approve,Approve(workerId)),200,"approve same worker");
        var approved = await ReadFlowAsync(await recovery.GetAsync(poll),200,"approved");
        Assert.That(Value(approved,"status"),Is.EqualTo("Approved"));
        var resumed = await ReadFlowAsync(await recovery.PostAsync(poll+"/redeem",null),201,"redeem");
        Assert.That(resumed.GetProperty("workerId").GetGuid(),Is.EqualTo(workerId));
        var again = await ReadFlowAsync(await recovery.PostAsync(poll+"/redeem",null),200,"redeem replay");
        Assert.That(Value(again,"participantId"),Is.EqualTo(Value(first,"participantId")));
        var newToken = Value(resumed,"accessToken");
        using var active = AsActor(newToken);
        var job = await ReadFlowAsync(await active.GetAsync(portal),200,"worker back");
        Assert.That(Value(job,"reworkReason"),Is.EqualTo(reason));
        using var now = await active.GetAsync(portal+"/current-completion");
        var current = await ReadFlowAsync(now,200,"current after rework");
        Assert.That(current.ValueKind,Is.EqualTo(JsonValueKind.Null));
        using var past = await active.GetAsync(portal+"/completion-history");
        var history = await ReadFlowAsync(past,200,"worker history");
        var version = past.Headers.GetValues("X-History-RowVersion").Single();
        Assert.That(version,Is.Not.Empty);
        Assert.That(now.Headers.GetValues("X-History-RowVersion").Single(),Is.EqualTo(version));
        var row = history.GetProperty("items").EnumerateArray().Single();
        var path = portal+"/completion-history/"+row.GetProperty("historyOrdinal").GetInt64();
        var query = "?historyRowVersion="+Uri.EscapeDataString(version);
        var photos = await ReadFlowAsync(await active.GetAsync(path+"/photos"+query),200,"prior photo list");
        Assert.That(photos.GetProperty("items")[0].GetProperty("id").GetGuid(),Is.EqualTo(one.Id));
        Assert.That((await active.GetByteArrayAsync(portal+"/photos/"+one.Id)).SequenceEqual(png),Is.True);
        var text = await ReadFlowAsync(await active.GetAsync(path+"/text-chunks"+query+"&field=reworkReason"),200,"rework text");
        Assert.That(Value(text.GetProperty("items")[0],"text"),Is.EqualTo(reason));
        var jpeg = CreateValidStaticJpegBytes();
        var two = await UploadWorkerPhotoSuccessfullyAsync(task,newToken,jpeg,"second.jpg","image/jpeg");
        var resubmitted = await ReadFlowAsync(await active.PostAsJsonAsync(portal+"/complete",new CompleteWorkerTaskRequest([two.Id],"Second pass",Version(job))),200,"second report");
        Assert.That(Value(resubmitted,"status"),Is.EqualTo("Completed"));
        Assert.That((int)(await active.GetAsync(portal)).StatusCode,Is.EqualTo(401));
        var replaced = await ReadFlowAsync(await owner.GetAsync(url),200,"owner after resubmission");
        var verify = new {rowVersion=Version(replaced),totalLaborCost=150000,actualVerifiedDate="2026-11-25",resourceVerifications=Array.Empty<object>()};
        await ReadFlowAsync(await owner.PostAsJsonAsync(url+"/verify",verify),200,"verify");
        var final = await ReadFlowAsync(await owner.GetAsync(url),200,"owner after verification");
        Assert.That(Value(final,"status"),Is.EqualTo("Verified"));
        var earlier = final.GetProperty("completionHistory").EnumerateArray().Single();
        Assert.That(Value(earlier,"reworkReason"),Is.EqualTo(reason));
        Assert.That(Value(earlier,"completionNotes"),Is.EqualTo("First pass"));
        Assert.That(Value(final.GetProperty("currentCompletion"),"completionNotes"),Is.EqualTo("Second pass"));
        await CheckOwnerPhoto(one.Id,png);
        await CheckOwnerPhoto(two.Id,jpeg);
        Assert.That(await ParticipantCount(), Is.EqualTo(1));
        await TestContext.Out.WriteLineAsync("Verified, one participant, both owner images byte-exact, first reason preserved, both used sessions rejected");
    }
    [Test]
    public async Task CareFlow_PreapprovedRecovery_CannotTakeOverAfterDifferentWorkerJoined()
    {
        var (orchard, _, ownerToken, task, initial) = await SeedOpenTaskAsync(false);
        using var owner = AsActor(ownerToken);
        using var anon = _factory.CreateClient();
        var url = $"/api/care-tasks/{task}";
        var portal = $"/api/worker-portal/tasks/{task}";
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var existing = Worker.Create(orchard,"Existing Picker","0907516051",_baseUtc).Value;
        db.Set<Worker>().Add(existing);
        await db.SaveChangesAsync();
        using var issued = await owner.PostAsJsonAsync(url+"/worker-invitation",new {rowVersion=initial});
        Assert.That(issued.StatusCode,Is.AnyOf(HttpStatusCode.OK,HttpStatusCode.Created));
        var invitation = (await issued.Content.ReadFromJsonAsync<WorkerInvitationResponse>(TestJsonOptions.CaseInsensitive))!;
        var invitationToken = Uri.UnescapeDataString(invitation.InvitationUrl.Split("token=",2)[1].Split('&')[0]);
        async Task<HttpClient> Bootstrap()
        {
            var boot = await ReadFlowAsync(await anon.PostAsJsonAsync("/api/worker-portal/bootstrap", new { invitationToken }),200,"bootstrap");
            return AsActor(boot.GetProperty("accessToken").GetString()!);
        }
        using var original = await Bootstrap();
        using var fresh = await Bootstrap();
        using var oldBrowser = await Bootstrap();
        var known = new {name="Existing Picker", phoneNumber="0907516051"};
        var pending = await ReadFlowAsync(await original.PostAsJsonAsync(portal+"/rejoin-requests",known),202,"registered worker request");
        var id = pending.GetProperty("requestId").GetGuid();
        var queue = await ReadFlowAsync(await owner.GetAsync(url+"/worker-rejoin-requests"),200,"queue");
        var row = queue.GetProperty("items").EnumerateArray().Single();
        var body = new {requestRowVersion=row.GetProperty("requestRowVersion").GetString(), taskRowVersion=row.GetProperty("taskRowVersion").GetString(),selectedWorkerId=existing.Id};
        await ReadFlowAsync(await owner.PostAsJsonAsync($"{url}/worker-rejoin-requests/{id}/approve",body),200,"approved before first assignment");
        var assigned = await ReadFlowAsync(await fresh.PostAsJsonAsync(portal+"/join",new {name="Assigned Picker",phoneNumber="0907516052"}),201,"first assignment");
        using var recovery = AsActor(pending.GetProperty("accessToken").GetString()!);
        var denied = await ReadFlowAsync(await recovery.PostAsync($"{portal}/rejoin-requests/{id}/redeem",null),409,"stale approval");
        Assert.That(denied.GetProperty("errorCode").GetString(), Is.EqualTo("WorkerPortal.TaskAlreadyAssigned"));
        var rejected = await ReadFlowAsync(await oldBrowser.PostAsJsonAsync(portal+"/join",known),409,"registered worker old bootstrap");
        Assert.That(rejected.GetProperty("errorCode").GetString(),Is.EqualTo("WorkerPortal.TaskAlreadyAssigned"));
        using var winner = AsActor(assigned.GetProperty("accessToken").GetString()!);
        await ReadFlowAsync(await winner.GetAsync(portal),200,"first session preserved");
        var only = await db.Set<CareTaskWorker>().AsNoTracking().SingleAsync(r=>r.CareTaskId==task);
        Assert.That(only.WorkerId,Is.EqualTo(assigned.GetProperty("workerId").GetGuid()));
    }

}
