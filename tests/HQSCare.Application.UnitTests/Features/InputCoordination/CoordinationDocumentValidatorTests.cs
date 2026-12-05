using HQSCare.Application.Features.InputCoordination.Commands.UploadCoordinationDocument;
using HQSCare.Application.Features.InputCoordination.Queries.GetCoordinationDocuments;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.InputCoordination;

[TestFixture]
public class CoordinationDocumentValidatorTests
{
    [TestCase("../document.pdf")]
    [TestCase("folder\\document.pdf")]
    [TestCase("document\r\n.pdf")]
    [TestCase("")]
    public void Upload_UnsafeFileName_IsRejected(string fileName)
    {
        var validator = new UploadCoordinationDocumentCommandValidator();
        var result = validator.Validate(new UploadCoordinationDocumentCommand("InputCampaign", Guid.NewGuid(), fileName, [1]));
        Assert.That(result.Errors.Any(e => e.PropertyName == "FileName"), Is.True);
    }

    [TestCase(0)]
    [TestCase(10485761)]
    public void Upload_UnsupportedSize_IsRejected(int size)
    {
        var result = new UploadCoordinationDocumentCommandValidator().Validate(
            new UploadCoordinationDocumentCommand("InputCampaign", Guid.NewGuid(), "document.pdf", new byte[size]));
        Assert.That(result.Errors.Any(e => e.PropertyName == "Content"), Is.True);
    }

    [TestCase(0, 20)]
    [TestCase(1, 101)]
    [TestCase(int.MaxValue, 100)]
    public void List_InvalidPaging_IsRejected(int page, int size)
    {
        var result = new GetCoordinationDocumentsQueryValidator().Validate(new GetCoordinationDocumentsQuery("InputHandover", Guid.NewGuid(), page, size));
        Assert.That(result.IsValid, Is.False);
    }

    [Test]
    public void Upload_UnknownTargetType_IsRejected()
    {
        var result = new UploadCoordinationDocumentCommandValidator().Validate(
            new UploadCoordinationDocumentCommand("User", Guid.NewGuid(), "document.pdf", [1]));
        Assert.That(result.Errors.Any(e => e.PropertyName == "TargetType"), Is.True);
    }
}
