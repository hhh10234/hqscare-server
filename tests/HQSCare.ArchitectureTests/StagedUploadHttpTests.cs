using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Encodings.Web;
using HQSCare.Api.Controllers;
using HQSCare.Application.Features.OutputContracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NUnit.Framework;

namespace HQSCare.ArchitectureTests;

[TestFixture]
public sealed class StagedUploadHttpTests
{
    [Test]
    public async Task Upload_ValidMultipart_PreservesBodyForBoundedReader()
    {
        await using var host = await UploadHost.StartAsync();
        using var request = Form();
        using var response = await host.Client.PostAsync("/api/contract-document-uploads", request);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created), await response.Content.ReadAsStringAsync());
        Assert.Multiple(() =>
        {
            Assert.That(host.Uploads.Calls, Is.EqualTo(1));
            Assert.That(host.Uploads.LastInput?.Content, Is.EqualTo("%PDF-1.7\nTest"u8.ToArray()));
            Assert.That(host.Uploads.LastInput?.Purpose, Is.EqualTo(ContractDocumentPurpose.Commercial));
            Assert.That(response.Headers.Location?.OriginalString, Does.StartWith("/api/contract-document-uploads/"));
        });
    }

    [TestCase("anonymous", HttpStatusCode.Unauthorized)]
    [TestCase("owner", HttpStatusCode.Forbidden)]
    public async Task Upload_NotRepresentative_RejectsBeforeStaging(string role, HttpStatusCode expected)
    {
        await using var host = await UploadHost.StartAsync();
        host.Client.DefaultRequestHeaders.Add("X-Test-Role", role);
        using var form = Form();
        using var response = await host.Client.PostAsync("/api/contract-document-uploads", form);
        Assert.That(response.StatusCode, Is.EqualTo(expected));
        Assert.That(host.Uploads.Calls, Is.Zero);
    }

    [TestCase("duplicate-purpose")]
    [TestCase("unknown")]
    [TestCase("invalid-purpose")]
    [TestCase("invalid-target")]
    [TestCase("missing-file")]
    [TestCase("metadata-limit")]
    [TestCase("missing-purpose")]
    [TestCase("too-many-parts")]
    [TestCase("filename-limit")]
    public async Task Upload_InvalidMultipart_RejectsBeforeStaging(string variant)
    {
        await using var host = await UploadHost.StartAsync();
        using var form = Form(variant);
        using var response = await host.Client.PostAsync("/api/contract-document-uploads", form);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        Assert.That(host.Uploads.Calls, Is.Zero);
    }

    [Test]
    public async Task Upload_OversizedFile_ReturnsProblemDetails413()
    {
        await using var host = await UploadHost.StartAsync();
        using var form = Form(fileSize: 10_000_001);
        using var response = await host.Client.PostAsync("/api/contract-document-uploads", form);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.RequestEntityTooLarge));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        Assert.That(host.Uploads.Calls, Is.Zero);
    }

    [Test]
    public async Task Upload_OversizedEnvelope_ReturnsProblemDetails413()
    {
        await using var host = await UploadHost.StartAsync();
        using var body = new ByteArrayContent(new byte[10_100_001]);
        body.Headers.ContentType = MediaTypeHeaderValue.Parse("multipart/form-data; boundary=test");
        using var response = await host.Client.PostAsync("/api/contract-document-uploads", body);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.RequestEntityTooLarge));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        Assert.That(host.Uploads.Calls, Is.Zero);
    }

    [Test]
    public async Task Upload_MaximumFile_IsAcceptedByParser()
    {
        await using var host = await UploadHost.StartAsync();
        using var form = Form(fileSize: 10_000_000);
        using var response = await host.Client.PostAsync("/api/contract-document-uploads", form);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        Assert.That(host.Uploads.LastInput?.Content, Has.Length.EqualTo(10_000_000));
    }

    [Test]
    public async Task Upload_WrongMedia_ReturnsProblemDetails415()
    {
        await using var host = await UploadHost.StartAsync();
        using var body = new StringContent("not multipart");
        using var response = await host.Client.PostAsync("/api/contract-document-uploads", body);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.UnsupportedMediaType));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        Assert.That(host.Uploads.Calls, Is.Zero);
    }

    private static MultipartFormDataContent Form(string variant = "valid", int? fileSize = null)
    {
        var form = new MultipartFormDataContent();
        if (variant != "missing-file")
        {
            var file = new ByteArrayContent(fileSize.HasValue ? new byte[fileSize.Value] : "%PDF-1.7\nTest"u8.ToArray());
            file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            form.Add(file, "file", variant == "filename-limit" ? new string('a', 1021) + ".pdf" : "test.pdf");
        }
        if (variant != "missing-purpose") { form.Add(new StringContent(variant == "invalid-purpose" ? "99" : "Commercial"), "purpose"); }
        if (variant == "too-many-parts")
        {
            form.Add(new StringContent(Guid.NewGuid().ToString("D")), "targetContractId");
            form.Add(new StringContent("one more"), "extra");
        }
        if (variant == "duplicate-purpose") { form.Add(new StringContent("Commercial"), "purpose"); }
        if (variant == "unknown") { form.Add(new StringContent("unexpected"), "unexpected"); }
        if (variant == "invalid-target") { form.Add(new StringContent("not-a-guid"), "targetContractId"); }
        if (variant == "metadata-limit") { form.Add(new StringContent(new string('a', 129)), "targetContractId"); }
        return form;
    }

    private sealed class UploadHost(WebApplication app, HttpClient client, RecordingUploads uploads) : IAsyncDisposable
    {
        public HttpClient Client { get; } = client;
        public RecordingUploads Uploads { get; } = uploads;

        public static async Task<UploadHost> StartAsync()
        {
            var builder = WebApplication.CreateBuilder();
            builder.WebHost.UseTestServer();
            builder.Services.AddSingleton<RecordingUploads>();
            builder.Services.AddSingleton<IStagedContractUploads>(sp => sp.GetRequiredService<RecordingUploads>());
            builder.Services.AddAuthentication("UploadTest")
                .AddScheme<AuthenticationSchemeOptions, TestIdentityHandler>("UploadTest", _ => { });
            builder.Services.AddAuthorization();
            builder.Services.AddControllers().AddApplicationPart(typeof(ContractDocumentUploadsController).Assembly);
            var app = builder.Build();
            app.UseAuthentication();
            app.UseAuthorization();
            app.MapControllers();
            await app.StartAsync();
            return new UploadHost(app, app.GetTestClient(), app.Services.GetRequiredService<RecordingUploads>());
        }

        public async ValueTask DisposeAsync()
        {
            Client.Dispose();
            await app.DisposeAsync();
        }
    }

    private sealed class RecordingUploads : IStagedContractUploads
    {
        public int Calls { get; private set; }
        public StageContractDocumentInput? LastInput { get; private set; }

        public Task<Result<StagedContractUploadReceipt>> StageAsync(StageContractDocumentInput input, CancellationToken ct)
        {
            Calls++;
            LastInput = input;
            return Task.FromResult(Result.Success(new StagedContractUploadReceipt(Guid.NewGuid(), input.Purpose,
                input.TargetContractId, input.OriginalFileName, input.ContentType, input.Content.Length,
                DateTimeOffset.MaxValue, "Staged", new byte[8])));
        }

        public Task<Result<StagedContractUploadReceipt>> GetReceiptAsync(Guid id, CancellationToken ct) =>
            throw new NotSupportedException();
    }

    private sealed class TestIdentityHandler(IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger, UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var role = Request.Headers["X-Test-Role"].ToString();
            if (role == "anonymous") { return Task.FromResult(AuthenticateResult.NoResult()); }
            var identity = new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
                new Claim(ClaimTypes.Role, role == "owner" ? Roles.OrchardOwner : Roles.CooperativeRepresentative)], Scheme.Name);
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name)));
        }
    }
}
