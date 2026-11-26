using System.IO.Compression;
using System.Text;
using HQSCare.Infrastructure.Storage;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Storage;

[TestFixture]
public class ContractFileContentValidatorTests
{
    [Test]
    public async Task Pdf_SignatureAndSafeName_AreChecked()
    {
        var result = await ContractFileContentValidator.ValidateAsync("%PDF-1.7\nQA"u8.ToArray(), "..\\folder/test\r\n.pdf", "application/pdf", CancellationToken.None);
        Assert.That(result.IsValid, Is.True);
        Assert.That(result.FileName, Is.EqualTo("test.pdf"));
        var invalid = await ContractFileContentValidator.ValidateAsync("not a pdf"u8.ToArray(), "test.pdf", "application/pdf", CancellationToken.None);
        Assert.That(invalid.ErrorCode, Is.EqualTo("Attachment.InvalidFileContent"));
    }

    [Test]
    public async Task Svg_IsUnsupported()
    {
        var result = await ContractFileContentValidator.ValidateAsync("<svg/>"u8.ToArray(), "test.svg", "image/svg+xml", CancellationToken.None);
        Assert.That(result.ErrorCode, Is.EqualTo("Attachment.UnsupportedFileType"));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Docx_StructureRequired_ExternalRelationshipsRejected(bool external)
    {
        using var bytes = new MemoryStream();
        using (var archive = new ZipArchive(bytes, ZipArchiveMode.Create, true))
        {
            await AddAsync(archive, "[Content_Types].xml", """
                <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/></Types>
                """);
            await AddAsync(archive, "word/document.xml", """
                <w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:body/></w:document>
                """);
            var relationships = external
                ? "<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'><Relationship Id='rId1' Type='http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument' Target='word/document.xml' TargetMode='External'/></Relationships>"
                : "<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'><Relationship Id='rId1' Type='http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument' Target='word/document.xml'/></Relationships>";
            await AddAsync(archive, "_rels/.rels", relationships);
        }
        var result = await ContractFileContentValidator.ValidateAsync(bytes.ToArray(), "test.docx",
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document", CancellationToken.None);
        Assert.That(result.IsValid, Is.EqualTo(!external));
    }

    [Test]
    public async Task ArbitraryZipAndDtd_AreRejected()
    {
        using var bytes = new MemoryStream();
        using (var archive = new ZipArchive(bytes, ZipArchiveMode.Create, true))
        {
            await AddAsync(archive, "[Content_Types].xml", "<!DOCTYPE x [<!ENTITY e 'test'>]><x>&e;</x>");
        }
        var result = await ContractFileContentValidator.ValidateAsync(bytes.ToArray(), "test.docx",
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document", CancellationToken.None);
        Assert.That(result.IsValid, Is.False);
    }

    private static async Task AddAsync(ZipArchive archive, string name, string text)
    {
        await using var entry = await archive.CreateEntry(name, CompressionLevel.Fastest).OpenAsync();
        await entry.WriteAsync(Encoding.UTF8.GetBytes(text));
    }
}
