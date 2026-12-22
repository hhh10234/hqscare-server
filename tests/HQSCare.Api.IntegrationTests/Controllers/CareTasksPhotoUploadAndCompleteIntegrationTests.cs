using System.Buffers.Binary;
using System.Data.Common;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Interfaces;
#if !NAME_KEY_DROP
using HQSCare.Application.Common.Helpers;
#endif
using HQSCare.Application.Features.CareTasks.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Infrastructure.Options;
using HQSCare.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

/// <summary>
/// End-to-end wire HTTP, SQL Server, <c>LocalFileStorage</c>, and out-of-process worker integration tests
/// for photo streaming upload (<c>POST /api/care-tasks/{id}/photos</c>), idempotent replay/conflict states,
/// quota/capacity ceilings, fault injection (<c>503 DatabaseUnavailable</c> / <c>CommitAmbiguous</c>),
/// task completion (<c>POST /api/care-tasks/{id}/complete</c>), CAS SQL rollback, and historic photo anti-reuse.
/// </summary>
[TestFixture]
[NonParallelizable]
public class CareTasksPhotoUploadAndCompleteIntegrationTests
{
    private const long OneKiB = 1024L;
    private const long OneMiB = 1024L * 1024;
    private const long TenMiB = 10L * 1024 * 1024;
    private const long TwelveMiB = 12L * 1024 * 1024;
    private const long OneHundredFiftyMiB = 150L * 1024 * 1024;
    private const long TwoGiB = 2L * 1024 * 1024 * 1024;
    private const long TenGiB = 10L * 1024 * 1024 * 1024;
    private static readonly DateTimeOffset BaseUtc = new(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);

    private static readonly byte[] DummyRowVersionBytes = [1, 2, 3, 4, 5, 6, 7, 8];
    private static readonly byte[] StaleRowVersionBytes = [9, 8, 7, 6, 5, 4, 3, 2];

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private sealed record CompleteCareTaskPayload(
        IReadOnlyList<Guid> PhotoAttachmentIds,
        string? CompletionNotes,
        string RowVersion);

    private sealed class SettableTimeProvider(DateTimeOffset initialUtcNow) : TimeProvider
    {
        private DateTimeOffset _utcNow = initialUtcNow;

        public void SetUtcNow(DateTimeOffset utcNow) => _utcNow = utcNow;

        public void Advance(TimeSpan delta) => _utcNow = _utcNow.Add(delta);

        public override DateTimeOffset GetUtcNow() => _utcNow;
    }

