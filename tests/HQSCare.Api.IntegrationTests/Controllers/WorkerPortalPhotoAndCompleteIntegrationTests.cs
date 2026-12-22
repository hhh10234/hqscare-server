using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Data.Common;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.WorkerPortal.Contracts;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Infrastructure.Options;
using HQSCare.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NUnit.Framework;
using HQSCare.Application.Features.WorkerPortal.Validation;

namespace HQSCare.Api.IntegrationTests.Controllers;

/// <summary>
/// End-to-end wire HTTP, SQL Server, LocalFileStorage, and lock/transaction observer integration tests
/// for Worker Portal Slice 57C (W11 streaming photo upload, W12 private binary download including E3.O owner-origin
/// referenced photos, W13 task completion, session revocation before/after finalize, and envelope/size bounds).
/// Covers IT-WPT-022..027 and IT-WPT-039..041 per SPEC §3.2-3.3, §5.3-5.4, §6, §8.2.
/// </summary>
[TestFixture]
[NonParallelizable]
public sealed partial class WorkerPortalPhotoAndCompleteIntegrationTests
{
    private const long _tenMiB = 10L * 1024 * 1024;
    private const long _twelveMiB = 12L * 1024 * 1024;
    private const long _tenGiB = 10L * 1024 * 1024 * 1024;
    private static readonly DateTimeOffset _baseUtc = new(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);

