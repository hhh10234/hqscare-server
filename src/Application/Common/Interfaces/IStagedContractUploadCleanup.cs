namespace HQSCare.Application.Common.Interfaces;

public interface IStagedContractUploadCleanup
{
    Task<int> CleanupExpiredAsync(CancellationToken ct);
}
