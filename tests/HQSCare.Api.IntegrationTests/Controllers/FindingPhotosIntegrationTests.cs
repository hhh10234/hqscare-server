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
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.Auth.DTOs;
using HQSCare.Application.Features.Findings.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

/// <summary>
/// Test-First end-to-end wire HTTP, SQL Server, <c>LocalFileStorage</c>, and out-of-process <c>SkiaSharp</c>
/// <c>DecoderWorker</c> integration tests for UC-064 Finding Photo upload, detail projection, and private download.
/// </summary>
[TestFixture]
[NonParallelizable]
public sealed class FindingPhotosIntegrationTests
{
    private const long TenGiB = 10L * 1024 * 1024 * 1024;
    private static readonly GeometryFactory GeometryFactory = new(new PrecisionModel(), 4326);
    private static readonly DateTimeOffset BaseUtc = new(2026, 11, 26, 4, 0, 0, TimeSpan.Zero);

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private sealed class SettableTimeProvider(DateTimeOffset initialUtcNow) : TimeProvider
    {
        private DateTimeOffset _utcNow = initialUtcNow;

        public void SetUtcNow(DateTimeOffset utcNow) => _utcNow = utcNow;

        public void Advance(TimeSpan delta) => _utcNow = _utcNow.Add(delta);

        public override DateTimeOffset GetUtcNow() => _utcNow;
    }

    private sealed record SeededFindingContext(
        Guid OwnerId,
        string OwnerToken,
        string OwnerUsername,
        string OwnerPassword,
        Guid OrchardId,
        Guid ZoneId,
        Guid FindingId);

    private SettableTimeProvider _timeProvider = null!;
    private FindingPhotoSqlFaultInterceptor _sqlFaultInterceptor = null!;
    private HookableIngressGateState _ingressGateHook = null!;
    private string _storageRoot = null!;
    private CustomWebApplicationFactory _factory = null!;
    private WebApplicationFactory<Program> _testFactory = null!;
    private HttpClient _client = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        _timeProvider = new SettableTimeProvider(BaseUtc);
        _sqlFaultInterceptor = new FindingPhotoSqlFaultInterceptor();
        _ingressGateHook = new HookableIngressGateState();
        _storageRoot = Path.Combine(Path.GetTempPath(), $"hqscare-finding-photo-it-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_storageRoot);

        _factory = new CustomWebApplicationFactory(timeProvider: _timeProvider);
        _testFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("LocalFileStorage:BasePath", _storageRoot);
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<IInterceptor>(_sqlFaultInterceptor);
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

                        return expires.Value >= now - skew;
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
        _ingressGateHook.Reset();
        _client.DefaultRequestHeaders.Authorization = null;
        _timeProvider.SetUtcNow(BaseUtc);
        await ResetGlobalAccountingAndLedgersAsync();
    }

    [TearDown]
    public async Task TearDownAsync()
    {
        _sqlFaultInterceptor.Reset();
        _ingressGateHook.Reset();
        _client.DefaultRequestHeaders.Authorization = null;
        await ResetGlobalAccountingAndLedgersAsync();
    }

