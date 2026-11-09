using System.Globalization;
using System.Security.Cryptography;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Security;
using HQSCare.Domain.Repositories;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace HQSCare.Infrastructure.Services;

public sealed class PasswordResetDeliveryWorker(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    ILogger<PasswordResetDeliveryWorker> logger)
    : BackgroundService
{
    private const int _maxAttempts = 3;
    private static readonly TimeSpan _pollingInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan _leaseDuration = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan _purgeInterval = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan _retentionAge = TimeSpan.FromHours(1);
    private const int _purgeBatchSize = 100;
    private DateTimeOffset _nextPurgeUtc = DateTimeOffset.MinValue;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (IsDocumentGenerationRun())
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await TryPurgeDiscardedAsync(stoppingToken);

                var processed = await ProcessNextJobAsync(stoppingToken);
                if (!processed)
                {
                    await Task.Delay(_pollingInterval, timeProvider, stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Unexpected error in password reset delivery worker execution cycle.");
                try
                {
                    await Task.Delay(_pollingInterval, timeProvider, stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }
    }

    public async Task<bool> ProcessNextJobAsync(CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var passwordResetRepo = scope.ServiceProvider.GetRequiredService<IPasswordResetRepository>();
        var userRepo = scope.ServiceProvider.GetRequiredService<IUserRepository>();
        var codeService = scope.ServiceProvider.GetRequiredService<IPasswordResetCodeService>();
        var smtpSender = scope.ServiceProvider.GetRequiredService<ISmtpEmailSender>();
        var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        var now = timeProvider.GetUtcNow();
        var delivery = await passwordResetRepo.GetPendingOrExpiredLeaseDeliveryAsync(now, ct);
        if (delivery is null)
        {
            return false;
        }

        var leaseOwner = $"worker-{Environment.MachineName}";
        delivery.Claim(leaseOwner, now.Add(_leaseDuration));

        var claimResult = await uow.SaveChangesAsync(ct);
        if (claimResult.IsFailure)
        {
            return true;
        }

        var user = await userRepo.GetByIdAsync(delivery.UserId, ct);
        if (user is null || !user.IsActive || user.IsDeleted)
        {
            delivery.MarkFailed();
            await uow.SaveChangesAsync(ct);
            return true;
        }

        // F2: Reclaim recovery check - if this is a retry attempt, verify if code was already activated
        if (delivery.AttemptNumber > 1)
        {
            var alreadyActivated = await codeService.IsGenerationActiveOrConsumedAsync(user.Email, delivery.Generation, ct);
            if (alreadyActivated)
            {
                if (logger.IsEnabled(LogLevel.Information))
                {
                    logger.LogInformation(
                        "Job generation {Generation} was already activated in Redis during a previous attempt. Marking as Activated without re-sending email.",
                        delivery.Generation);
                }

                delivery.MarkActivated();
                await uow.SaveChangesAsync(ct);
                return true;
            }
        }

        var code = RandomNumberGenerator.GetInt32(100000, 1000000).ToString(CultureInfo.InvariantCulture);
        var codeHash = PasswordResetCodeBinding.Hash(user.Id, user.RowVersion, code);

        // F3: Atomic pending write with generation/attempt fencing
        var pendingSet = await codeService.SetPendingCodeAsync(user.Email, delivery.Generation, delivery.AttemptNumber, codeHash, ct);
        if (!pendingSet)
        {
            logger.LogWarning("Pending code rejected due to fencing (newer generation/attempt or already active). Aborting delivery attempt.");
            return true;
        }

        var sendSuccess = false;
        try
        {
            await smtpSender.SendPasswordResetEmailAsync(user.Email, code, ct);
            sendSuccess = true;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to send password reset email for delivery job.");
            await codeService.ClearPendingCodeAsync(user.Email, delivery.Generation, delivery.AttemptNumber, ct);
        }

        if (sendSuccess)
        {
            // F1: Exclusive SQL coordination & delivery fencing barrier held across Redis activation
            var barrierResult = await passwordResetRepo.ExecuteWithActivationLockAsync(
                delivery.UserId,
                delivery.Id,
                delivery.Generation,
                delivery.AttemptNumber,
                leaseOwner,
                timeProvider.GetUtcNow(),
                async () => await codeService.ActivateCodeAsync(user.Email, delivery.Generation, delivery.AttemptNumber, ct),
                whileHoldingLockHook: null,
                ct: ct);

            if (!barrierResult.Success)
            {
                if (logger.IsEnabled(LogLevel.Warning))
                {
                    logger.LogWarning("Activation rejected by barrier: {Reason}", barrierResult.Reason);
                }

                await codeService.ClearPendingCodeAsync(user.Email, delivery.Generation, delivery.AttemptNumber, ct);
                if (barrierResult.Reason == "StaleGeneration")
                {
                    delivery.MarkFailed();
                    await uow.SaveChangesAsync(ct);
                }
            }
        }
        else
        {
            if (delivery.AttemptNumber >= _maxAttempts)
            {
                delivery.MarkFailed();
                await uow.SaveChangesAsync(ct);
            }
        }

        return true;
    }

    public async Task<int> ExecutePurgeCycleAsync(CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var passwordResetRepo = scope.ServiceProvider.GetRequiredService<IPasswordResetRepository>();
        var now = timeProvider.GetUtcNow();
        var threshold = now.Subtract(_retentionAge);
        return await passwordResetRepo.PurgeDiscardedDeliveriesAsync(threshold, _purgeBatchSize, ct);
    }

    private async Task TryPurgeDiscardedAsync(CancellationToken ct)
    {
        var now = timeProvider.GetUtcNow();
        if (now < _nextPurgeUtc)
        {
            return;
        }

        try
        {
            var purged = await ExecutePurgeCycleAsync(ct);
            if (purged > 0 && logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation("Purged {Count} expired discarded delivery records.", purged);
            }

            _nextPurgeUtc = now.Add(_purgeInterval);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Worker is stopping
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to purge expired discarded deliveries. Retrying later.");
            // Postpone next purge attempt by 1 minute on failure to avoid continuous tight loop errors
            _nextPurgeUtc = now.AddMinutes(1);
        }
    }

    private static bool IsDocumentGenerationRun() =>
        AppDomain.CurrentDomain.FriendlyName.Contains("getdocument", StringComparison.OrdinalIgnoreCase)
        || Environment.GetCommandLineArgs().Any(arg => arg.Contains("getdocument", StringComparison.OrdinalIgnoreCase));
}
