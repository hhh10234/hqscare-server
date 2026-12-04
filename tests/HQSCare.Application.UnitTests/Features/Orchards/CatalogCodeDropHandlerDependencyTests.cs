#if NAME_KEY_DROP
using System.Reflection;
using HQSCare.Application.Features.FruitTypes.Commands.CreateFruitType;
using HQSCare.Application.Features.MemberOrchards.Commands.RegisterMemberOrchard;
using HQSCare.Application.Features.Orchards.Commands.CreateZone;
using HQSCare.Application.Features.Varieties.Commands.CreateVariety;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Orchards;

[TestFixture]
public sealed class CatalogCodeDropHandlerDependencyTests
{
    [TestCase(typeof(RegisterMemberOrchardCommandHandler), "IMemberOrchardLegacyCodes")]
    [TestCase(typeof(CreateZoneCommandHandler), "IZoneLegacyCodes")]
    [TestCase(typeof(CreateFruitTypeCommandHandler), "IFruitTypeLegacyCodes")]
    [TestCase(typeof(CreateVarietyCommandHandler), "IVarietyLegacyCodes")]
    public void CreateHandler_WhenConstructed_DoesNotRequireLegacyCodeAdapter(Type handlerType, string legacyServiceName)
    {
        var constructors = handlerType.GetConstructors(BindingFlags.Public | BindingFlags.Instance);
        Assert.That(constructors, Is.Not.Empty, "The runtime handler must be constructible through DI.");
        var parameters = constructors.SelectMany(constructor => constructor.GetParameters()).ToArray();

        Assert.Multiple(() =>
        {
            Assert.That(parameters.Select(parameter => parameter.ParameterType.Name), Does.Not.Contain(legacyServiceName));
            Assert.That(parameters.Select(parameter => parameter.Name), Does.Not.Contain("candidateGuidProvider"));
        });
    }
}
#endif
