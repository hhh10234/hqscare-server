using HQSCare.Application.Common.Options;
using MediatR;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HQSCare.Application.Common.Behaviours;

internal sealed class PerformanceBehaviour<TRequest, TResponse>(
    ILogger<PerformanceBehaviour<TRequest, TResponse>> logger,
    IOptions<RequestLoggingOptions> options,
    TimeProvider? timeProvider = null)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;
    private readonly int _slowRequestThresholdMilliseconds = options.Value.SlowRequestThresholdMilliseconds;

    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        var startTimestamp = _timeProvider.GetTimestamp();
        var response = await next();
        var elapsedMilliseconds = (long)_timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;

        if (elapsedMilliseconds > _slowRequestThresholdMilliseconds)
        {
            var requestName = typeof(TRequest).Name;
            logger.LogWarning(
                "Long running request: {RequestName} ({ElapsedMilliseconds} ms)",
                requestName,
                elapsedMilliseconds);
        }

        return response;
    }
}
