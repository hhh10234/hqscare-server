using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Infrastructure.Services;
using HQSCare.Application.Common.Time;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

// FE-02 part 2 (AMENDMENT-v0.5 §2): post-publish changes, early close and member purchase price. Test cases ITC-FE02SR-001..009.
[TestFixture]
[NonParallelizable]
public sealed class SupplyRequestChangesIntegrationTests
{
    private const string Reason = "Buyer asked for a different volume";
    private CustomWebApplicationFactory _factory = null!;
    private HttpClient _client = null!;
    private HttpClient _owner = null!;
    private Guid _actorId;
    private Guid _ownerId;
    private (Guid OrchardId, Guid FruitTypeId, Guid VarietyId, Guid UnitId)? _hierarchy;

    [SetUp]
    public async Task SetUp()
    {
        _factory = new CustomWebApplicationFactory();
        _client = _factory.CreateClient();
        var (token, _, _, _, actorId) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _actorId = actorId;
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        _owner = _factory.CreateClient();
        var (ownerToken, _, _, _, ownerId) = await _owner.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _ownerId = ownerId;
        _hierarchy = null;
        _owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);
    }

    [TearDown]
    public async Task TearDown()
    {
        _client.Dispose();
        _owner.Dispose();
        await _factory.DisposeAsync();
    }

    // ITC-001, 003, 007, 008: price on the draft, owner sees it, restricted change rejected, allowed change notifies the owner.
    [Test]
    public async Task DraftWithPrice_PublishCommitChange_NotifiesOwnerWithoutReason()
    {
        var seed = await SeedAsync(publish: false, withPrice: false);
        var today = Day(seed.Today);
        using var missingPrice = await _client.PostAsJsonAsync($"/api/output-contracts/{seed.ContractId}/supply-requests", new
        {
            requestCode = "SRC-" + Guid.NewGuid().ToString("N")[..8], notes = (string?)null,
            items = new[] { new { contractItemId = seed.ContractItemId, quantityNeeded = 10m, qualityCriteria = "A", responseDeadline = today, deliveryDeadline = today } }
        });
        await AssertValidationAsync(missingPrice, "OrchardSupplyRequest.Items.InvalidValue");

        using var created = await _client.PostAsJsonAsync($"/api/output-contracts/{seed.ContractId}/supply-requests", new
        {
            requestCode = "SRC-" + Guid.NewGuid().ToString("N")[..8], notes = (string?)null,
            items = new[]
            {
                new
                {
                    contractItemId = seed.ContractItemId, quantityNeeded = 10m, qualityCriteria = "Grade A", responseDeadline = Day(seed.Today.AddDays(2)),
                    deliveryDeadline = Day(seed.Today.AddDays(10)), memberPurchasePrice = 12_000.5m
                }
            }
        });
        Assert.That(created.StatusCode, Is.EqualTo(HttpStatusCode.Created), await created.Content.ReadAsStringAsync());
        using var draft = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
        var requestId = draft.RootElement.GetProperty("id").GetGuid();
        var item = draft.RootElement.GetProperty("items")[0];
        var itemId = item.GetProperty("id").GetGuid();
        Assert.That(item.GetProperty("memberPurchasePrice").GetDecimal(), Is.EqualTo(12_000.5m));

        using var published = await _client.PostAsJsonAsync($"/api/supply-requests/{requestId}/publish",
            new { rowVersion = draft.RootElement.GetProperty("rowVersion").GetString() });
        Assert.That(published.StatusCode, Is.EqualTo(HttpStatusCode.OK), await published.Content.ReadAsStringAsync());

        var ownerView = await _owner.GetStringAsync($"/api/supply-requests/{requestId}");
        Assert.That(ownerView, Does.Contain("\"memberPurchasePrice\":12000.5").And.Not.Contain("agreedUnitPrice"));

        using var committed = await _owner.PostAsJsonAsync($"/api/orchards/{seed.OrchardId}/output-commitments",
            new { items = new[] { new { supplyRequestItemId = itemId, quantity = 4m, notes = (string?)null } } });
        Assert.That(committed.StatusCode, Is.EqualTo(HttpStatusCode.Created), await committed.Content.ReadAsStringAsync());

        var token = await RowVersionAsync(requestId);
        using var change = await _client.PostAsJsonAsync($"/api/supply-requests/{requestId}/changes", new
        {
            rowVersion = token, reason = Reason,
            items = new[] { new { id = itemId, quantityNeeded = 15m, responseDeadline = Day(seed.Today.AddDays(5)) } }
        });
        Assert.That(change.StatusCode, Is.EqualTo(HttpStatusCode.OK), await change.Content.ReadAsStringAsync());

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var stored = await db.SupplyRequestItems.AsNoTracking().SingleAsync(i => i.Id == itemId);
        var history = await db.ChangeHistories.AsNoTracking().SingleAsync(h => h.EntityId == itemId && h.Reason == Reason);
        var eventId = await db.Database.SqlQuery<Guid>($"""
            SELECT EventId AS [Value] FROM Fe02NotificationJobs WHERE TargetId={requestId} AND EventKind='SupplyRequestChanged'
            """).SingleAsync();
        var recipients = await db.Database.SqlQuery<Guid>($"SELECT RecipientId AS [Value] FROM Fe02NotificationRecipients WHERE EventId={eventId}")
            .ToListAsync();
        Assert.Multiple(() =>
        {
            Assert.That(stored.QuantityNeeded, Is.EqualTo(15m));
            Assert.That(stored.ResponseDeadline, Is.EqualTo(seed.Today.AddDays(5)));
            Assert.That(stored.MemberPurchasePrice, Is.EqualTo(12_000.5m));
            Assert.That(history.ChangedBy, Is.EqualTo(_actorId));
            Assert.That(history.ChangedFields, Is.EqualTo("ResponseDeadline,QuantityNeeded"));
            Assert.That(recipients, Does.Contain(_ownerId).And.Not.Contain(_actorId));
            Assert.That(recipients, Is.Unique);
        });

        await DrainAsync(eventId);
        var notification = await db.Notifications.AsNoTracking().SingleAsync(n => n.UserId == _ownerId && n.EventType == "SupplyRequestChanged");
        Assert.Multiple(() =>
        {
            Assert.That(notification.ReferenceRecordId, Is.EqualTo(requestId));
            Assert.That(notification.Content, Does.Contain("quantity increased from 10").And.Contain("response deadline extended"));
            Assert.That(notification.Content, Does.Not.Contain(Reason));
        });

        // The new CHECK constraints guard the stored values directly.
        await using var transaction = await db.Database.BeginTransactionAsync();
        var negative = Assert.ThrowsAsync<Microsoft.Data.SqlClient.SqlException>(() =>
            db.Database.ExecuteSqlInterpolatedAsync($"UPDATE SupplyRequestItems SET MemberPurchasePrice=-1 WHERE Id={itemId}"));
        Assert.That(negative!.Message, Does.Contain("CK_SupplyRequestItems_MemberPurchasePrice"));
        await transaction.RollbackAsync();
        await using var second = await db.Database.BeginTransactionAsync();
        var noDetail = Assert.ThrowsAsync<Microsoft.Data.SqlClient.SqlException>(() =>
            db.Database.ExecuteSqlInterpolatedAsync($"UPDATE Fe02NotificationJobs SET Detail=NULL WHERE EventId={eventId}"));
        Assert.That(noDetail!.Message, Does.Contain("CK_Fe02NotificationJobs_Detail"));
        await second.RollbackAsync();
    }

    // GBR-123: after publishing, both sides may agree on another delivery day. The commitment stays as it is and the owners are told.
    [Test]
    public async Task DeliveryDeadline_MovesAfterPublishing_WithinTheContract()
    {
        var seed = await SeedAsync(withCommitment: true);
        async Task<HttpResponseMessage> MoveAsync(int days) => await _client.PostAsJsonAsync($"/api/supply-requests/{seed.RequestId}/changes", new
        {
            rowVersion = await RowVersionAsync(seed.RequestId), reason = Reason,
            items = new[] { new { id = seed.SupplyItemId, deliveryDeadline = Day(seed.Today.AddDays(days)) } }
        });

        // The contract item is due in ten days and orchards may answer for two more days.
        using var afterContract = await MoveAsync(11);
        await AssertProblemAsync(afterContract, HttpStatusCode.BadRequest, "SupplyRequestItem.DeliveryDeadlineExceedsContract");
        using var beforeResponse = await MoveAsync(1);
        await AssertProblemAsync(beforeResponse, HttpStatusCode.BadRequest, "SupplyRequestItem.ResponseDeadlineExceedsDelivery");
        using var past = await MoveAsync(-1);
        await AssertProblemAsync(past, HttpStatusCode.BadRequest, "SupplyRequestItem.DeliveryDeadlineInPast");
        using var earlier = await MoveAsync(4);
        Assert.That(earlier.StatusCode, Is.EqualTo(HttpStatusCode.OK), await earlier.Content.ReadAsStringAsync());
        using var later = await MoveAsync(10);
        Assert.That(later.StatusCode, Is.EqualTo(HttpStatusCode.OK), await later.Content.ReadAsStringAsync());

        using var detail = JsonDocument.Parse(await _owner.GetStringAsync($"/api/orchards/{seed.OrchardId}/output-commitments/{seed.CommitmentId}"));
        using var ownerView = JsonDocument.Parse(await _owner.GetStringAsync($"/api/supply-requests/{seed.RequestId}"));
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var messages = await db.Database.SqlQuery<string>($"""
            SELECT Detail AS [Value] FROM Fe02NotificationJobs WHERE TargetId={seed.RequestId} AND EventKind='SupplyRequestChanged'
            """).ToListAsync();
        var changes = await db.ChangeHistories.AsNoTracking().Where(h => h.EntityId == seed.SupplyItemId).Select(h => h.ChangedFields).ToListAsync();
        Assert.Multiple(() =>
        {
            Assert.That(detail.RootElement.GetProperty("needsReconfirmation").GetBoolean(), Is.False);
            Assert.That(ownerView.RootElement.GetProperty("items")[0].GetProperty("deliveryDeadline").GetString(), Is.EqualTo(Day(seed.Today.AddDays(10))));
            Assert.That(messages, Has.Count.EqualTo(2));
            Assert.That(messages, Has.Some.Contains($"delivery deadline moved from {Day(seed.Today.AddDays(10))} to {Day(seed.Today.AddDays(4))}"));
            Assert.That(changes, Is.EqualTo((string[])["DeliveryDeadline", "DeliveryDeadline"]));
        });
    }

    // ITC-002: extending an expired item reopens commitments.
    [Test]
    public async Task ExtendExpiredDeadline_ReopensCommitments()
    {
        var seed = await SeedAsync(responseDeadlineOffset: -1);
        var body = new { items = new[] { new { supplyRequestItemId = seed.SupplyItemId, quantity = 3m, notes = (string?)null } } };
        using var expired = await _owner.PostAsJsonAsync($"/api/orchards/{seed.OrchardId}/output-commitments", body);
        await AssertProblemAsync(expired, HttpStatusCode.BadRequest, "OutputCommitment.ResponseDeadlineExpired");

        using var extend = await _client.PostAsJsonAsync($"/api/supply-requests/{seed.RequestId}/changes", new
        {
            rowVersion = await RowVersionAsync(seed.RequestId), reason = Reason,
            items = new[] { new { id = seed.SupplyItemId, responseDeadline = Day(seed.Today) } }
        });
        Assert.That(extend.StatusCode, Is.EqualTo(HttpStatusCode.OK), await extend.Content.ReadAsStringAsync());

        using var reopened = await _owner.PostAsJsonAsync($"/api/orchards/{seed.OrchardId}/output-commitments", body);
        Assert.That(reopened.StatusCode, Is.EqualTo(HttpStatusCode.Created), await reopened.Content.ReadAsStringAsync());
    }

    // ITC-004: closing keeps commitments, blocks new and changed ones, and stays readable for owners.
    [Test]
    public async Task Close_KeepsCommitmentsAndBlocksFurtherCommitmentChanges()
    {
        var seed = await SeedAsync(withCommitment: true);
        using var close = await _client.PostAsJsonAsync($"/api/supply-requests/{seed.RequestId}/close",
            new { rowVersion = await RowVersionAsync(seed.RequestId), reason = Reason });
        Assert.That(close.StatusCode, Is.EqualTo(HttpStatusCode.OK), await close.Content.ReadAsStringAsync());
        using (var closed = JsonDocument.Parse(await close.Content.ReadAsStringAsync()))
        {
            Assert.That(closed.RootElement.GetProperty("status").GetString(), Is.EqualTo("Closed"));
        }

        var commitmentToken = await CommitmentRowVersionAsync(seed.CommitmentId!.Value);
        using var submit = await _owner.PostAsJsonAsync($"/api/orchards/{seed.OrchardId}/output-commitments",
            new { items = new[] { new { supplyRequestItemId = seed.SupplyItemId, quantity = 1m, notes = (string?)null } } });
        using var revise = await _owner.PutAsJsonAsync($"/api/orchards/{seed.OrchardId}/output-commitments/{seed.CommitmentId}",
            new { quantity = 2m, notes = (string?)null, reason = (string?)null, rowVersion = commitmentToken });
        using var withdraw = await _owner.PostAsJsonAsync($"/api/orchards/{seed.OrchardId}/output-commitments/{seed.CommitmentId}/withdraw",
            new { reason = (string?)null, rowVersion = commitmentToken });
        var token = await RowVersionAsync(seed.RequestId);
        using var closeAgain = await _client.PostAsJsonAsync($"/api/supply-requests/{seed.RequestId}/close", new { rowVersion = token, reason = Reason });
        using var change = await _client.PostAsJsonAsync($"/api/supply-requests/{seed.RequestId}/changes",
            new { rowVersion = token, reason = Reason, items = new[] { new { id = seed.SupplyItemId, quantityNeeded = 50m } } });
        using var ownerView = await _owner.GetAsync($"/api/supply-requests/{seed.RequestId}");

        await AssertProblemAsync(submit, HttpStatusCode.BadRequest, "OutputCommitment.SupplyRequestClosed");
        await AssertProblemAsync(revise, HttpStatusCode.BadRequest, "OutputCommitment.SupplyRequestClosed");
        await AssertProblemAsync(withdraw, HttpStatusCode.BadRequest, "OutputCommitment.SupplyRequestClosed");
        await AssertProblemAsync(closeAgain, HttpStatusCode.Conflict, "OrchardSupplyRequest.AlreadyClosed");
        await AssertProblemAsync(change, HttpStatusCode.Conflict, "OrchardSupplyRequest.AlreadyClosed");
        var ownerText = await ownerView.Content.ReadAsStringAsync();
        Assert.That(ownerView.StatusCode, Is.EqualTo(HttpStatusCode.OK), ownerText);
        Assert.That(ownerText, Does.Contain("\"status\":\"Closed\"").And.Not.Contain(Reason));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var commitment = await db.OutputCommitments.AsNoTracking().SingleAsync(c => c.Id == seed.CommitmentId);
        var request = await db.OrchardSupplyRequests.AsNoTracking().SingleAsync(r => r.Id == seed.RequestId);
        var jobs = await db.Database.SqlQuery<string>($"""
            SELECT Detail AS [Value] FROM Fe02NotificationJobs WHERE TargetId={seed.RequestId} AND EventKind='SupplyRequestChanged'
            """).ToListAsync();
        Assert.Multiple(() =>
        {
            Assert.That(commitment.DeletedAt, Is.Null);
            Assert.That(commitment.CommittedQuantity, Is.EqualTo(10m));
            Assert.That(request.Status, Is.EqualTo(SupplyRequestStatus.Closed));
            Assert.That(request.ClosureReason, Is.EqualTo(Reason));
            Assert.That(jobs.Single(), Does.Contain("has been closed"));
        });
    }

    // ITC-005: an ended contract blocks changes and closing.
    [Test]
    public async Task EndedContract_RejectsChangeAndClose()
    {
        var seed = await SeedAsync();
        using (var cancel = await _client.PostAsJsonAsync($"/api/output-contracts/{seed.ContractId}/cancel",
            new { rowVersion = await ContractRowVersionAsync(seed.ContractId), reason = Reason }))
        {
            Assert.That(cancel.StatusCode, Is.EqualTo(HttpStatusCode.OK), await cancel.Content.ReadAsStringAsync());
        }
        var token = await RowVersionAsync(seed.RequestId);
        using var change = await _client.PostAsJsonAsync($"/api/supply-requests/{seed.RequestId}/changes",
            new { rowVersion = token, reason = Reason, items = new[] { new { id = seed.SupplyItemId, quantityNeeded = 50m } } });
        using var close = await _client.PostAsJsonAsync($"/api/supply-requests/{seed.RequestId}/close", new { rowVersion = token, reason = Reason });
        using var commit = await _owner.PostAsJsonAsync($"/api/orchards/{seed.OrchardId}/output-commitments",
            new { items = new[] { new { supplyRequestItemId = seed.SupplyItemId, quantity = 1m, notes = (string?)null } } });

        await AssertProblemAsync(change, HttpStatusCode.Conflict, "OutputContract.ContractNotOpen");
        await AssertProblemAsync(close, HttpStatusCode.Conflict, "OutputContract.ContractNotOpen");
        await AssertProblemAsync(commit, HttpStatusCode.Conflict, "OutputContract.ContractNotOpen");
    }

    // ITC-006: authorization, concurrency, missing targets, validation, draft status and the publish price guard.
    [Test]
    public async Task ChangeAndClose_RejectInvalidCallers()
    {
        var seed = await SeedAsync();
        var draft = await SeedAsync(publish: false, withPrice: false);
        using var anonymous = _factory.CreateClient();
        var token = await RowVersionAsync(seed.RequestId);
        var stale = Convert.ToBase64String([9, 9, 9, 9, 9, 9, 9, 9]);
        var line = new[] { new { id = seed.SupplyItemId, quantityNeeded = 50m } };

        using var owner = await _owner.PostAsJsonAsync($"/api/supply-requests/{seed.RequestId}/close", new { rowVersion = token, reason = Reason });
        using var unauthenticated = await anonymous.PostAsJsonAsync($"/api/supply-requests/{seed.RequestId}/changes",
            new { rowVersion = token, reason = Reason, items = line });
        using var staleChange = await _client.PostAsJsonAsync($"/api/supply-requests/{seed.RequestId}/changes",
            new { rowVersion = stale, reason = Reason, items = line });
        using var missing = await _client.PostAsJsonAsync($"/api/supply-requests/{Guid.NewGuid()}/close", new { rowVersion = token, reason = Reason });
        using var foreignItem = await _client.PostAsJsonAsync($"/api/supply-requests/{seed.RequestId}/changes",
            new { rowVersion = token, reason = Reason, items = new[] { new { id = Guid.NewGuid(), quantityNeeded = 50m } } });
        using var noReason = await _client.PostAsJsonAsync($"/api/supply-requests/{seed.RequestId}/close", new { rowVersion = token, reason = " " });
        using var shorter = await _client.PostAsJsonAsync($"/api/supply-requests/{seed.RequestId}/changes",
            new { rowVersion = token, reason = Reason, items = new[] { new { id = seed.SupplyItemId, responseDeadline = Day(seed.Today.AddDays(1)) } } });
        var draftToken = await RowVersionAsync(draft.RequestId);
        using var draftClose = await _client.PostAsJsonAsync($"/api/supply-requests/{draft.RequestId}/close", new { rowVersion = draftToken, reason = Reason });
        using var draftPublish = await _client.PostAsJsonAsync($"/api/supply-requests/{draft.RequestId}/publish", new { rowVersion = draftToken });

        await AssertProblemAsync(owner, HttpStatusCode.Forbidden, "Auth.Forbidden");
        await AssertProblemAsync(unauthenticated, HttpStatusCode.Unauthorized, "Auth.Unauthorized");
        await AssertProblemAsync(staleChange, HttpStatusCode.Conflict, "Common.ConcurrencyConflict");
        await AssertProblemAsync(missing, HttpStatusCode.NotFound, "OrchardSupplyRequest.NotFound");
        await AssertProblemAsync(foreignItem, HttpStatusCode.NotFound, "SupplyRequestItem.NotFound");
        await AssertValidationAsync(noReason, "OrchardSupplyRequest.Reason.Required");
        await AssertProblemAsync(shorter, HttpStatusCode.BadRequest, "SupplyRequestItem.ResponseDeadlineNotExtended");
        await AssertProblemAsync(draftClose, HttpStatusCode.BadRequest, "OrchardSupplyRequest.InvalidStatusTransition");
        await AssertProblemAsync(draftPublish, HttpStatusCode.BadRequest, "SupplyRequestItem.MemberPurchasePriceRequired");
        Assert.That(await RowVersionAsync(seed.RequestId), Is.EqualTo(token));
    }

    // AMENDMENT-v0.6 AC-W1-01..06: a criteria change with a commitment raises the terms version; the owner must accept the new
    // version before anything else, and stale versions are refused.
    [Test]
    public async Task CriteriaChange_WithCommitment_RequiresAndAcceptsReconfirmation()
    {
        var seed = await SeedAsync(withCommitment: true);
        var commitmentId = seed.CommitmentId!.Value;
        using var change = await _client.PostAsJsonAsync($"/api/supply-requests/{seed.RequestId}/changes", new
        {
            rowVersion = await RowVersionAsync(seed.RequestId), reason = Reason,
            items = new[] { new { id = seed.SupplyItemId, qualityCriteria = "Grade B, Brix >= 11", quantityNeeded = 8m } }
        });
        var changeText = await change.Content.ReadAsStringAsync();
        Assert.That(change.StatusCode, Is.EqualTo(HttpStatusCode.OK), changeText);
        using (var changed = JsonDocument.Parse(changeText))
        {
            Assert.That(changed.RootElement.GetProperty("items")[0].GetProperty("termsVersion").GetInt32(), Is.EqualTo(2));
        }

        using (var detail = JsonDocument.Parse(await _owner.GetStringAsync($"/api/orchards/{seed.OrchardId}/output-commitments/{commitmentId}")))
        using (var summary = JsonDocument.Parse(await _client.GetStringAsync($"/api/output-contracts/{seed.ContractId}/commitments/summary")))
        using (var list = JsonDocument.Parse(await _client.GetStringAsync($"/api/output-contracts/{seed.ContractId}/commitments")))
        {
            var owner = detail.RootElement;
            Assert.Multiple(() =>
            {
                Assert.That(owner.GetProperty("needsReconfirmation").GetBoolean(), Is.True);
                Assert.That(owner.GetProperty("acceptedTermsVersion").GetInt32(), Is.EqualTo(1));
                Assert.That(owner.GetProperty("currentTermsVersion").GetInt32(), Is.EqualTo(2));
                Assert.That(owner.GetProperty("acceptedQualityCriteria").GetString(), Is.EqualTo("Grade A"));
                Assert.That(owner.GetProperty("acceptedMemberPurchasePrice").GetDecimal(), Is.EqualTo(12_000m));
                Assert.That(summary.RootElement.GetProperty("items")[0].GetProperty("awaitingReconfirmationQuantity").GetDecimal(), Is.EqualTo(10m));
                Assert.That(list.RootElement.GetProperty("items")[0].GetProperty("needsReconfirmation").GetBoolean(), Is.True);
            });
        }

        var token = await CommitmentRowVersionAsync(commitmentId);
        using var stale = await _owner.PostAsJsonAsync($"/api/orchards/{seed.OrchardId}/output-commitments/{commitmentId}/reconfirm",
            new { termsVersion = 1, rowVersion = token });
        using var staleRevise = await _owner.PutAsJsonAsync($"/api/orchards/{seed.OrchardId}/output-commitments/{commitmentId}",
            new { quantity = 9m, notes = (string?)null, reason = (string?)null, rowVersion = token, termsVersion = 1 });
        await AssertProblemAsync(stale, HttpStatusCode.Conflict, "OutputCommitment.TermsChanged");
        await AssertProblemAsync(staleRevise, HttpStatusCode.Conflict, "OutputCommitment.TermsChanged");

        using var reconfirm = await _owner.PostAsJsonAsync($"/api/orchards/{seed.OrchardId}/output-commitments/{commitmentId}/reconfirm",
            new { termsVersion = 2, rowVersion = token });
        var reconfirmText = await reconfirm.Content.ReadAsStringAsync();
        Assert.That(reconfirm.StatusCode, Is.EqualTo(HttpStatusCode.OK), reconfirmText);
        using var accepted = JsonDocument.Parse(reconfirmText);
        Assert.That(accepted.RootElement.GetProperty("acceptedTermsVersion").GetInt32(), Is.EqualTo(2));
        using var again = await _owner.PostAsJsonAsync($"/api/orchards/{seed.OrchardId}/output-commitments/{commitmentId}/reconfirm",
            new { termsVersion = 2, rowVersion = accepted.RootElement.GetProperty("rowVersion").GetString() });
        await AssertProblemAsync(again, HttpStatusCode.Conflict, "OutputCommitment.NoReconfirmationNeeded");

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var stored = await db.OutputCommitments.AsNoTracking().SingleAsync(c => c.Id == commitmentId);
        var history = await db.ChangeHistories.AsNoTracking().SingleAsync(h => h.EntityId == commitmentId && h.Action == "Update");
        var job = await db.Database.SqlQuery<string>($"""
            SELECT Detail AS [Value] FROM Fe02NotificationJobs WHERE TargetId={seed.RequestId} AND EventKind='SupplyRequestChanged'
            """).SingleAsync();
        var commitmentJobs = await db.Database.SqlQuery<int>($"""
            SELECT COUNT(*) AS [Value] FROM Fe02NotificationJobs WHERE TargetId={commitmentId} AND EventKind='CommitmentChanged'
            """).SingleAsync();
        Assert.Multiple(() =>
        {
            Assert.That(stored.AcceptedTermsVersion, Is.EqualTo(2));
            Assert.That(stored.AcceptedQualityCriteria, Is.EqualTo("Grade B, Brix >= 11"));
            Assert.That(stored.CommittedQuantity, Is.EqualTo(10m));
            Assert.That(history.ChangedFields, Is.EqualTo("AcceptedTermsVersion,AcceptedQualityCriteria,AcceptedMemberPurchasePrice,AcceptedServiceFeePerUnit"));
            Assert.That(history.ChangedBy, Is.EqualTo(_ownerId));
            Assert.That(job, Does.Contain("must reconfirm their commitment").And.Contain("(reconfirm)"));
            Assert.That(commitmentJobs, Is.Zero);
        });
    }

    // GBR-131: a higher price needs no reconfirmation and reaches the commitment at once.
    [Test]
    public async Task HigherPrice_WithCommitment_AppliesWithoutReconfirmation()
    {
        var seed = await SeedAsync(withCommitment: true);
        using var change = await _client.PostAsJsonAsync($"/api/supply-requests/{seed.RequestId}/changes", new
        {
            rowVersion = await RowVersionAsync(seed.RequestId), reason = Reason, items = new[] { new { id = seed.SupplyItemId, memberPurchasePrice = 15_000m } }
        });
        Assert.That(change.StatusCode, Is.EqualTo(HttpStatusCode.OK), await change.Content.ReadAsStringAsync());

        using var detail = JsonDocument.Parse(await _owner.GetStringAsync($"/api/orchards/{seed.OrchardId}/output-commitments/{seed.CommitmentId}"));
        Assert.Multiple(() =>
        {
            Assert.That(detail.RootElement.GetProperty("needsReconfirmation").GetBoolean(), Is.False);
            Assert.That(detail.RootElement.GetProperty("acceptedTermsVersion").GetInt32(), Is.EqualTo(1));
            Assert.That(detail.RootElement.GetProperty("acceptedMemberPurchasePrice").GetDecimal(), Is.EqualTo(15_000m));
        });
    }

    // AMENDMENT-v0.6 AC-W1-07, F3, F4: on a Closed request a commitment awaiting reconfirmation may only be lowered.
    [Test]
    public async Task ClosedRequest_AwaitingCommitment_ReconfirmsOnlyLowerQuantity()
    {
        var seed = await SeedAsync(withCommitment: true);
        var commitmentId = seed.CommitmentId!.Value;
        await ChangeTermsAndCloseAsync(seed);
        var token = await CommitmentRowVersionAsync(commitmentId);
        using var higher = await _owner.PostAsJsonAsync($"/api/orchards/{seed.OrchardId}/output-commitments/{commitmentId}/reconfirm",
            new { termsVersion = 2, quantity = 12m, rowVersion = token });
        await AssertProblemAsync(higher, HttpStatusCode.BadRequest, "OutputCommitment.SupplyRequestClosed");
        using var lower = await _owner.PostAsJsonAsync($"/api/orchards/{seed.OrchardId}/output-commitments/{commitmentId}/reconfirm",
            new { termsVersion = 2, quantity = 6m, rowVersion = token });
        var lowerText = await lower.Content.ReadAsStringAsync();
        Assert.That(lower.StatusCode, Is.EqualTo(HttpStatusCode.OK), lowerText);
        using var lowered = JsonDocument.Parse(lowerText);
        // Accepted terms bring the commitment back under the usual Closed rule.
        using var withdraw = await _owner.PostAsJsonAsync($"/api/orchards/{seed.OrchardId}/output-commitments/{commitmentId}/withdraw",
            new { reason = (string?)null, rowVersion = lowered.RootElement.GetProperty("rowVersion").GetString() });
        await AssertProblemAsync(withdraw, HttpStatusCode.BadRequest, "OutputCommitment.SupplyRequestClosed");
        Assert.That(lowered.RootElement.GetProperty("committedQuantity").GetDecimal(), Is.EqualTo(6m));
    }

    // AMENDMENT-v0.6 D3: an orchard that has not delivered may leave terms it does not accept, even on a Closed request.
    [Test]
    public async Task ClosedRequest_AwaitingCommitmentWithoutLots_CanWithdraw()
    {
        var seed = await SeedAsync(withCommitment: true);
        await ChangeTermsAndCloseAsync(seed);
        using var withdraw = await _owner.PostAsJsonAsync($"/api/orchards/{seed.OrchardId}/output-commitments/{seed.CommitmentId}/withdraw",
            new { reason = (string?)null, rowVersion = await CommitmentRowVersionAsync(seed.CommitmentId!.Value) });
        Assert.That(withdraw.StatusCode, Is.EqualTo(HttpStatusCode.OK), await withdraw.Content.ReadAsStringAsync());
    }

    // UC-024 Step 8.2 (MSG-13), GBR-121: ending the contract closes its drafts too, and they can no longer be published.
    [Test]
    public async Task Publish_AfterTheContractEnded_IsBlocked()
    {
        var seed = await SeedAsync(publish: false);
        using (var cancel = await _client.PostAsJsonAsync($"/api/output-contracts/{seed.ContractId}/cancel",
            new { rowVersion = await ContractRowVersionAsync(seed.ContractId), reason = Reason }))
        {
            Assert.That(cancel.StatusCode, Is.EqualTo(HttpStatusCode.OK), await cancel.Content.ReadAsStringAsync());
        }
        using var publish = await _client.PostAsJsonAsync($"/api/supply-requests/{seed.RequestId}/publish", new { rowVersion = await RowVersionAsync(seed.RequestId) });
        await AssertProblemAsync(publish, HttpStatusCode.Conflict, "OutputContract.ContractNotOpen");
        using var scope = _factory.Services.CreateScope();
        Assert.That(await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().OrchardSupplyRequests.AsNoTracking()
            .Where(r => r.Id == seed.RequestId).Select(r => r.Status).SingleAsync(), Is.EqualTo(SupplyRequestStatus.Closed));
    }

    private async Task ChangeTermsAndCloseAsync(Seed seed)
    {
        using var change = await _client.PostAsJsonAsync($"/api/supply-requests/{seed.RequestId}/changes", new
        {
            rowVersion = await RowVersionAsync(seed.RequestId), reason = Reason,
            items = new[] { new { id = seed.SupplyItemId, memberPurchasePrice = 11_000m } }
        });
        Assert.That(change.StatusCode, Is.EqualTo(HttpStatusCode.OK), await change.Content.ReadAsStringAsync());
        using var close = await _client.PostAsJsonAsync($"/api/supply-requests/{seed.RequestId}/close",
            new { rowVersion = await RowVersionAsync(seed.RequestId), reason = Reason });
        Assert.That(close.StatusCode, Is.EqualTo(HttpStatusCode.OK), await close.Content.ReadAsStringAsync());
    }

    internal sealed record Seed(Guid ContractId, Guid ContractItemId, Guid RequestId, Guid SupplyItemId, Guid OrchardId, DateOnly Today,
        Guid? CommitmentId);

    private async Task<Seed> SeedAsync(bool publish = true, bool withPrice = true, int responseDeadlineOffset = 2, bool withCommitment = false)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var clock = scope.ServiceProvider.GetRequiredService<TimeProvider>();
        // One orchard per owner: reuse the hierarchy across seeds of the same test.
        if (_hierarchy is null)
        {
            var (seededOrchard, _, seededVariety, _, _, seededUnit) = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, _ownerId, "SRCHG");
            _hierarchy = (seededOrchard.Id, seededVariety.FruitTypeId, seededVariety.Id, seededUnit.Id);
        }
        var (orchardId, fruitTypeId, varietyId, unitId) = _hierarchy.Value;
        var today = clock.GetVietnamToday();
        var contract = OutputContract.Create($"SRC-{Guid.NewGuid():N}", "Private Buyer", today.AddDays(-5), today.AddMonths(1)).Value;
        var contractItem = contract.AddItem(fruitTypeId, unitId, "Grade A", 100m, 10m, today.AddDays(10), varietyId).Value;
        var request = OrchardSupplyRequest.Create(contract.Id, $"SRC-{Guid.NewGuid():N}"[..20]).Value;
        var item = request.AddItem(contractItem.Id, 10m, "Grade A", today.AddDays(responseDeadlineOffset), today.AddDays(10),
            withPrice ? 12_000m : null).Value;
        if (publish)
        {
            Assert.That(request.Publish(today.AddDays(-2)).IsSuccess, Is.True);
        }
        await db.AddRangeAsync(contract, request);
        OutputCommitment? commitment = null;
        if (withCommitment)
        {
            commitment = OutputCommitment.Create(orchardId, item.Id, 10m, today, clock.GetUtcNow(), item.ResponseDeadline,
                terms: item.CurrentCommitmentTerms).Value;
            await db.AddAsync(commitment);
        }
        await db.SaveChangesAsync();
        return new Seed(contract.Id, contractItem.Id, request.Id, item.Id, orchardId, today, commitment?.Id);
    }

    private static string Day(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private async Task<string> RowVersionAsync(Guid requestId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return Convert.ToBase64String(await db.OrchardSupplyRequests.AsNoTracking().Where(r => r.Id == requestId).Select(r => r.RowVersion).SingleAsync());
    }

    private async Task<string> ContractRowVersionAsync(Guid contractId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return Convert.ToBase64String(await db.OutputContracts.AsNoTracking().Where(c => c.Id == contractId).Select(c => c.RowVersion).SingleAsync());
    }

    private async Task<string> CommitmentRowVersionAsync(Guid commitmentId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return Convert.ToBase64String(await db.OutputCommitments.AsNoTracking().Where(c => c.Id == commitmentId).Select(c => c.RowVersion).SingleAsync());
    }

    // Processes every batch of the job; the published snapshot covers all active owners in the shared test database.
    private async Task DrainAsync(Guid eventId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var dispatcher = scope.ServiceProvider.GetRequiredService<IFe02NotificationDispatcher>();
        var clock = scope.ServiceProvider.GetRequiredService<TimeProvider>();
        for (var batch = 0; batch < 1000; batch++)
        {
            var leaseOwner = Guid.NewGuid();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE Fe02NotificationJobs SET Status='Processing',LeaseOwner={leaseOwner},LeaseGeneration=LeaseGeneration+1,
                    LeaseExpiresAt={clock.GetUtcNow().AddMinutes(1)} WHERE EventId={eventId}
                """);
            var generation = await db.Database.SqlQuery<long>($"SELECT LeaseGeneration AS [Value] FROM Fe02NotificationJobs WHERE EventId={eventId}").SingleAsync();
            var result = await dispatcher.ProcessAsync(new Fe02NotificationLease(eventId, leaseOwner, generation), CancellationToken.None);
            Assert.That(result, Is.Not.Null);
            if (result!.Completed)
            {
                return;
            }
        }
        Assert.Fail("The notification job did not complete.");
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string errorCode)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(status), text);
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        using var problem = JsonDocument.Parse(text);
        Assert.That(problem.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(errorCode), text);
    }

    private static async Task AssertValidationAsync(HttpResponseMessage response, string code)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest), text);
        using var problem = JsonDocument.Parse(text);
        Assert.That(problem.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ValidationFailed"));
        Assert.That(problem.RootElement.GetProperty("validationErrors").EnumerateArray().Select(e => e.GetProperty("code").GetString()), Does.Contain(code));
    }
}
