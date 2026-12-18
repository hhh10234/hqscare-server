using System.Net;
using System.Net.Sockets;

namespace HQSCare.Application.Features.Plants.Common;

internal static class AuditClientIpNormalizer
{
    public static string Normalize(string? value)
    {
        if (!IPAddress.TryParse(value, out var address))
        {
            return "unknown";
        }

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }
        else if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            // Scope identifiers belong to the local machine, not to the persisted network address.
            address = new IPAddress(address.GetAddressBytes());
        }

        return address.ToString();
    }
}
