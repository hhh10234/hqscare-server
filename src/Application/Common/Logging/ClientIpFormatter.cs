using System.Net;

namespace HQSCare.Application.Common.Logging;

public static class ClientIpFormatter
{
    public const string Unknown = "unknown";

    public static string Format(IPAddress? ipAddress)
    {
        if (ipAddress is null)
        {
            return Unknown;
        }

        if (ipAddress.IsIPv4MappedToIPv6)
        {
            return ipAddress.MapToIPv4().ToString();
        }

        return ipAddress.ToString();
    }
}
