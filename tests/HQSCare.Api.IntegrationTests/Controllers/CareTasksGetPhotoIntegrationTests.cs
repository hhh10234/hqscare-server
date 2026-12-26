using System.Collections;
using System.Data.Common;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using HQSCare.Api.Controllers;
using HQSCare.Api.Extensions;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.CareTasks.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Services;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Primitives;
using NUnit.Framework;
using Serilog.Core;
using Serilog.Events;

namespace HQSCare.Api.IntegrationTests.Controllers;

/// <summary>
/// Integration and Seam test suite for Package 5A Private Photo Streaming GET:
/// Endpoints: GET /api/care-tasks/{id}/photos/{photoId}.
/// Traceability: SPEC §2 SEC-01..03, §3.2 PHOTO-04..06, §3.3 ERR-26, ERR-31; HOW §4.2, §4.3;
/// Canonical test cases: IT-EXV-022, IT-EXV-023, IT-PHR-001..007, UT-PHR-007 (Var D, Var E1..E3).
/// Status: Authored Test-First; Compile/Runtime/Execution is UNVERIFIED prior to G5A-D implementation.
/// </summary>
[TestFixture]
public sealed class CareTasksGetPhotoIntegrationTests
{
    #region Wire HTTP Integration Tests (SQL Server & Isolated LocalFileStorage)

    [TestFixture]
    public sealed class WireTests
    {
        private CustomWebApplicationFactory _factory = null!;
        private WebApplicationFactory<Program>? _customFactory;
        private HttpClient _client = null!;
        private string _storageBasePath = null!;
        private ObservableFileStorage _observableStorage = null!;
        private readonly QueryCountInterceptor _queryInterceptor = new();
        private readonly TestLogCaptureProvider _logCapture = new();

        [OneTimeSetUp]
        public void OneTimeSetUp()
        {
            _storageBasePath = Path.Combine(Path.GetTempPath(), "hqscare_photo_tests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_storageBasePath);

            _factory = new CustomWebApplicationFactory();
        }

        [SetUp]
        public void SetUp()
        {
            _queryInterceptor.Reset();
            _logCapture.Reset();

            _customFactory = _factory.WithWebHostBuilder(builder =>
            {
                builder.ConfigureServices(services =>
                {
                    services.Configure<LocalFileStorageOptions>(opts =>
                    {
                        opts.BasePath = _storageBasePath;
                    });
                    services.AddSingleton<Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor>(_queryInterceptor);
                    services.AddSingleton<ILogEventSink>(_logCapture);
                });
                builder.ConfigureTestServices(services =>
                {
                    services.AddSingleton<ILoggerProvider>(_logCapture);
                    services.AddSingleton<ILogEventSink>(_logCapture);
                    services.AddSingleton<ObservableFileStorage>(sp =>
                    {
                        var options = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<LocalFileStorageOptions>>();
                        var inner = new LocalFileStorage(options);
                        return new ObservableFileStorage(inner);
                    });
                    services.AddSingleton<IFileStorage>(sp => sp.GetRequiredService<ObservableFileStorage>());
                });
            });

            _client = _customFactory.CreateClient();
            var httpContextAccessor = _customFactory.Services.GetService<IHttpContextAccessor>();
            _queryInterceptor.AttachHttpContextAccessor(httpContextAccessor);
            _observableStorage = _customFactory.Services.GetRequiredService<ObservableFileStorage>();
            _observableStorage.Reset();
        }

        [TearDown]
        public void TearDown()
        {
            _client.Dispose();
            _customFactory?.Dispose();
            _customFactory = null;
        }

        [OneTimeTearDown]
        public async Task OneTimeTearDownAsync()
        {
            await _factory.DisposeAsync();

            try
            {
                if (Directory.Exists(_storageBasePath))
                {
                    Directory.Delete(_storageBasePath, recursive: true);
                }
            }
            catch
            {
                // Best-effort cleanup of temporary test directory
            }
        }

        private async Task<(MemberOrchard Orchard, CareTask Task, Attachment Attachment, byte[] FileBytes)> SeedTaskAndPhotoAsync(
            Guid ownerId,
            string fileName = "photo_test.jpg",
            string contentType = "image/jpeg",
            DocumentKind documentKind = DocumentKind.CompletionPhoto,
            FileType fileType = FileType.Photo,
            bool writePhysicalFile = true)
        {
            var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, ownerId);
            var today = PlantSpatialSeeder.VietnamToday();
            var taskIds = await PlantSpatialSeeder.SeedRoutineCareTasksAsync(
                _factory.Services,
                seeded,
                (CareTaskTargetScope.Zone, today.AddDays(2)));

            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var orchard = await db.MemberOrchards.SingleAsync(o => o.Id == seeded.OrchardId);
            var task = await db.CareTasks.SingleAsync(t => t.Id == taskIds[0]);

            var photoId = Guid.NewGuid();
            var relativeUrl = $"care-tasks/{task.Id}/{photoId}.jpg";
            var fileBytes = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00, 0x01 };

            var attachment = Attachment.Create(
                entityType: "CareTask",
                entityId: task.Id,
                fileType: fileType,
                documentKind: documentKind,
                fileUrl: relativeUrl,
                fileName: fileName,
                contentType: contentType,
                fileSize: fileBytes.Length,
                uploadedBy: ownerId,
                actorType: ActorType.User,
                uploadedAt: DateTimeOffset.UtcNow);

