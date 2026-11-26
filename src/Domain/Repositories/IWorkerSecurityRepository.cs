using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface IWorkerSecurityRepository
{
    Task<WorkerSecurityRoot> GetSecurityRootAsync(CancellationToken ct = default);

    Task<WorkerTaskSecurityState?> GetTaskSecurityStateAsync(Guid taskId, CancellationToken ct = default);

    Task AddTaskSecurityStateAsync(WorkerTaskSecurityState state, CancellationToken ct = default);

    Task<CareTask?> FindTaskByInvitationTokenHashAsync(string tokenHash, CancellationToken ct = default);

    Task<WorkerPortalSession?> GetSessionByIdAsync(Guid sessionId, CancellationToken ct = default);

    Task<WorkerPortalSession?> GetSessionByAdmissionReceiptAsync(Guid taskId, string admissionReceiptId, CancellationToken ct = default);

    Task AddSessionAsync(WorkerPortalSession session, CancellationToken ct = default);

    Task<WorkerRejoinAdmissionReservation?> GetReservationByReceiptAsync(Guid taskId, string admissionReceiptId, CancellationToken ct = default);

    Task<WorkerRejoinAdmissionReservation?> GetActiveReservationByTaskAsync(Guid taskId, DateTimeOffset nowUtc, CancellationToken ct = default);

    Task<WorkerRejoinAdmissionReservation?> GetActiveReservationByBootstrapSidAsync(Guid taskId, Guid bootstrapSid, DateTimeOffset nowUtc, CancellationToken ct = default);

    Task AddReservationAsync(WorkerRejoinAdmissionReservation reservation, CancellationToken ct = default);

    Task<WorkerRejoinRequest?> GetRejoinRequestByIdAsync(Guid taskId, Guid requestId, CancellationToken ct = default);

    Task<WorkerRejoinRequest?> GetRejoinRequestForUpdateAsync(Guid taskId, Guid requestId, byte[] originalRowVersion, CancellationToken ct = default);

    Task<WorkerRejoinRequest?> GetRejoinRequestByBootstrapSidAsync(Guid taskId, int generation, Guid bootstrapSid, CancellationToken ct = default);

    Task<int> CountActivePublicRecoveryOccupancyAsync(Guid taskId, int generation, DateTimeOffset nowUtc, CancellationToken ct = default);

    Task<bool> HasActiveReservedSeatOccupancyAsync(Guid taskId, int generation, DateTimeOffset nowUtc, CancellationToken ct = default);

    Task AddRejoinRequestAsync(WorkerRejoinRequest request, CancellationToken ct = default);

    Task InvalidateGenerationCredentialsAsync(Guid taskId, int generation, DateTimeOffset nowUtc, string reason, CancellationToken ct = default);

    Task RevokeWorkerTaskSessionsForWorkerAsync(Guid taskId, Guid workerId, DateTimeOffset nowUtc, string reason, CancellationToken ct = default);

    Task InvalidateCompetingApprovedGrantsAsync(Guid taskId, int generation, Guid workerId, Guid redeemedRequestId, DateTimeOffset nowUtc, CancellationToken ct = default);
}
