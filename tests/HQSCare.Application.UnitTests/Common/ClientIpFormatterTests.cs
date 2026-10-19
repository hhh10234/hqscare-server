using System.Net;
using HQSCare.Application.Common.Logging;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Common;

[TestFixture]
public class ClientIpFormatterTests
{
    [Test]
    public void Format_WhenIpIsNull_ReturnsUnknown()
    {
        var result = ClientIpFormatter.Format((IPAddress?)null);

        Assert.That(result, Is.EqualTo("unknown"));
    }

    [Test]
    public void Format_WhenStandardIPv4_ReturnsIPv4String()
    {
        var ip = IPAddress.Parse("127.0.0.1");

        var result = ClientIpFormatter.Format(ip);

        Assert.That(result, Is.EqualTo("127.0.0.1"));
    }

    [Test]
    public void Format_WhenAnotherIPv4_ReturnsIPv4String()
    {
        var ip = IPAddress.Parse("192.168.1.100");

        var result = ClientIpFormatter.Format(ip);

        Assert.That(result, Is.EqualTo("192.168.1.100"));
    }

    [Test]
    public void Format_WhenStandardIPv6_ReturnsIPv6String()
    {
        var ip = IPAddress.Parse("::1");

        var result = ClientIpFormatter.Format(ip);

        Assert.That(result, Is.EqualTo("::1"));
    }

    [Test]
    public void Format_WhenIPv4MappedIPv6_UnmapsToIPv4String()
    {
        // ::ffff:192.168.1.50 is an IPv4-mapped IPv6 address
        var ip = IPAddress.Parse("::ffff:192.168.1.50");

        var result = ClientIpFormatter.Format(ip);

        Assert.That(result, Is.EqualTo("192.168.1.50"));
    }
}
