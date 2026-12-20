using System.Data.Common;
using HQSCare.Application.Common.Time;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace HQSCare.Infrastructure.BackgroundJobs;

public sealed class SeasonalCarePlanEffectiveAdjustmentProcessor(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    ILogger<SeasonalCarePlanEffectiveAdjustmentProcessor> logger)
    : BackgroundService
{
    private static readonly TimeZoneInfo _vietnamTimeZone = TimeZoneInfo.FindSystemTimeZoneById(VietnamTime.TimeZoneId);

    public static readonly TimeSpan CadenceInterval = TimeSpan.FromMinutes(30);
    public static readonly TimeSpan LockTtl = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan MaxCycleRunTime = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan RetryBackoff = TimeSpan.FromMinutes(30);
    public const int BatchSize = 50;
    public const int MaxAdjustmentsPerCycle = 500;
    public const string LockKeySuffix = "lock:cropseason:careplan:processor";
    internal const string ClosedSeasonSupersedeReason = "Crop season is closed";
    internal const string OneTimeOutOfBoundsSupersedeReason = "OneTime date out of active season bounds";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (IsDocumentGenerationRun())
        {
            return;
        }

        var lastProcessedSeasonId = Guid.Empty;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var coordinationLock = scope.ServiceProvider.GetRequiredService<ISeasonalCarePlanAdjustmentCoordinationLock>();
                await using var lease = await coordinationLock.TryAcquireAsync(LockTtl, stoppingToken);

                if (lease.ShouldProceed)
                {
                    var executor = scope.ServiceProvider.GetRequiredService<ISeasonalCarePlanAdjustmentCycleExecutor>();
                    using var budgetCts = new CancellationTokenSource(MaxCycleRunTime, timeProvider);
                    using var cycleCts = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken, budgetCts.Token);

                    try
                    {
                        lastProcessedSeasonId = await executor.ExecuteCycleAsync(lastProcessedSeasonId, cycleCts.Token);
                    }
                    catch (OperationCanceledException) when (budgetCts.IsCancellationRequested && !stoppingToken.IsCancellationRequested)
                    {
                        logger.LogInformation("Seasonal care plan adjustment cycle budget elapsed; yielding until next scheduled run");
                    }
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception)
            {
                logger.LogError("Seasonal care plan adjustment processing cycle failed");
            }

            if (stoppingToken.IsCancellationRequested)
            {
                return;
            }

            try
            {
                var delay = ComputeNextWakeDelay(timeProvider.GetUtcNow());
                await Task.Delay(delay, timeProvider, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
        }
    }

    internal static TimeSpan ComputeNextWakeDelay(DateTimeOffset nowUtc)
    {
        var vnNow = TimeZoneInfo.ConvertTime(nowUtc, _vietnamTimeZone);
        var todayVn = DateOnly.FromDateTime(vnNow.DateTime);
        var nextMidnightBoundary = VietnamTime.GetStartOfVietnamDay(todayVn).AddSeconds(5);
        if (nextMidnightBoundary <= nowUtc)
        {
            nextMidnightBoundary = VietnamTime.GetStartOfVietnamDay(todayVn.AddDays(1)).AddSeconds(5);
        }

        var cadenceBoundary = nowUtc.Add(CadenceInterval);
        var nextWake = nextMidnightBoundary < cadenceBoundary ? nextMidnightBoundary : cadenceBoundary;
        var delay = nextWake - nowUtc;
        return delay > TimeSpan.Zero ? delay : TimeSpan.FromMilliseconds(1);
    }

    internal static bool IsOneTimeDateOutOfActiveSeasonBounds(
        DateOnly newOneTimeDate,
        DateOnly? activeStageStartDate,
        DateOnly? seasonEndDate)
    {
        if (activeStageStartDate.HasValue && newOneTimeDate < activeStageStartDate.Value)
        {
            return true;
        }

        if (seasonEndDate.HasValue && newOneTimeDate > seasonEndDate.Value)
        {
            return true;
        }

        return false;
    }

    internal static Guid ResolveNextPageCursor(
        IReadOnlyList<Guid> fetchedSeasonIds,
        int batchSize,
        Guid previousCursor,
        Guid? lastCompletedSeasonId,
        bool stoppedEarlyOrIncomplete)
    {
        if (stoppedEarlyOrIncomplete)
        {
            return lastCompletedSeasonId ?? previousCursor;
        }

        if (fetchedSeasonIds.Count < batchSize)
        {
            return Guid.Empty;
        }

        return fetchedSeasonIds[^1];
    }

    internal static string ResolveChangeHistoryReason(
        CarePlanAdjustmentStatus status,
        string? errorMessage,
        string adjustmentReason)
    {
        if (status == CarePlanAdjustmentStatus.Superseded && !string.IsNullOrWhiteSpace(errorMessage))
        {
            return errorMessage;
        }

        return adjustmentReason;
    }

    internal static DateOnly ToVietnamDate(DateTimeOffset utcTimestamp)
    {
        var local = TimeZoneInfo.ConvertTime(utcTimestamp, _vietnamTimeZone);
        return DateOnly.FromDateTime(local.DateTime);
    }

    internal static string MapExceptionToSafeFailureCode(Exception ex)
    {
        if (ex is TimeoutException or OperationCanceledException)
        {
            return CarePlanAdjustment.SafeFailureCodes.TransientTimeout;
        }

        if (ex is SqlException sqlEx && IsSqlTimeoutNumber(sqlEx.Number))
        {
            return CarePlanAdjustment.SafeFailureCodes.TransientTimeout;
        }

        if (ex.InnerException is SqlException innerSqlEx && IsSqlTimeoutNumber(innerSqlEx.Number))
        {
            return CarePlanAdjustment.SafeFailureCodes.TransientTimeout;
        }

        if (ex is (DbUpdateException or DbException) and not DbUpdateConcurrencyException)
        {
            return CarePlanAdjustment.SafeFailureCodes.TransientDatabaseError;
        }

        return CarePlanAdjustment.SafeFailureCodes.UnexpectedProcessingError;
    }

    internal static string MapDomainErrorToSafeFailureCode(Error error)
    {
        if (error == CropSeasonErrors.CareActionNotFound)
        {
            return CarePlanAdjustment.SafeFailureCodes.CareActionNotFound;
        }

        if (error == CropSeasonErrors.TargetStageMismatch
            || error == CropSeasonErrors.StageNotFound
            || error == CropSeasonErrors.LifecycleStageNotFound
            || string.Equals(error.Code, "CropSeason.SeasonalStageNotFound", StringComparison.Ordinal))
        {
            return CarePlanAdjustment.SafeFailureCodes.TargetStageMismatch;
        }

        return CarePlanAdjustment.SafeFailureCodes.InvalidAdjustmentState;
    }

    private static bool IsSqlTimeoutNumber(int number) =>
        number is -2 or 121 or 258;

    private static bool IsDocumentGenerationRun()
        => AppDomain.CurrentDomain.FriendlyName.Contains("getdocument", StringComparison.OrdinalIgnoreCase)
            || Environment.GetCommandLineArgs().Any(arg => arg.Contains("getdocument", StringComparison.OrdinalIgnoreCase));
}
