using System.Diagnostics;

namespace HQSCare.Api.Extensions;

public static class HttpContextExtensions
{
    public static string GetTraceId(this HttpContext? httpContext)
    {
        if (Activity.Current is { TraceId: var traceId } && traceId != default)
        {
            return traceId.ToHexString();
        }

        return httpContext?.TraceIdentifier ?? string.Empty;
    }
}
