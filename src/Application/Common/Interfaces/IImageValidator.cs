using HQSCare.Domain.Common;

namespace HQSCare.Application.Common.Interfaces;

/// <summary>
/// Abstraction for preflight and out-of-process raster validation of image streams.
/// Implementations must not dispose caller input streams and must rewind stream position on completion or failure.
/// </summary>
public interface IImageValidator
{
    /// <summary>
    /// Validates image stream syntax, dimension bounds (&lt;= 4096 x 4096), static format proof, and raster integrity.
    /// Caller retains ownership of <paramref name="imageStream"/>.
    /// </summary>
    /// <param name="imageStream">Input image byte stream.</param>
    /// <param name="declaredContentType">Declared MIME type (e.g. image/jpeg, image/png, image/webp).</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Validation result containing dimensions, proven MIME type, and byte length, or domain error.</returns>
    Task<Result<ImageValidationResult>> ValidateAsync(
        Stream imageStream,
        string declaredContentType,
        CancellationToken ct = default);
}

/// <summary>
/// Verified image metadata and dimensions resulting from successful raster validation.
/// </summary>
public sealed record ImageValidationResult(
    int Width,
    int Height,
    string MimeType,
    long FileSizeBytes);
