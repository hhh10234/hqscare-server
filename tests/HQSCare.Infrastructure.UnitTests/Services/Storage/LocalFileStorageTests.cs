using HQSCare.Application.Common.Interfaces;
using HQSCare.Infrastructure.Services;
using NUnit.Framework;

namespace HQSCare.Infrastructure.UnitTests.Services;

/// <summary>
/// Unit tests for <see cref="LocalFileStorage"/> verifying storage seam contracts,
/// create-only semantics, lexical root containment, concurrent stream reading, and fail-closed termination fencing.
/// Mapped to Report-5.1_Unit Test.xls sheet CareTaskExecutionVerification cases UT-STR-001..008.
/// </summary>
[TestFixture]
public class LocalFileStorageTests
{
    private string _tempRoot = null!;
    private LocalFileStorage _storage = null!;

    [SetUp]
    public void SetUp()
    {
        // Each test runs with an isolated temporary directory (no hardcoded C:\store)
        _tempRoot = Path.Combine(Path.GetTempPath(), "hqscare-storage-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempRoot);

        var options = Microsoft.Extensions.Options.Options.Create(new LocalFileStorageOptions
        {
            BasePath = _tempRoot
        });

        _storage = new LocalFileStorage(options);
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(_tempRoot))
        {
            try
            {
                Directory.Delete(_tempRoot, recursive: true);
            }
            catch
            {
                // Best-effort cleanup of temporary test root
            }
        }
    }

    /// <summary>
    /// UT-STR-001 (Normal): UploadAsync happy path.
    /// Saves file successfully to disk with attempt identity; content matches stream 100%; returns relative storage key.
    /// SPEC §3.2 PHOTO-04.
    /// </summary>
    [Test]
    public async Task UploadAsync_WithValidStreamAndKey_ShouldSaveFilePhysicallyAndReturnKey()
    {
        // Arrange
        var taskId = Guid.NewGuid();
        var attemptKey = Guid.NewGuid();
        var photoId = Guid.NewGuid();
        var storageKey = $"care-tasks/{taskId:N}/{attemptKey:N}/{photoId:N}.jpg";
        byte[] expectedBytes = [0xFF, 0xD8, 0xFF, 0xE0, 0x01, 0x02, 0x03, 0x04];
        using var stream = new MemoryStream(expectedBytes);

        // Act
        var returnedKey = await _storage.UploadAsync(stream, storageKey, "image/jpeg", CancellationToken.None);

        // Assert
        Assert.That(returnedKey, Is.EqualTo(storageKey));
        var physicalPath = Path.Combine(_tempRoot, storageKey.Replace('/', Path.DirectorySeparatorChar));
        Assert.That(File.Exists(physicalPath), Is.True, "Physical file must exist on disk.");
        var actualBytes = await File.ReadAllBytesAsync(physicalPath);
        Assert.That(actualBytes, Is.EqualTo(expectedBytes));
    }

    /// <summary>
    /// UT-STR-002 (Boundary): UploadAsync duplicate key overwrite rejection.
    /// Throws IOException due to FileMode.CreateNew write-once invariant; overwrite rejected.
    /// SPEC §3.2 PHOTO-04.
    /// </summary>
    [Test]
    public async Task UploadAsync_WhenFileAlreadyExistsAtKey_ShouldThrowIOException_RejectingOverwrite()
    {
        // Arrange
        var storageKey = $"care-tasks/{Guid.NewGuid():N}/{Guid.NewGuid():N}/{Guid.NewGuid():N}.jpg";
        byte[] initialBytes = [0x01, 0x02, 0x03];
        using var initialStream = new MemoryStream(initialBytes);
        await _storage.UploadAsync(initialStream, storageKey, "image/jpeg", CancellationToken.None);

        byte[] duplicateBytes = [0x04, 0x05, 0x06];
        using var duplicateStream = new MemoryStream(duplicateBytes);

        // Act & Assert
        Assert.ThrowsAsync<IOException>(async () =>
        {
            await _storage.UploadAsync(duplicateStream, storageKey, "image/jpeg", CancellationToken.None);
        });

        // Verify original content was NOT overwritten
        var physicalPath = Path.Combine(_tempRoot, storageKey.Replace('/', Path.DirectorySeparatorChar));
        var bytesOnDisk = await File.ReadAllBytesAsync(physicalPath);
        Assert.That(bytesOnDisk, Is.EqualTo(initialBytes));
    }

