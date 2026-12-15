namespace HQSCare.Application.Common.Interfaces;

/// <summary>
/// Result of an attempt to terminate and fence a physical blob writer.
/// </summary>
public enum StorageTerminationResult
{
    /// <summary>
    /// Termination state is ambiguous (e.g. provider lacks kernel-level process fencing).
    /// Caller must fail-closed, retaining writer liability without unverified quota refund or purge.
    /// </summary>
    Ambiguous = 0,

    /// <summary>
    /// Writer termination is durably confirmed by storage infrastructure.
    /// </summary>
    ConfirmedTerminated = 1
}

/// <summary>
/// Abstraction for task-scoped blob storage operations.
/// Enforces write-once create-only semantics and relative task-scoped storage keys.
/// </summary>
public interface IFileStorage
{
    /// <summary>
    /// Uploads content stream to the designated storage key with create-only (write-once) semantics.
    /// Overwriting existing keys must be rejected with <see cref="System.IO.IOException"/>.
    /// </summary>
    /// <param name="content">Data stream to upload.</param>
    /// <param name="storageKey">Task-scoped relative storage key.</param>
    /// <param name="contentType">MIME content type of the blob.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Relative storage key of the stored blob.</returns>
    Task<string> UploadAsync(Stream content, string storageKey, string contentType, CancellationToken ct = default);

    /// <summary>
    /// Opens a readable stream for the designated storage key with shared read access.
    /// Missing blobs or missing parent directories must throw <see cref="System.IO.FileNotFoundException"/>
    /// to distinguish missing data from storage infrastructure outages.
    /// </summary>
    /// <param name="storageKey">Task-scoped relative storage key.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Readable stream of blob contents.</returns>
    Task<Stream> OpenReadAsync(string storageKey, CancellationToken ct = default);

    /// <summary>
    /// Verifies physical existence of a blob at the designated storage key without downloading its contents.
    /// </summary>
    /// <param name="storageKey">Task-scoped relative storage key.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns><c>true</c> if blob physically exists; <c>false</c> if missing.</returns>
    Task<bool> ExistsAsync(string storageKey, CancellationToken ct = default);

    /// <summary>
    /// Idempotently deletes a blob if it exists.
    /// Returns <c>true</c> if the blob existed and was deleted; <c>false</c> if the blob did not exist.
    /// Neither case throws on missing blob.
    /// </summary>
    /// <param name="storageKey">Task-scoped relative storage key.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns><c>true</c> if deleted; <c>false</c> if not found.</returns>
    Task<bool> DeleteIfExistsAsync(string storageKey, CancellationToken ct = default);

    /// <summary>
    /// Attempts to terminate and fence an in-flight writer lease for a storage key.
    /// </summary>
    /// <param name="storageKey">Task-scoped relative storage key.</param>
    /// <param name="attemptKey">Lease / attempt identity key.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Termination result indicating whether fencing was confirmed or remains ambiguous.</returns>
    Task<StorageTerminationResult> TerminateAndFenceWriterAsync(string storageKey, Guid attemptKey, CancellationToken ct = default);
}
