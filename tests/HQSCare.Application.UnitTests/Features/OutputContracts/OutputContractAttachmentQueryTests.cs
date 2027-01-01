using FluentValidation.TestHelper;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.OutputContracts.Queries.GetOutputContracts;
using HQSCare.Application.Features.OutputContracts;
using HQSCare.Application.Features.OutputContracts.Contracts;
using HQSCare.Application.Features.OutputContracts.Queries.GetOutputContractAttachmentContent;
using HQSCare.Application.Features.OutputContracts.Queries.GetOutputContractAttachments;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NUnit.Framework;
using HQSCare.Application.Features.OutputContracts.Common;

namespace HQSCare.Application.UnitTests.Features.OutputContracts;

[TestFixture]
public sealed class OutputContractAttachmentQueryTests
{
    private static readonly Guid _contractId = Guid.NewGuid();
    private static readonly Guid _attachmentId = Guid.NewGuid();
    private static readonly string[] _expectedReads = ["attachments/2026/11/key"];
    private FakeAttachmentQueries _queries = null!;
    private FakeStorage _storage = null!;

    [SetUp]
    public void SetUp()
    {
        _queries = new FakeAttachmentQueries();
        _storage = new FakeStorage();
    }

    [TestCase(0, 20, CommonValidationCodes.PageNumberOutOfRange)]
    [TestCase(1, 0, CommonValidationCodes.PageSizeOutOfRange)]
    [TestCase(1, 101, CommonValidationCodes.PageSizeOutOfRange)]
    public void ListValidator_WhenPagingOutOfRange_ReturnsCommonCode(int pageNumber, int pageSize, string code)
    {
        var result = new GetOutputContractAttachmentsQueryValidator().TestValidate(new GetOutputContractAttachmentsQuery(_contractId, pageNumber, pageSize));

        Assert.That(result.Errors.Select(e => e.ErrorCode), Does.Contain(code));
    }