    /// <summary>
    /// UT-STR-003 Variant A (Abnormal): Directory traversal relative escape on UploadAsync.
    /// Key attempting traversal outside normalized root via '..' must throw ArgumentException.
    /// SPEC §3.2 PHOTO-04, SF-02.
    /// </summary>
    [Test]
    public void UploadAsync_WhenStorageKeyContainsParentTraversal_ShouldThrowArgumentException()
    {
        // Arrange
        var traversalKey = "../outside.jpg";
        using var stream = new MemoryStream([0x01, 0x02]);

        // Act & Assert
        Assert.ThrowsAsync<ArgumentException>(async () =>
        {
            await _storage.UploadAsync(stream, traversalKey, "image/jpeg", CancellationToken.None);
        });
    }

    /// <summary>
    /// UT-STR-003 Variant B (Abnormal): Sibling-prefix directory escape on UploadAsync (SF-02).
    /// Prevents bypass where fullPath starts with base path as a string prefix but resides in a sibling directory.
    /// (e.g. root = /temp/store/, target = /temp/store-other/file.jpg).
    /// SPEC §3.2 PHOTO-04, SF-02.
    /// </summary>
    [Test]
    public void UploadAsync_WhenStorageKeyEscapesToSiblingPrefixDirectory_ShouldThrowArgumentException()
    {
        // Arrange: construct key resolving to sibling directory sharing root directory prefix
        var rootDirName = Path.GetFileName(_tempRoot);
        var siblingKey = $"../{rootDirName}-sibling/photo.jpg";
        using var stream = new MemoryStream([0x01, 0x02]);

        // Act & Assert
        Assert.ThrowsAsync<ArgumentException>(async () =>
        {
            await _storage.UploadAsync(stream, siblingKey, "image/jpeg", CancellationToken.None);
        });
    }

    /// <summary>
    /// UT-STR-003 Variant C (Abnormal): Rooted path key on UploadAsync.
    /// Absolute / rooted paths must be rejected immediately to enforce task-scoped relative containment.
    /// SPEC §3.2 PHOTO-04, SF-02.
    /// </summary>
    [Test]
    public void UploadAsync_WhenStorageKeyIsRootedPath_ShouldThrowArgumentException()
    {
        // Arrange
        var rootedKey = Path.Combine(Path.GetTempPath(), "rooted.jpg");
        using var stream = new MemoryStream([0x01, 0x02]);

        // Act & Assert
        Assert.ThrowsAsync<ArgumentException>(async () =>
        {
            await _storage.UploadAsync(stream, rootedKey, "image/jpeg", CancellationToken.None);
        });
    }

