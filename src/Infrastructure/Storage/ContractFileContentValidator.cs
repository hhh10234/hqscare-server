using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;

namespace HQSCare.Infrastructure.Storage;

internal sealed record ContractFileValidation(bool IsValid, string? ErrorCode, string FileName, string ContentType);

internal static class ContractFileContentValidator
{
    private static readonly Dictionary<string, string> _types = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        [".pdf"] = "application/pdf", [".jpg"] = "image/jpeg", [".jpeg"] = "image/jpeg", [".png"] = "image/png",
        [".docx"] = "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        [".xlsx"] = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"
    };

    public static async Task<ContractFileValidation> ValidateAsync(byte[] bytes, string originalName, string contentType, CancellationToken ct)
    {
        var basename = originalName.Replace('\\', '/').Split('/')[^1];
        var extension = Path.GetExtension(basename).ToLowerInvariant();
        if (!_types.TryGetValue(extension, out var expected) || !string.Equals(contentType, expected, StringComparison.OrdinalIgnoreCase))
        {
            return new(false, "Attachment.UnsupportedFileType", string.Empty, string.Empty);
        }
        var safeName = new string(basename.Where(c => !char.IsControl(c) && c is not ('/' or '\\')).ToArray()).Trim();
        if (safeName.Length > 255) { safeName = safeName[..(255 - extension.Length)] + extension; }
        if (safeName.Length <= extension.Length) { safeName = "document" + extension; }
        if (bytes.Length is 0 or > 10_000_000 || originalName.Length > 1024)
        {
            return new(false, "Attachment.InvalidFileContent", safeName, expected);
        }
        var valid = extension switch
        {
            ".pdf" => bytes.AsSpan().StartsWith("%PDF-"u8),
            ".jpg" or ".jpeg" => bytes.AsSpan().StartsWith((byte[])[0xff, 0xd8, 0xff]),
            ".png" => bytes.AsSpan().StartsWith((byte[])[137, 80, 78, 71, 13, 10, 26, 10]),
            _ => await ValidateOfficeAsync(bytes, extension, ct)
        };
        return new(valid, valid ? null : "Attachment.InvalidFileContent", safeName, expected);
    }

    private static async Task<bool> ValidateOfficeAsync(byte[] bytes, string extension, CancellationToken ct)
    {
        try
        {
            using var archive = new ZipArchive(new MemoryStream(bytes, false), ZipArchiveMode.Read);
            if (archive.Entries.Count is 0 or > 2048) { return false; }
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            long total = 0;
            XDocument? types = null;
            XDocument? main = null;
            XDocument? packageRelationships = null;
            var mainName = extension == ".docx" ? "word/document.xml" : "xl/workbook.xml";
            var buffer = new byte[8192];
            foreach (var entry in archive.Entries)
            {
                ct.ThrowIfCancellationRequested();
                if (!names.Add(entry.FullName) || entry.FullName.Contains("..", StringComparison.Ordinal) || entry.FullName.Contains('\\') ||
                    entry.FullName.StartsWith('/') || entry.FullName.Contains("vbaProject", StringComparison.OrdinalIgnoreCase) ||
                    entry.FullName.Contains("activeX", StringComparison.OrdinalIgnoreCase) || entry.FullName.Contains("embeddings/", StringComparison.OrdinalIgnoreCase))
                { return false; }
                await using var stream = await entry.OpenAsync(ct);
                using var content = new MemoryStream();
                int read;
                while ((read = await stream.ReadAsync(buffer, ct)) != 0)
                {
                    total += read;
                    if (total > 50_000_000 || content.Length + read > 20_000_000 || total > bytes.Length * 100L ||
                        content.Length + read > Math.Max(entry.CompressedLength, 1) * 100L) { return false; }
                    await content.WriteAsync(buffer.AsMemory(0, read), ct);
                }
                if (entry.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) || entry.FullName.EndsWith(".rels", StringComparison.OrdinalIgnoreCase))
                {
                    content.Position = 0;
                    using var reader = XmlReader.Create(content, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit,
                        XmlResolver = null, MaxCharactersInDocument = 20_000_000 });
                    var document = XDocument.Load(reader);
                    if (document.Descendants().Attributes().Any(a => a.Name.LocalName == "TargetMode" && a.Value.Equals("External", StringComparison.OrdinalIgnoreCase)) ||
                        document.Descendants().Attributes().Any(a => a.Value.Contains("macroEnabled", StringComparison.OrdinalIgnoreCase) || a.Value.Contains("vbaProject", StringComparison.OrdinalIgnoreCase)))
                    { return false; }
                    if (entry.FullName == "[Content_Types].xml") { types = document; }
                    if (entry.FullName == mainName) { main = document; }
                    if (entry.FullName == "_rels/.rels") { packageRelationships = document; }
                }
            }
            var contentType = extension == ".docx"
                ? "application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"
                : "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml";
            XNamespace contentNs = "http://schemas.openxmlformats.org/package/2006/content-types";
            XNamespace relNs = "http://schemas.openxmlformats.org/package/2006/relationships";
            var rootName = extension == ".docx" ? XName.Get("document", "http://schemas.openxmlformats.org/wordprocessingml/2006/main")
                : XName.Get("workbook", "http://schemas.openxmlformats.org/spreadsheetml/2006/main");
            return types?.Root?.Name == contentNs + "Types" && main?.Root?.Name == rootName &&
                types.Root.Elements(contentNs + "Override").Any(e => (string?)e.Attribute("PartName") == "/" + mainName && (string?)e.Attribute("ContentType") == contentType) &&
                packageRelationships?.Root?.Name == relNs + "Relationships" &&
                packageRelationships.Root.Elements(relNs + "Relationship").Any(e => (string?)e.Attribute("Target") == mainName &&
                    (string?)e.Attribute("Type") == "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument");
        }
        catch (Exception exception) when (exception is InvalidDataException or XmlException or IOException)
        {
            return false;
        }
    }
}
