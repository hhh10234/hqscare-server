using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.Orchards;

public interface IOrchardLayoutSnapshotService
{
    Task<Result<OrchardLayoutVersion>> CaptureAndStageSnapshotAsync(
        Guid orchardId,
        string versionName,
        string? notes,
        string sourceType,
        Guid? cropSeasonId,
        string? cropSeasonName,
        Guid? capturedByUserId,
        DateTimeOffset capturedAt,
        CancellationToken ct = default);
}