    private SettableTimeProvider _timeProvider = null!;
    private PortalPhotoTestHarness _harness = null!;
    private SqlTransactionObserverInterceptor _sqlTxObserver = null!;
    private string _storageRoot = null!;
    private CustomWebApplicationFactory _baseFactory = null!;
    private WebApplicationFactory<Program> _factory = null!;
    private HttpClient _client = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        _timeProvider = new SettableTimeProvider(_baseUtc);
        _harness = new PortalPhotoTestHarness();
        _sqlTxObserver = new SqlTransactionObserverInterceptor(_harness);
        _storageRoot = Path.Combine(Path.GetTempPath(), $"hqscare-wpt57c-it-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_storageRoot);

        _baseFactory = new CustomWebApplicationFactory(
            redisKeyPrefix: $"wpt57c-it-{Guid.NewGuid():N}",
            permitLimit: 5000,
            timeProvider: _timeProvider);

        _factory = _baseFactory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ForwardedHeaders:KnownProxies:0", "127.0.0.1");
            builder.UseSetting("LocalFileStorage:BasePath", _storageRoot);

            builder.ConfigureAppConfiguration((_, config) =>
            {
                var keyBytes1 = Convert.ToBase64String(Encoding.UTF8.GetBytes("WorkerJoin-57C-SigningKey-32Byte"));
                var keyBytes2 = Convert.ToBase64String(Encoding.UTF8.GetBytes("WorkerRecov-57C-SigningKey-32Byt"));
                var keyBytes3 = Convert.ToBase64String(Encoding.UTF8.GetBytes("WorkerTask-57C-SigningKey-32Byte"));

                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["WorkerJwt:Issuer"] = "HQSCare.WorkerPortal",
                    ["WorkerJwt:WorkerJoin:Audience"] = "HQSCare.WorkerJoin",
                    ["WorkerJwt:WorkerJoin:LifetimeMinutes"] = "5",
                    ["WorkerJwt:WorkerJoin:ActiveKid"] = "join-kid-57c-1",
                    ["WorkerJwt:WorkerJoin:Keys:0:Kid"] = "join-kid-57c-1",
                    ["WorkerJwt:WorkerJoin:Keys:0:Key"] = keyBytes1,
                    ["WorkerJwt:WorkerRecovery:Audience"] = "HQSCare.WorkerRecovery",
                    ["WorkerJwt:WorkerRecovery:LifetimeMinutes"] = "15",
                    ["WorkerJwt:WorkerRecovery:ActiveKid"] = "recovery-kid-57c-1",
                    ["WorkerJwt:WorkerRecovery:Keys:0:Kid"] = "recovery-kid-57c-1",
                    ["WorkerJwt:WorkerRecovery:Keys:0:Key"] = keyBytes2,
                    ["WorkerJwt:WorkerTask:Audience"] = "HQSCare.WorkerTask",
                    ["WorkerJwt:WorkerTask:LifetimeHours"] = "8",
                    ["WorkerJwt:WorkerTask:ActiveKid"] = "task-kid-57c-1",
                    ["WorkerJwt:WorkerTask:Keys:0:Kid"] = "task-kid-57c-1",
                    ["WorkerJwt:WorkerTask:Keys:0:Key"] = keyBytes3
                });
            });

            builder.ConfigureServices(services =>
            {
                services.AddSingleton<IStartupFilter>(new LocalRemoteIpStartupFilter(IPAddress.Parse("127.0.0.1")));
                services.AddSingleton<IInterceptor>(_sqlTxObserver);
                DecorateService<HQSCare.Application.Features.WorkerPortal.IWorkerReworkProjection>(services, (inner, _) => new ProjectionFault(inner, () => _simulatePublicationFault && ++_injectedFaults > 0));
                DecorateService<IFileStorage>(services, (inner, _) => new HookableFileStorage(inner, _harness));
                DecorateService<IWorkerPortalTransactionFactory>(services, (inner, _) => new SpyTransactionFactory(inner, _harness));
                services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
                {
                    options.TokenValidationParameters.LifetimeValidator = (notBefore, expires, _, _) =>
                    {
                        if (!expires.HasValue)
                        {
                            return false;
                        }

                        var now = _timeProvider.GetUtcNow().UtcDateTime;
                        return now < expires.Value && (!notBefore.HasValue || notBefore.Value <= now);
                    };
                });
            });
        });

        _client = _factory.CreateClient();
    }

    [OneTimeTearDown]
    public async Task OneTimeTearDownAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
        await _baseFactory.DisposeAsync();

        if (Directory.Exists(_storageRoot))
        {
            try
            {
                Directory.Delete(_storageRoot, recursive: true);
            }
            catch
            {
                // Best-effort cleanup of temp storage directory
            }
        }
    }

    [SetUp]
    public async Task SetUpAsync()
    {
        _harness.Reset();
        _client.DefaultRequestHeaders.Authorization = null;
        _timeProvider.SetUtcNow(_baseUtc);
        await ResetStorageAccountingAsync();
    }

    [TearDown]
    public async Task TearDownAsync()
    {
        _harness.Reset();
        _client.DefaultRequestHeaders.Authorization = null;
        await ResetStorageAccountingAsync();
    }

    #region IT-WPT-022..023: Photo Upload Two-Phase Lease & Private Stream Download (W11, W12)

    [Test]
    public async Task IT_WPT_022_UploadWorkerPhoto_ExecutesTwoPhaseLeaseWithZeroSqlLocksDuringTransfer_EnforcesSizeAndEnvelopeLimits_AndReturns201()
    {
        var (_, _, _, taskId, _) = await SeedOpenTaskAsync(startTask: true);
        var (workerToken, workerSid, workerId) = await JoinWorkerAsync(taskId, "Tran Van Upload", "0903111222");

        var jpegBytes = CreateValidStaticJpegBytes();
        _harness.ResetObservations();

        using var uploadResp = await PostWorkerPhotoAsync(taskId, workerToken, jpegBytes, "field-1.jpg", "image/jpeg", $"idem-022-{Guid.NewGuid():N}");
        var uploadBody = await uploadResp.Content.ReadAsStringAsync();

        Assert.That(uploadResp.StatusCode, Is.EqualTo(HttpStatusCode.Created), $"Expected 201 Created, got {uploadResp.StatusCode}: {uploadBody}");
        AssertSecurityHeaders(uploadResp);

        var dto = JsonSerializer.Deserialize<WorkerAttachmentResponse>(uploadBody, TestJsonOptions.CaseInsensitive);
        Assert.That(dto, Is.Not.Null);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var attachment = await db.Attachments.AsNoTracking().SingleOrDefaultAsync(a => a.Id == dto!.Id);
            var binding = await db.Set<WorkerPhotoBinding>().AsNoTracking().SingleOrDefaultAsync(b => b.AttachmentId == dto!.Id);
            var reservation = await db.Set<TaskPhotoUploadReservation>().AsNoTracking().SingleOrDefaultAsync(r => r.AttachmentId == dto!.Id);

            Assert.Multiple(() =>
            {
                Assert.That(dto!.Id, Is.Not.EqualTo(Guid.Empty));
                Assert.That(dto.TaskId, Is.EqualTo(taskId));
                Assert.That(dto.FileName, Is.EqualTo("field-1.jpg"));
                Assert.That(dto.FileSize, Is.EqualTo(jpegBytes.LongLength));
                Assert.That(dto.ContentType, Is.EqualTo("image/jpeg"));
                Assert.That(dto.Width, Is.GreaterThan(0));
                Assert.That(dto.Height, Is.GreaterThan(0));
                Assert.That(dto.DownloadUrl, Is.EqualTo($"/api/worker-portal/tasks/{taskId}/photos/{dto.Id}"));
                Assert.That(uploadResp.Headers.Location?.ToString(), Does.EndWith($"/api/worker-portal/tasks/{taskId}/photos/{dto.Id}"));

                Assert.That(_harness.MaxActiveCoordinatorTxDuringBlobUpload, Is.EqualTo(0), "Coordinator SQL transaction must NOT remain open across blob stream upload.");
                Assert.That(_harness.MaxActiveDbTxDuringBlobUpload, Is.EqualTo(0), "Database transaction must NOT remain open across blob stream upload.");
                Assert.That(_harness.MaxActiveAppLocksDuringBlobUpload, Is.EqualTo(0), "SQL sp_getapplock must NOT be held across blob stream upload.");
                Assert.That(_harness.CoordinatorTxBeginCount, Is.GreaterThanOrEqualTo(2), "Protocol must execute separate Acquire and Finalize SQL transactions.");

                Assert.That(attachment, Is.Not.Null);
                Assert.That(attachment!.ActorType, Is.EqualTo(ActorType.WorkerToken));
                Assert.That(attachment.UploadedBy, Is.Null);
                Assert.That(attachment.EntityType, Is.EqualTo("CareTask"));
                Assert.That(attachment.EntityId, Is.EqualTo(taskId));

                Assert.That(binding, Is.Not.Null);
                Assert.That(binding!.CareTaskId, Is.EqualTo(taskId));
                Assert.That(binding.WorkerId, Is.EqualTo(workerId));
                Assert.That(binding.WorkerSessionId, Is.EqualTo(workerSid));
                Assert.That(binding.InvitationGeneration, Is.EqualTo(1));

                Assert.That(reservation, Is.Not.Null);
                Assert.That(reservation!.Status, Is.EqualTo(UploadReservationStatus.Committed));
            });
        }

        // Size & binary bounds: < 1 KiB (512 bytes) -> 400 InvalidBinaryFormat
        var tinyPng = new byte[512];
        Array.Copy(CreateValidStaticPngBytes(16, 16), tinyPng, Math.Min(tinyPng.Length, 32));
        using (var tinyResp = await PostWorkerPhotoAsync(taskId, workerToken, tinyPng, "tiny.png", "image/png"))
        {
            await AssertProblemErrorAsync(tinyResp, HttpStatusCode.BadRequest, CareTaskErrors.PhotoAttachment.InvalidBinaryFormat.Code);
        }

        // > 10 MiB (within 12 MiB multipart envelope) -> 400 InvalidBinaryFormat
        var overTenMiB = new byte[_tenMiB + 1024];
        var pngHeader = CreateValidStaticPngBytes(16, 16);
        Array.Copy(pngHeader, overTenMiB, Math.Min(pngHeader.Length, overTenMiB.Length));
        using (var overTenResp = await PostWorkerPhotoAsync(taskId, workerToken, overTenMiB, "over-10mb.png", "image/png"))
        {
            await AssertProblemErrorAsync(overTenResp, HttpStatusCode.BadRequest, CareTaskErrors.PhotoAttachment.InvalidBinaryFormat.Code);
        }

        // Invalid magic bytes -> 400 InvalidBinaryFormat
        var badMagic = Encoding.ASCII.GetBytes(new string('Z', 2048));
        using (var badMagicResp = await PostWorkerPhotoAsync(taskId, workerToken, badMagic, "text.jpg", "image/jpeg"))
        {
            await AssertProblemErrorAsync(badMagicResp, HttpStatusCode.BadRequest, CareTaskErrors.PhotoAttachment.InvalidBinaryFormat.Code);
        }

        // Multipart envelope > 12 MiB -> 413 RequestEntityTooLarge ProblemDetails
        var overEnvelope = new byte[_twelveMiB + 8192];
        Array.Copy(pngHeader, overEnvelope, Math.Min(pngHeader.Length, overEnvelope.Length));
        using (var tooLargeResp = await PostWorkerPhotoAsync(taskId, workerToken, overEnvelope, "huge-envelope.png", "image/png"))
        {
            Assert.Multiple(() =>
            {
                Assert.That(tooLargeResp.StatusCode, Is.EqualTo(HttpStatusCode.RequestEntityTooLarge));
                Assert.That(tooLargeResp.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
            });
        }
    }

    [Test]
    public async Task UploadWorkerPhoto_CompetingCapacityGuardsAndReplay_KeepAdmissionOrderAndLedger()
    {
        var (_, _, _, taskId, _) = await SeedOpenTaskAsync(startTask: true);
        var (workerToken, _, _) = await JoinWorkerAsync(taskId, "Tran Worker Quota", "0903111224");
        var jpegBytes = CreateValidStaticJpegBytes();
        var committedKey = $"idem-quota-{Guid.NewGuid():N}";

        var utcToday = DateOnly.FromDateTime(_timeProvider.GetUtcNow().UtcDateTime);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await db.StorageVolumeAccountings.Where(x => x.Id == 1)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.MaxVolumeBytes, _tenMiB));
        await db.Set<DailyStorageIngestionLedger>().AddAsync(DailyStorageIngestionLedger.Create(utcToday, 0, _tenMiB));
        await db.SaveChangesAsync();

        using var upload = await PostWorkerPhotoAsync(taskId, workerToken, jpegBytes, "field.jpg", "image/jpeg", committedKey);
        Assert.That(upload.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        var baseline = await db.StorageVolumeAccountings.AsNoTracking().SingleAsync();
        var dailyBaseline = await db.Set<DailyStorageIngestionLedger>().AsNoTracking().SingleAsync(x => x.DateUtc == utcToday);
        Assert.That(dailyBaseline.IngestedBytes, Is.EqualTo(_tenMiB));

        await db.StorageVolumeAccountings.Where(x => x.Id == 1)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.MaxVolumeBytes, baseline.TotalAllocatedBytes)
                .SetProperty(x => x.LastObservedMetricTimestamp, (DateTimeOffset?)null));
        await db.Set<DailyStorageIngestionLedger>().Where(x => x.DateUtc == utcToday)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.MaxDailyIngestionBytes, dailyBaseline.IngestedBytes));

        using var physical = await PostWorkerPhotoAsync(taskId, workerToken, jpegBytes, "physical.jpg", "image/jpeg");
        await AssertProblemErrorAsync(physical, HttpStatusCode.ServiceUnavailable, StorageErrors.CapacityUnknownOrExceeded.Code);

        using var replay = await PostWorkerPhotoAsync(taskId, workerToken, jpegBytes, "field.jpg", "image/jpeg", committedKey);
        Assert.That(replay.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var now = _timeProvider.GetUtcNow();
        await db.StorageVolumeAccountings.Where(x => x.Id == 1)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.LastObservedMetricTimestamp, (DateTimeOffset?)now));
        using var logical = await PostWorkerPhotoAsync(taskId, workerToken, jpegBytes, "logical.jpg", "image/jpeg");
        await AssertProblemErrorAsync(logical, HttpStatusCode.InsufficientStorage, StorageErrors.CapacityUnknownOrExceeded.Code);

        await db.StorageVolumeAccountings.Where(x => x.Id == 1)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.MaxVolumeBytes, _tenGiB));
        using var daily = await PostWorkerPhotoAsync(taskId, workerToken, jpegBytes, "daily.jpg", "image/jpeg");
        await AssertProblemErrorAsync(daily, HttpStatusCode.TooManyRequests, StorageErrors.DailyIngestionCeilingExceeded.Code);

        using var readbackScope = _factory.Services.CreateScope();
        var readback = readbackScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var accounting = await readback.StorageVolumeAccountings.AsNoTracking().SingleAsync();
        var ledger = await readback.Set<DailyStorageIngestionLedger>().AsNoTracking().SingleAsync(x => x.DateUtc == utcToday);
        var reservations = await readback.Set<TaskPhotoUploadReservation>().CountAsync(x => x.TaskId == taskId);
        Assert.Multiple(() =>
        {
            Assert.That(accounting.TotalAllocatedBytes, Is.EqualTo(baseline.TotalAllocatedBytes));
            Assert.That(accounting.OutstandingWriterLiabilityBytes, Is.EqualTo(baseline.OutstandingWriterLiabilityBytes));
            Assert.That(ledger.IngestedBytes, Is.EqualTo(dailyBaseline.IngestedBytes));
            Assert.That(reservations, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task StorageTelemetryWriter_WorkerUploadRejectsStaleAndThresholdTelemetryUntilFresh()
    {
        var (_, _, _, taskId, _) = await SeedOpenTaskAsync(startTask: true);
        var (workerToken, _, _) = await JoinWorkerAsync(taskId, "Worker Physical Telemetry", "0903111225");
        var jpegBytes = CreateValidStaticJpegBytes();
        var now = _timeProvider.GetUtcNow();
        var utcToday = DateOnly.FromDateTime(now.UtcDateTime);
        var photoStorage = _factory.Services.GetRequiredService<IOptions<PhotoStorageOptions>>().Value;

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var baseline = await db.StorageVolumeAccountings.AsNoTracking().SingleAsync();
        await db.Set<DailyStorageIngestionLedger>().AddAsync(DailyStorageIngestionLedger.Create(utcToday, 0, _tenMiB));
        await db.SaveChangesAsync();

        Task<int> SetPhysicalObservationAsync(long bytes, DateTimeOffset observedAt) =>
            db.StorageVolumeAccountings.Where(x => x.Id == 1)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.LastPhysicalBytesObserved, (long?)bytes)
                    .SetProperty(x => x.LastObservedMetricTimestamp, (DateTimeOffset?)observedAt)
                    .SetProperty(x => x.LastTelemetryPolledAt, (DateTimeOffset?)now));

        await SetPhysicalObservationAsync(0L, now.AddHours(-2).AddSeconds(-1));
        using var stale = await PostWorkerPhotoAsync(taskId, workerToken, jpegBytes, "stale.jpg", "image/jpeg");
        await AssertProblemErrorAsync(stale, HttpStatusCode.ServiceUnavailable, StorageErrors.CapacityUnknownOrExceeded.Code);

        await SetPhysicalObservationAsync(photoStorage.MaxPhysicalThresholdBytes, now);
        using var threshold = await PostWorkerPhotoAsync(taskId, workerToken, jpegBytes, "threshold.jpg", "image/jpeg");
        await AssertProblemErrorAsync(threshold, HttpStatusCode.ServiceUnavailable, StorageErrors.CapacityUnknownOrExceeded.Code);

        using var readbackScope = _factory.Services.CreateScope();
        var readback = readbackScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var accounting = await readback.StorageVolumeAccountings.AsNoTracking().SingleAsync();
        var ledger = await readback.Set<DailyStorageIngestionLedger>().AsNoTracking().SingleAsync(x => x.DateUtc == utcToday);
        var taskReservations = readback.Set<TaskPhotoUploadReservation>().Where(x => x.TaskId == taskId);
        var reservations = await taskReservations.CountAsync();
        Assert.Multiple(() =>
        {
            Assert.That(accounting.TotalAllocatedBytes, Is.EqualTo(baseline.TotalAllocatedBytes));
            Assert.That(accounting.OutstandingWriterLiabilityBytes, Is.EqualTo(baseline.OutstandingWriterLiabilityBytes));
            Assert.That(ledger.IngestedBytes, Is.Zero);
            Assert.That(reservations, Is.Zero);
        });

        await SetPhysicalObservationAsync(0L, now);
        using var recovered = await PostWorkerPhotoAsync(taskId, workerToken, jpegBytes, "recovered.jpg", "image/jpeg");
        Assert.That(recovered.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        var recoveredLedger = await readback.Set<DailyStorageIngestionLedger>().AsNoTracking()
            .SingleAsync(x => x.DateUtc == utcToday);
        var recoveredReservations = await taskReservations.CountAsync();
        Assert.Multiple(() =>
        {
            Assert.That(recoveredLedger.IngestedBytes, Is.EqualTo(_tenMiB));
            Assert.That(recoveredReservations, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task IT_WPT_023_GetWorkerPhoto_StreamsUploadedBinaryForAuthorizedWorker_AndMasksForeignTaskWith404()
    {
        var (_, _, _, taskAId, _) = await SeedOpenTaskAsync(startTask: true);
        var (_, _, _, taskBId, _) = await SeedOpenTaskAsync(startTask: true);

        var (workerTokenA, _, _) = await JoinWorkerAsync(taskAId, "Worker Alpha", "0903222001");
        var (workerTokenB, _, _) = await JoinWorkerAsync(taskBId, "Worker Beta", "0903222002");

        var jpegPayload = CreateValidStaticJpegBytes();
        var uploaded = await UploadWorkerPhotoSuccessfullyAsync(taskAId, workerTokenA, jpegPayload, "task-a.jpg", "image/jpeg");

        // 1) Authorized worker downloads binary stream -> 200 OK + exact bytes
        using var getReqA = new HttpRequestMessage(HttpMethod.Get, $"/api/worker-portal/tasks/{taskAId}/photos/{uploaded.Id}");
        getReqA.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerTokenA);
        getReqA.Headers.Accept.ParseAdd("image/*");
        using var getRespA = await _client.SendAsync(getReqA);
        var downloadedBytes = await getRespA.Content.ReadAsByteArrayAsync();

        AssertSecurityHeaders(getRespA);
        Assert.Multiple(() =>
        {
            Assert.That(getRespA.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(getRespA.Content.Headers.ContentType?.MediaType, Is.EqualTo("image/jpeg"));
            Assert.That(downloadedBytes, Is.EqualTo(jpegPayload));
        });

        // 2) Foreign worker session scoped to Task B attempting to read Task A photo -> 404 CareTask.NotFound
        using var foreignReq = new HttpRequestMessage(HttpMethod.Get, $"/api/worker-portal/tasks/{taskAId}/photos/{uploaded.Id}");
        foreignReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerTokenB);
        foreignReq.Headers.Accept.ParseAdd("*/*");
        using var foreignResp = await _client.SendAsync(foreignReq);
        var foreignBody = await AssertProblemErrorAsync(foreignResp, HttpStatusCode.NotFound, CareTaskErrors.NotFoundCode);
        Assert.That(foreignBody, Does.Not.Contain("care-tasks/"));
    }

    #endregion

    #region IT-WPT-024..027: Worker Complete, Status Guard, Validation & Credential Revocation (W13)

    [Test]
    public async Task IT_WPT_024_CompleteWorkerTask_TransitionsInProgressToCompleted_RotatesRowVersion_RevokesSession_AndMarksPhotosReferenced()
    {
        var (_, _, _, taskId, _) = await SeedOpenTaskAsync(startTask: false);
        var (workerToken, workerSid, workerId) = await JoinWorkerAsync(taskId, "Tran Van Complete", "0903444555");
        var currentRv = await GetLatestTaskRowVersionAsync(taskId);

        // Move Scheduled -> InProgress via progress update
        var inProgressRv = await PostProgressToInProgressAsync(taskId, workerToken, currentRv);

        var photo1 = await UploadWorkerPhotoSuccessfullyAsync(taskId, workerToken, CreateValidStaticPngBytes(64, 64), "done-1.png", "image/png");
        var photo2 = await UploadWorkerPhotoSuccessfullyAsync(taskId, workerToken, CreateValidStaticPngBytes(48, 48), "done-2.png", "image/png");

        using var completeReq = new HttpRequestMessage(HttpMethod.Post, $"/api/worker-portal/tasks/{taskId}/complete");
        completeReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        completeReq.Content = JsonContent.Create(new CompleteWorkerTaskRequest([photo1.Id, photo2.Id], "All rows weeded thoroughly", inProgressRv));

        using var completeResp = await _client.SendAsync(completeReq);
        var completeBody = await completeResp.Content.ReadAsStringAsync();

        Assert.That(completeResp.StatusCode, Is.EqualTo(HttpStatusCode.OK), $"Expected 200 OK on Complete, got {completeResp.StatusCode}: {completeBody}");
        AssertSecurityHeaders(completeResp);

        var completeDto = JsonSerializer.Deserialize<WorkerCompleteTaskResponse>(completeBody, TestJsonOptions.CaseInsensitive);
        Assert.That(completeDto, Is.Not.Null);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var dbTask = await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == taskId);
        var dbSession = await db.WorkerPortalSessions.AsNoTracking().SingleAsync(s => s.Id == workerSid);
        var securityState = await db.WorkerTaskSecurityStates.AsNoTracking().SingleAsync(s => s.CareTaskId == taskId);
        var res1 = await db.Set<TaskPhotoUploadReservation>().AsNoTracking().SingleAsync(r => r.AttachmentId == photo1.Id);
        var res2 = await db.Set<TaskPhotoUploadReservation>().AsNoTracking().SingleAsync(r => r.AttachmentId == photo2.Id);
        var audit = await db.ChangeHistories.AsNoTracking()
            .Where(h => h.EntityId == taskId && h.ActorType == ActorType.WorkerToken)
            .OrderByDescending(h => h.ChangedAt)
            .FirstOrDefaultAsync();

        Assert.Multiple(() =>
        {
            Assert.That(completeDto!.Id, Is.EqualTo(taskId));
            Assert.That(completeDto.Status, Is.EqualTo("Completed"));
            Assert.That(completeDto.StartedAt, Is.Not.Null);
            Assert.That(completeDto.CompletedAt, Is.Not.Null);
            Assert.That(Convert.FromBase64String(completeDto.RowVersion), Has.Length.EqualTo(8));
            Assert.That(completeDto.RowVersion, Is.Not.EqualTo(inProgressRv));
            Assert.That(completeDto.RowVersion, Is.EqualTo(RowVersionHelper.ToBase64(dbTask.RowVersion)));

            Assert.That(dbTask.Status, Is.EqualTo(CareTaskStatus.Completed));
            Assert.That(dbTask.IsInvitationActive, Is.False);
            Assert.That(dbTask.CurrentCompletion, Is.Not.Null);
            Assert.That(dbTask.CurrentCompletion!.CompletedByWorkerId, Is.EqualTo(workerId));
            Assert.That(dbTask.CurrentCompletion.PhotoAttachmentIds, Is.EqualTo(new[] { photo1.Id, photo2.Id }));

            Assert.That(dbSession.State, Is.Not.EqualTo(WorkerSessionState.Active), "Worker session must be revoked upon task completion.");
            Assert.That(securityState.IsClosed, Is.True);
            Assert.That(res1.Status, Is.EqualTo(UploadReservationStatus.Referenced));
            Assert.That(res1.ReferencedAt, Is.Not.Null);
            Assert.That(res2.Status, Is.EqualTo(UploadReservationStatus.Referenced));
            Assert.That(res2.ReferencedAt, Is.Not.Null);

            Assert.That(audit, Is.Not.Null);
            Assert.That(audit!.ActorType, Is.EqualTo(ActorType.WorkerToken));
            Assert.That(audit.ChangedBy, Is.Null);
        });
    }

    [Test]
    public async Task IT_WPT_025_CompleteWorkerTask_WhenTaskIsScheduled_RejectsWith409InvalidStatusTransition()
    {
        var (_, _, _, taskId, _) = await SeedOpenTaskAsync(startTask: false);
        var (workerToken, _, _) = await JoinWorkerAsync(taskId, "Scheduled Completer", "0903666777");
        var currentRv = await GetLatestTaskRowVersionAsync(taskId);

        var photo = await UploadWorkerPhotoSuccessfullyAsync(taskId, workerToken, CreateValidStaticPngBytes(64, 64), "sched.png", "image/png");

        using var req = new HttpRequestMessage(HttpMethod.Post, $"/api/worker-portal/tasks/{taskId}/complete");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        req.Content = JsonContent.Create(new CompleteWorkerTaskRequest([photo.Id], "Trying to skip InProgress", currentRv));

        using var resp = await _client.SendAsync(req);
        await AssertProblemErrorAsync(resp, HttpStatusCode.Conflict, CareTaskErrors.InvalidStatusTransition.Code);
    }

    [Test]
    public async Task IT_WPT_026_CompleteWorkerTask_EnforcesPhotoAttachmentIdsBounds_RequiredLimitAndDuplicates()
    {
        var (_, _, _, taskId, initialRv) = await SeedOpenTaskAsync(startTask: true);
        var (workerToken, _, _) = await JoinWorkerAsync(taskId, "Bounds Checker", "0903777888");

        // 1) Empty array -> 400 CareTask.PhotoAttachmentIds.Required
        using (var emptyReq = new HttpRequestMessage(HttpMethod.Post, $"/api/worker-portal/tasks/{taskId}/complete"))
        {
            emptyReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
            emptyReq.Content = JsonContent.Create(new CompleteWorkerTaskRequest([], null, initialRv));
            using var emptyResp = await _client.SendAsync(emptyReq);
            await AssertValidationProblemAsync(emptyResp, HttpStatusCode.BadRequest, CareTaskValidationCodes.PhotoAttachmentIdsRequired);
        }

        // 2) 11 GUIDs -> 400 CareTask.PhotoAttachmentIds.ExceedsLimit
        var elevenIds = Enumerable.Range(0, 11).Select(_ => Guid.NewGuid()).ToArray();
        using (var limitReq = new HttpRequestMessage(HttpMethod.Post, $"/api/worker-portal/tasks/{taskId}/complete"))
        {
            limitReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
            limitReq.Content = JsonContent.Create(new CompleteWorkerTaskRequest(elevenIds, null, initialRv));
            using var limitResp = await _client.SendAsync(limitReq);
            await AssertValidationProblemAsync(limitResp, HttpStatusCode.BadRequest, CareTaskValidationCodes.PhotoAttachmentIdsExceedsLimit);
        }

        // 3) Duplicate GUIDs -> 400 WorkerPortal.PhotoAttachmentIds.Duplicate
        var dupId = Guid.NewGuid();
        using (var dupReq = new HttpRequestMessage(HttpMethod.Post, $"/api/worker-portal/tasks/{taskId}/complete"))
        {
            dupReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
            dupReq.Content = JsonContent.Create(new CompleteWorkerTaskRequest([dupId, dupId], null, initialRv));
            using var dupResp = await _client.SendAsync(dupReq);
            await AssertValidationProblemAsync(dupResp, HttpStatusCode.BadRequest, WorkerPortalValidationCodes.PhotoAttachmentIdsDuplicate);
        }

        // 4) Guid.Empty element -> 400 WorkerPortal.PhotoAttachmentIds.InvalidItem
        using (var invalidItemReq = new HttpRequestMessage(HttpMethod.Post, $"/api/worker-portal/tasks/{taskId}/complete"))
        {
            invalidItemReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
            invalidItemReq.Content = JsonContent.Create(new CompleteWorkerTaskRequest([Guid.Empty], null, initialRv));
            using var invalidItemResp = await _client.SendAsync(invalidItemReq);
            await AssertValidationProblemAsync(invalidItemResp, HttpStatusCode.BadRequest, WorkerPortalValidationCodes.PhotoAttachmentIdsInvalidItem);
        }
    }

    [Test]
    public async Task IT_WPT_027_CompleteWorkerTask_AfterCompletion_RejectsSubsequentWorkerCallsWith401CredentialRejected()
    {
        var (_, _, _, taskId, _) = await SeedOpenTaskAsync(startTask: true);
        var (workerToken, _, _) = await JoinWorkerAsync(taskId, "Revoked Post Complete", "0903888999");

        var photo = await UploadWorkerPhotoSuccessfullyAsync(taskId, workerToken, CreateValidStaticPngBytes(64, 64), "final.png", "image/png");
        var currentRv = await GetLatestTaskRowVersionAsync(taskId);

        using (var completeReq = new HttpRequestMessage(HttpMethod.Post, $"/api/worker-portal/tasks/{taskId}/complete"))
        {
            completeReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
            completeReq.Content = JsonContent.Create(new CompleteWorkerTaskRequest([photo.Id], "Done", currentRv));
            using var completeResp = await _client.SendAsync(completeReq);
            Assert.That(completeResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }

        // Subsequent progress update, detail read, and upload with same WorkerTask JWT must all fail 401 WorkerPortal.CredentialRejected
        var postRv = await GetLatestTaskRowVersionAsync(taskId);
        using (var progReq = new HttpRequestMessage(HttpMethod.Post, $"/api/worker-portal/tasks/{taskId}/progress-updates"))
        {
            progReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
            progReq.Content = JsonContent.Create(new { note = "After complete", issueFlag = "None", rowVersion = postRv });
            using var progResp = await _client.SendAsync(progReq);
            await AssertProblemErrorAsync(progResp, HttpStatusCode.Unauthorized, WorkerPortalErrors.CredentialRejected.Code);
        }

        using (var detailReq = new HttpRequestMessage(HttpMethod.Get, $"/api/worker-portal/tasks/{taskId}"))
        {
            detailReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
            using var detailResp = await _client.SendAsync(detailReq);
            await AssertProblemErrorAsync(detailResp, HttpStatusCode.Unauthorized, WorkerPortalErrors.CredentialRejected.Code);
        }

        using (var uploadAfterResp = await PostWorkerPhotoAsync(taskId, workerToken, CreateValidStaticJpegBytes(), "after.jpg", "image/jpeg"))
        {
            await AssertProblemErrorAsync(uploadAfterResp, HttpStatusCode.Unauthorized, WorkerPortalErrors.CredentialRejected.Code);
        }
    }

    #endregion

    #region IT-WPT-039..041: Mid-Upload Session Revocation, Private Streaming Headers & Owner-Origin E3.O (W11, W12)

    [Test]
    public async Task IT_WPT_039_UploadWorkerPhoto_WhenSessionRevokedBeforeFinalize_Returns401CredentialRejectedDistinctFromExpiredJwt_AndRetainsLiability()
    {
        var (_, _, _, taskId, _) = await SeedOpenTaskAsync(startTask: true);
        var (workerToken, workerSid, _) = await JoinWorkerAsync(taskId, "Mid Upload Revoke", "0903999000");

        var blobUploadedEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var sessionRevokedGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        _harness.AfterBlobUploadBarrierAsync = async (_, ct) =>
        {
            blobUploadedEntered.TrySetResult();
            await sessionRevokedGate.Task.WaitAsync(TimeSpan.FromSeconds(15), ct);
        };

        var jpegBytes = CreateValidStaticJpegBytes();
        var uploadTask = PostWorkerPhotoAsync(taskId, workerToken, jpegBytes, "mid-revoke.jpg", "image/jpeg", $"idem-039-{Guid.NewGuid():N}");

        await blobUploadedEntered.Task.WaitAsync(TimeSpan.FromSeconds(15));
        _harness.AfterBlobUploadBarrierAsync = null;

        // Revoke active WorkerPortalSession in SQL Server right before Finalize CAS transaction
        using (var revokeScope = _factory.Services.CreateScope())
        {
            var db = revokeScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var session = await db.WorkerPortalSessions.SingleAsync(s => s.Id == workerSid);
            session.Revoke(_timeProvider.GetUtcNow(), "IT-WPT-039 mid-upload revoke");
            await db.SaveChangesAsync();
        }

        sessionRevokedGate.TrySetResult();
        using var revokedFinalizeResp = await uploadTask;
        await AssertProblemErrorAsync(revokedFinalizeResp, HttpStatusCode.Unauthorized, WorkerPortalErrors.CredentialRejected.Code);

        // Contrast: expired WorkerTask JWT returns 401 Auth.Unauthorized
        _timeProvider.Advance(TimeSpan.FromHours(9));
        using (var expiredResp = await PostWorkerPhotoAsync(taskId, workerToken, jpegBytes, "expired.jpg", "image/jpeg"))
        {
            await AssertProblemErrorAsync(expiredResp, HttpStatusCode.Unauthorized, "Auth.Unauthorized");
        }

        // Assert zero Attachment/WorkerPhotoBinding committed while retaining physical blob & reconciliation liability
        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var attachmentsCount = await verifyDb.Attachments.CountAsync(a => a.EntityId == taskId);
        var bindingsCount = await verifyDb.Set<WorkerPhotoBinding>().CountAsync(b => b.CareTaskId == taskId);
        var reservations = await verifyDb.Set<TaskPhotoUploadReservation>().AsNoTracking().Where(r => r.TaskId == taskId).ToListAsync();
        var accounting = await verifyDb.Set<StorageVolumeAccounting>().AsNoTracking().SingleAsync(a => a.Id == 1);

        Assert.Multiple(() =>
        {
            Assert.That(attachmentsCount, Is.EqualTo(0), "Revoked Finalize must NOT attach photo.");
            Assert.That(bindingsCount, Is.EqualTo(0));
            Assert.That(reservations, Is.Not.Empty, "Reconciliation reservation identity must be retained.");
            Assert.That(reservations.All(r =>
                r.AttachmentId is null
                && r.PurgeCompletedAt is null
                && r.Status != UploadReservationStatus.Committed
                && r.Status != UploadReservationStatus.Referenced
                && r.Status != UploadReservationStatus.Purged), Is.True);
            Assert.That(CountFilesUnderTask(taskId), Is.GreaterThanOrEqualTo(1), "Physical blob must be retained without premature deletion.");
            Assert.That(accounting.TotalAllocatedBytes, Is.EqualTo(0L));
            Assert.That(accounting.OutstandingWriterLiabilityBytes, Is.GreaterThan(0L), "Writer quota liability must remain reserved without unearned refund.");
        });
    }

    [Test]
    public async Task IT_WPT_040_GetWorkerPhoto_EnforcesNoStoreNosniffInlineDisposition_ClosesSqlBeforeOpenRead_AndSeparatesExpiredVsRevoked401()
    {
        var (_, _, _, taskId, _) = await SeedOpenTaskAsync(startTask: true);
        var (workerToken, workerSid, _) = await JoinWorkerAsync(taskId, "Stream Header Worker", "0903999111");

        var jpegBytes = CreateValidStaticJpegBytes();
        var uploaded = await UploadWorkerPhotoSuccessfullyAsync(taskId, workerToken, jpegBytes, "canopy check #1.jpg", "image/jpeg");

        _harness.ResetObservations();

        using (var getReq = new HttpRequestMessage(HttpMethod.Get, $"/api/worker-portal/tasks/{taskId}/photos/{uploaded.Id}"))
        {
            getReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
            getReq.Headers.Accept.ParseAdd("image/*");
            using var getResp = await _client.SendAsync(getReq);
            var bodyBytes = await getResp.Content.ReadAsByteArrayAsync();

            Assert.Multiple(() =>
            {
                Assert.That(getResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
                Assert.That(bodyBytes, Is.EqualTo(jpegBytes));
                Assert.That(getResp.Content.Headers.ContentType?.MediaType, Is.EqualTo("image/jpeg"));

                Assert.That(getResp.Headers.CacheControl?.NoStore, Is.True, "Worker photo response must enforce Cache-Control: no-store.");
                Assert.That(getResp.Headers.CacheControl?.MaxAge, Is.Null, "Worker photo response must NOT inherit owner 86400s caching.");
                Assert.That(getResp.Headers.TryGetValues("X-Content-Type-Options", out var xcto), Is.True);
                Assert.That(xcto!.Single(), Is.EqualTo("nosniff"));

                Assert.That(getResp.Content.Headers.ContentDisposition, Is.Not.Null);
                Assert.That(getResp.Content.Headers.ContentDisposition!.DispositionType, Is.EqualTo("inline"));
                var dispositionName = getResp.Content.Headers.ContentDisposition.FileNameStar
                    ?? getResp.Content.Headers.ContentDisposition.FileName;
                Assert.That(dispositionName, Is.Not.Null.And.Not.Empty);

                Assert.That(_harness.MaxActiveCoordinatorTxDuringOpenRead, Is.EqualTo(0), "Coordinator SQL transaction must close before OpenReadAsync.");
                Assert.That(_harness.MaxActiveDbTxDuringOpenRead, Is.EqualTo(0), "Database transaction must close before OpenReadAsync.");
                Assert.That(_harness.MaxActiveAppLocksDuringOpenRead, Is.EqualTo(0), "SQL applock must release before OpenReadAsync.");
            });
        }

        // Expired WorkerTask JWT -> 401 Auth.Unauthorized
        _timeProvider.Advance(TimeSpan.FromHours(9));
        using (var expiredReq = new HttpRequestMessage(HttpMethod.Get, $"/api/worker-portal/tasks/{taskId}/photos/{uploaded.Id}"))
        {
            expiredReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
            expiredReq.Headers.Accept.ParseAdd("image/*");
            using var expiredResp = await _client.SendAsync(expiredReq);
            await AssertProblemErrorAsync(expiredResp, HttpStatusCode.Unauthorized, "Auth.Unauthorized");
        }

        // Reset clock within 8h so JWT crypto/lifetime is valid again, revoke authoritative SQL session -> 401 WorkerPortal.CredentialRejected
        _timeProvider.SetUtcNow(_baseUtc.AddHours(1));
        using (var revokeScope = _factory.Services.CreateScope())
        {
            var db = revokeScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var session = await db.WorkerPortalSessions.SingleAsync(s => s.Id == workerSid);
            session.Revoke(_timeProvider.GetUtcNow(), "IT-WPT-040 revoked session");
            await db.SaveChangesAsync();
        }

        using (var revokedReq = new HttpRequestMessage(HttpMethod.Get, $"/api/worker-portal/tasks/{taskId}/photos/{uploaded.Id}"))
        {
            revokedReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
            revokedReq.Headers.Accept.ParseAdd("image/*");
            using var revokedResp = await _client.SendAsync(revokedReq);
            await AssertProblemErrorAsync(revokedResp, HttpStatusCode.Unauthorized, WorkerPortalErrors.CredentialRejected.Code);
        }
    }

    [Test]
    public async Task IT_WPT_041_GetWorkerPhoto_OwnerOriginReferencedPhoto_ServesBinaryStrippingPii_MasksStagingForeignInvalidWith404_AndOutage503()
    {
        var (_, ownerIdA, _, taskAId, _) = await SeedOpenTaskAsync(startTask: true);
        var (_, ownerIdB, _, taskBId, _) = await SeedOpenTaskAsync(startTask: true);

        var ownerRefBytes = CreateValidStaticJpegBytes();
        var ownerStagingBytes = CreateValidStaticPngBytes(48, 48);
        var brokenBindingBytes = CreateValidStaticPngBytes(32, 32);

        Guid ownerRefPhotoId;
        Guid ownerStagingPhotoId;
        Guid brokenBindingPhotoId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var storage = scope.ServiceProvider.GetRequiredService<IFileStorage>();

            var ownerRefKey = $"care-tasks/{taskAId:N}/owner-ref-{Guid.NewGuid():N}.jpg";
            var ownerRefAtt = Attachment.Create(
                "CareTask",
                taskAId,
                FileType.Photo,
                DocumentKind.CompletionPhoto,
                ownerRefKey,
                "owner-ref.jpg",
                "image/jpeg",
                ownerRefBytes.LongLength,
                uploadedBy: ownerIdA,
                actorType: ActorType.User,
                uploadedAt: _baseUtc.AddHours(-2));

            var ownerStagingKey = $"care-tasks/{taskAId:N}/owner-staging-{Guid.NewGuid():N}.png";
            var ownerStagingAtt = Attachment.Create(
                "CareTask",
                taskAId,
                FileType.Photo,
                DocumentKind.CompletionPhoto,
                ownerStagingKey,
                "owner-staging.png",
                "image/png",
                ownerStagingBytes.LongLength,
                uploadedBy: ownerIdA,
                actorType: ActorType.User,
                uploadedAt: _baseUtc.AddMinutes(-30));

            // Invalid owner-origin binding: Attachment has ActorType.User with null UploadedBy (unproven uploader identity)
            var brokenKey = $"care-tasks/{taskAId:N}/owner-broken-{Guid.NewGuid():N}.png";
            var brokenAtt = Attachment.Create(
                "CareTask",
                taskAId,
                FileType.Photo,
                DocumentKind.CompletionPhoto,
                brokenKey,
                "owner-broken.png",
                "image/png",
                brokenBindingBytes.LongLength,
                uploadedBy: null,
                actorType: ActorType.User,
                uploadedAt: _baseUtc.AddHours(-2));

            await storage.UploadAsync(new MemoryStream(ownerRefBytes), ownerRefKey, "image/jpeg");
            await storage.UploadAsync(new MemoryStream(ownerStagingBytes), ownerStagingKey, "image/png");
            await storage.UploadAsync(new MemoryStream(brokenBindingBytes), brokenKey, "image/png");

            await db.Attachments.AddRangeAsync(ownerRefAtt, ownerStagingAtt, brokenAtt);

            var dbTask = await db.CareTasks.SingleAsync(t => t.Id == taskAId);
            // A new owner report is forbidden for hired work. Reconstruct a pre-existing
            // owner report from a personal task before representing the legacy handoff.
            var blocked = dbTask.ReportCompletion(_baseUtc.AddHours(-2), [ownerRefAtt.Id], "Owner round 1");
            Assert.That(blocked.Error.Code, Is.EqualTo(CareTaskErrors.OnlyWorkerCanReportCompletion.Code));
            var method = db.Entry(dbTask).Property(t => t.ExecutionMethod);
            method.CurrentValue = CareTaskExecutionMethod.Personal;
            Assert.That(dbTask.ReportCompletion(_baseUtc.AddHours(-2), [ownerRefAtt.Id], "Owner round 1").IsSuccess, Is.True);
            method.CurrentValue = CareTaskExecutionMethod.Worker;
            await db.SaveChangesAsync();
            Assert.That(dbTask.RequestRework(ownerIdA, ownerIdA, "Retake closeups", _baseUtc.AddHours(-1)).IsSuccess, Is.True);
            await db.SaveChangesAsync();

            var dataset = CareTaskCompletionDataset.CreateBuilding(taskAId, dbTask.CompletionRevision, _baseUtc);
            dataset.Seal();
            dataset.ValidateAndMarkValidated($"digest-e3o-{Guid.NewGuid():N}", "v1", historyCount: 1, hasCurrent: false);
            dataset.Publish(taskAId, dataset.ManifestDigest!, _baseUtc);

            var head = CareTaskCompletionProjectionHead.CreateNotReady(taskAId, _baseUtc);
            head.PublishDataset(dataset.Id, dbTask.CompletionRevision, historyCount: 1, hasCurrent: false, _baseUtc);

            var histRecord = CareTaskCompletionProjectionRecord.CreateHistory(
                dataset.Id,
                0,
                _baseUtc.AddHours(-2),
                completedByWorkerId: null,
                photoCount: 2,
                completionNotesIsNull: false,
                completionNotesChunkCount: 1,
                reworkReasonIsNull: false,
                reworkReasonChunkCount: 1,
                reworkRequestedAt: _baseUtc.AddHours(-1),
                reworkRequestedByUserId: ownerIdA);

            var projOwnerRef = CareTaskCompletionProjectionPhoto.CreateOwnerPhoto(dataset.Id, 0, 0, ownerRefAtt.Id, ownerIdA);
            var projBroken = CareTaskCompletionProjectionPhoto.CreateOwnerPhoto(dataset.Id, 0, 1, brokenAtt.Id, ownerIdA);

            await db.Set<CareTaskCompletionDataset>().AddAsync(dataset);
            await db.Set<CareTaskCompletionProjectionHead>().AddAsync(head);
            await db.Set<CareTaskCompletionProjectionRecord>().AddAsync(histRecord);
            await db.Set<CareTaskCompletionProjectionPhoto>().AddRangeAsync(projOwnerRef, projBroken);
            await db.Set<CareTaskCompletionProjectionTextChunk>().AddRangeAsync(
                CareTaskCompletionProjectionTextChunk.Create(dataset.Id, 0, "completionNotes", 0, "Owner round 1"),
                CareTaskCompletionProjectionTextChunk.Create(dataset.Id, 0, "reworkReason", 0, "Retake closeups"));
            await db.SaveChangesAsync();

            ownerRefPhotoId = ownerRefAtt.Id;
            ownerStagingPhotoId = ownerStagingAtt.Id;
            brokenBindingPhotoId = brokenAtt.Id;
        }

        // Open worker sessions on Task A & foreign Task B
        var (workerTokenA, _, _) = await JoinWorkerAsync(taskAId, "Worker A E3O", "0903555001");
        var (workerTokenB, _, _) = await JoinWorkerAsync(taskBId, "Worker B Foreign", "0903555002");

        // 1) Positive E3.O: referenced Owner-origin photo -> 200 OK binary without leaking owner identity or storage key
        using (var okReq = new HttpRequestMessage(HttpMethod.Get, $"/api/worker-portal/tasks/{taskAId}/photos/{ownerRefPhotoId}"))
        {
            okReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerTokenA);
            okReq.Headers.Accept.ParseAdd("image/*");
            using var okResp = await _client.SendAsync(okReq);
            var okBytes = await okResp.Content.ReadAsByteArrayAsync();
            var headerDump = string.Join(";", okResp.Headers.Select(h => $"{h.Key}:{string.Join(",", h.Value)}"));

            AssertSecurityHeaders(okResp);
            Assert.Multiple(() =>
            {
                Assert.That(okResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
                Assert.That(okBytes, Is.EqualTo(ownerRefBytes));
                Assert.That(headerDump, Does.Not.Contain(ownerIdA.ToString()));
                Assert.That(headerDump, Does.Not.Contain(ownerIdB.ToString()));
                Assert.That(headerDump, Does.Not.Contain("care-tasks/"));
            });
        }

        // 2) Unreferenced Owner staging photo -> 404 CareTask.NotFound
        using (var stagingReq = new HttpRequestMessage(HttpMethod.Get, $"/api/worker-portal/tasks/{taskAId}/photos/{ownerStagingPhotoId}"))
        {
            stagingReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerTokenA);
            stagingReq.Headers.Accept.ParseAdd("image/*");
            using var stagingResp = await _client.SendAsync(stagingReq);
            await AssertProblemErrorAsync(stagingResp, HttpStatusCode.NotFound, CareTaskErrors.NotFoundCode);
        }

        // 3) Foreign WorkerTask token requesting Task A photo -> 404 CareTask.NotFound
        using (var foreignReq = new HttpRequestMessage(HttpMethod.Get, $"/api/worker-portal/tasks/{taskAId}/photos/{ownerRefPhotoId}"))
        {
            foreignReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerTokenB);
            foreignReq.Headers.Accept.ParseAdd("image/*");
            using var foreignResp = await _client.SendAsync(foreignReq);
            await AssertProblemErrorAsync(foreignResp, HttpStatusCode.NotFound, CareTaskErrors.NotFoundCode);
        }

        // 4) Invalid/missing owner-origin uploader proof binding -> 404 CareTask.NotFound (distinguished from 503 storage outage)
        using (var brokenReq = new HttpRequestMessage(HttpMethod.Get, $"/api/worker-portal/tasks/{taskAId}/photos/{brokenBindingPhotoId}"))
        {
            brokenReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerTokenA);
            brokenReq.Headers.Accept.ParseAdd("image/*");
            using var brokenResp = await _client.SendAsync(brokenReq);
            await AssertProblemErrorAsync(brokenResp, HttpStatusCode.NotFound, CareTaskErrors.NotFoundCode);
        }

        // 5) Storage provider outage during OpenRead -> 503 Storage.BlobUnavailable
        _harness.ThrowOnOpenRead = true;
        using (var outageReq = new HttpRequestMessage(HttpMethod.Get, $"/api/worker-portal/tasks/{taskAId}/photos/{ownerRefPhotoId}"))
        {
            outageReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerTokenA);
            outageReq.Headers.Accept.ParseAdd("image/*");
            using var outageResp = await _client.SendAsync(outageReq);
            await AssertProblemErrorAsync(outageResp, HttpStatusCode.ServiceUnavailable, StorageErrors.BlobUnavailable.Code);
        }
        _harness.ThrowOnOpenRead = false;
    }

    #endregion

    #region Private Seeders, Assertions & Test Doubles

    private async Task<(Guid OrchardId, Guid OwnerId, string OwnerToken, Guid TaskId, string RowVersion)> SeedOpenTaskAsync(bool startTask)
    {
        var (ownerToken, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_baseFactory, Roles.OrchardOwner);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(scope.ServiceProvider, ownerId);
        var zone = await db.Set<Zone>().FirstAsync(z => z.MemberOrchardId == seeded.OrchardId);
        var today = _timeProvider.GetVietnamToday();

        var lifecycle = VarietyLifecycle.Create(seeded.OrchardId, seeded.VarietyId, today, 1).Value;
        var lStage = lifecycle.AddLifecycleStage(10, "Productive").Value;
        var sStage = lStage.AddSeasonalStage(10, "Flowering").Value;
        await db.Set<VarietyLifecycle>().AddAsync(lifecycle);
        await db.SaveChangesAsync();

        var season = CropSeason.Create(zone.Id, seeded.VarietyId, lStage.Id, lifecycle.Id, sStage.Id,
            $"S57C-{Guid.NewGuid():N}"[..16], today, baselineLifecycle: lifecycle, zone: zone).Value;
        var stage = season.AddStage(sStage.Id, 10, "Stage 1", today.AddDays(30)).Value;
        var task = CareTask.CreateRoutine(
            seeded.OrchardId,
            season.Id,
            stage.Id,
            CareTaskTargetScope.Zone,
            today.AddDays(1),
            CareTaskExecutionMethod.Worker,
            cropSeason: season,
            cropSeasonStage: stage,
            targetZoneId: zone.Id,
            targetZone: zone,
            workInstructions: "Capture clear field completion photos").Value;

        if (startTask)
        {
            Assert.That(task.Start(_baseUtc.AddMinutes(-30)).IsSuccess, Is.True);
        }

        await db.Set<CropSeason>().AddAsync(season);
        await db.CareTasks.AddAsync(task);
        await db.SaveChangesAsync();

        return (seeded.OrchardId, ownerId, ownerToken, task.Id, RowVersionHelper.ToBase64(task.RowVersion));
    }

    private async Task<(string WorkerToken, Guid WorkerSid, Guid WorkerId)> JoinWorkerAsync(
        Guid taskId,
        string workerName,
        string phone)
    {
        string rawToken;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var protector = scope.ServiceProvider.GetRequiredService<IWorkerInvitationProtector>();
            var dbTask = await db.CareTasks.SingleAsync(t => t.Id == taskId);
            rawToken = protector.GenerateRawToken();
            var hash = protector.HashToken(rawToken);
            var prot = protector.ProtectToken(taskId, 1, rawToken);
            dbTask.ActivateInvitation(hash, prot);

            if (!await db.Set<WorkerTaskSecurityState>().AnyAsync(s => s.CareTaskId == taskId))
            {
                var root = await db.Set<WorkerSecurityRoot>().FirstOrDefaultAsync();
                if (root is null)
                {
                    root = WorkerSecurityRoot.Create("dep-57c", "epoch-57c", _timeProvider.GetUtcNow());
                    await db.Set<WorkerSecurityRoot>().AddAsync(root);
                }

                await db.Set<WorkerTaskSecurityState>().AddAsync(
                    WorkerTaskSecurityState.Create(taskId, 1, root.RestoreEpoch, _timeProvider.GetUtcNow()));
            }

            await db.SaveChangesAsync();
        }

        using var anonClient = _factory.CreateClient();
        using var bootResp = await anonClient.PostAsJsonAsync("/api/worker-portal/bootstrap", new { invitationToken = rawToken });
        Assert.That(bootResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var boot = (await bootResp.Content.ReadFromJsonAsync<WorkerBootstrapResponse>(TestJsonOptions.CaseInsensitive))!;

        using var joinClient = _factory.CreateClient();
        joinClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", boot.AccessToken);
        using var joinResp = await joinClient.PostAsJsonAsync(
            $"/api/worker-portal/tasks/{taskId}/join",
            new { name = workerName, phoneNumber = phone });
        Assert.That(joinResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var sessionDto = (await joinResp.Content.ReadFromJsonAsync<WorkerJoinSessionResponse>(TestJsonOptions.CaseInsensitive))!;

        var sid = Guid.Parse(new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler { MapInboundClaims = false }
            .ReadJwtToken(sessionDto.AccessToken).Claims.First(c => c.Type == "sid").Value);

        return (sessionDto.AccessToken, sid, sessionDto.WorkerId);
    }

    private async Task<string> PostProgressToInProgressAsync(Guid taskId, string workerToken, string rowVersion)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, $"/api/worker-portal/tasks/{taskId}/progress-updates");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        req.Content = JsonContent.Create(new { note = "Started work", issueFlag = "None", rowVersion });
        using var resp = await _client.SendAsync(req);
        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var dto = (await resp.Content.ReadFromJsonAsync<WorkerProgressUpdateResponse>(TestJsonOptions.CaseInsensitive))!;
        return dto.RowVersion;
    }

    private async Task<string> GetLatestTaskRowVersionAsync(Guid taskId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var rv = await db.CareTasks.AsNoTracking().Where(t => t.Id == taskId).Select(t => t.RowVersion).SingleAsync();
        return RowVersionHelper.ToBase64(rv);
    }

    private async Task<HttpResponseMessage> PostWorkerPhotoAsync(
        Guid taskId,
        string workerToken,
        byte[] payload,
        string fileName,
        string contentType,
        string? idempotencyKey = null)
    {
        using var content = new MultipartFormDataContent();
        using var fileContent = new ByteArrayContent(payload);
        fileContent.Headers.ContentType = MediaTypeHeaderValue.Parse(contentType);
        content.Add(fileContent, "file", fileName);

        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/worker-portal/tasks/{taskId}/photos");
        request.Content = content;
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        if (!string.IsNullOrWhiteSpace(idempotencyKey))
        {
            request.Headers.TryAddWithoutValidation("Idempotency-Key", idempotencyKey);
        }

        return await _client.SendAsync(request);
    }

    private async Task<WorkerAttachmentResponse> UploadWorkerPhotoSuccessfullyAsync(
        Guid taskId,
        string workerToken,
        byte[] payload,
        string fileName,
        string contentType)
    {
        using var resp = await PostWorkerPhotoAsync(taskId, workerToken, payload, fileName, contentType, $"idem-{Guid.NewGuid():N}");
        var text = await resp.Content.ReadAsStringAsync();
        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.Created), $"Worker photo upload prerequisite failed: {text}");
        var dto = JsonSerializer.Deserialize<WorkerAttachmentResponse>(text, TestJsonOptions.CaseInsensitive);
        Assert.That(dto, Is.Not.Null);
        return dto!;
    }

    private async Task ResetStorageAccountingAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        await db.Set<TaskPhotoUploadReservation>().ExecuteDeleteAsync();
        await db.Set<DailyStorageIngestionLedger>().ExecuteDeleteAsync();

        var now = _timeProvider.GetUtcNow();
        var accounting = await db.Set<StorageVolumeAccounting>().FirstOrDefaultAsync(x => x.Id == 1);
        if (accounting is null)
        {
            await db.Set<StorageVolumeAccounting>().AddAsync(StorageVolumeAccounting.CreateSingleton(
                maxVolumeBytes: _tenGiB,
                totalAllocatedBytes: 0,
                outstandingWriterLiabilityBytes: 0,
                lastPhysicalBytesObserved: 0,
                lastObservedMetricTimestamp: now,
                lastTelemetryPolledAt: now));
            await db.SaveChangesAsync();
        }
        else
        {
            await db.Set<StorageVolumeAccounting>()
                .Where(x => x.Id == 1)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.TotalAllocatedBytes, 0L)
                    .SetProperty(x => x.OutstandingWriterLiabilityBytes, 0L)
                    .SetProperty(x => x.MaxVolumeBytes, _tenGiB)
                    .SetProperty(x => x.LastPhysicalBytesObserved, (long?)0L)
                    .SetProperty(x => x.LastObservedMetricTimestamp, (DateTimeOffset?)now)
                    .SetProperty(x => x.LastTelemetryPolledAt, (DateTimeOffset?)now));
        }
    }

    private int CountFilesUnderTask(Guid taskId)
    {
        var dir = Path.Combine(_storageRoot, "care-tasks", taskId.ToString("N"));
        return Directory.Exists(dir) ? Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Length : 0;
    }

    private static void AssertSecurityHeaders(HttpResponseMessage response)
    {
        Assert.Multiple(() =>
        {
            Assert.That(response.Headers.CacheControl?.NoStore, Is.True, "Response must include Cache-Control: no-store.");
            Assert.That(response.Headers.TryGetValues("X-Content-Type-Options", out var xcto), Is.True);
            Assert.That(xcto!.Single(), Is.EqualTo("nosniff"));
        });
    }

    private static async Task<string> AssertProblemErrorAsync(
        HttpResponseMessage response,
        HttpStatusCode expectedStatus,
        string expectedErrorCode)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(expectedStatus), $"Expected {(int)expectedStatus} but got {(int)response.StatusCode}: {body}");
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        });

        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;
        var errorCode = root.TryGetProperty("errorCode", out var codeEl) ? codeEl.GetString() : null;
        var traceId = root.TryGetProperty("traceId", out var traceEl) ? traceEl.GetString() : null;

        Assert.Multiple(() =>
        {
            Assert.That(errorCode, Is.EqualTo(expectedErrorCode), $"Body: {body}");
            Assert.That(traceId, Is.Not.Null.And.Not.Empty);
        });

        return body;
    }

    private static async Task AssertValidationProblemAsync(
        HttpResponseMessage response,
        HttpStatusCode expectedStatus,
        string expectedValidationCode)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(expectedStatus), $"Expected {(int)expectedStatus} but got {(int)response.StatusCode}: {body}");
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
            Assert.That(body, Does.Contain("Common.ValidationFailed"));
            Assert.That(body, Does.Contain(expectedValidationCode));
            Assert.That(body, Does.Contain("traceId"));
        });
    }

    private static void DecorateService<TService>(
        IServiceCollection services,
        Func<TService, IServiceProvider, TService> decorator)
        where TService : class
    {
        var descriptor = services.LastOrDefault(d => d.ServiceType == typeof(TService));
        if (descriptor is null)
        {
            return;
        }

        services.Remove(descriptor);
        services.Add(new ServiceDescriptor(
            typeof(TService),
            sp =>
            {
                var innerInstance = descriptor.ImplementationInstance as TService
                    ?? (descriptor.ImplementationFactory is not null
                        ? (TService)descriptor.ImplementationFactory(sp)
                        : (TService)ActivatorUtilities.CreateInstance(sp, descriptor.ImplementationType!));
                return decorator(innerInstance, sp);
            },
            descriptor.Lifetime));
    }

    #endregion

    #region Deterministic Binary Image Generators

    private static byte[] CreateValidStaticPngBytes(int width = 64, int height = 64)
    {
        using var output = new MemoryStream();
        output.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);

        var ihdr = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(0, 4), width);
        BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(4, 4), height);
        ihdr[8] = 8;
        ihdr[9] = 2;
        WritePngChunk(output, "IHDR", ihdr);

        var stride = 1 + (width * 3);
        var rawScanlines = new byte[height * stride];
        for (var y = 0; y < height; y++)
        {
            var rowOffset = y * stride;
            rawScanlines[rowOffset] = 0;
            for (var x = 0; x < width; x++)
            {
                var pxOffset = rowOffset + 1 + (x * 3);
                rawScanlines[pxOffset] = (byte)((x * 37 + y * 91) & 0xFF);
                rawScanlines[pxOffset + 1] = (byte)((x * 53 ^ y * 139) & 0xFF);
                rawScanlines[pxOffset + 2] = (byte)((x * 17 + y * 211) & 0xFF);
            }
        }

        byte[] idat;
        using (var compressed = new MemoryStream())
        {
            using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
            {
                zlib.Write(rawScanlines);
            }

            idat = compressed.ToArray();
        }

        WritePngChunk(output, "IDAT", idat);
        WritePngChunk(output, "IEND", []);
        return output.ToArray();
    }

    private static void WritePngChunk(MemoryStream output, string chunkType, byte[] data)
    {
        var lenBytes = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(lenBytes, data.Length);
        output.Write(lenBytes);

        var typeBytes = Encoding.ASCII.GetBytes(chunkType);
        output.Write(typeBytes);
        output.Write(data);

        var crc = ComputeCrc32(typeBytes, data);
        var crcBytes = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(crcBytes, crc);
        output.Write(crcBytes);
    }

    private static uint ComputeCrc32(ReadOnlySpan<byte> chunkType, ReadOnlySpan<byte> data)
    {
        var crc = 0xFFFFFFFFu;
        crc = UpdateCrc32(crc, chunkType);
        crc = UpdateCrc32(crc, data);
        return crc ^ 0xFFFFFFFFu;
    }

    private static uint UpdateCrc32(uint crc, ReadOnlySpan<byte> bytes)
    {
        foreach (var b in bytes)
        {
            crc ^= b;
            for (var i = 0; i < 8; i++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
            }
        }

        return crc;
    }

    private static byte[] CreateValidStaticJpegBytes()
    {
        using var output = new MemoryStream();
        output.Write([0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00, 0x01, 0x01, 0x00, 0x00, 0x01, 0x00, 0x01, 0x00, 0x00]);

        const ushort comPayloadLen = 1024;
        output.Write([0xFF, 0xFE]);
        var comLen = new byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(comLen, (ushort)(comPayloadLen + 2));
        output.Write(comLen);
        var commentBytes = new byte[comPayloadLen];
        Array.Fill(commentBytes, (byte)'A');
        output.Write(commentBytes);

        output.Write([0xFF, 0xDB, 0x00, 0x43, 0x00]);
        var quant = new byte[64];
        Array.Fill(quant, (byte)1);
        output.Write(quant);

        output.Write([0xFF, 0xC0, 0x00, 0x0B, 0x08, 0x00, 0x01, 0x00, 0x01, 0x01, 0x01, 0x11, 0x00]);
        output.Write([0xFF, 0xC4, 0x00, 0x15, 0x00, 0x00, 0x02, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x01]);
        output.Write([0xFF, 0xC4, 0x00, 0x15, 0x10, 0x00, 0x02, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x01]);
        output.Write([0xFF, 0xDA, 0x00, 0x08, 0x01, 0x01, 0x00, 0x00, 0x3F, 0x00, 0x0F, 0xFF, 0xD9]);
        return output.ToArray();
    }

    #endregion

    #region Observers, Hooks & Synchronization Harnesses

    private sealed class LocalRemoteIpStartupFilter(IPAddress address) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
        {
            return app =>
            {
                app.Use(reqNext => context =>
                {
                    context.Connection.RemoteIpAddress ??= address;
                    return reqNext(context);
                });
                next(app);
            };
        }
    }

    private sealed class PortalPhotoTestHarness
    {
        private readonly List<string> _activeLockResources = [];
        private int _activeCoordinatorTx;
        private int _activeDbTx;
        private int _coordinatorTxBeginCount;

        public Func<string, CancellationToken, Task>? AfterBlobUploadBarrierAsync { get; set; }
        public bool ThrowOnOpenRead { get; set; }
        public bool ThrowOnExists { get; set; }

        public int CoordinatorTxBeginCount => Volatile.Read(ref _coordinatorTxBeginCount);
        public int MaxActiveCoordinatorTxDuringBlobUpload { get; private set; }
        public int MaxActiveDbTxDuringBlobUpload { get; private set; }
        public int MaxActiveAppLocksDuringBlobUpload { get; private set; }
        public int MaxActiveCoordinatorTxDuringOpenRead { get; private set; }
        public int MaxActiveDbTxDuringOpenRead { get; private set; }
        public int MaxActiveAppLocksDuringOpenRead { get; private set; }

        public void Reset()
        {
            AfterBlobUploadBarrierAsync = null;
            ThrowOnOpenRead = false;
            ThrowOnExists = false;
            ResetObservations();
        }

        public void ResetObservations()
        {
            lock (_activeLockResources)
            {
                _activeLockResources.Clear();
            }

            Interlocked.Exchange(ref _activeCoordinatorTx, 0);
            Interlocked.Exchange(ref _activeDbTx, 0);
            Interlocked.Exchange(ref _coordinatorTxBeginCount, 0);
            MaxActiveCoordinatorTxDuringBlobUpload = 0;
            MaxActiveDbTxDuringBlobUpload = 0;
            MaxActiveAppLocksDuringBlobUpload = 0;
            MaxActiveCoordinatorTxDuringOpenRead = 0;
            MaxActiveDbTxDuringOpenRead = 0;
            MaxActiveAppLocksDuringOpenRead = 0;
        }

        public void OnCoordinatorTxBegin()
        {
            Interlocked.Increment(ref _activeCoordinatorTx);
            Interlocked.Increment(ref _coordinatorTxBeginCount);
        }

        public void OnCoordinatorTxEnd() => Interlocked.Decrement(ref _activeCoordinatorTx);

        public void OnDbTxBegin() => Interlocked.Increment(ref _activeDbTx);

        public void OnDbTxEnd()
        {
            if (Volatile.Read(ref _activeDbTx) > 0)
            {
                Interlocked.Decrement(ref _activeDbTx);
            }
        }

        public void MarkLockHeld(string resourceName)
        {
            lock (_activeLockResources)
            {
                _activeLockResources.Add(resourceName);
            }
        }

        public void ReleaseLocks(IEnumerable<string> resourceNames)
        {
            lock (_activeLockResources)
            {
                foreach (var r in resourceNames)
                {
                    _activeLockResources.Remove(r);
                }
            }
        }

        public void SnapshotAtBlobUpload()
        {
            int locks;
            lock (_activeLockResources)
            {
                locks = _activeLockResources.Count;
            }

            MaxActiveCoordinatorTxDuringBlobUpload = Math.Max(MaxActiveCoordinatorTxDuringBlobUpload, Volatile.Read(ref _activeCoordinatorTx));
            MaxActiveDbTxDuringBlobUpload = Math.Max(MaxActiveDbTxDuringBlobUpload, Volatile.Read(ref _activeDbTx));
            MaxActiveAppLocksDuringBlobUpload = Math.Max(MaxActiveAppLocksDuringBlobUpload, locks);
        }

        public void SnapshotAtOpenRead()
        {
            int locks;
            lock (_activeLockResources)
            {
                locks = _activeLockResources.Count;
            }

            MaxActiveCoordinatorTxDuringOpenRead = Math.Max(MaxActiveCoordinatorTxDuringOpenRead, Volatile.Read(ref _activeCoordinatorTx));
            MaxActiveDbTxDuringOpenRead = Math.Max(MaxActiveDbTxDuringOpenRead, Volatile.Read(ref _activeDbTx));
            MaxActiveAppLocksDuringOpenRead = Math.Max(MaxActiveAppLocksDuringOpenRead, locks);
        }
    }

    private sealed class HookableFileStorage(IFileStorage inner, PortalPhotoTestHarness harness) : IFileStorage
    {
        public async Task<string> UploadAsync(Stream content, string storageKey, string contentType, CancellationToken ct = default)
        {
            harness.SnapshotAtBlobUpload();
            var key = await inner.UploadAsync(content, storageKey, contentType, ct);

            if (harness.AfterBlobUploadBarrierAsync is not null)
            {
                await harness.AfterBlobUploadBarrierAsync(key, ct);
            }

            return key;
        }

        public Task<Stream> OpenReadAsync(string storageKey, CancellationToken ct = default)
        {
            harness.SnapshotAtOpenRead();
            if (harness.ThrowOnOpenRead)
            {
                throw new IOException("Simulated blob storage outage during OpenReadAsync.");
            }

            return inner.OpenReadAsync(storageKey, ct);
        }

        public Task<bool> ExistsAsync(string storageKey, CancellationToken ct = default)
        {
            if (harness.ThrowOnExists)
            {
                throw new IOException("Simulated blob storage outage during ExistsAsync.");
            }

            return inner.ExistsAsync(storageKey, ct);
        }

        public Task<bool> DeleteIfExistsAsync(string storageKey, CancellationToken ct = default) =>
            inner.DeleteIfExistsAsync(storageKey, ct);

        public Task<StorageTerminationResult> TerminateAndFenceWriterAsync(string storageKey, Guid attemptKey, CancellationToken ct = default) =>
            inner.TerminateAndFenceWriterAsync(storageKey, attemptKey, ct);
    }

    private sealed class SpyTransactionFactory(
        IWorkerPortalTransactionFactory inner,
        PortalPhotoTestHarness harness) : IWorkerPortalTransactionFactory
    {
        public async Task<IWorkerPortalTransactionSession> BeginTransactionAsync(CancellationToken ct = default)
        {
            var session = await inner.BeginTransactionAsync(ct);
            harness.OnCoordinatorTxBegin();
            return new SpyTransactionSession(session, harness);
        }
    }

    private sealed class SpyTransactionSession(
        IWorkerPortalTransactionSession inner,
        PortalPhotoTestHarness harness) : IWorkerPortalTransactionSession
    {
        private readonly List<string> _heldResources = [];
        private int _txClosed;

        public bool IsTransportConnected => inner.IsTransportConnected;

        public async Task<int> AcquireAppLockAsync(string resourceName, int timeoutMilliseconds, CancellationToken ct = default)
        {
            var result = await inner.AcquireAppLockAsync(resourceName, timeoutMilliseconds, ct);
            if (result >= 0)
            {
                lock (_heldResources)
                {
                    _heldResources.Add(resourceName);
                }

                harness.MarkLockHeld(resourceName);
            }

            return result;
        }

        public async Task CommitAsync(CancellationToken ct = default)
        {
            await inner.CommitAsync(ct);
            CloseSessionLocksAndTx();
        }

        public async Task RollbackAsync(CancellationToken ct = default)
        {
            try
            {
                await inner.RollbackAsync(ct);
            }
            finally
            {
                CloseSessionLocksAndTx();
            }
        }

        public async ValueTask DisposeAsync()
        {
            try
            {
                await inner.DisposeAsync();
            }
            finally
            {
                CloseSessionLocksAndTx();
            }
        }

        private void CloseSessionLocksAndTx()
        {
            List<string> toRelease;
            lock (_heldResources)
            {
                toRelease = _heldResources.Count == 0 ? [] : [.. _heldResources];
                _heldResources.Clear();
            }

            if (toRelease.Count > 0)
            {
                harness.ReleaseLocks(toRelease);
            }

            if (Interlocked.Exchange(ref _txClosed, 1) == 0)
            {
                harness.OnCoordinatorTxEnd();
            }
        }
    }

    private sealed class SqlTransactionObserverInterceptor(PortalPhotoTestHarness harness) : DbTransactionInterceptor
    {
        private readonly ConcurrentDictionary<int, byte> _activeTxIds = new();

        public override DbTransaction TransactionStarted(DbConnection connection, TransactionEndEventData eventData, DbTransaction result)
        {
            MarkStarted(result);
            return base.TransactionStarted(connection, eventData, result);
        }

        public override ValueTask<DbTransaction> TransactionStartedAsync(
            DbConnection connection,
            TransactionEndEventData eventData,
            DbTransaction result,
            CancellationToken cancellationToken = default)
        {
            MarkStarted(result);
            return base.TransactionStartedAsync(connection, eventData, result, cancellationToken);
        }

        public override void TransactionCommitted(DbTransaction transaction, TransactionEndEventData eventData)
        {
            MarkEnded(transaction);
            base.TransactionCommitted(transaction, eventData);
        }

        public override Task TransactionCommittedAsync(
            DbTransaction transaction,
            TransactionEndEventData eventData,
            CancellationToken cancellationToken = default)
        {
            MarkEnded(transaction);
            return base.TransactionCommittedAsync(transaction, eventData, cancellationToken);
        }

        public override void TransactionRolledBack(DbTransaction transaction, TransactionEndEventData eventData)
        {
            MarkEnded(transaction);
            base.TransactionRolledBack(transaction, eventData);
        }

        public override Task TransactionRolledBackAsync(
            DbTransaction transaction,
            TransactionEndEventData eventData,
            CancellationToken cancellationToken = default)
        {
            MarkEnded(transaction);
            return base.TransactionRolledBackAsync(transaction, eventData, cancellationToken);
        }

        private void MarkStarted(DbTransaction transaction)
        {
            if (_activeTxIds.TryAdd(transaction.GetHashCode(), 0))
            {
                harness.OnDbTxBegin();
            }
        }

        private void MarkEnded(DbTransaction transaction)
        {
            if (_activeTxIds.TryRemove(transaction.GetHashCode(), out _))
            {
                harness.OnDbTxEnd();
            }
        }
    }

    private sealed class SettableTimeProvider(DateTimeOffset initialUtcNow) : TimeProvider
    {
        private readonly Lock _gate = new();
        private DateTimeOffset _utcNow = initialUtcNow;

        public void SetUtcNow(DateTimeOffset value)
        {
            lock (_gate)
            {
                _utcNow = value;
            }
        }

        public void Advance(TimeSpan delta)
        {
            lock (_gate)
            {
                _utcNow = _utcNow.Add(delta);
            }
        }

        public override DateTimeOffset GetUtcNow()
        {
            lock (_gate)
            {
                return _utcNow;
            }
        }
    }

    #endregion
}