    /// <summary>
    /// UT-STR-003 Variant D (Abnormal): Directory traversal relative escape on OpenReadAsync with canary (STR-T02).
    /// Verifies OpenReadAsync enforces root boundary containment against traversal '..' paths,
    /// demanding ArgumentException (not generic FileNotFoundException), ensuring canary remains intact.
    /// SPEC §3.2 PHOTO-04, SF-02.
    /// </summary>
    [Test]
    public async Task OpenReadAsync_WhenStorageKeyContainsParentTraversal_ShouldThrowArgumentException()
    {
        // Arrange: seed canary inside an isolated temp directory owned by this test
        var parentDir = Path.GetDirectoryName(_tempRoot)!;
        var canaryDir = Path.Combine(parentDir, "hqscare-canary-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(canaryDir);
        var canaryFile = Path.Combine(canaryDir, "traversal-canary.txt");
        byte[] canaryBytes = [0xCA, 0xFE, 0xBA, 0xBE];
        await File.WriteAllBytesAsync(canaryFile, canaryBytes);

        try
        {
            // Construct relative traversal key pointing to canary
            var relativeCanaryKey = $"../{Path.GetFileName(canaryDir)}/traversal-canary.txt";

            // Act & Assert: Must throw ArgumentException indicating boundary containment, NOT FileNotFoundException
            Assert.ThrowsAsync<ArgumentException>(async () =>
            {
                await _storage.OpenReadAsync(relativeCanaryKey, CancellationToken.None);
            });

            // Verify canary file remains untouched
            var content = await File.ReadAllBytesAsync(canaryFile);
            Assert.That(content, Is.EqualTo(canaryBytes));
        }
        finally
        {
            if (Directory.Exists(canaryDir))
            {
                try { Directory.Delete(canaryDir, recursive: true); } catch { /* ignore */ }
            }
        }
    }

    /// <summary>
    /// UT-STR-003 Variant E (Abnormal): Sibling-prefix directory escape on OpenReadAsync with canary (STR-T02).
    /// Seed canary in sibling directory sharing the root prefix (_tempRoot + "-sibling");
    /// verifies OpenReadAsync rejects with ArgumentException, not reading canary.
    /// SPEC §3.2 PHOTO-04, SF-02.
    /// </summary>
    [Test]
    public async Task OpenReadAsync_WhenStorageKeyEscapesToSiblingPrefixDirectory_ShouldThrowArgumentException()
    {
        // Arrange: seed canary in sibling folder sharing same prefix name
        var rootDirName = Path.GetFileName(_tempRoot);
        var parentDir = Path.GetDirectoryName(_tempRoot)!;
        var siblingDir = Path.Combine(parentDir, $"{rootDirName}-sibling");
        Directory.CreateDirectory(siblingDir);
        var canaryFile = Path.Combine(siblingDir, "sibling-canary.txt");
        byte[] canaryBytes = [0x51, 0x42, 0x4C, 0x47];
        await File.WriteAllBytesAsync(canaryFile, canaryBytes);

        try
        {
            var siblingKey = $"../{rootDirName}-sibling/sibling-canary.txt";

            // Act & Assert: Must throw ArgumentException, NOT FileNotFoundException
            Assert.ThrowsAsync<ArgumentException>(async () =>
            {
                await _storage.OpenReadAsync(siblingKey, CancellationToken.None);
            });

            // Verify canary file remains untouched
            var content = await File.ReadAllBytesAsync(canaryFile);
            Assert.That(content, Is.EqualTo(canaryBytes));
        }
        finally
        {
            if (Directory.Exists(siblingDir))
            {
                try { Directory.Delete(siblingDir, recursive: true); } catch { /* ignore */ }
            }
        }
    }

    /// <summary>
    /// UT-STR-003 Variant F (Abnormal): Rooted path key on OpenReadAsync with canary (STR-T02).
    /// Seed canary at rooted path outside temp root; verifies OpenReadAsync rejects with ArgumentException.
    /// SPEC §3.2 PHOTO-04, SF-02.
    /// </summary>
    [Test]
    public async Task OpenReadAsync_WhenStorageKeyIsRootedPath_ShouldThrowArgumentException()
    {
        // Arrange: seed canary in separate temp folder
        var outsideDir = Path.Combine(Path.GetTempPath(), "hqscare-rooted-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(outsideDir);
        var canaryFile = Path.Combine(outsideDir, "rooted-canary.txt");
        byte[] canaryBytes = [0xAA, 0xBB, 0xCC, 0xDD];
        await File.WriteAllBytesAsync(canaryFile, canaryBytes);

        try
        {
            // Act & Assert: Rooted path must throw ArgumentException
            Assert.ThrowsAsync<ArgumentException>(async () =>
            {
                await _storage.OpenReadAsync(canaryFile, CancellationToken.None);
            });

            // Verify canary file remains untouched
            var content = await File.ReadAllBytesAsync(canaryFile);
            Assert.That(content, Is.EqualTo(canaryBytes));
        }
        finally
        {
            if (Directory.Exists(outsideDir))
            {
                try { Directory.Delete(outsideDir, recursive: true); } catch { /* ignore */ }
            }
        }
    }

    /// <summary>
    /// UT-STR-003 Variant G (Abnormal): StorageKey containing drive volume colon on OpenReadAsync.
    /// Keys with colon (e.g. C:escape.jpg) must be rejected.
    /// SPEC §3.2 PHOTO-04, SF-02.
    /// </summary>
    [Test]
    public void OpenReadAsync_WhenStorageKeyContainsColon_ShouldThrowArgumentException()
    {
        // Arrange
        var colonKey = "C:escape.jpg";

        // Act & Assert
        Assert.ThrowsAsync<ArgumentException>(async () =>
        {
            await _storage.OpenReadAsync(colonKey, CancellationToken.None);
        });
    }

    /// <summary>
    /// UT-STR-004 (Normal): OpenReadAsync readable FileStream and concurrent read sharing (STR-T01).
    /// Returns readable FileStream with FileShare.Read; confirms a second reader can open concurrently
    /// while the first reader stream remains open; both read exact matching byte content.
    /// SPEC §3.2 PHOTO-04, PHOTO-06.
    /// </summary>
    [Test]
    public async Task OpenReadAsync_WhenFileExists_ShouldReturnReadableStreamAndAllowConcurrentReaders()
    {
        // Arrange
        var storageKey = $"care-tasks/{Guid.NewGuid():N}/{Guid.NewGuid():N}/photo.jpg";
        byte[] originalBytes = [0xDE, 0xAD, 0xBE, 0xEF, 0x10, 0x20];
        using var uploadStream = new MemoryStream(originalBytes);
        await _storage.UploadAsync(uploadStream, storageKey, "image/jpeg", CancellationToken.None);

        // Act 1: Open first reader stream
        await using var firstReadStream = await _storage.OpenReadAsync(storageKey, CancellationToken.None);

        // Assert 1: First stream is valid and readable
        Assert.That(firstReadStream, Is.Not.Null);
        Assert.That(firstReadStream.CanRead, Is.True);

        // Act 2 & Assert 2: Open second concurrent reader stream while first reader stream is STILL OPEN (FileShare.Read oracle per STR-T01)
        await using var secondReadStream = await _storage.OpenReadAsync(storageKey, CancellationToken.None);
        Assert.That(secondReadStream, Is.Not.Null);
        Assert.That(secondReadStream.CanRead, Is.True);

        // Read and verify bytes from both active concurrent streams
        using var memoryStream1 = new MemoryStream();
        await firstReadStream.CopyToAsync(memoryStream1);
        Assert.That(memoryStream1.ToArray(), Is.EqualTo(originalBytes));

        using var memoryStream2 = new MemoryStream();
        await secondReadStream.CopyToAsync(memoryStream2);
        Assert.That(memoryStream2.ToArray(), Is.EqualTo(originalBytes));
    }

    /// <summary>
    /// UT-STR-005 Variant A (Abnormal): OpenReadAsync missing blob in existing parent folder.
    /// Throws FileNotFoundException (allowing caller to map to 404 CareTask.NotFound per ERR-31);
    /// separates missing blob from storage I/O outages (SF-01/SF-05).
    /// SPEC §3.2 PHOTO-06, ERR-26, ERR-31.
    /// </summary>
    [Test]
    public void OpenReadAsync_WhenFileDoesNotExistInExistingDirectory_ShouldThrowFileNotFoundException()
    {
        // Arrange: create parent folder but do not create file
        var existingDir = Path.Combine(_tempRoot, "care-tasks", "task-1");
        Directory.CreateDirectory(existingDir);
        var missingKey = "care-tasks/task-1/missing-photo.jpg";

        // Act & Assert
        Assert.ThrowsAsync<FileNotFoundException>(async () =>
        {
            await _storage.OpenReadAsync(missingKey, CancellationToken.None);
        });
    }

    /// <summary>
    /// UT-STR-005 Variant B (Abnormal): OpenReadAsync missing parent folder.
    /// When parent directory does not exist, must throw FileNotFoundException (not generic DirectoryNotFoundException
    /// or unhandled crash), ensuring uniform 404 mapping for all missing blobs per review 02.
    /// SPEC §3.2 PHOTO-06, ERR-31.
    /// </summary>
    [Test]
    public void OpenReadAsync_WhenParentDirectoryDoesNotExist_ShouldThrowFileNotFoundException()
    {
        // Arrange: parent folder is completely absent
        var missingKey = "care-tasks/completely-nonexistent-folder/missing.jpg";

        // Act & Assert
        Assert.ThrowsAsync<FileNotFoundException>(async () =>
        {
            await _storage.OpenReadAsync(missingKey, CancellationToken.None);
        });
    }

    /// <summary>
    /// UT-STR-006 (Boundary): ExistsAsync returns true for existing blob, false for missing blob.
    /// Missing blob returns false without throwing; only storage outage throws.
    /// SPEC §3.2 PHOTO-05.
    /// </summary>
    [Test]
    public async Task ExistsAsync_ShouldReturnTrueForExistingAndFalseForMissing()
    {
        // Arrange
        var existingKey = $"care-tasks/{Guid.NewGuid():N}/{Guid.NewGuid():N}/existing.jpg";
        var missingKey = $"care-tasks/{Guid.NewGuid():N}/{Guid.NewGuid():N}/missing.jpg";

        using var stream = new MemoryStream([0x01, 0x02, 0x03]);
        await _storage.UploadAsync(stream, existingKey, "image/jpeg", CancellationToken.None);

        // Act
        var existsReal = await _storage.ExistsAsync(existingKey, CancellationToken.None);
        var existsMissing = await _storage.ExistsAsync(missingKey, CancellationToken.None);

        // Assert
        Assert.That(existsReal, Is.True, "ExistsAsync must return true for physically present blob.");
        Assert.That(existsMissing, Is.False, "ExistsAsync must return false for missing blob without throwing.");
    }

    /// <summary>
    /// UT-STR-007 (Normal): DeleteIfExistsAsync idempotent physical delete contract.
    /// First call deletes file physically and returns true; second call detects file gone and returns false.
    /// Both calls complete normally without throwing, ensuring idempotent cleanup for recovery workers (SF-01).
    /// SPEC §3.2 PHOTO-04, §5.2 DATA-05.
    /// </summary>
    [Test]
    public async Task DeleteIfExistsAsync_WhenCalledSequentially_ShouldBeIdempotentReturningTrueThenFalse()
    {
        // Arrange
        var storageKey = $"care-tasks/{Guid.NewGuid():N}/{Guid.NewGuid():N}/to-delete.jpg";
        using var stream = new MemoryStream([0xAA, 0xBB, 0xCC]);
        await _storage.UploadAsync(stream, storageKey, "image/jpeg", CancellationToken.None);

        var physicalPath = Path.Combine(_tempRoot, storageKey.Replace('/', Path.DirectorySeparatorChar));
        Assert.That(File.Exists(physicalPath), Is.True, "Precondition: file must exist before delete.");

        // Act 1: First delete
        var firstResult = await _storage.DeleteIfExistsAsync(storageKey, CancellationToken.None);

        // Assert 1
        Assert.That(firstResult, Is.True, "First delete must return true indicating file was removed.");
        Assert.That(File.Exists(physicalPath), Is.False, "Physical file must be deleted from disk.");

        // Act 2: Second delete on now-missing file
        var secondResult = await _storage.DeleteIfExistsAsync(storageKey, CancellationToken.None);

        // Assert 2
        Assert.That(secondResult, Is.False, "Second delete must return false without throwing when file already absent.");
    }

    /// <summary>
    /// UT-STR-008 (Abnormal): TerminateAndFenceWriterAsync returns StorageTerminationResult.Ambiguous (SF-01).
    /// Local provider has no kernel-level writer process interruption; must fail-closed returning Ambiguous,
    /// never returning fake ConfirmedTerminated physical ACK to prevent unverified quota refund or purge.
    /// SPEC §5.2 DATA-06, ERR-33.
    /// </summary>
    [Test]
    public async Task TerminateAndFenceWriterAsync_ForLocalFileStorage_MustAlwaysReturnAmbiguous_FailClosed()
    {
        // Arrange
        var storageKey = $"care-tasks/{Guid.NewGuid():N}/{Guid.NewGuid():N}/photo.jpg";
        var attemptKey = Guid.NewGuid();

        // Act
        var result = await _storage.TerminateAndFenceWriterAsync(storageKey, attemptKey, CancellationToken.None);

        // Assert
        Assert.That(result, Is.EqualTo(StorageTerminationResult.Ambiguous),
            "LocalFileStorage must fail-closed returning Ambiguous for writer termination fence (SF-01/DATA-06).");
    }
}