    [Test]
    public async Task UploadPhoto_WhenUnauthenticated_ShouldReturn401Unauthorized()
    {
        using var response = await PostFindingPhotoMultipartAsync(
            Guid.NewGuid(),
            Guid.NewGuid(),
            CreateValidStaticPngBytes(),
            "photo.png",
            "image/png");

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

        using var response = await PostFindingPhotoMultipartAsync(
            Guid.NewGuid(),
            Guid.NewGuid(),
            CreateValidStaticPngBytes(),
            "photo.png",
            "image/png");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
            Assert.That(body, Does.Contain("Auth.Forbidden"));
        });
    }

    [Test]
    public async Task UploadAndGetPhoto_WhenRouteIdsAreInvalidGuids_ShouldReturn400CommonInvalidInputType()
    {
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var getResp = await _client.GetAsync($"/api/orchards/not-a-guid/findings/{Guid.NewGuid()}/photos/{Guid.NewGuid()}");
        using var getPhotoResp = await _client.GetAsync($"/api/orchards/{Guid.NewGuid()}/findings/{Guid.NewGuid()}/photos/bad-photo-id");

        using var content = new MultipartFormDataContent();
        using var fileContent = new ByteArrayContent(CreateValidStaticPngBytes());
        fileContent.Headers.ContentType = MediaTypeHeaderValue.Parse("image/png");
        content.Add(fileContent, "file", "leaf.png");
        using var postResp = await _client.PostAsync($"/api/orchards/{Guid.NewGuid()}/findings/not-a-guid/photos", content);

        var getBody = await getResp.Content.ReadAsStringAsync();
        var getPhotoBody = await getPhotoResp.Content.ReadAsStringAsync();
        var postBody = await postResp.Content.ReadAsStringAsync();

        Assert.Multiple(() =>
        {
            Assert.That(getResp.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(getBody, Does.Contain("Common.InvalidInputType"));
            Assert.That(getPhotoResp.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(getPhotoBody, Does.Contain("Common.InvalidInputType"));
            Assert.That(postResp.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(postBody, Does.Contain("Common.InvalidInputType"));
        });
    }

    [Test]
    public async Task UploadPhoto_WhenOrchardOrFindingMissingOrForeign_ShouldReturn404WithoutWritingBlobOrLedger()
    {
        var foreign = await SeedOrchardAndFindingAsync();
        var caller = await SeedOrchardAndFindingAsync();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", caller.OwnerToken);

        var pngBytes = CreateValidStaticPngBytes();

        using var missingOrchardResp = await PostFindingPhotoMultipartAsync(
            Guid.NewGuid(), caller.FindingId, pngBytes, "a.png", "image/png");
        using var missingFindingResp = await PostFindingPhotoMultipartAsync(
            caller.OrchardId, Guid.NewGuid(), pngBytes, "b.png", "image/png");
        using var foreignOrchardResp = await PostFindingPhotoMultipartAsync(
            foreign.OrchardId, foreign.FindingId, pngBytes, "c.png", "image/png");
        using var crossOrchardFindingResp = await PostFindingPhotoMultipartAsync(
            caller.OrchardId, foreign.FindingId, pngBytes, "d.png", "image/png");

        using var scope = _testFactory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var foreignReservations = await db.TaskPhotoUploadReservations.CountAsync(r => r.TaskId == foreign.FindingId);

        Assert.Multiple(() =>
        {
            Assert.That(missingOrchardResp.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(missingFindingResp.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(foreignOrchardResp.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(crossOrchardFindingResp.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(foreignReservations, Is.EqualTo(0));
            Assert.That(Directory.Exists(Path.Combine(_storageRoot, "findings", foreign.FindingId.ToString("N"))), Is.False);
        });
    }

    [Test]
    public async Task UploadPhoto_WhenFindingIsResolved_ShouldReturn409AlreadyResolvedWithoutMutatingStorage()
    {
        var ctx = await SeedOrchardAndFindingAsync(FindingStatus.Resolved);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ctx.OwnerToken);

        using var response = await PostFindingPhotoMultipartAsync(
            ctx.OrchardId,
            ctx.FindingId,
            CreateValidStaticPngBytes(),
            "resolved.png",
            "image/png",
            Guid.NewGuid().ToString("N"));
        var body = await response.Content.ReadAsStringAsync();

        using var scope = _testFactory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var reservations = await db.TaskPhotoUploadReservations.CountAsync(r => r.TaskId == ctx.FindingId);

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            Assert.That(body, Does.Contain(FindingErrors.AlreadyResolved.Code));
            Assert.That(reservations, Is.EqualTo(0));
            Assert.That(Directory.Exists(Path.Combine(_storageRoot, "findings", ctx.FindingId.ToString("N"))), Is.False);
        });
    }

    [Test]
    public async Task UploadPhoto_WhenValidPngJpegAndWebp_ShouldPersistReferencedAttachmentWriteAuditProjectDetailAndServePrivateDownload()
    {
        var ctx = await SeedOrchardAndFindingAsync();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ctx.OwnerToken);

        var cases = new (string MimeType, string FileName, byte[] Bytes)[]
        {
            ("image/png", "leaf-spot.png", CreateValidStaticPngBytes(64, 48)),
            ("image/jpeg", "bark-lesion.jpg", CreateValidStaticJpegBytes()),
            ("image/webp", "fruit-rot.webp", CreateValidStaticWebpBytes())
        };

        var uploadedIds = new List<Guid>();
        foreach (var (mimeType, fileName, payload) in cases)
        {
            _timeProvider.Advance(TimeSpan.FromSeconds(5));
            using var response = await PostFindingPhotoMultipartAsync(
                ctx.OrchardId,
                ctx.FindingId,
                payload,
                fileName,
                mimeType,
                Guid.NewGuid().ToString("N"));
            var responseText = await response.Content.ReadAsStringAsync();

            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created), $"Expected 201 for {mimeType}, body: {responseText}");

            var dto = JsonSerializer.Deserialize<FindingPhotoAttachmentDto>(responseText, JsonOptions);
            Assert.That(dto, Is.Not.Null);
            uploadedIds.Add(dto!.Id);

            Assert.Multiple(() =>
            {
                Assert.That(dto.Id, Is.Not.EqualTo(Guid.Empty));
                Assert.That(dto.FindingId, Is.EqualTo(ctx.FindingId));
                Assert.That(dto.FileName, Is.EqualTo(fileName));
                Assert.That(dto.FileSize, Is.EqualTo(payload.Length));
                Assert.That(dto.ContentType, Is.EqualTo(mimeType));
                Assert.That(dto.Width, Is.GreaterThan(0));
                Assert.That(dto.Height, Is.GreaterThan(0));
                Assert.That(
                    response.Headers.Location?.ToString(),
                    Does.EndWith($"/api/orchards/{ctx.OrchardId}/findings/{ctx.FindingId}/photos/{dto.Id}"));
            });

            using var downloadResp = await _client.GetAsync(
                $"/api/orchards/{ctx.OrchardId}/findings/{ctx.FindingId}/photos/{dto.Id}");
            var downloadedBytes = await downloadResp.Content.ReadAsByteArrayAsync();

            Assert.Multiple(() =>
            {
                Assert.That(downloadResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
                Assert.That(downloadedBytes, Is.EqualTo(payload));
                Assert.That(downloadResp.Content.Headers.ContentType?.MediaType, Is.EqualTo(mimeType));
                Assert.That(downloadResp.Headers.CacheControl?.ToString(), Does.Contain("private"));
                Assert.That(downloadResp.Headers.CacheControl?.ToString(), Does.Contain("no-store"));
                Assert.That(downloadResp.Headers.TryGetValues("X-Content-Type-Options", out var nosniffValues), Is.True);
                Assert.That(nosniffValues!.Single(), Is.EqualTo("nosniff"));
                Assert.That(downloadResp.Content.Headers.ContentDisposition?.DispositionType, Is.EqualTo("inline"));
            });
        }

        using var scope = _testFactory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var attachments = await db.Attachments
            .AsNoTracking()
            .Where(a => a.EntityType == "Finding" && a.EntityId == ctx.FindingId && a.DocumentKind == DocumentKind.FindingPhoto)
            .OrderBy(a => a.UploadedAt)
            .ThenBy(a => a.Id)
            .ToListAsync();
        var reservations = await db.TaskPhotoUploadReservations
            .AsNoTracking()
            .Where(r => r.TaskId == ctx.FindingId)
            .ToListAsync();
        var histories = await db.ChangeHistories
            .AsNoTracking()
            .Where(h => h.EntityType == "Finding" && h.EntityId == ctx.FindingId && h.ChangedFields == "Photos")
            .ToListAsync();
        var accounting = await db.StorageVolumeAccountings.AsNoTracking().SingleAsync(x => x.Id == 1);

        Assert.Multiple(() =>
        {
            Assert.That(attachments, Has.Count.EqualTo(3));
            Assert.That(attachments.All(a => a.FileType == FileType.Photo && a.ActorType == ActorType.User), Is.True);
            Assert.That(reservations, Has.Count.EqualTo(3));
            Assert.That(reservations.All(r =>
                r.Status == UploadReservationStatus.Referenced &&
                r.ChargeState == ChargeAccountingState.Allocated &&
                r.ReferencedAt.HasValue), Is.True);
            Assert.That(histories, Has.Count.EqualTo(3));
            Assert.That(histories.All(h => h.Action == "Update" && h.ChangedBy == ctx.OwnerId), Is.True);
            Assert.That(accounting.OutstandingWriterLiabilityBytes, Is.EqualTo(0));
            Assert.That(accounting.TotalAllocatedBytes, Is.EqualTo(attachments.Sum(a => a.FileSize)));
        });

        using var detailResp = await _client.GetAsync($"/api/orchards/{ctx.OrchardId}/findings/{ctx.FindingId}");
        var detailBody = await detailResp.Content.ReadAsStringAsync();
        Assert.That(detailResp.StatusCode, Is.EqualTo(HttpStatusCode.OK), detailBody);
        var detailDto = JsonSerializer.Deserialize<FindingDetailDto>(detailBody, JsonOptions);

        Assert.That(detailDto, Is.Not.Null);
        Assert.That(detailDto!.Photos.Select(p => p.Id), Is.EqualTo(uploadedIds));
    }

    [Test]
    public async Task UploadPhoto_WhenReplayedWithIdempotencyKey_ShouldReturn200SamePhotoAndRejectMismatchWith422()
    {
        var ctx = await SeedOrchardAndFindingAsync();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ctx.OwnerToken);

        var payloadA = CreateValidStaticPngBytes(64, 64);
        var payloadB = CreateValidStaticPngBytes(48, 48);
        var idemKey = $"finding-idem-{Guid.NewGuid():N}";

        using var firstResp = await PostFindingPhotoMultipartAsync(
            ctx.OrchardId, ctx.FindingId, payloadA, "photo.png", "image/png", idemKey);
        Assert.That(firstResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var created = await firstResp.Content.ReadFromJsonAsync<FindingPhotoAttachmentDto>(JsonOptions);

        using var replayResp = await PostFindingPhotoMultipartAsync(
            ctx.OrchardId, ctx.FindingId, payloadA, "photo.png", "image/png", idemKey);
        var replayBody = await replayResp.Content.ReadAsStringAsync();
        var replayed = JsonSerializer.Deserialize<FindingPhotoAttachmentDto>(replayBody, JsonOptions);

        using var mismatchResp = await PostFindingPhotoMultipartAsync(
            ctx.OrchardId, ctx.FindingId, payloadB, "photo.png", "image/png", idemKey);
        var mismatchBody = await mismatchResp.Content.ReadAsStringAsync();

        using var scope = _testFactory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var attachmentCount = await db.Attachments.CountAsync(a => a.EntityType == "Finding" && a.EntityId == ctx.FindingId);
        var auditCount = await db.ChangeHistories.CountAsync(h => h.EntityType == "Finding" && h.EntityId == ctx.FindingId && h.ChangedFields == "Photos");

        Assert.Multiple(() =>
        {
            Assert.That(replayResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(replayed, Is.Not.Null);
            Assert.That(replayed!.Id, Is.EqualTo(created!.Id));
            Assert.That(replayed.Width, Is.EqualTo(64));
            Assert.That(replayed.Height, Is.EqualTo(64));
            Assert.That(mismatchResp.StatusCode, Is.EqualTo(HttpStatusCode.UnprocessableEntity));
            Assert.That(mismatchBody, Does.Contain(CareTaskErrors.PhotoAttachment.IdempotencyKeyPayloadMismatch.Code));
            Assert.That(attachmentCount, Is.EqualTo(1));
            Assert.That(auditCount, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task UploadPhoto_WhenExceeding10PhotosPerFinding_ShouldReject11thWith400TooManyPhotosAndAllowReplayOf10th()
    {
        var ctx = await SeedOrchardAndFindingAsync();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ctx.OwnerToken);

        var photo10Payload = CreateValidStaticPngBytes(72, 72);
        var photo10Key = $"photo10-{Guid.NewGuid():N}";

        for (var i = 1; i <= 10; i++)
        {
            var payload = i == 10 ? photo10Payload : CreateValidStaticPngBytes(64, 64);
            var key = i == 10 ? photo10Key : Guid.NewGuid().ToString("N");
            using var resp = await PostFindingPhotoMultipartAsync(
                ctx.OrchardId, ctx.FindingId, payload, $"p{i}.png", "image/png", key);
            var txt = await resp.Content.ReadAsStringAsync();
            Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.Created), $"Photo #{i} failed: {txt}");
        }

        using var eleventhNoKey = await PostFindingPhotoMultipartAsync(
            ctx.OrchardId, ctx.FindingId, CreateValidStaticPngBytes(64, 64), "p11a.png", "image/png");
        var eleventhNoKeyBody = await eleventhNoKey.Content.ReadAsStringAsync();

        using var eleventhWithNewKey = await PostFindingPhotoMultipartAsync(
            ctx.OrchardId, ctx.FindingId, CreateValidStaticPngBytes(64, 64), "p11b.png", "image/png", Guid.NewGuid().ToString("N"));
        var eleventhWithNewKeyBody = await eleventhWithNewKey.Content.ReadAsStringAsync();

        using var replay10th = await PostFindingPhotoMultipartAsync(
            ctx.OrchardId, ctx.FindingId, photo10Payload, "p10.png", "image/png", photo10Key);

        Assert.Multiple(() =>
        {
            Assert.That(eleventhNoKey.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(eleventhNoKeyBody, Does.Contain(FindingErrors.TooManyPhotos.Code));
            Assert.That(eleventhNoKeyBody, Does.Not.Contain("validationErrors"));
            Assert.That(eleventhWithNewKey.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(eleventhWithNewKeyBody, Does.Contain(FindingErrors.TooManyPhotos.Code));
            Assert.That(eleventhWithNewKeyBody, Does.Not.Contain("validationErrors"));
            Assert.That(replay10th.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        });
    }

    [Test]
    public async Task UploadPhoto_WhenInvalidFormatAnimatedOrOversizedDimensions_ShouldReject400ViaSkiaSharpDecoderWorkerWithoutOrphans()
    {
        var ctx = await SeedOrchardAndFindingAsync();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ctx.OwnerToken);

        var badBinary = new byte[2048];
        Encoding.ASCII.GetBytes("NOT_IMAGE_DATA").CopyTo(badBinary, 0);

        using var badResp = await PostFindingPhotoMultipartAsync(ctx.OrchardId, ctx.FindingId, badBinary, "fake.jpg", "image/jpeg");
        using var apngResp = await PostFindingPhotoMultipartAsync(ctx.OrchardId, ctx.FindingId, CreateAnimatedPngBytes(32, 32), "anim.png", "image/png");
        using var oversizedResp = await PostFindingPhotoMultipartAsync(ctx.OrchardId, ctx.FindingId, CreateValidStaticPngBytes(4097, 4), "wide.png", "image/png");

        var apngBody = await apngResp.Content.ReadAsStringAsync();
        var oversizedBody = await oversizedResp.Content.ReadAsStringAsync();

        using var scope = _testFactory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var attachmentCount = await db.Attachments.CountAsync(a => a.EntityType == "Finding" && a.EntityId == ctx.FindingId);

        Assert.Multiple(() =>
        {
            Assert.That(badResp.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(apngResp.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(apngBody, Does.Contain(CareTaskErrors.PhotoAttachment.AnimatedImagesNotAllowed.Code));
            Assert.That(oversizedResp.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(oversizedBody, Does.Contain(CareTaskErrors.PhotoAttachment.DimensionsExceeded.Code));
            Assert.That(attachmentCount, Is.EqualTo(0));
            Assert.That(CountFilesUnderFinding(ctx.FindingId), Is.EqualTo(0));
        });
    }

    [Test]
    public async Task UploadPhoto_WhenSqlFaultDuringAttachmentInsert_ShouldReturn503CommitAmbiguousAndRetainBlobAndLiability()
    {
        var ctx = await SeedOrchardAndFindingAsync();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ctx.OwnerToken);

        long baselineLiability;
        using (var baselineScope = _testFactory.Services.CreateScope())
        {
            var baselineDb = baselineScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            baselineLiability = (await baselineDb.StorageVolumeAccountings.AsNoTracking().SingleAsync(x => x.Id == 1))
                .OutstandingWriterLiabilityBytes;
        }

        var payload = CreateValidStaticPngBytes(64, 64);
        var idemKey = $"fault-{Guid.NewGuid():N}";

        _sqlFaultInterceptor.FailOnAttachmentInsertSql = true;
        using var faultResp = await PostFindingPhotoMultipartAsync(
            ctx.OrchardId, ctx.FindingId, payload, "fault.png", "image/png", idemKey);
        var faultBody = await faultResp.Content.ReadAsStringAsync();

        _sqlFaultInterceptor.Reset();

        using var immediateRetryResp = await PostFindingPhotoMultipartAsync(
            ctx.OrchardId, ctx.FindingId, payload, "fault.png", "image/png", idemKey);
        var immediateRetryBody = await immediateRetryResp.Content.ReadAsStringAsync();

        _timeProvider.Advance(TimeSpan.FromMinutes(35));
        using var refreshLoginResp = await _client.PostAsJsonAsync(
            "/api/auth/login",
            new { Identifier = ctx.OwnerUsername, Password = ctx.OwnerPassword });
        Assert.That(refreshLoginResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var refreshedAuth = await refreshLoginResp.Content.ReadFromJsonAsync<AuthResponseDto>(JsonOptions);
        Assert.That(refreshedAuth, Is.Not.Null);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", refreshedAuth!.AccessToken);

        using var expiredRetryResp = await PostFindingPhotoMultipartAsync(
            ctx.OrchardId, ctx.FindingId, payload, "fault.png", "image/png", idemKey);
        var expiredRetryBody = await expiredRetryResp.Content.ReadAsStringAsync();

        using var scope = _testFactory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var reservation = await db.TaskPhotoUploadReservations
            .AsNoTracking()
            .SingleOrDefaultAsync(r => r.TaskId == ctx.FindingId);
        var accounting = await db.StorageVolumeAccountings.AsNoTracking().SingleAsync(x => x.Id == 1);

        Assert.Multiple(() =>
        {
            Assert.That(faultResp.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
            Assert.That(faultBody, Does.Contain(StorageErrors.CommitAmbiguous.Code));
            Assert.That(immediateRetryResp.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            Assert.That(immediateRetryBody, Does.Contain(CareTaskErrors.PhotoAttachment.UploadInProgress.Code));
            Assert.That(expiredRetryResp.StatusCode, Is.EqualTo(HttpStatusCode.Gone));
            Assert.That(expiredRetryBody, Does.Contain(CareTaskErrors.PhotoAttachment.LeaseExpired.Code));
            Assert.That(reservation, Is.Not.Null);
            Assert.That(reservation!.Status, Is.EqualTo(UploadReservationStatus.Uploaded));
            Assert.That(reservation.ChargeState, Is.EqualTo(ChargeAccountingState.Outstanding));
            Assert.That(accounting.OutstandingWriterLiabilityBytes - baselineLiability, Is.EqualTo(payload.Length));
            Assert.That(CountFilesUnderFinding(ctx.FindingId), Is.EqualTo(1));
        });
    }

    [Test]
    public async Task GetPhoto_WhenMissingOrWrongKindOrForeignOwner_ShouldReturn404()
    {
        var foreign = await SeedOrchardAndFindingAsync();
        var caller = await SeedOrchardAndFindingAsync();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", caller.OwnerToken);

        Attachment completionPhotoForSameId;
        using (var scope = _testFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            completionPhotoForSameId = Attachment.Create(
                "Finding",
                caller.FindingId,
                FileType.Photo,
                DocumentKind.CompletionPhoto,
                $"findings/{caller.FindingId:N}/wrong-kind.bin",
                "wrong-kind.png",
                "image/png",
                1024,
                caller.OwnerId,
                ActorType.User,
                BaseUtc);
            db.Attachments.Add(completionPhotoForSameId);
            await db.SaveChangesAsync();
        }

        using var missingResp = await _client.GetAsync($"/api/orchards/{caller.OrchardId}/findings/{caller.FindingId}/photos/{Guid.NewGuid()}");
        using var wrongKindResp = await _client.GetAsync($"/api/orchards/{caller.OrchardId}/findings/{caller.FindingId}/photos/{completionPhotoForSameId.Id}");
        using var foreignResp = await _client.GetAsync($"/api/orchards/{foreign.OrchardId}/findings/{foreign.FindingId}/photos/{Guid.NewGuid()}");

        var missingBody = await missingResp.Content.ReadAsStringAsync();
        var wrongKindBody = await wrongKindResp.Content.ReadAsStringAsync();

        Assert.Multiple(() =>
        {
            Assert.That(missingResp.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(missingBody, Does.Contain(FindingErrors.PhotoNotFoundCode));
            Assert.That(wrongKindResp.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(wrongKindBody, Does.Contain(FindingErrors.PhotoNotFoundCode));
            Assert.That(foreignResp.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        });
    }

    [Test]
    public async Task UploadPhoto_WhenIngressGateBusy_ShouldReturn503IngressBusy()
    {
        var ctx = await SeedOrchardAndFindingAsync();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ctx.OwnerToken);
        _ingressGateHook.ReturnBusy = true;

        using var response = await PostFindingPhotoMultipartAsync(
            ctx.OrchardId,
            ctx.FindingId,
            CreateValidStaticPngBytes(64, 64),
            "busy.png",
            "image/png");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
            Assert.That(body, Does.Contain(StorageErrors.IngressBusy.Code));
        });
    }

    private async Task<HttpResponseMessage> PostFindingPhotoMultipartAsync(
        Guid orchardId,
        Guid findingId,
        byte[] payload,
        string fileName,
        string contentType,
        string? idempotencyKey = null)
    {
        using var content = new MultipartFormDataContent();
        using var fileContent = new ByteArrayContent(payload);
        fileContent.Headers.ContentType = MediaTypeHeaderValue.Parse(contentType);
        content.Add(fileContent, "file", fileName);

        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/orchards/{orchardId}/findings/{findingId}/photos");
        request.Content = content;
        if (!string.IsNullOrWhiteSpace(idempotencyKey))
        {
            request.Headers.TryAddWithoutValidation("Idempotency-Key", idempotencyKey);
        }

        return await _client.SendAsync(request);
    }

    private async Task<SeededFindingContext> SeedOrchardAndFindingAsync(FindingStatus status = FindingStatus.OpenMonitoring)
    {
        var (token, username, _, password, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var today = _timeProvider.GetVietnamToday();

        using var scope = _testFactory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var orchardLegacyCode = $"ORC_{suffix}".Trim().ToUpperInvariant();
        var orchard = MemberOrchard.Create($"Orchard {suffix}", "Ben Tre", ownerId: ownerId);
        orchard.UpdateBoundary(CreatePolygon(106.0, 10.0, 106.5, 10.5));
        var zoneLegacyCode = "ZN-01";
        var zone = Zone.Create(orchard.Id, "Zone A", CreatePolygon(106.1, 10.1, 106.3, 10.3));
        var finding = Finding.Create(
            orchard.Id,
            today.AddDays(-2),
            InspectionScope.Zone,
            "Abnormal pest damage",
            affectedZoneId: zone.Id,
            affectedZone: zone).Value;

        if (status == FindingStatus.UnderTreatment)
        {
            finding.MarkUnderTreatment();
        }
        else if (status == FindingStatus.Resolved)
        {
            finding.Resolve(today.AddDays(-1));
        }

        db.MemberOrchards.Add(orchard);
        db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = orchardLegacyCode;
        db.Zones.Add(zone);
        db.Entry(zone).Property<string>("ZoneCode").CurrentValue = zoneLegacyCode;
        db.Findings.Add(finding);
        await db.SaveChangesAsync();

        return new SeededFindingContext(ownerId, token, username, password, orchard.Id, zone.Id, finding.Id);
    }

    private int CountFilesUnderFinding(Guid findingId)
    {
        var dir = Path.Combine(_storageRoot, "findings", findingId.ToString("N"));
        return Directory.Exists(dir) ? Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Length : 0;
    }

    private async Task ResetGlobalAccountingAndLedgersAsync()
    {
        using var scope = _testFactory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        await db.Set<TaskPhotoUploadReservation>().ExecuteDeleteAsync();
        await db.Set<DailyStorageIngestionLedger>().ExecuteDeleteAsync();

        var now = _timeProvider.GetUtcNow();
        var accounting = await db.Set<StorageVolumeAccounting>().FirstOrDefaultAsync(x => x.Id == 1);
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

    private static void DecorateService<TService>(
        IServiceCollection services,
        Func<TService, TService> decoratorFactory)
        where TService : class
    {
        var descriptor = services.LastOrDefault(d => d.ServiceType == typeof(TService));
        if (descriptor is null)
        {
            throw new InvalidOperationException($"Service '{typeof(TService).FullName}' must be registered before decorating.");
        }

        services.Remove(descriptor);
        services.Add(new ServiceDescriptor(
            typeof(TService),
            sp =>
            {
                TService inner;
                if (descriptor.ImplementationInstance is TService instance)
                {
                    inner = instance;
                }
                else if (descriptor.ImplementationFactory is not null)
                {
                    inner = (TService)descriptor.ImplementationFactory(sp);
                }
                else if (descriptor.ImplementationType is not null)
                {
                    inner = (TService)ActivatorUtilities.CreateInstance(sp, descriptor.ImplementationType);
                }
                else
                {
                    throw new InvalidOperationException($"Unsupported descriptor for '{typeof(TService).FullName}'.");
                }

                return decoratorFactory(inner);
            },
            descriptor.Lifetime));
    }

    private static Polygon CreatePolygon(double x1, double y1, double x2, double y2) =>
        GeometryFactory.CreatePolygon([
            new Coordinate(x1, y1),
            new Coordinate(x2, y1),
            new Coordinate(x2, y2),
            new Coordinate(x1, y2),
            new Coordinate(x1, y1)
        ]);

    private static byte[] CreateValidStaticPngBytes(int width = 64, int height = 64, bool includeAcTl = false)
    {
        using var output = new MemoryStream();
        output.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);

        var ihdr = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(0, 4), width);
        BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(4, 4), height);
        ihdr[8] = 8;
        ihdr[9] = 2;
        WritePngChunk(output, "IHDR", ihdr);

        if (includeAcTl)
        {
            var actl = new byte[8];
            BinaryPrimitives.WriteInt32BigEndian(actl.AsSpan(0, 4), 2);
            WritePngChunk(output, "acTL", actl);
        }

        var stride = 1 + (width * 3);
        var rawScanlines = new byte[height * stride];
        for (var y = 0; y < height; y++)
        {
            var rowOffset = y * stride;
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

    private static byte[] CreateValidStaticWebpBytes()
    {
        using var chunks = new MemoryStream();
        byte[] vp8x = [0x04, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00];
        WriteRiffChunk(chunks, "VP8X", vp8x);
        byte[] vp8l = [0x2F, 0x00, 0x00, 0x00, 0x00, 0x88, 0x88, 0xFE, 0x07];
        WriteRiffChunk(chunks, "VP8L", vp8l);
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

    private sealed class HookableIngressGateState
    {
        public bool ReturnBusy { get; set; }

        public void Reset() => ReturnBusy = false;
    }

    private sealed class HookableIngressUploadConcurrencyGate(
        IIngressUploadConcurrencyGate inner,
        HookableIngressGateState state) : IIngressUploadConcurrencyGate
    {
        public Task<Result<IAsyncDisposable>> TryEnterAsync(CancellationToken ct = default) =>
            state.ReturnBusy
                ? Task.FromResult(Result.Failure<IAsyncDisposable>(StorageErrors.IngressBusy))
                : inner.TryEnterAsync(ct);
    }

    private sealed class SimulatedSqlUnavailableException(string message) : DbException(message);

    private sealed class FindingPhotoSqlFaultInterceptor : DbCommandInterceptor
    {
        public bool FailOnAttachmentInsertSql { get; set; }

        public void Reset() => FailOnAttachmentInsertSql = false;

        private bool ShouldFaultAttachmentInsert(DbCommand command)
        {
            var sql = command.CommandText;
            return !string.IsNullOrEmpty(sql) &&
                   FailOnAttachmentInsertSql &&
                   sql.Contains("INSERT", StringComparison.OrdinalIgnoreCase) &&
                   sql.Contains("Attachments", StringComparison.OrdinalIgnoreCase);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (ShouldFaultAttachmentInsert(command))
            {
                throw new SimulatedSqlUnavailableException("Simulated SQL outage during Finding photo Attachment insert.");
            }

            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (ShouldFaultAttachmentInsert(command))
            {
                throw new SimulatedSqlUnavailableException("Simulated SQL outage during Finding photo Attachment insert.");
            }

            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}