    private SettableTimeProvider _timeProvider = null!;
    private PhotoUploadSqlFaultInterceptor _sqlFaultInterceptor = null!;
    private HookableFileStorageState _storageHook = null!;
    private HookableIngressGateState _ingressGateHook = null!;
    private string _storageRoot = null!;
    private CustomWebApplicationFactory _factory = null!;
    private WebApplicationFactory<Program> _testFactory = null!;
    private HttpClient _client = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        _timeProvider = new SettableTimeProvider(BaseUtc);
        _sqlFaultInterceptor = new PhotoUploadSqlFaultInterceptor();
        _storageHook = new HookableFileStorageState();
        _ingressGateHook = new HookableIngressGateState();
        _storageRoot = Path.Combine(Path.GetTempPath(), $"hqscare-photo-it-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_storageRoot);

        _factory = new CustomWebApplicationFactory(timeProvider: _timeProvider);
        _testFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("LocalFileStorage:BasePath", _storageRoot);
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<IInterceptor>(_sqlFaultInterceptor);
                DecorateService<IFileStorage>(services, inner => new HookableFileStorage(inner, _storageHook));
                DecorateService<IIngressUploadConcurrencyGate>(
                    services,
                    inner => new HookableIngressUploadConcurrencyGate(inner, _ingressGateHook));
                services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
                {
                    options.TokenValidationParameters.LifetimeValidator = (notBefore, expires, _, parameters) =>
                    {
                        if (!parameters.ValidateLifetime)
                        {
                            return true;
                        }

                        if (!expires.HasValue)
                        {
                            return false;
                        }

                        var now = _timeProvider.GetUtcNow().UtcDateTime;
                        var skew = parameters.ClockSkew;

                        if (notBefore.HasValue && notBefore.Value > now + skew)
                        {
                            return false;
                        }

                        if (expires.Value < now - skew)
                        {
                            return false;
                        }

                        return true;
                    };
                });
            });
        });

        _client = _testFactory.CreateClient();
    }

    [OneTimeTearDown]
    public async Task OneTimeTearDownAsync()
    {
        _client.Dispose();
        await _testFactory.DisposeAsync();
        await _factory.DisposeAsync();

        if (Directory.Exists(_storageRoot))
        {
            try
            {
                Directory.Delete(_storageRoot, recursive: true);
            }
            catch
            {
                // Best-effort temp cleanup
            }
        }
    }

    [SetUp]
    public async Task SetUpAsync()
    {
        _sqlFaultInterceptor.Reset();
        _storageHook.Reset();
        _ingressGateHook.Reset();
        _client.DefaultRequestHeaders.Authorization = null;
        _timeProvider.SetUtcNow(BaseUtc);
        await ResetGlobalAccountingAndLedgersAsync();
    }

    [TearDown]
    public async Task TearDownAsync()
    {
        _sqlFaultInterceptor.Reset();
        _storageHook.Reset();
        _ingressGateHook.Reset();
        _client.DefaultRequestHeaders.Authorization = null;
        await ResetGlobalAccountingAndLedgersAsync();
    }

    #region Auth, Role & Ownership Masking

    [Test]
    public async Task UploadPhoto_WhenUnauthenticated_ShouldReturn401Unauthorized()
    {
        var taskId = Guid.NewGuid();
        var pngBytes = CreateValidStaticPngBytes();

        using var response = await PostPhotoMultipartAsync(taskId, pngBytes, "photo.png", "image/png");

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        });
    }

    [Test]
    public async Task UploadPhoto_WhenCallerLacksOrchardOwnerRole_ShouldReturn403Forbidden()
    {
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var pngBytes = CreateValidStaticPngBytes();
        using var response = await PostPhotoMultipartAsync(Guid.NewGuid(), pngBytes, "photo.png", "image/png");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
            Assert.That(body, Does.Contain("Auth.Forbidden"));
        });
    }

    [Test]
    public async Task UploadPhoto_WhenTaskMissingOrOwnedByForeignOrchard_ShouldReturn404NotFoundWithoutWritingBlobOrLedger()
    {
        var (_, _, _, _, foreignOwnerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var foreignTaskId = await SeedInProgressTaskAsync(foreignOwnerId);

        var (callerToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", callerToken);

        var pngBytes = CreateValidStaticPngBytes();
        var missingTaskId = Guid.NewGuid();

        using var missingResp = await PostPhotoMultipartAsync(missingTaskId, pngBytes, "missing.png", "image/png");
        using var foreignResp = await PostPhotoMultipartAsync(foreignTaskId, pngBytes, "foreign.png", "image/png");

        var missingBody = await missingResp.Content.ReadAsStringAsync();
        var foreignBody = await foreignResp.Content.ReadAsStringAsync();

        using var scope = _testFactory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var reservationsForForeign = await db.TaskPhotoUploadReservations.CountAsync(r => r.TaskId == foreignTaskId);

        Assert.Multiple(() =>
        {
            Assert.That(missingResp.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(foreignResp.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(missingBody, Does.Contain(CareTaskErrors.NotFoundCode));
            Assert.That(foreignBody, Does.Contain(CareTaskErrors.NotFoundCode));
            Assert.That(reservationsForForeign, Is.EqualTo(0));
            Assert.That(Directory.Exists(Path.Combine(_storageRoot, "care-tasks", foreignTaskId.ToString("N"))), Is.False);
        });
    }

    #endregion

    #region Valid Uploads (JPEG / PNG / WebP) & Wire Contracts

    [Test]
    public async Task UploadPhoto_WhenValidPngJpegAndWebp_ShouldReturn201CreatedLocationAttachmentDtoAndServeViaGetPhoto()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var taskId = await SeedInProgressTaskAsync(ownerId);

        var cases = new (string MimeType, string FileName, byte[] Bytes)[]
        {
            ("image/png", "leaf-check.png", CreateValidStaticPngBytes(64, 64)),
            ("image/jpeg", "stem-check.jpg", CreateValidStaticJpegBytes()),
            ("image/webp", "canopy-check.webp", CreateValidStaticWebpBytes())
        };

        foreach (var (mimeType, fileName, payload) in cases)
        {
            using var response = await PostPhotoMultipartAsync(taskId, payload, fileName, mimeType, Guid.NewGuid().ToString("N"));
            var responseText = await response.Content.ReadAsStringAsync();
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created), $"Expected 201 Created for {mimeType}, body: {responseText}");

            var dto = JsonSerializer.Deserialize<AttachmentResponse>(responseText, JsonOptions);
            Assert.That(dto, Is.Not.Null);

            Assert.Multiple(() =>
            {
                Assert.That(dto!.Id, Is.Not.EqualTo(Guid.Empty));
                Assert.That(dto.TaskId, Is.EqualTo(taskId));
                Assert.That(dto.FileName, Is.EqualTo(fileName));
                Assert.That(dto.FileSize, Is.EqualTo(payload.Length));
                Assert.That(dto.ContentType, Is.EqualTo(mimeType));
                Assert.That(dto.Width, Is.GreaterThan(0));
                Assert.That(dto.Height, Is.GreaterThan(0));
                Assert.That(response.Headers.Location?.ToString(), Does.EndWith($"/api/care-tasks/{taskId}/photos/{dto.Id}"));
            });

            using var verifyScope = _testFactory.Services.CreateScope();
            var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var attachment = await db.Attachments.AsNoTracking().SingleOrDefaultAsync(a => a.Id == dto!.Id);
            var reservation = await db.TaskPhotoUploadReservations.AsNoTracking().SingleOrDefaultAsync(r => r.AttachmentId == dto!.Id);

            Assert.Multiple(() =>
            {
                Assert.That(attachment, Is.Not.Null);
                Assert.That(attachment!.EntityType, Is.EqualTo("CareTask"));
                Assert.That(attachment.EntityId, Is.EqualTo(taskId));
                Assert.That(attachment.FileType, Is.EqualTo(FileType.Photo));
                Assert.That(attachment.DocumentKind, Is.EqualTo(DocumentKind.CompletionPhoto));
                Assert.That(attachment.ActorType, Is.EqualTo(ActorType.User));
                Assert.That(attachment.UploadedBy, Is.EqualTo(ownerId));
                Assert.That(attachment.FileUrl, Does.StartWith($"care-tasks/{taskId:N}/"));

                Assert.That(reservation, Is.Not.Null);
                Assert.That(reservation!.Status, Is.EqualTo(UploadReservationStatus.Committed));
                Assert.That(reservation.ChargeState, Is.EqualTo(ChargeAccountingState.Allocated));
                Assert.That(reservation.FileSize, Is.EqualTo(payload.Length));
            });

            using var downloadResp = await _client.GetAsync($"/api/care-tasks/{taskId}/photos/{dto!.Id}");
            var downloadedBytes = await downloadResp.Content.ReadAsByteArrayAsync();
            Assert.Multiple(() =>
            {
                Assert.That(downloadResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
                Assert.That(downloadedBytes, Is.EqualTo(payload));
            });
        }
    }

    #endregion

    #region Idempotency (200 / 409 / 410 / 422 / Key > 64)

    [Test]
    public async Task UploadPhoto_IdempotencyReplayMismatchInProgressExpiredAndOversizedKey_ShouldEnforceContracts()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var taskId = await SeedInProgressTaskAsync(ownerId);

        var pngPayloadA = CreateValidStaticPngBytes(64, 64);
        var pngPayloadB = CreateValidStaticPngBytes(48, 48);
        var idemKey = $"idem-{Guid.NewGuid():N}";

        // 1. First upload -> 201 Created
        using var createResp = await PostPhotoMultipartAsync(taskId, pngPayloadA, "photo.png", "image/png", idemKey);
        Assert.That(createResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var created = await createResp.Content.ReadFromJsonAsync<AttachmentResponse>(JsonOptions);
        Assert.That(created, Is.Not.Null);

        long allocatedAfterFirst;
        int attachmentCountAfterFirst;
        int fileCountAfterFirst;
        using (var scope = _testFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            allocatedAfterFirst = await db.StorageVolumeAccountings
                .AsNoTracking()
                .Where(x => x.Id == 1)
                .Select(x => x.TotalAllocatedBytes)
                .SingleAsync();
            attachmentCountAfterFirst = await db.Attachments.CountAsync(a => a.EntityId == taskId);
            fileCountAfterFirst = CountFilesUnderTask(taskId);
        }

        // 2. Identical replay -> 200 OK with same attachment Id and zero extra disk/DB writes
        using var replayResp = await PostPhotoMultipartAsync(taskId, pngPayloadA, "photo.png", "image/png", idemKey);
        var replayed = await replayResp.Content.ReadFromJsonAsync<AttachmentResponse>(JsonOptions);

        using (var scope = _testFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var allocatedAfterReplay = await db.StorageVolumeAccountings
                .AsNoTracking()
                .Where(x => x.Id == 1)
                .Select(x => x.TotalAllocatedBytes)
                .SingleAsync();
            var attachmentCountAfterReplay = await db.Attachments.CountAsync(a => a.EntityId == taskId);
            var fileCountAfterReplay = CountFilesUnderTask(taskId);

            Assert.Multiple(() =>
            {
                Assert.That(replayResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
                Assert.That(replayed, Is.Not.Null);
                Assert.That(replayed!.Id, Is.EqualTo(created!.Id));
                Assert.That(allocatedAfterReplay, Is.EqualTo(allocatedAfterFirst));
                Assert.That(attachmentCountAfterReplay, Is.EqualTo(attachmentCountAfterFirst));
                Assert.That(fileCountAfterReplay, Is.EqualTo(fileCountAfterFirst));
            });
        }

        // 3. Same key + different bytes -> 422 UnprocessableEntity (IdempotencyKeyPayloadMismatch)
        using var mismatchResp = await PostPhotoMultipartAsync(taskId, pngPayloadB, "photo2.png", "image/png", idemKey);
        var mismatchBody = await mismatchResp.Content.ReadAsStringAsync();
        Assert.Multiple(() =>
        {
            Assert.That(mismatchResp.StatusCode, Is.EqualTo(HttpStatusCode.UnprocessableEntity));
            Assert.That(mismatchResp.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
            Assert.That(mismatchBody, Does.Contain(CareTaskErrors.PhotoAttachment.IdempotencyKeyPayloadMismatch.Code));
        });

        // 4. In-progress reservation with same Idempotency-Key -> 409 Conflict (UploadInProgress)
        var inProgressKey = $"inprog-{Guid.NewGuid():N}";
        var expiredKey = $"expired-{Guid.NewGuid():N}";
        using (var scope = _testFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var leaseService = scope.ServiceProvider.GetRequiredService<ITaskPhotoUploadLeaseService>();

            var leaseInProg = await leaseService.AcquireLeaseAsync(
                taskId,
                ownerId,
                Guid.NewGuid(),
                inProgressKey,
                TenMiB);
            Assert.That(leaseInProg.IsSuccess, Is.True);

            var leaseExpired = await leaseService.AcquireLeaseAsync(
                taskId,
                ownerId,
                Guid.NewGuid(),
                expiredKey,
                TenMiB);
            Assert.That(leaseExpired.IsSuccess, Is.True);

            await db.TaskPhotoUploadReservations
                .Where(r => r.Id == leaseExpired.Value.ReservationId)
                .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, UploadReservationStatus.Expired));
        }

        using var inProgResp = await PostPhotoMultipartAsync(taskId, pngPayloadA, "photo.png", "image/png", inProgressKey);
        var inProgBody = await inProgResp.Content.ReadAsStringAsync();
        Assert.Multiple(() =>
        {
            Assert.That(inProgResp.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            Assert.That(inProgBody, Does.Contain(CareTaskErrors.PhotoAttachment.UploadInProgress.Code));
        });

        // 5. Expired reservation with same Idempotency-Key -> 410 Gone (LeaseExpired)
        using var expiredResp = await PostPhotoMultipartAsync(taskId, pngPayloadA, "photo.png", "image/png", expiredKey);
        var expiredBody = await expiredResp.Content.ReadAsStringAsync();
        Assert.Multiple(() =>
        {
            Assert.That(expiredResp.StatusCode, Is.EqualTo(HttpStatusCode.Gone));
            Assert.That(expiredBody, Does.Contain(CareTaskErrors.PhotoAttachment.LeaseExpired.Code));
        });

        // 6. Idempotency-Key > 64 characters -> 400 BadRequest (InvalidAttachment)
        var oversizedKey = new string('x', 65);
        using var oversizedResp = await PostPhotoMultipartAsync(taskId, pngPayloadA, "photo.png", "image/png", oversizedKey);
        var oversizedBody = await oversizedResp.Content.ReadAsStringAsync();
        Assert.Multiple(() =>
        {
            Assert.That(oversizedResp.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(oversizedBody, Does.Contain(CareTaskErrors.PhotoAttachment.InvalidAttachment.Code));
        });
    }

    #endregion

    #region Multipart Envelope & Binary / Decoder Rejections

    [Test]
    public async Task UploadPhoto_WhenEnvelopeExceeds12MiB_ShouldReturn413RequestEntityTooLarge()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var taskId = await SeedInProgressTaskAsync(ownerId);

        var oversizedPayload = new byte[TwelveMiB + 8192];
        var pngHeader = CreateValidStaticPngBytes(64, 64);
        Array.Copy(pngHeader, oversizedPayload, Math.Min(pngHeader.Length, oversizedPayload.Length));

        using var response = await PostPhotoMultipartAsync(taskId, oversizedPayload, "huge.png", "image/png");

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.RequestEntityTooLarge));
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        });
    }

    [Test]
    public async Task UploadPhoto_WhenMultipartHasUnexpectedOrExtraSections_ShouldReturn400UnexpectedMultipartSection()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var taskId = await SeedInProgressTaskAsync(ownerId);

        var pngBytes = CreateValidStaticPngBytes(64, 64);
        using var content = new MultipartFormDataContent();
        using var fileContent = new ByteArrayContent(pngBytes);
        fileContent.Headers.ContentType = MediaTypeHeaderValue.Parse("image/png");
        content.Add(fileContent, "file", "photo.png");
        using var unexpectedContent = new StringContent("extra-unwanted-field");
        content.Add(unexpectedContent, "unexpectedSection");

        using var response = await _client.PostAsync($"/api/care-tasks/{taskId}/photos", content);
        var body = await response.Content.ReadAsStringAsync();

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
            Assert.That(body, Does.Contain(CareTaskErrors.PhotoAttachment.UnexpectedMultipartSection.Code));
        });
    }

    [Test]
    public async Task UploadPhoto_WhenBinaryInvalidOversizedAnimatedOrCorrupt_ShouldReturn400BadRequest()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var taskId = await SeedInProgressTaskAsync(ownerId);

        // 1. Too small (< 1 KiB)
        var tinyPng = new byte[512];
        Array.Copy(CreateValidStaticPngBytes(16, 16), tinyPng, Math.Min(tinyPng.Length, 32));
        using (var resp = await PostPhotoMultipartAsync(taskId, tinyPng, "tiny.png", "image/png"))
        {
            var body = await resp.Content.ReadAsStringAsync();
            Assert.Multiple(() =>
            {
                Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
                Assert.That(body, Does.Contain(CareTaskErrors.PhotoAttachment.InvalidBinaryFormat.Code));
            });
        }

        // 2. Bad magic bytes
        var randomText = Encoding.ASCII.GetBytes(new string('Z', 2048));
        using (var resp = await PostPhotoMultipartAsync(taskId, randomText, "text.jpg", "image/jpeg"))
        {
            var body = await resp.Content.ReadAsStringAsync();
            Assert.Multiple(() =>
            {
                Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
                Assert.That(body, Does.Contain(CareTaskErrors.PhotoAttachment.InvalidBinaryFormat.Code));
            });
        }

        // 3. GIF container
        var gifPayload = CreateGifBytes(2048);
        using (var resp = await PostPhotoMultipartAsync(taskId, gifPayload, "anim.gif", "image/gif"))
        {
            Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        }

        // 4. Oversized PNG dimensions (> 4096 px)
        var oversizedPng = CreateValidStaticPngBytes(1, 4097);
        using (var resp = await PostPhotoMultipartAsync(taskId, oversizedPng, "tall.png", "image/png"))
        {
            var body = await resp.Content.ReadAsStringAsync();
            Assert.Multiple(() =>
            {
                Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
                Assert.That(body, Does.Contain(CareTaskErrors.PhotoAttachment.DimensionsExceeded.Code));
            });
        }

        // 5. Animated PNG (APNG acTL chunk before IDAT)
        var animatedPng = CreateAnimatedPngBytes(64, 64);
        using (var resp = await PostPhotoMultipartAsync(taskId, animatedPng, "apng.png", "image/png"))
        {
            var body = await resp.Content.ReadAsStringAsync();
            Assert.Multiple(() =>
            {
                Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
                Assert.That(body, Does.Contain(CareTaskErrors.PhotoAttachment.AnimatedImagesNotAllowed.Code));
            });
        }

        // 6. Animated WebP (VP8X animation bit 0x02)
        var animatedWebp = CreateAnimatedWebpBytes();
        using (var resp = await PostPhotoMultipartAsync(taskId, animatedWebp, "awebp.webp", "image/webp"))
        {
            var body = await resp.Content.ReadAsStringAsync();
            Assert.Multiple(() =>
            {
                Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
                Assert.That(body, Does.Contain(CareTaskErrors.PhotoAttachment.AnimatedImagesNotAllowed.Code));
            });
        }

        // 7. Valid JPEG magic prefix + corrupted body -> worker DecodeFailed
        var corruptJpeg = new byte[2048];
        Array.Fill(corruptJpeg, (byte)0x55);
        corruptJpeg[0] = 0xFF;
        corruptJpeg[1] = 0xD8;
        corruptJpeg[2] = 0xFF;
        corruptJpeg[3] = 0xE0;
        using (var resp = await PostPhotoMultipartAsync(taskId, corruptJpeg, "corrupt.jpg", "image/jpeg"))
        {
            var body = await resp.Content.ReadAsStringAsync();
            Assert.Multiple(() =>
            {
                Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
                Assert.That(body, Does.Contain(CareTaskErrors.PhotoAttachment.DecodeFailed.Code));
            });
        }
    }

    #endregion

    #region Quotas, Capacity Ceilings, Stale Telemetry, Ingress Busy & SQL Failures

    [Test]
    public async Task UploadPhoto_WhenTaskExceeds15StagingSlotsOr150MiB_ShouldReturn400StagingQuotaExceeded()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var pngBytes = CreateValidStaticPngBytes(64, 64);

        // Case A: 15 slots already active -> 16th rejected (400 StagingQuotaExceeded)
        var taskSlotsId = await SeedInProgressTaskAsync(ownerId);
        using (var scope = _testFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            for (var i = 0; i < 15; i++)
            {
                db.TaskPhotoUploadReservations.Add(TaskPhotoUploadReservation.CreateReserved(
                    taskSlotsId,
                    ownerId,
                    $"slot-{i}",
                    $"care-tasks/{taskSlotsId:N}/slot-{i}.bin",
                    OneKiB,
                    Guid.NewGuid(),
                    Guid.NewGuid(),
                    BaseUtc,
                    BaseUtc.AddMinutes(30)));
            }
            await db.SaveChangesAsync();
        }

        using (var resp = await PostPhotoMultipartAsync(taskSlotsId, pngBytes, "slot16.png", "image/png"))
        {
            var body = await resp.Content.ReadAsStringAsync();
            Assert.Multiple(() =>
            {
                Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
                Assert.That(body, Does.Contain(CareTaskErrors.PhotoAttachment.StagingQuotaExceeded.Code));
            });
        }

        // Case B: Staging bytes > 140 MiB -> next worst-case 10 MiB reservation exceeds 150 MiB ceiling
        var taskBytesId = await SeedInProgressTaskAsync(ownerId);
        using (var scope = _testFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.TaskPhotoUploadReservations.Add(TaskPhotoUploadReservation.CreateReserved(
                taskBytesId,
                ownerId,
                "heavy-1",
                $"care-tasks/{taskBytesId:N}/heavy-1.bin",
                OneHundredFiftyMiB - OneMiB,
                Guid.NewGuid(),
                Guid.NewGuid(),
                BaseUtc,
                BaseUtc.AddMinutes(30)));
            await db.SaveChangesAsync();
        }

        using (var resp = await PostPhotoMultipartAsync(taskBytesId, pngBytes, "over-bytes.png", "image/png"))
        {
            var body = await resp.Content.ReadAsStringAsync();
            Assert.Multiple(() =>
            {
                Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
                Assert.That(body, Does.Contain(CareTaskErrors.PhotoAttachment.StagingQuotaExceeded.Code));
            });
        }
    }

    [Test]
    public async Task UploadPhoto_WhenDailyCeilingLogicalCeilingOrTelemetryStale_ShouldReturn429Or507Or503()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var taskId = await SeedInProgressTaskAsync(ownerId);
        var pngBytes = CreateValidStaticPngBytes(64, 64);

        // 1. Daily ceiling (> 2 GiB) -> 429 TooManyRequests
        using (var scope = _testFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var utcToday = DateOnly.FromDateTime(BaseUtc.UtcDateTime);
            await db.DailyStorageIngestionLedgers.AddAsync(
                DailyStorageIngestionLedger.Create(utcToday, TwoGiB - OneMiB, TwoGiB));
            await db.SaveChangesAsync();
        }

        using (var dailyResp = await PostPhotoMultipartAsync(taskId, pngBytes, "daily.png", "image/png"))
        {
            var body = await dailyResp.Content.ReadAsStringAsync();
            Assert.Multiple(() =>
            {
                Assert.That(dailyResp.StatusCode, Is.EqualTo(HttpStatusCode.TooManyRequests));
                Assert.That(body, Does.Contain(StorageErrors.DailyIngestionCeilingExceeded.Code));
            });
        }

        await ResetGlobalAccountingAndLedgersAsync();

        // 2. Logical volume ceiling (TotalAllocated + Outstanding + 10 MiB > 10 GiB) -> 507 InsufficientStorage with ProblemDetails fields
        await ConfigureGlobalAccountingAsync(
            totalAllocatedBytes: TenGiB - OneMiB,
            outstandingBytes: 0L,
            lastPhysicalBytes: 0L,
            lastObservedTimestamp: BaseUtc,
            lastPolledAt: BaseUtc);

        using (var logicalResp = await PostPhotoMultipartAsync(taskId, pngBytes, "logical.png", "image/png"))
        {
            var body = await logicalResp.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(body);
            Assert.Multiple(() =>
            {
                Assert.That((int)logicalResp.StatusCode, Is.EqualTo(507));
                Assert.That(body, Does.Contain(StorageErrors.CapacityUnknownOrExceeded.Code));
                Assert.That(doc.RootElement.TryGetProperty("logicalAllocatedBytes", out _), Is.True);
                Assert.That(doc.RootElement.TryGetProperty("maxVolumeBytes", out _), Is.True);
            });
        }

        await ResetGlobalAccountingAndLedgersAsync();

        // Missing physical bytes fail closed even when polling and the metric timestamp are current.
        await ConfigureGlobalAccountingAsync(
            lastPhysicalBytes: null,
            lastObservedTimestamp: BaseUtc,
            lastPolledAt: BaseUtc);
        using (var missingResp = await PostPhotoMultipartAsync(taskId, pngBytes, "missing.png", "image/png"))
        {
            var body = await missingResp.Content.ReadAsStringAsync();
            using var problem = JsonDocument.Parse(body);
            Assert.Multiple(() =>
            {
                Assert.That(missingResp.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
                Assert.That(problem.RootElement.GetProperty("errorCode").GetString(),
                    Is.EqualTo(StorageErrors.CapacityUnknownOrExceeded.Code));
            });
        }

        await ResetGlobalAccountingAndLedgersAsync();

        // 3. Stale physical telemetry (> 2h) -> 503 ServiceUnavailable
        await ConfigureGlobalAccountingAsync(
            lastPhysicalBytes: 0L,
            lastObservedTimestamp: BaseUtc.AddHours(-3),
            lastPolledAt: BaseUtc);

        using (var staleResp = await PostPhotoMultipartAsync(taskId, pngBytes, "stale.png", "image/png"))
        {
            var body = await staleResp.Content.ReadAsStringAsync();
            using var problem = JsonDocument.Parse(body);
            Assert.Multiple(() =>
            {
                Assert.That(staleResp.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
                Assert.That(body, Does.Contain(StorageErrors.CapacityUnknownOrExceeded.Code));
                Assert.That(problem.RootElement.GetProperty("errorCode").GetString(),
                    Is.EqualTo(StorageErrors.CapacityUnknownOrExceeded.Code));
            });
        }

        await ResetGlobalAccountingAndLedgersAsync();

        // 4. Physical usage at the configured threshold -> 503 ServiceUnavailable
        var photoStorage = _testFactory.Services.GetRequiredService<IOptions<PhotoStorageOptions>>().Value;
        await ConfigureGlobalAccountingAsync(
            lastPhysicalBytes: photoStorage.MaxPhysicalThresholdBytes,
            lastObservedTimestamp: BaseUtc,
            lastPolledAt: BaseUtc);

        using (var physicalResp = await PostPhotoMultipartAsync(taskId, pngBytes, "phys-full.png", "image/png"))
        {
            var body = await physicalResp.Content.ReadAsStringAsync();
            using var problem = JsonDocument.Parse(body);
            Assert.Multiple(() =>
            {
                Assert.That(physicalResp.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
                Assert.That(body, Does.Contain(StorageErrors.CapacityUnknownOrExceeded.Code));
                Assert.That(problem.RootElement.GetProperty("errorCode").GetString(),
                    Is.EqualTo(StorageErrors.CapacityUnknownOrExceeded.Code));
            });
        }

        await ConfigureGlobalAccountingAsync(lastObservedTimestamp: BaseUtc, lastPolledAt: BaseUtc);
        using var recovered = await PostPhotoMultipartAsync(taskId, pngBytes, "recovered.png", "image/png");
        Assert.That(recovered.StatusCode, Is.EqualTo(HttpStatusCode.Created));
    }

    [Test]
    public async Task UploadPhoto_WhenIngressConcurrencyGateIsSaturated_ShouldReturn503IngressBusy()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var taskId = await SeedInProgressTaskAsync(ownerId);

        _ingressGateHook.ReturnBusy = true;
        var pngBytes = CreateValidStaticPngBytes(64, 64);

        using var response = await PostPhotoMultipartAsync(taskId, pngBytes, "busy.png", "image/png");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
            Assert.That(body, Does.Contain(StorageErrors.IngressBusy.Code));
        });
    }

    [Test]
    public async Task UploadPhoto_WhenDatabaseUnavailableOnAcquire_ShouldReturn503DatabaseUnavailableWithRetryAfter5()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var taskId = await SeedInProgressTaskAsync(ownerId);

        _sqlFaultInterceptor.FailOnTaskReservationSql = true;
        var pngBytes = CreateValidStaticPngBytes(64, 64);

        using var response = await PostPhotoMultipartAsync(taskId, pngBytes, "db-down.png", "image/png");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
            Assert.That(response.Headers.TryGetValues("Retry-After", out var retryAfterValues), Is.True, "503 DatabaseUnavailable must include Retry-After: 5 header.");
            Assert.That(retryAfterValues?.FirstOrDefault(), Is.EqualTo("5"));
            Assert.That(body, Does.Contain(StorageErrors.DatabaseUnavailable.Code));
            Assert.That(CountFilesUnderTask(taskId), Is.EqualTo(0));
        });
    }

    [Test]
    public async Task UploadPhoto_WhenDatabaseFailsOnFinalize_ShouldReturn503CommitAmbiguousAndRetainBlobAndLiability()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var taskId = await SeedInProgressTaskAsync(ownerId);

        _sqlFaultInterceptor.FailOnAttachmentInsertSql = true;
        var pngBytes = CreateValidStaticPngBytes(64, 64);

        using var response = await PostPhotoMultipartAsync(taskId, pngBytes, "commit-ambiguous.png", "image/png", "idem-commit-fail");
        var body = await response.Content.ReadAsStringAsync();

        _sqlFaultInterceptor.Reset();

        using var verifyScope = _testFactory.Services.CreateScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var reservation = await db.TaskPhotoUploadReservations
            .AsNoTracking()
            .SingleOrDefaultAsync(r => r.TaskId == taskId);
        var accounting = await db.StorageVolumeAccountings
            .AsNoTracking()
            .SingleAsync(a => a.Id == 1);

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
            Assert.That(body, Does.Contain(StorageErrors.CommitAmbiguous.Code));
            Assert.That(CountFilesUnderTask(taskId), Is.EqualTo(1), "Physical blob must be retained when Finalize commit outcome is ambiguous.");
            Assert.That(reservation, Is.Not.Null);
            Assert.That(reservation!.Status, Is.EqualTo(UploadReservationStatus.Uploaded));
            Assert.That(reservation.ChargeState, Is.EqualTo(ChargeAccountingState.Outstanding));
            Assert.That(accounting.OutstandingWriterLiabilityBytes, Is.EqualTo(pngBytes.LongLength));
            Assert.That(accounting.TotalAllocatedBytes, Is.EqualTo(0L));
        });
    }

    #endregion

    #region CompleteCareTask, Projection Isolation, CAS SQL Atomicity & Anti-Reuse

    [Test]
    public async Task HiredTask_OwnerCannotUploadOrReportOnBehalfOfWorker()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var taskId = await SeedInProgressTaskAsync(ownerId, executionMethod: CareTaskExecutionMethod.Worker, activateInvitation: true);
        var before = await GetTaskRowVersionBase64Async(taskId);
        using var photo = await PostPhotoMultipartAsync(taskId, CreateValidStaticPngBytes(48, 48),
            "worker.png", "image/png", Guid.NewGuid().ToString("N"));
        using var report = await _client.PostAsJsonAsync(
            $"/api/care-tasks/{taskId}/complete",
            new CompleteCareTaskPayload([Guid.NewGuid()], "Owner cannot file a worker report", before));
        HttpResponseMessage[] rejected = [photo, report];
        foreach (var response in rejected)
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
            Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain(CareTaskErrors.OnlyWorkerCanReportCompletion.Code));
        }

        Assert.That(await GetTaskRowVersionBase64Async(taskId), Is.EqualTo(before));
        using var scope = _testFactory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await db.TaskPhotoUploadReservations.AnyAsync(x => x.TaskId == taskId), Is.False);
        Assert.That(await db.CareTasks.AnyAsync(x => x.Id == taskId && x.IsInvitationActive), Is.True);
    }

    [Test]
    public async Task CompleteCareTask_HappyPath_ShouldTransitionTaskMarkReferencedAndHideUnsubmittedStagingInGetById()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var taskId = await SeedInProgressTaskAsync(ownerId);

        var png1 = CreateValidStaticPngBytes(64, 64);
        var png2 = CreateValidStaticPngBytes(32, 32);
        var pngStagingOnly = CreateValidStaticPngBytes(48, 48);

        var photo1 = await UploadPhotoSuccessfullyAsync(taskId, png1, "done-1.png", "image/png");
        var photo2 = await UploadPhotoSuccessfullyAsync(taskId, png2, "done-2.png", "image/png");
        var stagingOnly = await UploadPhotoSuccessfullyAsync(taskId, pngStagingOnly, "unused-staging.png", "image/png");

        var rowVersionBefore = await GetTaskRowVersionBase64Async(taskId);

        using var completeResp = await _client.PostAsJsonAsync(
            $"/api/care-tasks/{taskId}/complete",
            new CompleteCareTaskPayload([photo1.Id, photo2.Id], "All tasks completed cleanly", rowVersionBefore));

        var completeText = await completeResp.Content.ReadAsStringAsync();
        Assert.That(completeResp.StatusCode, Is.EqualTo(HttpStatusCode.OK), $"Expected 200 OK on Complete, body: {completeText}");
        var actionDto = JsonSerializer.Deserialize<CareTaskActionResponse>(completeText, JsonOptions);
        Assert.That(actionDto, Is.Not.Null);

        using (var scope = _testFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var task = await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == taskId);
            var reservations = await db.TaskPhotoUploadReservations
                .AsNoTracking()
                .Where(r => r.TaskId == taskId)
                .ToListAsync();

            var res1 = reservations.Single(r => r.AttachmentId == photo1.Id);
            var res2 = reservations.Single(r => r.AttachmentId == photo2.Id);
            var resStaging = reservations.Single(r => r.AttachmentId == stagingOnly.Id);

            Assert.Multiple(() =>
            {
                Assert.That(actionDto!.Id, Is.EqualTo(taskId));
                Assert.That(actionDto.Status, Is.EqualTo("Completed"));
                Assert.That(actionDto.CompletedAt, Is.Not.Null);
                Assert.That(Convert.FromBase64String(actionDto.RowVersion), Has.Length.EqualTo(8));
                Assert.That(actionDto.RowVersion, Is.Not.EqualTo(rowVersionBefore));

                Assert.That(task.Status, Is.EqualTo(CareTaskStatus.Completed));
                Assert.That(task.IsInvitationActive, Is.False);
                Assert.That(res1.Status, Is.EqualTo(UploadReservationStatus.Referenced));
                Assert.That(res1.ReferencedAt, Is.Not.Null);
                Assert.That(res2.Status, Is.EqualTo(UploadReservationStatus.Referenced));
                Assert.That(res2.ReferencedAt, Is.Not.Null);
                Assert.That(resStaging.Status, Is.EqualTo(UploadReservationStatus.Committed), "Unsubmitted staging photo must stay Committed.");
                Assert.That(resStaging.ReferencedAt, Is.Null);
            });
        }

        // Verify GET /api/care-tasks/{id} projects CurrentCompletion.Photos accurately and hides unsubmitted staging photos
        using var getResp = await _client.GetAsync($"/api/care-tasks/{taskId}");
        Assert.That(getResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var detail = await getResp.Content.ReadFromJsonAsync<CareTaskDetailResponse>(JsonOptions);
        Assert.That(detail, Is.Not.Null);

        Guid[] expectedCompletedPhotoIds = [photo1.Id, photo2.Id];
        Assert.Multiple(() =>
        {
            Assert.That(detail!.CurrentCompletion, Is.Not.Null);
            Assert.That(detail.CurrentCompletion!.Photos, Has.Count.EqualTo(2));
            Assert.That(detail.CurrentCompletion.Photos.Select(p => p.PhotoId).ToArray(), Is.EqualTo(expectedCompletedPhotoIds));
            Assert.That(detail.CurrentCompletion.Photos.Select(p => p.PhotoId), Does.Not.Contain(stagingOnly.Id));
            Assert.That(detail.CurrentCompletion.Photos[0].DownloadUrl, Is.EqualTo($"/api/care-tasks/{taskId}/photos/{photo1.Id}"));
        });
    }

    [Test]
    public async Task CompleteCareTask_AuthOwnershipStatusRowVersionAndStorageOutage_ShouldEnforceContracts()
    {
        var pngBytes = CreateValidStaticPngBytes(64, 64);
        var dummyRowVersion = Convert.ToBase64String(DummyRowVersionBytes);

        // 1. Unauthenticated -> 401
        using (var unauthResp = await _client.PostAsJsonAsync(
            $"/api/care-tasks/{Guid.NewGuid()}/complete",
            new CompleteCareTaskPayload([Guid.NewGuid()], null, dummyRowVersion)))
        {
            Assert.That(unauthResp.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        }

        // 2. Non-owner role -> 403
        var (repToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", repToken);
        using (var forbiddenResp = await _client.PostAsJsonAsync(
            $"/api/care-tasks/{Guid.NewGuid()}/complete",
            new CompleteCareTaskPayload([Guid.NewGuid()], null, dummyRowVersion)))
        {
            Assert.That(forbiddenResp.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        }

        // 3. Setup valid owner + InProgress task + Scheduled task + Foreign task
        var (ownerToken, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (_, _, _, _, foreignOwnerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var foreignTaskId = await SeedInProgressTaskAsync(foreignOwnerId);
        var scheduledTaskId = await SeedScheduledTaskAsync(ownerId);
        var taskId = await SeedInProgressTaskAsync(ownerId);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);
        var photo = await UploadPhotoSuccessfullyAsync(taskId, pngBytes, "valid.png", "image/png");
        var validRowVersion = await GetTaskRowVersionBase64Async(taskId);
        var scheduledRowVersion = await GetTaskRowVersionBase64Async(scheduledTaskId);
        var foreignRowVersion = await GetTaskRowVersionBase64Async(foreignTaskId);

        // 4. Foreign task -> 404
        using (var foreignResp = await _client.PostAsJsonAsync(
            $"/api/care-tasks/{foreignTaskId}/complete",
            new CompleteCareTaskPayload([photo.Id], null, foreignRowVersion)))
        {
            var body = await foreignResp.Content.ReadAsStringAsync();
            Assert.Multiple(() =>
            {
                Assert.That(foreignResp.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
                Assert.That(body, Does.Contain(CareTaskErrors.NotFoundCode));
            });
        }

        // 5. Wrong status (Scheduled) -> 409 InvalidStatusTransition
        using (var scheduledResp = await _client.PostAsJsonAsync(
            $"/api/care-tasks/{scheduledTaskId}/complete",
            new CompleteCareTaskPayload([photo.Id], null, scheduledRowVersion)))
        {
            var body = await scheduledResp.Content.ReadAsStringAsync();
            Assert.Multiple(() =>
            {
                Assert.That(scheduledResp.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
                Assert.That(body, Does.Contain(CareTaskErrors.InvalidStatusTransition.Code));
            });
        }

        // 6. Stale RowVersion -> 409 ConcurrencyConflict
        var staleToken = Convert.ToBase64String(StaleRowVersionBytes);
        using (var staleResp = await _client.PostAsJsonAsync(
            $"/api/care-tasks/{taskId}/complete",
            new CompleteCareTaskPayload([photo.Id], null, staleToken)))
        {
            var body = await staleResp.Content.ReadAsStringAsync();
            Assert.Multiple(() =>
            {
                Assert.That(staleResp.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
                Assert.That(body, Does.Contain(CommonErrors.ConcurrencyConflict.Code));
            });
        }

        // 7. Missing physical blob (ExistsAsync == false) -> 400 InvalidAttachment
        _storageHook.ReturnExistsFalse = true;
        using (var missingBlobResp = await _client.PostAsJsonAsync(
            $"/api/care-tasks/{taskId}/complete",
            new CompleteCareTaskPayload([photo.Id], null, validRowVersion)))
        {
            var body = await missingBlobResp.Content.ReadAsStringAsync();
            Assert.Multiple(() =>
            {
                Assert.That(missingBlobResp.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
                Assert.That(body, Does.Contain(CareTaskErrors.PhotoAttachment.InvalidAttachment.Code));
            });
        }
        _storageHook.Reset();

        // 8. Storage ExistsAsync outage -> 503 Storage.BlobUnavailable + Retry-After: 5
        _storageHook.ThrowOnExists = true;
        using (var outageResp = await _client.PostAsJsonAsync(
            $"/api/care-tasks/{taskId}/complete",
            new CompleteCareTaskPayload([photo.Id], null, validRowVersion)))
        {
            var body = await outageResp.Content.ReadAsStringAsync();
            Assert.Multiple(() =>
            {
                Assert.That(outageResp.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
                Assert.That(outageResp.Headers.TryGetValues("Retry-After", out var retryAfter), Is.True);
                Assert.That(retryAfter?.FirstOrDefault(), Is.EqualTo("5"));
                Assert.That(body, Does.Contain(StorageErrors.BlobUnavailable.Code));
            });
        }
        _storageHook.Reset();
    }

    [Test]
    public async Task CompleteCareTask_WhenCasSqlPreconditionFailsOrConcurrentRaces_ShouldRollbackAtomically()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var taskId = await SeedInProgressTaskAsync(ownerId);

        var photoValid = await UploadPhotoSuccessfullyAsync(taskId, CreateValidStaticPngBytes(64, 64), "p1.png", "image/png");
        var photoClaimed = await UploadPhotoSuccessfullyAsync(taskId, CreateValidStaticPngBytes(48, 48), "p2.png", "image/png");

        // Mark photoClaimed's reservation as claimed for purge so SQL CAS rejects MarkAttachmentsReferencedAsync
        using (var scope = _testFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.TaskPhotoUploadReservations
                .Where(r => r.AttachmentId == photoClaimed.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(r => r.PurgeClaimedAt, (DateTimeOffset?)BaseUtc.AddHours(-1)));
        }

        var rowVersionBefore = await GetTaskRowVersionBase64Async(taskId);
        using var casFailResp = await _client.PostAsJsonAsync(
            $"/api/care-tasks/{taskId}/complete",
            new CompleteCareTaskPayload([photoValid.Id, photoClaimed.Id], "Should rollback", rowVersionBefore));
        var casFailBody = await casFailResp.Content.ReadAsStringAsync();

        using (var verifyScope = _testFactory.Services.CreateScope())
        {
            var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var persistedTask = await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == taskId);
            var validReservation = await db.TaskPhotoUploadReservations.AsNoTracking().SingleAsync(r => r.AttachmentId == photoValid.Id);
            var historyCount = await db.ChangeHistories.CountAsync(h => h.EntityId == taskId && h.Action == "Update");

            Assert.Multiple(() =>
            {
                Assert.That(casFailResp.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
                Assert.That(casFailBody, Does.Contain(CareTaskErrors.PhotoAttachment.InvalidAttachment.Code));
                Assert.That(persistedTask.Status, Is.EqualTo(CareTaskStatus.InProgress), "Task update must roll back on CAS failure.");
                Assert.That(persistedTask.CurrentCompletion, Is.Null);
                Assert.That(Convert.ToBase64String(persistedTask.RowVersion), Is.EqualTo(rowVersionBefore));
                Assert.That(validReservation.Status, Is.EqualTo(UploadReservationStatus.Committed), "Sibling valid reservation must stay Committed on CAS rollback.");
                Assert.That(validReservation.ReferencedAt, Is.Null);
                Assert.That(historyCount, Is.EqualTo(0));
            });
        }

        // Concurrent Complete race with identical RowVersion -> one 200 OK, one 409 Conflict
        using var client2 = _testFactory.CreateClient();
        client2.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var raceTaskA = _client.PostAsJsonAsync(
            $"/api/care-tasks/{taskId}/complete",
            new CompleteCareTaskPayload([photoValid.Id], "Winner A", rowVersionBefore));
        var raceTaskB = client2.PostAsJsonAsync(
            $"/api/care-tasks/{taskId}/complete",
            new CompleteCareTaskPayload([photoValid.Id], "Winner B", rowVersionBefore));

        var raceResponses = await Task.WhenAll(raceTaskA, raceTaskB);
        try
        {
            var okCount = raceResponses.Count(r => r.StatusCode == HttpStatusCode.OK);
            var conflictCount = raceResponses.Count(r => r.StatusCode == HttpStatusCode.Conflict);

            using var verifyRaceScope = _testFactory.Services.CreateScope();
            var verifyRaceDb = verifyRaceScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var racedTask = await verifyRaceDb.CareTasks.AsNoTracking().SingleAsync(t => t.Id == taskId);
            var racedReservation = await verifyRaceDb.TaskPhotoUploadReservations.AsNoTracking().SingleAsync(r => r.AttachmentId == photoValid.Id);
            var raceHistoryCount = await verifyRaceDb.ChangeHistories.CountAsync(h => h.EntityId == taskId && h.Action == "Update");

            Assert.Multiple(() =>
            {
                Assert.That(okCount, Is.EqualTo(1));
                Assert.That(conflictCount, Is.EqualTo(1));
                Assert.That(racedTask.Status, Is.EqualTo(CareTaskStatus.Completed));
                Assert.That(racedReservation.Status, Is.EqualTo(UploadReservationStatus.Referenced));
                Assert.That(raceHistoryCount, Is.EqualTo(1));
            });
        }
        finally
        {
            foreach (var r in raceResponses)
            {
                r.Dispose();
            }
        }
    }

    [Test]
    public async Task CompleteCareTask_AfterRework_ShouldRejectReusedHistoricPhotoAndPreserveHistory()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var taskId = await SeedInProgressTaskAsync(ownerId);

        // Round 1: upload P1 + Complete
        var p1 = await UploadPhotoSuccessfullyAsync(taskId, CreateValidStaticPngBytes(64, 64), "round1.png", "image/png");
        var rv1 = await GetTaskRowVersionBase64Async(taskId);
        using (var complete1 = await _client.PostAsJsonAsync(
            $"/api/care-tasks/{taskId}/complete",
            new CompleteCareTaskPayload([p1.Id], "Round 1 report", rv1)))
        {
            Assert.That(complete1.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }

        // Request Rework -> status returns InProgress, P1 archived to CompletionHistory[0]
        var rv2 = await GetTaskRowVersionBase64Async(taskId);
        using (var reworkResp = await _client.PostAsJsonAsync(
            $"/api/care-tasks/{taskId}/rework",
            new RequestCareTaskReworkRequest("Photo blurry; take a fresh shot", rv2)))
        {
            Assert.That(reworkResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }

        // Round 2: upload P2, attempt to reuse P1 -> 400 ReusedHistoricPhoto; history retained in GetById
        var p2 = await UploadPhotoSuccessfullyAsync(taskId, CreateValidStaticPngBytes(48, 48), "round2.png", "image/png");
        var rv3 = await GetTaskRowVersionBase64Async(taskId);

        using (var reuseResp = await _client.PostAsJsonAsync(
            $"/api/care-tasks/{taskId}/complete",
            new CompleteCareTaskPayload([p2.Id, p1.Id], "Reusing P1", rv3)))
        {
            var body = await reuseResp.Content.ReadAsStringAsync();
            Assert.Multiple(() =>
            {
                Assert.That(reuseResp.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
                Assert.That(reuseResp.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
                Assert.That(body, Does.Contain(CareTaskErrors.PhotoAttachment.ReusedHistoricPhoto.Code));
            });
        }

        using (var detailResp = await _client.GetAsync($"/api/care-tasks/{taskId}"))
        {
            Assert.That(detailResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            var detail = await detailResp.Content.ReadFromJsonAsync<CareTaskDetailResponse>(JsonOptions);
            Assert.Multiple(() =>
            {
                Assert.That(detail, Is.Not.Null);
                Assert.That(detail!.CurrentCompletion, Is.Null);
                Assert.That(detail.CompletionHistory, Has.Count.EqualTo(1));
                Assert.That(detail.CompletionHistory[0].Photos, Has.Count.EqualTo(1));
                Assert.That(detail.CompletionHistory[0].Photos[0].PhotoId, Is.EqualTo(p1.Id));
            });
        }

        // Round 2 with strictly fresh P2 succeeds
        using var finalResp = await _client.PostAsJsonAsync(
            $"/api/care-tasks/{taskId}/complete",
            new CompleteCareTaskPayload([p2.Id], "Fresh Round 2", rv3));
        Assert.That(finalResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    #endregion

    #region Helpers & Infrastructure Decorations

    private async Task<HttpResponseMessage> PostPhotoMultipartAsync(
        Guid taskId,
        byte[] payload,
        string fileName,
        string contentType,
        string? idempotencyKey = null)
    {
        using var content = new MultipartFormDataContent();
        using var fileContent = new ByteArrayContent(payload);
        fileContent.Headers.ContentType = MediaTypeHeaderValue.Parse(contentType);
        content.Add(fileContent, "file", fileName);

        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/care-tasks/{taskId}/photos");
        request.Content = content;
        if (!string.IsNullOrWhiteSpace(idempotencyKey))
        {
            request.Headers.TryAddWithoutValidation("Idempotency-Key", idempotencyKey);
        }

        return await _client.SendAsync(request);
    }

    private async Task<AttachmentResponse> UploadPhotoSuccessfullyAsync(
        Guid taskId,
        byte[] payload,
        string fileName,
        string contentType)
    {
        using var resp = await PostPhotoMultipartAsync(taskId, payload, fileName, contentType, Guid.NewGuid().ToString("N"));
        var text = await resp.Content.ReadAsStringAsync();
        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.Created), $"Upload prerequisite failed: {text}");
        var dto = JsonSerializer.Deserialize<AttachmentResponse>(text, JsonOptions);
        Assert.That(dto, Is.Not.Null);
        return dto!;
    }

    private async Task<string> GetTaskRowVersionBase64Async(Guid taskId)
    {
        using var scope = _testFactory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var rowVersion = await db.CareTasks
            .AsNoTracking()
            .Where(t => t.Id == taskId)
            .Select(t => t.RowVersion)
            .SingleAsync();
        return Convert.ToBase64String(rowVersion);
    }

    private int CountFilesUnderTask(Guid taskId)
    {
        var taskDir = Path.Combine(_storageRoot, "care-tasks", taskId.ToString("N"));
        return Directory.Exists(taskDir)
            ? Directory.GetFiles(taskDir, "*", SearchOption.AllDirectories).Length
            : 0;
    }

    private async Task ResetGlobalAccountingAndLedgersAsync()
    {
        using var scope = _testFactory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        await db.Set<TaskPhotoUploadReservation>().ExecuteDeleteAsync();
        await db.Set<DailyStorageIngestionLedger>().ExecuteDeleteAsync();

        var accounting = await db.Set<StorageVolumeAccounting>().FirstOrDefaultAsync(x => x.Id == 1);
        var now = _timeProvider.GetUtcNow();
        if (accounting is null)
        {
            accounting = StorageVolumeAccounting.CreateSingleton(
                maxVolumeBytes: TenGiB,
                totalAllocatedBytes: 0,
                outstandingWriterLiabilityBytes: 0,
                lastPhysicalBytesObserved: 0,
                lastObservedMetricTimestamp: now,
                lastTelemetryPolledAt: now);
            await db.Set<StorageVolumeAccounting>().AddAsync(accounting);
            await db.SaveChangesAsync();
        }
        else
        {
            await db.Set<StorageVolumeAccounting>()
                .Where(x => x.Id == 1)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.TotalAllocatedBytes, 0L)
                    .SetProperty(x => x.OutstandingWriterLiabilityBytes, 0L)
                    .SetProperty(x => x.MaxVolumeBytes, TenGiB)
                    .SetProperty(x => x.LastPhysicalBytesObserved, (long?)0L)
                    .SetProperty(x => x.LastObservedMetricTimestamp, (DateTimeOffset?)now)
                    .SetProperty(x => x.LastTelemetryPolledAt, (DateTimeOffset?)now));
        }
    }

    private async Task ConfigureGlobalAccountingAsync(
        long maxVolumeBytes = TenGiB,
        long totalAllocatedBytes = 0,
        long outstandingBytes = 0,
        long? lastPhysicalBytes = 0,
        DateTimeOffset? lastObservedTimestamp = null,
        DateTimeOffset? lastPolledAt = null)
    {
        using var scope = _testFactory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await db.Set<StorageVolumeAccounting>()
            .Where(x => x.Id == 1)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.MaxVolumeBytes, maxVolumeBytes)
                .SetProperty(x => x.TotalAllocatedBytes, totalAllocatedBytes)
                .SetProperty(x => x.OutstandingWriterLiabilityBytes, outstandingBytes)
                .SetProperty(x => x.LastPhysicalBytesObserved, lastPhysicalBytes)
                .SetProperty(x => x.LastObservedMetricTimestamp, lastObservedTimestamp)
                .SetProperty(x => x.LastTelemetryPolledAt, lastPolledAt));
    }

    private Task<Guid> SeedInProgressTaskAsync(
        Guid ownerId,
        CareTaskExecutionMethod executionMethod = CareTaskExecutionMethod.Personal,
        bool activateInvitation = false) =>
        SeedTaskCoreAsync(ownerId, startTask: true, executionMethod, activateInvitation);

    private Task<Guid> SeedScheduledTaskAsync(Guid ownerId) =>
        SeedTaskCoreAsync(ownerId, startTask: false, CareTaskExecutionMethod.Personal, activateInvitation: false);

    private async Task<Guid> SeedTaskCoreAsync(
        Guid ownerId,
        bool startTask,
        CareTaskExecutionMethod executionMethod,
        bool activateInvitation)
    {
        Guid orchardId;
        Guid varietyId;
        using (var lookupScope = _testFactory.Services.CreateScope())
        {
            var lookupDb = lookupScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var existingOrchard = await lookupDb.MemberOrchards.FirstOrDefaultAsync(o => o.OwnerId == ownerId);
            if (existingOrchard is not null)
            {
                orchardId = existingOrchard.Id;
                var fruitType = FruitType.Create($"Fruit {Guid.NewGuid():N}");
                var variety = Variety.Create(fruitType.Id, "Cam Sanh");
                lookupDb.FruitTypes.Add(fruitType);
                lookupDb.Varieties.Add(variety);
#if !NAME_KEY_DROP
                var extraSuffix = Guid.NewGuid().ToString("N")[..8];
                lookupDb.Entry(fruitType).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT{extraSuffix}");
                lookupDb.Entry(variety).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VR{extraSuffix}");
#endif
                await lookupDb.SaveChangesAsync();
                varietyId = variety.Id;
            }
            else
            {
                orchardId = Guid.Empty;
                varietyId = Guid.Empty;
            }
        }

        if (orchardId == Guid.Empty)
        {
            var seededPlant = await PlantSpatialSeeder.SeedPlantAsync(_testFactory.Services, ownerId);
            orchardId = seededPlant.OrchardId;
            varietyId = seededPlant.VarietyId;
        }

        using var scope = _testFactory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var today = PlantSpatialSeeder.VietnamToday();

        var zone = await db.Zones.FirstAsync(z => z.MemberOrchardId == orchardId);

        var lifecycle = VarietyLifecycle.Create(orchardId, varietyId, today, 1).Value;
        var lifecycleStage = lifecycle.AddLifecycleStage(10, "Productive").Value;
        var seasonalStage = lifecycleStage.AddSeasonalStage(10, "Flowering").Value;

        var season = CropSeason.Create(
            zone.Id,
            varietyId,
            lifecycleStage.Id,
            lifecycle.Id,
            seasonalStage.Id,
            $"Season {suffix}",
            today,
            baselineLifecycle: lifecycle,
            zone: zone).Value;

        var applyResult = season.ApplyCarePlan(lifecycle, today, new Dictionary<Guid, DateOnly>());
        Assert.That(applyResult.IsSuccess, Is.True);

        var stage = season.Stages.First(s => s.SeasonalStageId == seasonalStage.Id);
        var task = CareTask.CreateRoutine(
            orchardId,
            season.Id,
            stage.Id,
            CareTaskTargetScope.Zone,
            today.AddDays(1),
            executionMethod,
            cropSeason: season,
            cropSeasonStage: stage,
            targetZoneId: zone.Id,
            targetZone: zone,
            workInstructions: "Capture clear completion photos").Value;

        if (startTask)
        {
            Assert.That(task.Start(BaseUtc.AddHours(-1)).IsSuccess, Is.True);
        }

        if (activateInvitation)
        {
            Assert.That(task.ActivateInvitation($"hash-{suffix}", $"prot-{suffix}").IsSuccess, Is.True);
        }

        db.VarietyLifecycles.Add(lifecycle);
        db.CropSeasons.Add(season);
        db.CareTasks.Add(task);
        await db.SaveChangesAsync();

        return task.Id;
    }

    private static void DecorateService<TService>(
        IServiceCollection services,
        Func<TService, TService> decoratorFactory)
        where TService : class
    {
        var descriptor = services.LastOrDefault(d => d.ServiceType == typeof(TService));
        if (descriptor is null)
        {
            return;
        }

        services.Remove(descriptor);
        services.Add(ServiceDescriptor.Describe(
            typeof(TService),
            sp =>
            {
                var inner = descriptor.ImplementationInstance as TService
                    ?? (descriptor.ImplementationFactory is not null
                        ? (TService)descriptor.ImplementationFactory(sp)
                        : (TService)ActivatorUtilities.CreateInstance(sp, descriptor.ImplementationType!));
                return decoratorFactory(inner);
            },
            descriptor.Lifetime));
    }

    #endregion

    #region Deterministic Binary Image Generators

    private static byte[] CreateValidStaticPngBytes(int width = 64, int height = 64, bool includeAcTl = false)
    {
        using var output = new MemoryStream();
        byte[] signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        output.Write(signature);

        var ihdr = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(0, 4), width);
        BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(4, 4), height);
        ihdr[8] = 8; // Bit depth
        ihdr[9] = 2; // RGB
        ihdr[10] = 0;
        ihdr[11] = 0;
        ihdr[12] = 0;
        WritePngChunk(output, "IHDR", ihdr);

        if (includeAcTl)
        {
            var actl = new byte[8];
            BinaryPrimitives.WriteInt32BigEndian(actl.AsSpan(0, 4), 2);
            BinaryPrimitives.WriteInt32BigEndian(actl.AsSpan(4, 4), 0);
            WritePngChunk(output, "acTL", actl);
        }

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

    private static byte[] CreateAnimatedPngBytes(int width, int height) =>
        CreateValidStaticPngBytes(width, height, includeAcTl: true);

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

        // SOI + APP0 (JFIF 1.01)
        output.Write([0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00, 0x01, 0x01, 0x00, 0x00, 0x01, 0x00, 0x01, 0x00, 0x00]);

        // COM segment (1024 padding bytes so total file >= 1 KiB)
        const ushort comPayloadLen = 1024;
        output.Write([0xFF, 0xFE]);
        var comLen = new byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(comLen, (ushort)(comPayloadLen + 2));
        output.Write(comLen);
        var commentBytes = new byte[comPayloadLen];
        Array.Fill(commentBytes, (byte)'A');
        output.Write(commentBytes);

        // DQT (table 0, all 1s)
        output.Write([0xFF, 0xDB, 0x00, 0x43, 0x00]);
        var quant = new byte[64];
        Array.Fill(quant, (byte)1);
        output.Write(quant);

        // SOF0 (Baseline DCT, 8-bit, 1x1 grayscale)
        output.Write([0xFF, 0xC0, 0x00, 0x0B, 0x08, 0x00, 0x01, 0x00, 0x01, 0x01, 0x01, 0x11, 0x00]);

        // DHT (DC 0: counts=[0,2,...], values=[0x00, 0x01])
        output.Write([0xFF, 0xC4, 0x00, 0x15, 0x00, 0x00, 0x02, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x01]);

        // DHT (AC 0: counts=[0,2,...], values=[0x00, 0x01])
        output.Write([0xFF, 0xC4, 0x00, 0x15, 0x10, 0x00, 0x02, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x01]);

        // SOS + 1 MCU (DC=0 [00], AC=EOB [00] -> 0000_1111 = 0x0F) + EOI
        output.Write([0xFF, 0xDA, 0x00, 0x08, 0x01, 0x01, 0x00, 0x00, 0x3F, 0x00, 0x0F, 0xFF, 0xD9]);
        return output.ToArray();
    }

    private static byte[] CreateValidStaticWebpBytes() => CreateWebpContainer(animated: false);

    private static byte[] CreateAnimatedWebpBytes() => CreateWebpContainer(animated: true);

    private static byte[] CreateWebpContainer(bool animated)
    {
        using var chunks = new MemoryStream();

        // VP8X (10 bytes): bit 2 = XMP (0x04), bit 1 = Animation (0x02)
        byte flags = animated ? (byte)0x06 : (byte)0x04;
        byte[] vp8x = [flags, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00];
        WriteRiffChunk(chunks, "VP8X", vp8x);

        // Minimal 1x1 VP8L payload (9 bytes)
        byte[] vp8l = [0x2F, 0x00, 0x00, 0x00, 0x00, 0x88, 0x88, 0xFE, 0x07];
        WriteRiffChunk(chunks, "VP8L", vp8l);

        // XMP metadata chunk padded >= 1024 bytes so file meets 1 KiB minimum
        var xmp = Encoding.UTF8.GetBytes("<x:xmpmeta xmlns:x=\"adobe:ns:meta/\">" + new string(' ', 1024) + "</x:xmpmeta>");
        WriteRiffChunk(chunks, "XMP ", xmp);

        var bodyBytes = chunks.ToArray();
        using var riff = new MemoryStream();
        riff.Write(Encoding.ASCII.GetBytes("RIFF"));
        var riffSize = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(riffSize, 4 + bodyBytes.Length);
        riff.Write(riffSize);
        riff.Write(Encoding.ASCII.GetBytes("WEBP"));
        riff.Write(bodyBytes);
        return riff.ToArray();
    }

    private static void WriteRiffChunk(MemoryStream output, string fourCc, byte[] data)
    {
        output.Write(Encoding.ASCII.GetBytes(fourCc));
        var lenBytes = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(lenBytes, data.Length);
        output.Write(lenBytes);
        output.Write(data);
        if ((data.Length & 1) != 0)
        {
            output.WriteByte(0x00);
        }
    }

    private static byte[] CreateGifBytes(int totalBytes)
    {
        var bytes = new byte[totalBytes];
        byte[] header = [0x47, 0x49, 0x46, 0x38, 0x39, 0x61, 0x01, 0x00, 0x01, 0x00, 0x80, 0x00, 0x00];
        Array.Copy(header, bytes, header.Length);
        bytes[^1] = 0x3B;
        return bytes;
    }

    #endregion

    #region Fault & Hook Test Doubles

    private sealed class HookableFileStorageState
    {
        public bool ReturnExistsFalse { get; set; }
        public bool ThrowOnExists { get; set; }

        public void Reset()
        {
            ReturnExistsFalse = false;
            ThrowOnExists = false;
        }
    }

    private sealed class HookableFileStorage(IFileStorage inner, HookableFileStorageState state) : IFileStorage
    {
        public Task<string> UploadAsync(Stream content, string storageKey, string contentType, CancellationToken ct = default) =>
            inner.UploadAsync(content, storageKey, contentType, ct);

        public Task<Stream> OpenReadAsync(string storageKey, CancellationToken ct = default) =>
            inner.OpenReadAsync(storageKey, ct);

        public Task<bool> ExistsAsync(string storageKey, CancellationToken ct = default)
        {
            if (state.ThrowOnExists)
            {
                throw new IOException("Simulated blob storage outage during completion ExistsAsync.");
            }

            if (state.ReturnExistsFalse)
            {
                return Task.FromResult(false);
            }

            return inner.ExistsAsync(storageKey, ct);
        }

        public Task<bool> DeleteIfExistsAsync(string storageKey, CancellationToken ct = default) =>
            inner.DeleteIfExistsAsync(storageKey, ct);

        public Task<StorageTerminationResult> TerminateAndFenceWriterAsync(string storageKey, Guid attemptKey, CancellationToken ct = default) =>
            inner.TerminateAndFenceWriterAsync(storageKey, attemptKey, ct);
    }

    private sealed class HookableIngressGateState
    {
        public bool ReturnBusy { get; set; }

        public void Reset() => ReturnBusy = false;
    }

    private sealed class HookableIngressUploadConcurrencyGate(
        IIngressUploadConcurrencyGate inner,
        HookableIngressGateState state) : IIngressUploadConcurrencyGate
    {
        public Task<Result<IAsyncDisposable>> TryEnterAsync(CancellationToken ct = default)
        {
            if (state.ReturnBusy)
            {
                return Task.FromResult(Result.Failure<IAsyncDisposable>(StorageErrors.IngressBusy));
            }

            return inner.TryEnterAsync(ct);
        }
    }

    private sealed class SimulatedSqlUnavailableException(string message) : DbException(message);

    private sealed class PhotoUploadSqlFaultInterceptor : DbCommandInterceptor
    {
        public bool FailOnTaskReservationSql { get; set; }
        public bool FailOnAttachmentInsertSql { get; set; }

        public void Reset()
        {
            FailOnTaskReservationSql = false;
            FailOnAttachmentInsertSql = false;
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            MaybeThrowFault(command);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            MaybeThrowFault(command);
            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }

        private void MaybeThrowFault(DbCommand command)
        {
            var sql = command.CommandText;
            if (string.IsNullOrEmpty(sql))
            {
                return;
            }

            if (FailOnTaskReservationSql && sql.Contains("TaskPhotoUploadReservations", StringComparison.Ordinal))
            {
                throw new SimulatedSqlUnavailableException("Simulated SQL outage during reservation lease query.");
            }

            if (FailOnAttachmentInsertSql &&
                sql.Contains("INSERT", StringComparison.OrdinalIgnoreCase) &&
                sql.Contains("Attachments", StringComparison.OrdinalIgnoreCase))
            {
                throw new SimulatedSqlUnavailableException("Simulated SQL outage during Finalize Attachment insert.");
            }
        }
    }

    #endregion
}
