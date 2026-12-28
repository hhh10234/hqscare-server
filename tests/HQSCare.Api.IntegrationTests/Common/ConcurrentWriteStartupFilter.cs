using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;

namespace HQSCare.Api.IntegrationTests.Common;

internal sealed class ConcurrentWriteStartupFilter(string routePrefix) : IStartupFilter
{
    private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _arrivals;

    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.Use(async (context, invoke) =>
        {
            if (context.Request.Path.StartsWithSegments(routePrefix)
                && (HttpMethods.IsPost(context.Request.Method) || HttpMethods.IsPut(context.Request.Method)))
            {
                if (Interlocked.Increment(ref _arrivals) == 2)
                {
                    _ready.TrySetResult();
                }

                // Synchronize HTTP arrival before either handler acquires its SQL locks.
                await _ready.Task.WaitAsync(TimeSpan.FromSeconds(10), context.RequestAborted);
            }

            await invoke(context);
        });
        next(app);
    };
}
