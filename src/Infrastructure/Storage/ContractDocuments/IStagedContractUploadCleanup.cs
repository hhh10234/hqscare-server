namespace HQSCare.Infrastructure.Storage;

public interface IStagedContractUploadCleanup
{
    Task<int> CleanupExpiredAsync(CancellationToken ct);
}