    [TestCase(1, 1)]
    [TestCase(1, 100)]
    public void ListValidator_WhenPagingAtBounds_IsValid(int pageNumber, int pageSize)
    {
        new GetOutputContractAttachmentsQueryValidator().TestValidate(new GetOutputContractAttachmentsQuery(_contractId, pageNumber, pageSize))
            .ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validators_WhenIdsEmpty_UseCatalogCodes()
    {
        new GetOutputContractAttachmentsQueryValidator().TestValidate(new GetOutputContractAttachmentsQuery(Guid.Empty))
            .ShouldHaveValidationErrorFor(x => x.Id).WithErrorCode(FulfillmentValidationCodes.ContractIdRequired);
        var content = new GetOutputContractAttachmentContentQueryValidator().TestValidate(new GetOutputContractAttachmentContentQuery(Guid.Empty, Guid.Empty));
        content.ShouldHaveValidationErrorFor(x => x.Id).WithErrorCode(FulfillmentValidationCodes.ContractIdRequired);
        content.ShouldHaveValidationErrorFor(x => x.AttachmentId).WithErrorCode(FulfillmentValidationCodes.AttachmentIdRequired);
    }

    [Test]
    public async Task List_WhenContractMissing_ReturnsContractNotFoundWithoutPaging()
    {
        _queries.ContractExists = false;

        var result = await new GetOutputContractAttachmentsQueryHandler(_queries)
            .Handle(new GetOutputContractAttachmentsQuery(_contractId), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.EqualTo(OutputContractErrors.NotFound(_contractId)));
            Assert.That(_queries.PageCalls, Is.Zero);
        });
    }

    [Test]
    public async Task List_WhenContractExists_ReturnsRequestedPage()
    {
        var result = await new GetOutputContractAttachmentsQueryHandler(_queries)
            .Handle(new GetOutputContractAttachmentsQuery(_contractId, 2, 5), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_queries.LastPage, Is.EqualTo((_contractId, 2, 5)));
        });
    }

    [Test]
    public async Task Content_WhenAttachmentNotInContract_ReturnsNotFoundWithoutReadingStorage()
    {
        _queries.File = null;

        var result = await ContentAsync();

        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.EqualTo(AttachmentErrors.NotFound));
            Assert.That(_storage.Reads, Is.Empty);
        });
    }

    [Test]
    public async Task Content_WhenObjectMissing_ReturnsContentNotFound()
    {
        _storage.Content = null;

        var result = await ContentAsync();

        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.EqualTo(AttachmentErrors.ContentNotFound));
            Assert.That(_storage.Reads, Is.EqualTo(_expectedReads));
        });
    }

    [Test]
    public async Task Content_WhenObjectExists_ReturnsStreamLengthAndStoredFileName()
    {
        var result = await ContentAsync();

        Assert.That(result.IsSuccess, Is.True);
        await using var content = result.Value;
        using var copy = new MemoryStream();
        await content.Content.CopyToAsync(copy);
        Assert.Multiple(() =>
        {
            Assert.That(copy.ToArray(), Is.EqualTo(FakeStorage.Bytes));
            Assert.That(content.Length, Is.EqualTo(FakeStorage.Bytes.Length));
            Assert.That(content.FileName, Is.EqualTo("contract.pdf"));
        });
    }

    [TestCase(DocumentKind.ContractDocument, "Commercial")]
    [TestCase(DocumentKind.FinalDeliveryReceipt, "FinalDeliveryReceipt")]
    public void DocumentKind_MapsToApiVocabulary(DocumentKind kind, string expected)
    {
        Assert.That(AttachmentDocumentKinds.ToApi(kind), Is.EqualTo(expected));
    }

    private Task<HQSCare.Domain.Common.Result<AttachmentContent>> ContentAsync()
        => new GetOutputContractAttachmentContentQueryHandler(_queries, _storage)
            .Handle(new GetOutputContractAttachmentContentQuery(_contractId, _attachmentId), CancellationToken.None);

    private sealed class FakeAttachmentQueries : IOutputContractQueries
    {
        public Task<PaginatedList<OutputContractSummaryResponse>> GetPagedAsync(GetOutputContractsQuery query, CancellationToken ct) => throw new NotSupportedException();
        public bool ContractExists { get; set; } = true;
        public int PageCalls { get; private set; }
        public (Guid, int, int) LastPage { get; private set; }
        public ContractAttachmentFile? File { get; set; } = new("attachments/2026/11/key", "contract.pdf");

        public Task<OutputContractDetailResponse?> GetDetailAsync(Guid id, CancellationToken ct) => throw new NotSupportedException();

        public Task<OutputContractReferences> GetReferencesAsync(IReadOnlyList<Guid> fruitIds, IReadOnlyList<Guid> unitIds, IReadOnlyList<Guid> varietyIds, CancellationToken ct) => throw new NotSupportedException();

        public Task<OutputContractCompletionState> GetCompletionStateAsync(Guid contractId, CancellationToken ct) => throw new NotSupportedException();

        public Task<bool> ContractExistsAsync(Guid contractId, CancellationToken ct) => Task.FromResult(ContractExists);

        public Task<PaginatedList<ContractAmendmentResponse>> GetAmendmentsPagedAsync(Guid contractId, int pageNumber, int pageSize, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<PaginatedList<AttachmentMetadataResponse>> GetAttachmentsPagedAsync(Guid contractId, int pageNumber, int pageSize, CancellationToken ct)
        {
            PageCalls++;
            LastPage = (contractId, pageNumber, pageSize);
            return Task.FromResult(new PaginatedList<AttachmentMetadataResponse>([], 0, pageNumber, pageSize));
        }

        public Task<ContractAttachmentFile?> FindAttachmentFileAsync(Guid contractId, Guid attachmentId, CancellationToken ct)
            => Task.FromResult(contractId == _contractId && attachmentId == _attachmentId ? File : null);
    }

    private sealed class FakeStorage : IContractFileStorage
    {
        public static readonly byte[] Bytes = "%PDF-1.7 unit"u8.ToArray();
        public byte[]? Content { get; set; } = Bytes;
        public List<string> Reads { get; } = [];

        public Task<StoredContractFile> UploadAsync(string objectKey, Stream content, string contentType, CancellationToken ct)
            => throw new InvalidOperationException("Reading an attachment must not upload.");

        public Task<ContractFileRead?> OpenReadAsync(string objectKey, CancellationToken ct)
        {
            Reads.Add(objectKey);
            return Task.FromResult(Content is null ? null : new ContractFileRead(new MemoryStream(Content, false), Content.Length, "application/pdf"));
        }

        public Task DeleteAsync(string objectKey, string expectedETag, CancellationToken ct)
            => throw new InvalidOperationException("Reading an attachment must not delete.");
    }
}
