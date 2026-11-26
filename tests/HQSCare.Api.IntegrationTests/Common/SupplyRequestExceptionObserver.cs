using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Common;

public sealed class SupplyRequestExceptionObserver : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (httpContext.Request.Path.Value?.EndsWith("/publish", StringComparison.Ordinal) == true)
        {
            await TestContext.Out.WriteLineAsync($"Publish failure type: {exception.GetType().FullName}; detail: {exception.Message}");
        }
        return false;
    }
}
