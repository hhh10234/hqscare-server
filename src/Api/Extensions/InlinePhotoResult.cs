using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace HQSCare.Api.Extensions;

internal static class InlinePhotoResult
{
    public static async Task<FileStreamResult> CreateAsync(
        HttpResponse response, Stream content, string contentType, string fileName, string cacheControl)
    {
        try
        {
            response.Headers.CacheControl = cacheControl;
            response.Headers.XContentTypeOptions = "nosniff";

            var disposition = new ContentDispositionHeaderValue("inline");
            disposition.SetHttpFileName(fileName);
            if (string.IsNullOrEmpty(disposition.FileNameStar.Value))
            {
                disposition.FileNameStar = $"UTF-8''{Uri.EscapeDataString(fileName)}";
            }

            response.Headers.ContentDisposition = disposition.ToString();
            return new FileStreamResult(content, contentType) { EnableRangeProcessing = false };
        }
        catch
        {
            await content.DisposeAsync();
            throw;
        }
    }
}
