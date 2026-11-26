namespace HQSCare.Application.Common.Interfaces;

public sealed record ContractFileMetadata(string ObjectKey, string ETag, long Length, string ContentType);

public interface IContractFileMetadataReader
{
    Task<ContractFileMetadata?> GetMetadataAsync(string objectKey, CancellationToken ct);
}

public enum UploadReconciliationResult { Unchanged, Recovered }

public interface IStagedContractUploadReconciliation
{
    Task<UploadReconciliationResult> ReconcileAsync(Guid uploadId, CancellationToken ct);
}
