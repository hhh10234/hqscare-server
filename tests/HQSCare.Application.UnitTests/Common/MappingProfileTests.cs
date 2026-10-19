using AutoMapper;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Common;

[TestFixture]
public class MappingProfileTests
{
    private IMapper _mapper = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        // AutoMapper 15+ requires an ILoggerFactory (ADR-006)
        var config = new MapperConfiguration(
            cfg => cfg.AddMaps(typeof(HQSCare.Application.AssemblyMarker).Assembly),
            NullLoggerFactory.Instance);
        _mapper = config.CreateMapper();
    }

    [Test]
    public void MappingConfiguration_ShouldBeValid()
    {
        _mapper.ConfigurationProvider.AssertConfigurationIsValid();
    }
}
