using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;

namespace HQSCare.Infrastructure.Services;

/// <summary>Measures only the configured local photo root. Never follow links or accept a partial scan.</summary>
internal sealed class LocalStorageTelemetry(IFileStorage storage, TimeProvider clock) : IStorageTelemetrySource
{
    internal void PrepareEmptyRoot()
    {
        if (storage is LocalFileStorage local)
        {
            for (var parent = new DirectoryInfo(local.RootPath); parent is not null; parent = parent.Parent)
            {
                if (parent.LinkTarget is not null || (parent.Exists && (parent.Attributes & FileAttributes.ReparsePoint) != 0))
                {
                    throw new IOException("Local storage must not traverse links.");
                }
            }

            Directory.CreateDirectory(local.RootPath);
        }
    }

    public Task<Result<PhysicalStorageTelemetryReading>> PollUsedCapacityAsync(CancellationToken ct)
    {
        if (storage is not LocalFileStorage local)
        {
            return UnavailableAsync();
        }

        try
        {
            var root = new DirectoryInfo(local.RootPath);
            for (var parent = root; parent is not null; parent = parent.Parent)
            {
                if ((parent.Attributes & FileAttributes.ReparsePoint) != 0)
                {
                    return UnavailableAsync();
                }
            }

            long bytes = 0;
            var pending = new Stack<DirectoryInfo>();
            pending.Push(root);
            while (pending.TryPop(out var folder))
            {
                ct.ThrowIfCancellationRequested();
                foreach (var entry in folder.EnumerateFileSystemInfos())
                {
                    ct.ThrowIfCancellationRequested();
                    if ((entry.Attributes & FileAttributes.ReparsePoint) != 0)
                    {
                        return UnavailableAsync();
                    }

                    if (entry is DirectoryInfo directory)
                    {
                        pending.Push(directory);
                    }
                    else if (entry is FileInfo file)
                    {
                        bytes = checked(bytes + file.Length);
                    }
                    else
                    {
                        return UnavailableAsync();
                    }
                }
            }

            var now = clock.GetUtcNow();
            return Task.FromResult(Result.Success(new PhysicalStorageTelemetryReading(bytes, now, now)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OverflowException)
        {
            return UnavailableAsync();
        }
    }

    private static Task<Result<PhysicalStorageTelemetryReading>> UnavailableAsync() =>
        Task.FromResult(Result.Failure<PhysicalStorageTelemetryReading>(StorageErrors.CapacityUnknownOrExceeded));
}
