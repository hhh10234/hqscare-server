using HQSCare.Api.Controllers;
using HQSCare.Application.Features.OutputContracts;
using HQSCare.Domain.Common;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public sealed class ContractDocumentUploadTransportTests
{
    [TestCase(false, false)]
    [TestCase(false, true)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public void Upload_TransportFaultBeforeOrAfterMalformedSection_PropagatesFault(
        bool sendMalformedSection, bool cancel)
    {
        using var cancellation = new CancellationTokenSource();
        Exception fault = cancel
            ? new OperationCanceledException(cancellation.Token)
            : new IOException("The request body transport failed.");
        byte[] bytes = sendMalformedSection ? new byte[8192] : [];
        if (sendMalformedSection)
        {
            "--framing\r\nContent-Disposition: form-data; name=\"unknown\"\r\n\r\nx\r\n--framing--\r\n"u8.CopyTo(bytes);
        }

        using var body = new FaultingUploadBody(bytes, fault, cancel ? cancellation : null);
        var http = new DefaultHttpContext();
        http.Request.Body = body;
        http.Request.ContentType = "multipart/form-data; boundary=framing";
        var controller = new ContractDocumentUploadsController { ControllerContext = new ControllerContext { HttpContext = http } };

        var actual = Assert.CatchAsync(async () => await controller.UploadAsync(new RejectStaging(), cancellation.Token));

        Assert.That(actual, Is.SameAs(fault));
    }

    private sealed class FaultingUploadBody(byte[] bytes, Exception fault, CancellationTokenSource? cancellation)
        : MemoryStream(bytes, writable: false)
    {
        public override bool CanSeek => false;

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (Position < Length)
            {
                return await base.ReadAsync(buffer, cancellationToken);
            }

            if (cancellation is not null)
            {
                await cancellation.CancelAsync();
            }

            throw fault;
        }
    }

    private sealed class RejectStaging : IStagedContractUploads
    {
        public Task<Result<StagedContractUploadReceipt>> StageAsync(StageContractDocumentInput input, CancellationToken ct) =>
            throw new AssertionException("The upload must fail before staging the document.");

        public Task<Result<StagedContractUploadReceipt>> GetReceiptAsync(Guid id, CancellationToken ct) =>
            throw new AssertionException("The upload must not read a staged document receipt.");
    }
}
