using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Logging;
using Microsoft.AspNetCore.Http;

namespace HQSCare.Infrastructure.Services;

internal sealed class ClientIpProvider(IHttpContextAccessor httpContextAccessor) : IClientIpProvider
{
    public string ClientIp => ClientIpFormatter.Format(httpContextAccessor.HttpContext?.Connection.RemoteIpAddress);
}
