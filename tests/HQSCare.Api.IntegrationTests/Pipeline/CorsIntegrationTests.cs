using System.Net;
using System.Net.Http.Json;
using HQSCare.Api.IntegrationTests.Common;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Pipeline;

[TestFixture]
public class CorsIntegrationTests
{
    [Test]
    public async Task RateLimitedRequest_WithValidOrigin_ExposesRetryAfterAndAllowsCredentials()
    {
        using var factory = new CustomWebApplicationFactory(permitLimit: 1);
        using var client = factory.CreateClient();

        const string origin = "http://localhost:4200";
        var payload = new { Email = "cors_test@hqscare.com", Password = "SomePassword123!" };

        using var request1 = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = JsonContent.Create(payload)
        };
        request1.Headers.Add("Origin", origin);

        var response1 = await client.SendAsync(request1);
        Assert.That(response1.StatusCode, Is.Not.EqualTo(HttpStatusCode.TooManyRequests));

        using var request2 = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = JsonContent.Create(payload)
        };
        request2.Headers.Add("Origin", origin);

        var response2 = await client.SendAsync(request2);

        Assert.Multiple(() =>
        {
            Assert.That(response2.StatusCode, Is.EqualTo(HttpStatusCode.TooManyRequests));
            Assert.That(response2.Headers.RetryAfter, Is.Not.Null, "Retry-After header must be present on 429");

            Assert.That(response2.Headers.Contains("Access-Control-Allow-Origin"), Is.True, "Access-Control-Allow-Origin must be present");
            Assert.That(response2.Headers.GetValues("Access-Control-Allow-Origin").FirstOrDefault(), Is.EqualTo(origin));

            Assert.That(response2.Headers.Contains("Access-Control-Allow-Credentials"), Is.True, "Access-Control-Allow-Credentials must be present");
            Assert.That(response2.Headers.GetValues("Access-Control-Allow-Credentials").FirstOrDefault(), Is.EqualTo("true"));

            Assert.That(response2.Headers.Contains("Access-Control-Expose-Headers"), Is.True, "Access-Control-Expose-Headers must be present");
            var exposedHeaders = response2.Headers.GetValues("Access-Control-Expose-Headers").FirstOrDefault() ?? string.Empty;
            Assert.That(exposedHeaders, Does.Contain("Retry-After"), "Access-Control-Expose-Headers must contain Retry-After");
        });
    }

    [Test]
    public async Task WorkerPortalEndpoints_WithAllowedOrigin_ExposesAllContractHeadersWithoutWildcardAndRejectsDisallowedOrigin()
    {
        await using var baseFactory = new CustomWebApplicationFactory(
            redisKeyPrefix: $"cors_wp_hdrs_{System.Guid.NewGuid():N}",
            permitLimit: 5000);
        await using var factory = baseFactory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ForwardedHeaders:KnownProxies:0", "127.0.0.1");

            var keyBytes1 = System.Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("WorkerJoin-Cors-SigningKey-32By!"));
            var keyBytes2 = System.Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("WorkerRecov-Cors-SigningKey-32B!"));
            var keyBytes3 = System.Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("WorkerTask-Cors-SigningKey-32By!"));

            builder.UseSetting("WorkerJwt:Issuer", "HQSCare.WorkerPortal");
            builder.UseSetting("WorkerJwt:WorkerJoin:Audience", "HQSCare.WorkerJoin");
            builder.UseSetting("WorkerJwt:WorkerJoin:LifetimeMinutes", "5");
            builder.UseSetting("WorkerJwt:WorkerJoin:ActiveKid", "join-kid-cors-1");
            builder.UseSetting("WorkerJwt:WorkerJoin:Keys:0:Kid", "join-kid-cors-1");
            builder.UseSetting("WorkerJwt:WorkerJoin:Keys:0:Key", keyBytes1);
            builder.UseSetting("WorkerJwt:WorkerRecovery:Audience", "HQSCare.WorkerRecovery");
            builder.UseSetting("WorkerJwt:WorkerRecovery:LifetimeMinutes", "15");
            builder.UseSetting("WorkerJwt:WorkerRecovery:ActiveKid", "recovery-kid-cors-1");
            builder.UseSetting("WorkerJwt:WorkerRecovery:Keys:0:Kid", "recovery-kid-cors-1");
            builder.UseSetting("WorkerJwt:WorkerRecovery:Keys:0:Key", keyBytes2);
            builder.UseSetting("WorkerJwt:WorkerTask:Audience", "HQSCare.WorkerTask");
            builder.UseSetting("WorkerJwt:WorkerTask:LifetimeHours", "8");
            builder.UseSetting("WorkerJwt:WorkerTask:ActiveKid", "task-kid-cors-1");
            builder.UseSetting("WorkerJwt:WorkerTask:Keys:0:Kid", "task-kid-cors-1");
            builder.UseSetting("WorkerJwt:WorkerTask:Keys:0:Key", keyBytes3);

            builder.ConfigureServices(services =>
            {
                Microsoft.Extensions.DependencyInjection.ServiceCollectionServiceExtensions.AddSingleton<
                    Microsoft.AspNetCore.Hosting.IStartupFilter>(services, new CorsRemoteIpStartupFilter());
            });
        });

        using var client = factory.CreateClient();
        var suffix = System.Guid.NewGuid().ToString("N")[..8];
        var username = $"cors_owner_{suffix}";
        var ownerId = await TestAuthHelpers.SeedUserAsync(
            factory,
            username,
            $"{username}@hqscare.com",
            "StrongPassword123!",
            role: HQSCare.Domain.Constants.Roles.OrchardOwner);

        using var loginResponse = await client.PostAsJsonAsync(
            "/api/auth/login",
            new { Identifier = username, Password = "StrongPassword123!" });
        Assert.That(loginResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var authData = await loginResponse.Content.ReadFromJsonAsync<HQSCare.Application.Features.Auth.Contracts.AuthResponse>(
            TestJsonOptions.CaseInsensitive);
        Assert.That(authData, Is.Not.Null);

        var seeded = await PlantSpatialSeeder.SeedPlantAsync(factory.Services, ownerId);
        System.Guid taskId;
        string taskRowVersionBase64;
        var nowUtc = System.TimeProvider.System.GetUtcNow();

        using (var scope = Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.CreateScope(factory.Services))
        {
            var db = Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions
                .GetRequiredService<HQSCare.Infrastructure.Persistence.ApplicationDbContext>(scope.ServiceProvider);
            var zone = db.Set<HQSCare.Domain.Entities.Zone>()
                .Where(z => z.MemberOrchardId == seeded.OrchardId)
                .Single();
            var today = PlantSpatialSeeder.VietnamToday();

            var lifecycle = HQSCare.Domain.Entities.VarietyLifecycle.Create(seeded.OrchardId, seeded.VarietyId, today, 1).Value;
            var lStage = lifecycle.AddLifecycleStage(10, "Productive").Value;
            var sStage = lStage.AddSeasonalStage(10, "Flowering").Value;
            db.Set<HQSCare.Domain.Entities.VarietyLifecycle>().Add(lifecycle);
            await db.SaveChangesAsync();

            var season = HQSCare.Domain.Entities.CropSeason.Create(
                zone.Id, seeded.VarietyId, lStage.Id, lifecycle.Id, sStage.Id,
                $"CS-{suffix}", today, baselineLifecycle: lifecycle, zone: zone).Value;
            var stage = season.AddStage(sStage.Id, 10, "Stage 1", today.AddDays(30)).Value;
            var task = HQSCare.Domain.Entities.CareTask.CreateRoutine(
                seeded.OrchardId,
                season.Id,
                stage.Id,
                HQSCare.Domain.Enums.CareTaskTargetScope.Zone,
                today.AddDays(1),
                HQSCare.Domain.Enums.CareTaskExecutionMethod.Worker,
                cropSeason: season,
                cropSeasonStage: stage,
                targetZoneId: zone.Id,
                targetZone: zone).Value;

            db.Set<HQSCare.Domain.Entities.CropSeason>().Add(season);
            db.CareTasks.Add(task);
            await db.SaveChangesAsync();

            taskId = task.Id;
            taskRowVersionBase64 = HQSCare.Application.Features.Orchards.Common.RowVersionHelper.ToBase64(task.RowVersion);
        }

        using var inviteRequest = new System.Net.Http.HttpRequestMessage(
            System.Net.Http.HttpMethod.Post,
            $"/api/care-tasks/{taskId}/worker-invitation");
        inviteRequest.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", authData!.AccessToken);
        inviteRequest.Content = JsonContent.Create(new { rowVersion = taskRowVersionBase64 });
        using var inviteResp = await client.SendAsync(inviteRequest, System.Threading.CancellationToken.None);
        Assert.That(inviteResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var inviteDto = await inviteResp.Content.ReadFromJsonAsync<HQSCare.Application.Features.WorkerPortal.Contracts.WorkerInvitationResponse>(
            TestJsonOptions.CaseInsensitive);
        var rawToken = System.Uri.UnescapeDataString(
            inviteDto!.InvitationUrl.Split("token=", 2, System.StringSplitOptions.None)[1].Split('&', 2)[0]);

        using var bootResp = await client.PostAsJsonAsync("/api/worker-portal/bootstrap", new { invitationToken = rawToken });
        Assert.That(bootResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var bootDto = await bootResp.Content.ReadFromJsonAsync<HQSCare.Application.Features.WorkerPortal.Contracts.WorkerBootstrapResponse>(
            TestJsonOptions.CaseInsensitive);

        using var joinRequest = new System.Net.Http.HttpRequestMessage(
            System.Net.Http.HttpMethod.Post,
            $"/api/worker-portal/tasks/{taskId}/join");
        joinRequest.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", bootDto!.AccessToken);
        joinRequest.Content = JsonContent.Create(new { name = "CORS Worker", phoneNumber = $"090{suffix}" });
        using var joinResp = await client.SendAsync(joinRequest, System.Threading.CancellationToken.None);
        Assert.That(joinResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var sessionDto = await joinResp.Content.ReadFromJsonAsync<HQSCare.Application.Features.WorkerPortal.Contracts.WorkerJoinSessionResponse>(
            TestJsonOptions.CaseInsensitive);

        string expectedHistoryRv;
        using (var scope = Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.CreateScope(factory.Services))
        {
            var db = Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions
                .GetRequiredService<HQSCare.Infrastructure.Persistence.ApplicationDbContext>(scope.ServiceProvider);
            var dbTask = db.CareTasks.Where(t => t.Id == taskId).Single();
            expectedHistoryRv = HQSCare.Application.Features.Orchards.Common.RowVersionHelper.ToBase64(dbTask.RowVersion);

            var dataset = HQSCare.Domain.Entities.CareTaskCompletionDataset.CreateBuilding(taskId, dbTask.CompletionRevision, nowUtc);
            dataset.Seal();
            dataset.ValidateAndMarkValidated("digest-cors-ready", "v1", historyCount: 1, hasCurrent: true);
            dataset.Publish(taskId, "digest-cors-ready", nowUtc);

            var head = HQSCare.Domain.Entities.CareTaskCompletionProjectionHead.CreateNotReady(taskId, nowUtc);
            head.PublishDataset(dataset.Id, dbTask.CompletionRevision, historyCount: 1, hasCurrent: true, nowUtc);

            var currentRecord = HQSCare.Domain.Entities.CareTaskCompletionProjectionRecord.CreateCurrent(
                dataset.Id, nowUtc, sessionDto!.WorkerId, 0,
                completionNotesIsNull: true, completionNotesChunkCount: 0,
                reworkReasonIsNull: true, reworkReasonChunkCount: 0);
            var historyRecord = HQSCare.Domain.Entities.CareTaskCompletionProjectionRecord.CreateHistory(
                dataset.Id, 0, nowUtc.AddDays(-1), sessionDto.WorkerId, 0,
                completionNotesIsNull: true, completionNotesChunkCount: 0,
                reworkReasonIsNull: true, reworkReasonChunkCount: 0,
                reworkRequestedAt: null, reworkRequestedByUserId: null);

            db.Set<HQSCare.Domain.Entities.CareTaskCompletionDataset>().Add(dataset);
            db.Set<HQSCare.Domain.Entities.CareTaskCompletionProjectionHead>().Add(head);
            await db.Set<HQSCare.Domain.Entities.CareTaskCompletionProjectionRecord>().AddRangeAsync(currentRecord, historyRecord);
            await db.SaveChangesAsync();
        }

        var historyPath = $"/api/worker-portal/tasks/{taskId}/completion-history?historyRowVersion={System.Uri.EscapeDataString(expectedHistoryRv)}&pageNumber=1&pageSize=20";
        var currentPath = $"/api/worker-portal/tasks/{taskId}/current-completion";

        using var historyRequest = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Get, historyPath);
        historyRequest.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", sessionDto!.AccessToken);
        historyRequest.Headers.Add("Origin", "http://localhost:4200");
        using var historyResponse = await client.SendAsync(historyRequest, System.Threading.CancellationToken.None);

        using var currentRequest = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Get, currentPath);
        currentRequest.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", sessionDto.AccessToken);
        currentRequest.Headers.Add("Origin", "http://localhost:4200");
        using var currentResponse = await client.SendAsync(currentRequest, System.Threading.CancellationToken.None);

        using var disallowedRequest = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Get, historyPath);
        disallowedRequest.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", sessionDto.AccessToken);
        disallowedRequest.Headers.Add("Origin", "http://untrusted-origin.com");
        using var disallowedResponse = await client.SendAsync(disallowedRequest, System.Threading.CancellationToken.None);

        var allowOriginValues = historyResponse.Headers.TryGetValues("Access-Control-Allow-Origin", out var originHeaders)
            ? originHeaders.ToArray()
            : [];
        var allowCredentials = historyResponse.Headers.TryGetValues("Access-Control-Allow-Credentials", out var credHeaders)
            ? string.Join(",", credHeaders)
            : string.Empty;
        var historyExposedRaw = historyResponse.Headers.TryGetValues("Access-Control-Expose-Headers", out var exposedHeaders1)
            ? string.Join(",", exposedHeaders1)
            : string.Empty;
        var currentExposedRaw = currentResponse.Headers.TryGetValues("Access-Control-Expose-Headers", out var exposedHeaders2)
            ? string.Join(",", exposedHeaders2)
            : string.Empty;
        var historyExposedTokens = historyExposedRaw
            .Split(',', System.StringSplitOptions.RemoveEmptyEntries | System.StringSplitOptions.TrimEntries);
        var currentExposedTokens = currentExposedRaw
            .Split(',', System.StringSplitOptions.RemoveEmptyEntries | System.StringSplitOptions.TrimEntries);

        string[] expectedOrigin = ["http://localhost:4200"];
        Assert.Multiple(() =>
        {
            Assert.That(historyResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(currentResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(disallowedResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

            Assert.That(allowOriginValues, Is.EqualTo(expectedOrigin));
            Assert.That(allowOriginValues, Does.Not.Contain("*"));
            Assert.That(allowCredentials, Is.EqualTo("true"));

            Assert.That(historyExposedTokens, Has.Some.EqualTo("Retry-After").IgnoreCase);
            Assert.That(historyExposedTokens, Has.Some.EqualTo("Location").IgnoreCase);
            Assert.That(historyExposedTokens, Has.Some.EqualTo("X-Task-RowVersion").IgnoreCase);
            Assert.That(historyExposedTokens, Has.Some.EqualTo("X-History-RowVersion").IgnoreCase);
            Assert.That(historyExposedTokens, Has.None.EqualTo("*"));

            Assert.That(currentExposedTokens, Has.Some.EqualTo("X-History-RowVersion").IgnoreCase);
            Assert.That(currentExposedTokens, Has.None.EqualTo("*"));

            Assert.That(historyResponse.Headers.TryGetValues("X-History-RowVersion", out var actualHistoryRv), Is.True);
            Assert.That(actualHistoryRv!.Single(), Is.EqualTo(expectedHistoryRv));
            Assert.That(currentResponse.Headers.TryGetValues("X-History-RowVersion", out var actualCurrentRv), Is.True);
            Assert.That(actualCurrentRv!.Single(), Is.EqualTo(expectedHistoryRv));
            Assert.That(historyResponse.Headers.CacheControl?.NoStore, Is.True);
            Assert.That(currentResponse.Headers.CacheControl?.NoStore, Is.True);

            Assert.That(disallowedResponse.Headers.Contains("Access-Control-Allow-Origin"), Is.False);
            Assert.That(disallowedResponse.Headers.Contains("Access-Control-Expose-Headers"), Is.False);
        });
    }

    private sealed class CorsRemoteIpStartupFilter : Microsoft.AspNetCore.Hosting.IStartupFilter
    {
        public System.Action<Microsoft.AspNetCore.Builder.IApplicationBuilder> Configure(
            System.Action<Microsoft.AspNetCore.Builder.IApplicationBuilder> next)
        {
            return app =>
            {
                app.Use(reqNext => context =>
                {
                    context.Connection.RemoteIpAddress ??= IPAddress.Parse("127.0.0.1");
                    return reqNext(context);
                });
                next(app);
            };
        }
    }
}
