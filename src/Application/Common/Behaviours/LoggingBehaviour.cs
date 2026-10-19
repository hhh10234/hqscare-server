using MediatR;
using Microsoft.Extensions.Logging;

namespace HQSCare.Application.Common.Behaviours;

internal sealed class LoggingBehaviour<TRequest, TResponse>(
    ILogger<LoggingBehaviour<TRequest, TResponse>> logger)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        if (logger.IsEnabled(LogLevel.Debug))
        {
            logger.LogDebug("Handling {RequestName}", typeof(TRequest).Name);
        }

        var response = await next();

        if (logger.IsEnabled(LogLevel.Debug))
        {
            logger.LogDebug("Handled {RequestName}", typeof(TRequest).Name);
        }

        return response;
    }
}
