using FluentValidation;
using HQSCare.Application.Features.FruitTypes.Commands.CreateFruitType;
using HQSCare.Application.Features.FruitTypes.Commands.UpdateFruitType;
using HQSCare.Application.Features.FruitTypes.Commands.UpdateFruitTypeStatus;
using HQSCare.Application.Features.FruitTypes.Queries.GetFruitTypeById;
using HQSCare.Application.Features.FruitTypes.Queries.GetFruitTypesPaged;
using HQSCare.Application.Features.MemberOrchards.Commands.RegisterMemberOrchard;
using HQSCare.Application.Features.MemberOrchards.Commands.UpdateMemberOrchardInformation;
using HQSCare.Application.Features.MemberOrchards.Commands.UpdateMemberOrchardStatus;
using HQSCare.Application.Features.MemberOrchards.Queries.GetMemberOrchardById;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Common;

[TestFixture]
public class ValidatorRegistrationTests
{
    [Test]
    public void AddApplication_RegistersInternalValidatorsForOrchardsAndFruitTypes()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        HQSCare.Application.DependencyInjection.AddApplication(services);
        using var provider = services.BuildServiceProvider();
        Type[] requests =
        [
            typeof(CreateFruitTypeCommand), typeof(UpdateFruitTypeCommand),
            typeof(UpdateFruitTypeStatusCommand), typeof(GetFruitTypeByIdQuery), typeof(GetFruitTypesPagedQuery),
            typeof(RegisterMemberOrchardCommand), typeof(UpdateMemberOrchardInformationCommand),
            typeof(UpdateMemberOrchardStatusCommand), typeof(GetMemberOrchardByIdQuery)
        ];

        foreach (var request in requests)
        {
            var validatorType = typeof(IValidator<>).MakeGenericType(request);
            Assert.That(provider.GetServices(validatorType), Is.Not.Empty,
                $"A validator must be registered for {request.Name}.");
        }
    }
}
