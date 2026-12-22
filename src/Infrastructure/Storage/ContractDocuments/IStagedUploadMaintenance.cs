namespace HQSCare.Infrastructure.Storage;

public sealed record StagedUploadMaintenanceResult(int Inspected, int Recovered, int Deleted);

public interface IStagedUploadMaintenance
{
    Task<StagedUploadMaintenanceResult> RunCycleAsync(CancellationToken ct);
}