            typeof(Attachment).BaseType!
                .GetProperty(nameof(Attachment.Id))!
                .SetValue(attachment, photoId);

            db.Attachments.Add(attachment);
            await db.SaveChangesAsync();

            if (writePhysicalFile)
            {
                var physicalDir = Path.Combine(_storageBasePath, "care-tasks", task.Id.ToString());
                Directory.CreateDirectory(physicalDir);
                var physicalPath = Path.Combine(physicalDir, $"{photoId}.jpg");
                await File.WriteAllBytesAsync(physicalPath, fileBytes);
            }

            return (orchard, task, attachment, fileBytes);
        }

        #region IT-EXV-022 & IT-EXV-023: Success Wire Stream & Multi-Tenancy Masking

        [Test]
        public async Task IT_EXV_022_OwnerReadsPrivatePhotoStream_ShouldReturn200WithSecurityHeadersAndBinaryStream()
        {
            var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
            const string unicodeFileName = "ảnh_chăm_sóc_test.jpg";
            var (_, task, attachment, expectedBytes) = await SeedTaskAndPhotoAsync(ownerId, fileName: unicodeFileName);

            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

            using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/care-tasks/{task.Id}/photos/{attachment.Id}");
            request.Headers.Range = new RangeHeaderValue(0, 1);
            using var response = await _client.SendAsync(request);

            await Assert.MultipleAsync(async () =>
            {
                Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
                Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("image/jpeg"));
                Assert.That(response.Content.Headers.ContentRange, Is.Null);
                Assert.That(response.Headers.AcceptRanges, Is.Empty);

                // Security headers
                Assert.That(response.Headers.CacheControl?.ToString(), Does.Contain("private"));
                Assert.That(response.Headers.CacheControl?.ToString(), Does.Contain("no-transform"));
                Assert.That(response.Headers.CacheControl?.ToString(), Does.Contain("max-age=86400"));

                Assert.That(response.Headers.Contains("X-Content-Type-Options"), Is.True);
                Assert.That(response.Headers.GetValues("X-Content-Type-Options").First(), Is.EqualTo("nosniff"));

                // Content-Disposition inline header with UTF-8 filename* assertion
                Assert.That(response.Content.Headers.ContentDisposition, Is.Not.Null);
                Assert.That(response.Content.Headers.ContentDisposition!.DispositionType, Is.EqualTo("inline"));
                var rawDisposition = response.Content.Headers.GetValues("Content-Disposition").First();
                Assert.That(rawDisposition, Does.Contain("filename*="), "Content-Disposition must declare filename* per RFC 5987 / RFC 6266");
                Assert.That(rawDisposition, Does.Contain("UTF-8''"));
                Assert.That(rawDisposition, Does.Contain("inline"));

                // Byte-for-byte fidelity check
                var receivedBytes = await response.Content.ReadAsByteArrayAsync();
                Assert.That(receivedBytes, Is.EqualTo(expectedBytes));
            });
        }

        [Test]
        public async Task IT_EXV_023_NonOwnerReadsPrivatePhotoStream_ShouldReturn404MaskedWithoutLeakingMetadata()
        {
            var (tokenOwnerA, _, _, _, ownerAId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
            var (tokenOwnerB, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
            var (_, taskA, photoA, _) = await SeedTaskAndPhotoAsync(ownerAId);

            // Owner B attempts to read Owner A's task photo
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenOwnerB);

            _observableStorage.Reset();
            var response = await _client.GetAsync($"/api/care-tasks/{taskA.Id}/photos/{photoA.Id}");

            await Assert.MultipleAsync(async () =>
            {
                Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
                Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));

                var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(TestJsonOptions.CaseInsensitive);
                Assert.That(problem, Is.Not.Null);
                Assert.That(problem!.Extensions["errorCode"]?.ToString(), Is.EqualTo("CareTask.NotFound"), "IDOR must be masked with CareTask.NotFound");
                Assert.That(_observableStorage.OpenReadCallCount, Is.EqualTo(0), "IDOR denied request must not read storage");
            });
        }

        #endregion

        #region IT-PHR-001 & IT-PHR-002: Authentication & Role Authorization (SEC-01)

        [Test]
        public async Task IT_PHR_001_AnonymousRequest_ShouldReturn401Unauthorized()
        {
            _client.DefaultRequestHeaders.Authorization = null;

            _observableStorage.Reset();
            _queryInterceptor.Reset();

            var response = await _client.GetAsync($"/api/care-tasks/{Guid.NewGuid()}/photos/{Guid.NewGuid()}");

            Assert.Multiple(() =>
            {
                Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
                Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
                Assert.That(_queryInterceptor.QueryCount, Is.EqualTo(0), "Anonymous request must short-circuit before any database query");
                Assert.That(_observableStorage.OpenReadCallCount, Is.EqualTo(0), "Anonymous request must short-circuit before any storage read");
            });
        }

        [Test]
        public async Task IT_PHR_002_NonOwnerRole_ShouldReturn403Forbidden()
        {
            var (coopToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", coopToken);

            _observableStorage.Reset();
            var response = await _client.GetAsync($"/api/care-tasks/{Guid.NewGuid()}/photos/{Guid.NewGuid()}");

            await Assert.MultipleAsync(async () =>
            {
                Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
                Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));

                var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(TestJsonOptions.CaseInsensitive);
                Assert.That(problem, Is.Not.Null);
                Assert.That(problem!.Extensions["errorCode"]?.ToString(), Is.EqualTo("Auth.Forbidden"));
                Assert.That(_observableStorage.OpenReadCallCount, Is.EqualTo(0), "Non-owner role must not read storage");
            });
        }

        #endregion

        #region IT-PHR-003 & IT-PHR-004: Resource Scope Invariants (SEC-02, PHOTO-05)

        [Test]
        public async Task IT_PHR_003_NonExistentTaskId_ShouldReturn404NotFoundMasked()
        {
            var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

            var nonExistentTaskId = Guid.NewGuid();
            var randomPhotoId = Guid.NewGuid();

            _observableStorage.Reset();
            var response = await _client.GetAsync($"/api/care-tasks/{nonExistentTaskId}/photos/{randomPhotoId}");

            await Assert.MultipleAsync(async () =>
            {
                Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));

                var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(TestJsonOptions.CaseInsensitive);
                Assert.That(problem, Is.Not.Null);
                Assert.That(problem!.Extensions["errorCode"]?.ToString(), Is.EqualTo("CareTask.NotFound"));
                Assert.That(_observableStorage.OpenReadCallCount, Is.EqualTo(0), "Non-existent task request must not read storage");
            });
        }

        [Test]
        public async Task IT_PHR_004_NonExistentPhotoIdInTaskScope_ShouldReturn404NotFoundMasked()
        {
            var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
            var (_, task, _, _) = await SeedTaskAndPhotoAsync(ownerId);

            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            var nonExistentPhotoId = Guid.NewGuid();

            _observableStorage.Reset();
            var response = await _client.GetAsync($"/api/care-tasks/{task.Id}/photos/{nonExistentPhotoId}");

            await Assert.MultipleAsync(async () =>
            {
                Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));

                var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(TestJsonOptions.CaseInsensitive);
                Assert.That(problem, Is.Not.Null);
                Assert.That(problem!.Extensions["errorCode"]?.ToString(), Is.EqualTo("CareTask.NotFound"));
                Assert.That(_observableStorage.OpenReadCallCount, Is.EqualTo(0), "Non-existent photo request must not read storage");
            });
        }

        #endregion

        #region IT-PHR-005: Metadata Mismatch Rejections (PHOTO-05, ERR-31)

        [Test]
        public async Task IT_PHR_005_MismatchedMetadataAttachment_ShouldReturn404NotFoundMasked()
        {
            var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
            // Seed attachment with DocumentKind == FindingPhoto instead of CompletionPhoto
            var (_, task, attachment, _) = await SeedTaskAndPhotoAsync(
                ownerId,
                documentKind: DocumentKind.FindingPhoto);

            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

            _observableStorage.Reset();
            var response = await _client.GetAsync($"/api/care-tasks/{task.Id}/photos/{attachment.Id}");

            await Assert.MultipleAsync(async () =>
            {
                Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));

                var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(TestJsonOptions.CaseInsensitive);
                Assert.That(problem, Is.Not.Null);
                Assert.That(problem!.Extensions["errorCode"]?.ToString(), Is.EqualTo("CareTask.NotFound"));
                Assert.That(_observableStorage.OpenReadCallCount, Is.EqualTo(0), "Mismatched metadata attachment request must not read storage");
            });
        }

        #endregion

        #region IT-PHR-006 & IT-PHR-007 Var 1: Storage Outage Discrimination (ERR-26, ERR-31, R3)

        [Test]
        public async Task IT_PHR_006_MissingPhysicalBlob_ShouldReturn404NotFound()
        {
            var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
            // Seed DB records but do NOT write physical file on disk
            var (_, task, attachment, _) = await SeedTaskAndPhotoAsync(ownerId, writePhysicalFile: false);

            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

            _observableStorage.Reset();
            _logCapture.Reset();
            var response = await _client.GetAsync($"/api/care-tasks/{task.Id}/photos/{attachment.Id}");

            await Assert.MultipleAsync(async () =>
            {
                Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));

                var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(TestJsonOptions.CaseInsensitive);
                Assert.That(problem, Is.Not.Null);
                Assert.That(problem!.Extensions["errorCode"]?.ToString(), Is.EqualTo("CareTask.NotFound"));
                Assert.That(_observableStorage.ActiveStreamCount, Is.EqualTo(0), "Zero stream leak on missing blob");

                var warningLog = _logCapture.Logs.FirstOrDefault(l =>
                    l.LogLevel == LogLevel.Warning &&
                    (l.Message.Contains(attachment.Id.ToString()) ||
                     l.StateProperties.Values.Any(v => v?.ToString() == attachment.Id.ToString())));
                Assert.That(warningLog, Is.Not.Null, "Structured warning log must be recorded on missing physical blob");
                Assert.That(warningLog!.StateProperties.Count, Is.GreaterThan(0), "Warning log must contain structured state properties");
                Assert.That(warningLog.StateProperties.Values.Any(v => v?.ToString() == attachment.Id.ToString()), Is.True,
                    "Warning structured state must contain PhotoId");
            });
        }

        [Test]
        public async Task IT_PHR_007_Var1_StorageInfrastructureOutage_ShouldReturn503ProblemDetails()
        {
            var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
            var (_, task, attachment, _) = await SeedTaskAndPhotoAsync(ownerId);

            // Create client with throwing IFileStorage test double simulating storage outage
            using var faultyClient = _factory.WithWebHostBuilder(builder =>
            {
                builder.ConfigureTestServices(services =>
                {
                    services.AddSingleton<IFileStorage>(_ => new ThrowingFileStorage(new IOException("Hardware storage drive controller failure")));
                });
            }).CreateClient();

            faultyClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

            var response = await faultyClient.GetAsync($"/api/care-tasks/{task.Id}/photos/{attachment.Id}");

            await Assert.MultipleAsync(async () =>
            {
                Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
                Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));

                var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(TestJsonOptions.CaseInsensitive);
                Assert.That(problem, Is.Not.Null);
                Assert.That(problem!.Status, Is.EqualTo(StatusCodes.Status503ServiceUnavailable));
                Assert.That(problem.Title, Is.EqualTo("The storage service is temporarily unavailable. Please retry later."));
                Assert.That(problem.Extensions["errorCode"]?.ToString(), Is.EqualTo("Storage.BlobUnavailable"));
                Assert.That(problem.Extensions.ContainsKey("traceId"), Is.True, "ProblemDetails must contain traceId");
            });
        }

        #endregion
    }

    #endregion

    #region In-Process Api Seam Tests (Decoupled, Zero SQL Dependencies)

    [TestFixture]
    public sealed class InProcessSeamTests
    {
        #region UT-PHR-007 Var D: Controller Header Fault Cleanup

        [Test]
        public void UT_PHR_007_VarD_Controller_WhenHeaderSetupFails_ShouldDisposeStreamAndRethrow()
        {
            var trackingStream = new TrackDisposalStream([0x01, 0x02, 0x03, 0x04]);
            var streamDto = new CareTaskPhotoStreamResponse(trackingStream, "image/jpeg", "test.jpg", 1024);

            var mockSender = new MockSender(Result.Success(streamDto));
            var serviceProvider = new ServiceCollection()
                .AddSingleton<ISender>(mockSender)
                .BuildServiceProvider();

            var faultyHeaders = new FaultyHeaderDictionary();
            var httpContext = new DefaultHttpContext
            {
                RequestServices = serviceProvider
            };

            // Inject faulty header dictionary into response feature
            var responseFeature = new HttpResponseFeature();
            responseFeature.Headers = faultyHeaders;
            httpContext.Features.Set<IHttpResponseFeature>(responseFeature);

            var controller = new CareTasksController
            {
                ControllerContext = new ControllerContext
                {
                    HttpContext = httpContext
                }
            };

            var ex = Assert.ThrowsAsync<InvalidOperationException>(() =>
                controller.GetPhotoAsync(Guid.NewGuid(), Guid.NewGuid(), CancellationToken.None));

            Assert.Multiple(() =>
            {
                Assert.That(ex!.Message, Is.EqualTo("Faulty header injection"));
                Assert.That(trackingStream.IsDisposed, Is.True, "Controller catch block must dispose ContentStream on header error");
                Assert.That(trackingStream.DisposeCount, Is.EqualTo(1));
            });
        }

        #endregion

        #region UT-PHR-007 Var E: Framework Execution & Response Boundary Status

        [Test]
        public async Task UT_PHR_007_VarE1_Executor_WhenNormalWrite_ShouldDisposeStreamAndReturn200()
        {
            var rawBytes = Encoding.UTF8.GetBytes("Binary photo content test data");
            var trackingStream = new TrackDisposalStream(rawBytes);
            var fileResult = new FileStreamResult(trackingStream, "image/jpeg") { EnableRangeProcessing = false };

            var executor = new FileStreamResultExecutor(NullLoggerFactory.Instance);

            var httpContext = new DefaultHttpContext();
            var responseFeature = new TestHttpResponseFeature();
            using var lifetimeFeature = new TestHttpRequestLifetimeFeature();

            httpContext.Features.Set<IHttpResponseFeature>(responseFeature);
            httpContext.Features.Set<IHttpResponseBodyFeature>(new StreamResponseBodyFeature(responseFeature.TrackingBody));
            httpContext.Features.Set<IHttpRequestLifetimeFeature>(lifetimeFeature);

            var actionContext = new ActionContext(httpContext, new RouteData(), new ActionDescriptor());

            await executor.ExecuteAsync(actionContext, fileResult);

            Assert.Multiple(() =>
            {
                Assert.That(trackingStream.IsDisposed, Is.True, "Framework double await using must dispose file stream");
                Assert.That(responseFeature.StatusCode, Is.EqualTo(200));
                Assert.That(responseFeature.TrackingBody.WrittenBytes, Is.EqualTo(rawBytes), "Response body must match source stream byte-for-byte");
            });
        }

        [Test]
        public async Task UT_PHR_007_VarE2_Executor_WhenClientCancels_ShouldAbortLifetimeAndDisposeStream()
        {
            var trackingStream = new TrackDisposalStream(Encoding.UTF8.GetBytes("Binary photo content test data"));
            var fileResult = new FileStreamResult(trackingStream, "image/jpeg") { EnableRangeProcessing = false };

            var executor = new FileStreamResultExecutor(NullLoggerFactory.Instance);

            var httpContext = new DefaultHttpContext();
            var responseFeature = new TestHttpResponseFeature();
            responseFeature.TrackingBody.Behavior = BodyStreamBehavior.ThrowOperationCanceled;

            using var lifetimeFeature = new TestHttpRequestLifetimeFeature();

            httpContext.Features.Set<IHttpResponseFeature>(responseFeature);
            httpContext.Features.Set<IHttpResponseBodyFeature>(new StreamResponseBodyFeature(responseFeature.TrackingBody));
            httpContext.Features.Set<IHttpRequestLifetimeFeature>(lifetimeFeature);

            var actionContext = new ActionContext(httpContext, new RouteData(), new ActionDescriptor());

            // FileResultHelper catches OperationCanceledException internally and invokes HttpContext.Abort()
            await executor.ExecuteAsync(actionContext, fileResult);

            Assert.Multiple(() =>
            {
                Assert.That(lifetimeFeature.IsAborted, Is.True, "FileResultHelper must trigger HttpContext.Abort on client disconnect");
                Assert.That(trackingStream.IsDisposed, Is.True, "Stream must be disposed when client disconnects");
            });
        }

        [Test]
        public void UT_PHR_007_VarE3_Executor_WhenBodyFailsAfterResponseStarted_ShouldPropagateIOExceptionAndPreserve200()
        {
            var trackingStream = new TrackDisposalStream(Encoding.UTF8.GetBytes("Binary photo content test data"));
            var fileResult = new FileStreamResult(trackingStream, "image/jpeg") { EnableRangeProcessing = false };

            var executor = new FileStreamResultExecutor(NullLoggerFactory.Instance);

            var httpContext = new DefaultHttpContext();
            var responseFeature = new TestHttpResponseFeature();
            responseFeature.TrackingBody.Behavior = BodyStreamBehavior.ThrowIOExceptionAfterFirstByte;

            using var lifetimeFeature = new TestHttpRequestLifetimeFeature();

            httpContext.Features.Set<IHttpResponseFeature>(responseFeature);
            httpContext.Features.Set<IHttpResponseBodyFeature>(new StreamResponseBodyFeature(responseFeature.TrackingBody));
            httpContext.Features.Set<IHttpRequestLifetimeFeature>(lifetimeFeature);

            var actionContext = new ActionContext(httpContext, new RouteData(), new ActionDescriptor());

            var ex = Assert.ThrowsAsync<IOException>(() => executor.ExecuteAsync(actionContext, fileResult));

            Assert.Multiple(() =>
            {
                Assert.That(ex!.Message, Is.EqualTo("Disk/Network write fault"));
                Assert.That(trackingStream.IsDisposed, Is.True, "Stream must be disposed on write fault");
                Assert.That(responseFeature.HasStarted, Is.True, "Response has committed first byte before write fault");
                Assert.That(responseFeature.StatusCode, Is.EqualTo(200), "StatusCode must remain 200, must NOT be overwritten to 503");
                Assert.That(responseFeature.TrackingBody.HasProblemDetailsPayload, Is.False, "Must not inject ProblemDetails into commenced body");
            });
        }

        #endregion

        #region IT-PHR-007 Var 2 & Var 3: ResultExtensions Public API Regression Guards (R3)

        [Test]
        public void IT_PHR_007_Var2_ResultExtensions_WhenOtherFailureError_ShouldReturn500WithErrorCode()
        {
            var httpContext = new DefaultHttpContext();
            var result = Result.Failure(Error.Failure("Some.Other.Failure", "Failure description"));

            var actionResult = result.ToActionResult(httpContext);

            Assert.Multiple(() =>
            {
                Assert.That(actionResult, Is.TypeOf<ObjectResult>());
                var objectResult = (ObjectResult)actionResult;
                Assert.That(objectResult.StatusCode, Is.EqualTo(StatusCodes.Status500InternalServerError));

                var problem = objectResult.Value as ProblemDetails;
                Assert.That(problem, Is.Not.Null);
                Assert.That(problem!.Extensions["errorCode"]?.ToString(), Is.EqualTo("Some.Other.Failure"));
            });
        }

        [Test]
        public void IT_PHR_007_Var3_ResultExtensions_WhenValidationTypeMismatch_ShouldReturn400WithErrorCode()
        {
            var httpContext = new DefaultHttpContext();
            // Error with matching Code "Storage.BlobUnavailable" but ErrorType == Validation
            var result = Result.Failure(Error.Validation("Storage.BlobUnavailable", "Validation error description"));

            var actionResult = result.ToActionResult(httpContext);

            Assert.Multiple(() =>
            {
                Assert.That(actionResult, Is.TypeOf<ObjectResult>());
                var objectResult = (ObjectResult)actionResult;
                Assert.That(objectResult.StatusCode, Is.EqualTo(StatusCodes.Status400BadRequest));

                var problem = objectResult.Value as ProblemDetails;
                Assert.That(problem, Is.Not.Null);
                Assert.That(problem!.Extensions["errorCode"]?.ToString(), Is.EqualTo("Storage.BlobUnavailable"));
            });
        }

        #endregion
    }

    #endregion

    #region Helpers & Test Doubles

    public sealed class TrackDisposalStream : MemoryStream
    {
        private bool _isDisposed;
        public int DisposeCount { get; private set; }
        public bool IsDisposed => DisposeCount > 0;

        public TrackDisposalStream() : base() { }
        public TrackDisposalStream(byte[] buffer) : base(buffer) { }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !_isDisposed)
            {
                _isDisposed = true;
                DisposeCount++;
            }
            base.Dispose(disposing);
        }

        public override async ValueTask DisposeAsync()
        {
            if (!_isDisposed)
            {
                _isDisposed = true;
                DisposeCount++;
            }
            await base.DisposeAsync();
        }
    }

    public sealed class ObservableFileStorage(IFileStorage inner) : IFileStorage
    {
        private int _openReadCallCount;
        private int _activeStreamCount;

        public int OpenReadCallCount => _openReadCallCount;
        public int ActiveStreamCount => _activeStreamCount;

        public void Reset()
        {
            Interlocked.Exchange(ref _openReadCallCount, 0);
            Interlocked.Exchange(ref _activeStreamCount, 0);
        }

        public async Task<Stream> OpenReadAsync(string storageKey, CancellationToken ct = default)
        {
            Interlocked.Increment(ref _openReadCallCount);
            var stream = await inner.OpenReadAsync(storageKey, ct);
            Interlocked.Increment(ref _activeStreamCount);
            return new ObservableStream(stream, this);
        }

        public Task<string> UploadAsync(Stream content, string storageKey, string contentType, CancellationToken ct = default) =>
            inner.UploadAsync(content, storageKey, contentType, ct);

        public Task<bool> ExistsAsync(string storageKey, CancellationToken ct = default) =>
            inner.ExistsAsync(storageKey, ct);

        public Task<bool> DeleteIfExistsAsync(string storageKey, CancellationToken ct = default) =>
            inner.DeleteIfExistsAsync(storageKey, ct);

        public Task<StorageTerminationResult> TerminateAndFenceWriterAsync(string storageKey, Guid attemptKey, CancellationToken ct = default) =>
            inner.TerminateAndFenceWriterAsync(storageKey, attemptKey, ct);

        private sealed class ObservableStream(Stream innerStream, ObservableFileStorage owner) : Stream
        {
            private bool _disposed;
            public override bool CanRead => innerStream.CanRead;
            public override bool CanSeek => innerStream.CanSeek;
            public override bool CanWrite => innerStream.CanWrite;
            public override long Length => innerStream.Length;
            public override long Position { get => innerStream.Position; set => innerStream.Position = value; }

            public override void Flush() => innerStream.Flush();
            public override Task FlushAsync(CancellationToken cancellationToken) => innerStream.FlushAsync(cancellationToken);
            public override int Read(byte[] buffer, int offset, int count) => innerStream.Read(buffer, offset, count);
            public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => innerStream.ReadAsync(buffer, offset, count, cancellationToken);
            public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => innerStream.ReadAsync(buffer, cancellationToken);
            public override long Seek(long offset, SeekOrigin origin) => innerStream.Seek(offset, origin);
            public override void SetLength(long value) => innerStream.SetLength(value);
            public override void Write(byte[] buffer, int offset, int count) => innerStream.Write(buffer, offset, count);

            protected override void Dispose(bool disposing)
            {
                if (disposing && !_disposed)
                {
                    _disposed = true;
                    Interlocked.Decrement(ref owner._activeStreamCount);
                }
                base.Dispose(disposing);
                innerStream.Dispose();
            }

            public override async ValueTask DisposeAsync()
            {
                if (!_disposed)
                {
                    _disposed = true;
                    Interlocked.Decrement(ref owner._activeStreamCount);
                }
                await base.DisposeAsync();
                await innerStream.DisposeAsync();
            }
        }
    }

    public sealed class QueryCountInterceptor : DbCommandInterceptor
    {
        private int _requestQueries;
        private int _backgroundQueries;
        private IHttpContextAccessor? _httpContextAccessor;
        private readonly List<string> _executedCommands = [];

        public int QueryCount => _requestQueries;
        public int BackgroundQueryCount => _backgroundQueries;
        public int TotalQueryCount => _requestQueries + _backgroundQueries;

        public IReadOnlyList<string> ExecutedCommands
        {
            get
            {
                lock (_executedCommands)
                {
                    return _executedCommands.ToList();
                }
            }
        }

        public void AttachHttpContextAccessor(IHttpContextAccessor? httpContextAccessor)
        {
            _httpContextAccessor = httpContextAccessor;
        }

        public void Reset()
        {
            Interlocked.Exchange(ref _requestQueries, 0);
            Interlocked.Exchange(ref _backgroundQueries, 0);
            lock (_executedCommands)
            {
                _executedCommands.Clear();
            }
        }

        private void Record(DbCommand command)
        {
            var inRequest = _httpContextAccessor is null || _httpContextAccessor.HttpContext is not null;
            if (inRequest)
            {
                Interlocked.Increment(ref _requestQueries);
            }
            else
            {
                Interlocked.Increment(ref _backgroundQueries);
            }

            lock (_executedCommands)
            {
                _executedCommands.Add($"[InRequest:{inRequest}] {command.CommandText}");
            }
        }

        public override InterceptionResult<DbDataReader> ReaderExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result)
        {
            Record(command);
            return base.ReaderExecuting(command, eventData, result);
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            Record(command);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override InterceptionResult<object> ScalarExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<object> result)
        {
            Record(command);
            return base.ScalarExecuting(command, eventData, result);
        }

        public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<object> result,
            CancellationToken cancellationToken = default)
        {
            Record(command);
            return base.ScalarExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override InterceptionResult<int> NonQueryExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result)
        {
            Record(command);
            return base.NonQueryExecuting(command, eventData, result);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            Record(command);
            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    public sealed class TestLogCaptureProvider : ILoggerProvider, ILogEventSink
    {
        public sealed record CapturedLog(
            LogLevel LogLevel,
            EventId EventId,
            string Message,
            Exception? Exception,
            IReadOnlyDictionary<string, object?> StateProperties);

        private readonly List<CapturedLog> _logs = [];

        public IReadOnlyList<CapturedLog> Logs
        {
            get
            {
                lock (_logs)
                {
                    return _logs.ToList();
                }
            }
        }

        public void Reset()
        {
            lock (_logs)
            {
                _logs.Clear();
            }
        }

        public void Emit(LogEvent logEvent)
        {
            var message = logEvent.RenderMessage(CultureInfo.InvariantCulture);
            var properties = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            foreach (var property in logEvent.Properties)
            {
                if (property.Value is ScalarValue scalar)
                {
                    properties[property.Key] = scalar.Value;
                }
                else
                {
                    properties[property.Key] = property.Value?.ToString();
                }
            }

            var level = logEvent.Level switch
            {
                LogEventLevel.Verbose => LogLevel.Trace,
                LogEventLevel.Debug => LogLevel.Debug,
                LogEventLevel.Information => LogLevel.Information,
                LogEventLevel.Warning => LogLevel.Warning,
                LogEventLevel.Error => LogLevel.Error,
                LogEventLevel.Fatal => LogLevel.Critical,
                _ => LogLevel.None
            };

            lock (_logs)
            {
                _logs.Add(new CapturedLog(level, default, message, logEvent.Exception, properties));
            }
        }

        public ILogger CreateLogger(string categoryName) => new TestCaptureLogger(this);

        public void Dispose() { }

        private sealed class TestCaptureLogger(TestLogCaptureProvider provider) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                var message = formatter(state, exception);
                var properties = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                if (state is IEnumerable<KeyValuePair<string, object?>> pairs)
                {
                    foreach (var pair in pairs)
                    {
                        if (pair.Key != "{OriginalFormat}")
                        {
                            properties[pair.Key] = pair.Value;
                        }
                    }
                }

                lock (provider._logs)
                {
                    provider._logs.Add(new CapturedLog(logLevel, eventId, message, exception, properties));
                }
            }
        }
    }

    private sealed class ThrowingFileStorage(Exception exceptionToThrow) : IFileStorage
    {
        public Task<Stream> OpenReadAsync(string storageKey, CancellationToken ct = default) =>
            throw exceptionToThrow;

        public Task<string> UploadAsync(Stream content, string storageKey, string contentType, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<bool> ExistsAsync(string storageKey, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<bool> DeleteIfExistsAsync(string storageKey, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<StorageTerminationResult> TerminateAndFenceWriterAsync(string storageKey, Guid attemptKey, CancellationToken ct = default) =>
            throw new NotSupportedException();
    }

    private sealed class MockSender(object response) : ISender
    {
        public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default) =>
            Task.FromResult((TResponse)response);

        public Task Send<TRequest>(TRequest request, CancellationToken cancellationToken = default) where TRequest : IRequest =>
            Task.CompletedTask;

        public Task<object?> Send(object request, CancellationToken cancellationToken = default) =>
            Task.FromResult<object?>(response);

        public IAsyncEnumerable<TResponse> CreateStream<TResponse>(IStreamRequest<TResponse> request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public IAsyncEnumerable<object?> CreateStream(object request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class FaultyHeaderDictionary : IHeaderDictionary
    {
        private readonly HeaderDictionary _inner = new();

        public StringValues this[string key]
        {
            get => _inner[key];
            set => throw new InvalidOperationException("Faulty header injection");
        }

        public long? ContentLength
        {
            get => _inner.ContentLength;
            set => throw new InvalidOperationException("Faulty header injection");
        }

        public ICollection<string> Keys => _inner.Keys;
        public ICollection<StringValues> Values => _inner.Values;
        public int Count => _inner.Count;
        public bool IsReadOnly => _inner.IsReadOnly;

        public void Add(string key, StringValues value) =>
            throw new InvalidOperationException("Faulty header injection");

        public void Add(KeyValuePair<string, StringValues> item) =>
            throw new InvalidOperationException("Faulty header injection");

        public void Clear() => _inner.Clear();

        public bool Contains(KeyValuePair<string, StringValues> item) => _inner.Contains(item);

        public bool ContainsKey(string key) => _inner.ContainsKey(key);

        public void CopyTo(KeyValuePair<string, StringValues>[] array, int arrayIndex) => _inner.CopyTo(array, arrayIndex);

        public IEnumerator<KeyValuePair<string, StringValues>> GetEnumerator() => _inner.GetEnumerator();

        public bool Remove(string key) => _inner.Remove(key);

        public bool Remove(KeyValuePair<string, StringValues> item) => _inner.Remove(item);

        public bool TryGetValue(string key, out StringValues value) => _inner.TryGetValue(key, out value);

        IEnumerator IEnumerable.GetEnumerator() => ((IEnumerable)_inner).GetEnumerator();
    }

    public enum BodyStreamBehavior
    {
        Normal,
        ThrowOperationCanceled,
        ThrowIOExceptionAfterFirstByte
    }

    public sealed class TestHttpResponseFeature : IHttpResponseFeature
    {
        public int StatusCode { get; set; } = 200;
        public string? ReasonPhrase { get; set; }
        public IHeaderDictionary Headers { get; set; } = new HeaderDictionary();
        public Stream Body { get; set; }
        public bool HasStarted => TrackingBody.HasStarted;

        public TrackingBodyStream TrackingBody { get; }

        public TestHttpResponseFeature()
        {
            TrackingBody = new TrackingBodyStream();
            Body = TrackingBody;
        }

        public void OnStarting(Func<object, Task> callback, object state) { }
        public void OnCompleted(Func<object, Task> callback, object state) { }
    }

    public sealed class TestHttpRequestLifetimeFeature : IHttpRequestLifetimeFeature, IDisposable
    {
        private readonly CancellationTokenSource _cts = new();

        public CancellationToken RequestAborted
        {
            get => _cts.Token;
            set { }
        }

        public bool IsAborted { get; private set; }

        public void Abort()
        {
            IsAborted = true;
            _cts.Cancel();
        }

        public void Dispose()
        {
            _cts.Dispose();
        }
    }

    public sealed class TrackingBodyStream : Stream
    {
        private readonly MemoryStream _inner = new();
        public bool HasStarted { get; private set; }
        public BodyStreamBehavior Behavior { get; set; } = BodyStreamBehavior.Normal;
        public byte[] WrittenBytes => _inner.ToArray();
        public bool HasProblemDetailsPayload =>
            Encoding.UTF8.GetString(WrittenBytes).Contains("problem", StringComparison.OrdinalIgnoreCase);

        public override bool CanRead => _inner.CanRead;
        public override bool CanSeek => _inner.CanSeek;
        public override bool CanWrite => true;
        public override long Length => _inner.Length;
        public override long Position { get => _inner.Position; set => _inner.Position = value; }

        public override void Flush() => _inner.Flush();
        public override Task FlushAsync(CancellationToken cancellationToken) => _inner.FlushAsync(cancellationToken);

        public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, count);
        public override long Seek(long offset, SeekOrigin origin) => _inner.Seek(offset, origin);
        public override void SetLength(long value) => _inner.SetLength(value);

        public override void Write(byte[] buffer, int offset, int count)
        {
            if (Behavior == BodyStreamBehavior.ThrowOperationCanceled)
            {
                if (count > 0)
                {
                    _inner.Write(buffer, offset, 1);
                    HasStarted = true;
                }
                throw new OperationCanceledException("Simulated client disconnect");
            }

            if (Behavior == BodyStreamBehavior.ThrowIOExceptionAfterFirstByte)
            {
                if (count > 0)
                {
                    _inner.Write(buffer, offset, 1);
                    HasStarted = true;
                }
                throw new IOException("Disk/Network write fault");
            }

            _inner.Write(buffer, offset, count);
            if (count > 0)
            {
                HasStarted = true;
            }
        }

        public override async Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            if (Behavior == BodyStreamBehavior.ThrowOperationCanceled)
            {
                if (count > 0)
                {
                    await _inner.WriteAsync(buffer.AsMemory(offset, 1), cancellationToken);
                    HasStarted = true;
                }
                throw new OperationCanceledException("Simulated client disconnect");
            }

            if (Behavior == BodyStreamBehavior.ThrowIOExceptionAfterFirstByte)
            {
                if (count > 0)
                {
                    await _inner.WriteAsync(buffer.AsMemory(offset, 1), cancellationToken);
                    HasStarted = true;
                }
                throw new IOException("Disk/Network write fault");
            }

            await _inner.WriteAsync(buffer.AsMemory(offset, count), cancellationToken);
            if (count > 0)
            {
                HasStarted = true;
            }
        }

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (Behavior == BodyStreamBehavior.ThrowOperationCanceled)
            {
                if (buffer.Length > 0)
                {
                    await _inner.WriteAsync(buffer.Slice(0, 1), cancellationToken);
                    HasStarted = true;
                }
                throw new OperationCanceledException("Simulated client disconnect");
            }

            if (Behavior == BodyStreamBehavior.ThrowIOExceptionAfterFirstByte)
            {
                if (buffer.Length > 0)
                {
                    await _inner.WriteAsync(buffer.Slice(0, 1), cancellationToken);
                    HasStarted = true;
                }
                throw new IOException("Disk/Network write fault");
            }

            await _inner.WriteAsync(buffer, cancellationToken);
            if (buffer.Length > 0)
            {
                HasStarted = true;
            }
        }
    }

    #endregion
}
