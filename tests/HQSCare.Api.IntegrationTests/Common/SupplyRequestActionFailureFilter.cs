using Microsoft.AspNetCore.Mvc.Filters;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Common;

public sealed class SupplyRequestActionFailureFilter : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var result = await next();
        if (result.Exception is not null)
        {
            await TestContext.Out.WriteLineAsync($"Action exception: {result.Exception.GetType().Name}: {result.Exception.Message}; inner: {result.Exception.InnerException?.Message}");
        }
    }
}
