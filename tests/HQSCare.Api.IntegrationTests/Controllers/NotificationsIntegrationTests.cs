using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Notifications.Contracts;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using HQSCare.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public class NotificationsIntegrationTests
{
    private CustomWebApplicationFactory _factory = null!;
    private HttpClient _client = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        _factory = new CustomWebApplicationFactory();
    }

    [SetUp]
    public void SetUp()
    {
        _client = _factory.CreateClient();
    }

    [TearDown]
    public void TearDown()
    {
        _client.Dispose();
    }

    [OneTimeTearDown]
    public void OneTimeTearDown()
    {
        _factory.Dispose();
    }

    [Test]
    public async Task GetNotifications_Anonymous_ShouldReturn401Unauthorized()
    {
        var response = await _client.GetAsync("/api/notifications");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task GetNotifications_UserCanOnlySeeTheirOwnNotifications_ShouldIsolateAcrossUsers()
    {
        var (token1, _, _, _, user1Id) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var client1 = _factory.CreateClient();
        client1.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token1);

        var (token2, _, _, _, user2Id) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var client2 = _factory.CreateClient();
        client2.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token2);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.Notifications.Add(Notification.Create(user1Id, "TaskDue", "User 1 notification", DateTimeOffset.UtcNow));
            db.Notifications.Add(Notification.Create(user2Id, "TaskDue", "User 2 notification", DateTimeOffset.UtcNow));
            await db.SaveChangesAsync();
        }

        var response1 = await client1.GetAsync("/api/notifications");
        Assert.That(response1.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var list1 = await response1.Content.ReadFromJsonAsync<PaginatedList<NotificationResponse>>(TestJsonOptions.CaseInsensitive);
        Assert.That(list1, Is.Not.Null);
        Assert.That(list1!.Items.All(n => n.Content == "User 1 notification"), Is.True);

        var response2 = await client2.GetAsync("/api/notifications");
        Assert.That(response2.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var list2 = await response2.Content.ReadFromJsonAsync<PaginatedList<NotificationResponse>>(TestJsonOptions.CaseInsensitive);
        Assert.That(list2, Is.Not.Null);
        Assert.That(list2!.Items.All(n => n.Content == "User 2 notification"), Is.True);
    }

    [Test]
    public async Task GetNotifications_WithIsReadFilter_ShouldFilterAccurately()
    {
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var unreadNotif = Notification.Create(userId, "TaskDue", "Unread Notif", DateTimeOffset.UtcNow);
            var readNotif = Notification.Create(userId, "Alert", "Read Notif", DateTimeOffset.UtcNow);
            readNotif.MarkAsRead();

            await db.Notifications.AddRangeAsync(unreadNotif, readNotif);
            await db.SaveChangesAsync();
        }

        // 1. isRead = false -> only unread
        var unreadResp = await _client.GetAsync("/api/notifications?isRead=false");
        Assert.That(unreadResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var unreadList = await unreadResp.Content.ReadFromJsonAsync<PaginatedList<NotificationResponse>>(TestJsonOptions.CaseInsensitive);
        Assert.That(unreadList, Is.Not.Null);
        Assert.That(unreadList!.Items.All(n => !n.IsRead), Is.True);

        // 2. isRead = true -> only read
        var readResp = await _client.GetAsync("/api/notifications?isRead=true");
        Assert.That(readResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var readList = await readResp.Content.ReadFromJsonAsync<PaginatedList<NotificationResponse>>(TestJsonOptions.CaseInsensitive);
        Assert.That(readList, Is.Not.Null);
        Assert.That(readList!.Items.All(n => n.IsRead), Is.True);

        // 3. isRead omitted -> both read and unread
        var allResp = await _client.GetAsync("/api/notifications");
        Assert.That(allResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var allList = await allResp.Content.ReadFromJsonAsync<PaginatedList<NotificationResponse>>(TestJsonOptions.CaseInsensitive);
        Assert.That(allList, Is.Not.Null);
        Assert.That(allList!.Items.Count, Is.GreaterThanOrEqualTo(2));
    }

    [Test]
    public async Task GetNotifications_PageNumberOverflow_ShouldReturn400BadRequest()
    {
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // pageNumber * pageSize > int.MaxValue
        var response = await _client.GetAsync($"/api/notifications?pageNumber={int.MaxValue}&pageSize=20");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(TestJsonOptions.CaseInsensitive);
        Assert.That(problem, Is.Not.Null);
        Assert.That(problem!.Status, Is.EqualTo(400));
    }

    [Test]
    public async Task OpenNotification_ForeignOrNotFound_ShouldReturn404NotFound()
    {
        var (token1, _, _, _, user1Id) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (token2, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var client2 = _factory.CreateClient();
        client2.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token2);

        Guid notifId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var notif = Notification.Create(user1Id, "TaskDue", "User 1 notif", DateTimeOffset.UtcNow);
            db.Notifications.Add(notif);
            await db.SaveChangesAsync();
            notifId = notif.Id;
        }

        var response = await client2.PostAsync($"/api/notifications/{notifId}/open", null);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(TestJsonOptions.CaseInsensitive);
        Assert.That(problem, Is.Not.Null);
        Assert.That(problem!.Extensions["errorCode"]?.ToString(), Is.EqualTo(NotificationErrors.NotFoundCode));
    }

    [Test]
    public async Task OpenNotification_MissingTarget_ShouldMarkReadAndReturnUnavailable()
    {
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        Guid notifId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var notif = Notification.Create(userId, "TaskDue", "Care task missing", DateTimeOffset.UtcNow, "CareTask", Guid.NewGuid());
            db.Notifications.Add(notif);
            await db.SaveChangesAsync();
            notifId = notif.Id;
        }

        var response = await _client.PostAsync($"/api/notifications/{notifId}/open", null);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var result = await response.Content.ReadFromJsonAsync<OpenNotificationResultResponse>(TestJsonOptions.CaseInsensitive);
        Assert.That(result, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(result!.TargetAvailability, Is.EqualTo("Unavailable"));
            Assert.That(result.Target, Is.Null);
            Assert.That(result.IsRead, Is.True);
        });
    }

    [Test]
    public async Task OpenNotification_UnsupportedTargetType_ShouldMarkReadAndReturnUnsupportedType()
    {
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        Guid notifId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var notif = Notification.Create(userId, "Alert", "Alert content", DateTimeOffset.UtcNow, "NonExistentType", Guid.NewGuid());
            db.Notifications.Add(notif);
            await db.SaveChangesAsync();
            notifId = notif.Id;
        }

        var response = await _client.PostAsync($"/api/notifications/{notifId}/open", null);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var result = await response.Content.ReadFromJsonAsync<OpenNotificationResultResponse>(TestJsonOptions.CaseInsensitive);
        Assert.That(result, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(result!.TargetAvailability, Is.EqualTo("UnsupportedType"));
            Assert.That(result.Target, Is.Null);
            Assert.That(result.IsRead, Is.True);
        });
    }

    [Test]
    public async Task OpenNotification_ValidTarget_ShouldMarkReadAndReturnAvailableWithTargetProjection()
    {
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        Guid notifId;
        Guid seasonId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var (_, _, _, season, _, _) = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, userId, "NOTIF_TGT");
            seasonId = season.Id;

            var notif = Notification.Create(userId, "SeasonStarted", "Season started", DateTimeOffset.UtcNow, "CropSeason", seasonId);
            db.Notifications.Add(notif);
            await db.SaveChangesAsync();
            notifId = notif.Id;
        }

        var response = await _client.PostAsync($"/api/notifications/{notifId}/open", null);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var result = await response.Content.ReadFromJsonAsync<OpenNotificationResultResponse>(TestJsonOptions.CaseInsensitive);
        Assert.That(result, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(result!.TargetAvailability, Is.EqualTo("Available"));
            Assert.That(result.Target, Is.Not.Null);
            Assert.That(result.Target!.RecordId, Is.EqualTo(seasonId));
            Assert.That(result.IsRead, Is.True);
        });

        // Re-open idempotency check
        var secondResponse = await _client.PostAsync($"/api/notifications/{notifId}/open", null);
        Assert.That(secondResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var secondResult = await secondResponse.Content.ReadFromJsonAsync<OpenNotificationResultResponse>(TestJsonOptions.CaseInsensitive);
        Assert.That(secondResult!.IsRead, Is.True);
    }
}
