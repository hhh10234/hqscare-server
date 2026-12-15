using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface IPasswordResetRepository
{
    Task<PasswordResetCoordination?> GetCoordinationByUserIdAsync(Guid userId, CancellationToken ct = default);

    Task AddCoordinationAsync(PasswordResetCoordination coordination, CancellationToken ct = default);

    Task AddDeliveryAsync(PasswordResetDelivery delivery, CancellationToken ct = default);

    Task<PasswordResetDelivery?> GetPendingOrExpiredLeaseDeliveryAsync(DateTimeOffset utcNow, CancellationToken ct = default);

    Task<PasswordResetDelivery?> GetDeliveryByIdAsync(Guid deliveryId, CancellationToken ct = default);

    Task<int> PurgeDiscardedDeliveriesAsync(DateTimeOffset olderThanUtc, int batchSize, CancellationToken ct = default);

    Task<PasswordResetBarrierResult> ExecuteWithActivationLockAsync(
        Guid userId,
        Guid deliveryId,
        int generation,
        int attemptNumber,
        string leaseOwner,
        DateTimeOffset utcNow,
        Func<Task<bool>> onLockAcquiredAndVerified,
        Func<int, Task>? whileHoldingLockHook = null,
        CancellationToken ct = default);
}
