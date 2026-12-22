using FluentValidation;
using HQSCare.Application;
using HQSCare.Application.Features.FruitTypes.Commands.CreateFruitType;
using HQSCare.Application.Features.FruitTypes.Commands.CreateFruitTypeByName;
using HQSCare.Application.Features.FruitTypes.Commands.UpdateFruitType;
using HQSCare.Application.Features.MemberOrchards.Commands.RegisterMemberOrchard;
using HQSCare.Application.Features.MemberOrchards.Commands.UpdateMemberOrchardInformation;
using HQSCare.Application.Features.Orchards.Commands.CreatePlantingRow;
using HQSCare.Application.Features.Orchards.Commands.CreatePlantingRowByName;
using HQSCare.Application.Features.Orchards.Commands.CreateZone;
using HQSCare.Application.Features.Orchards.Commands.UpdatePlantingRow;
using HQSCare.Application.Features.Orchards.Commands.UpdateZone;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Application.Features.Varieties.Commands.CreateVariety;
using HQSCare.Application.Features.Varieties.Commands.CreateVarietyByName;
using HQSCare.Application.Features.Varieties.Commands.UpdateVariety;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Infrastructure.UnitTests.Repositories;

[TestFixture]
public sealed class NameKeyInputValidationTests
{
    private static readonly Guid Id = Guid.Parse("a66ba6b8-4acd-4bdc-8ddb-64d80c2bf26c");
    private const string RowVersion = "AAAAAAAAAAA=";
    private static readonly string[] ValidNames = ["Ordinary name", "A�Z", "A￿Z", "A\U0001FFFEZ"];

    private static IEnumerable<TestCaseData> NameCommands()
    {
        yield return Case<RegisterMemberOrchardCommand>(name => new(name, "Address", null, null, Id), "OrchardName", "MemberOrchard");
        yield return Case<UpdateMemberOrchardInformationCommand>(name => new(Id, name, "Address", null, null, new byte[8]), "OrchardName", "MemberOrchard");
        yield return Case<CreateZoneCommand>(name => new(Id, name, Polygon()), "ZoneName", "Zone");
        yield return Case<UpdateZoneCommand>(name => new(Id, Id, name, Polygon(), RowVersion), "ZoneName", "Zone");
        yield return Case<CreatePlantingRowCommand>(name => new(Id, Id, name, Line()), "RowName", "PlantingRow");
        yield return Case<CreatePlantingRowByNameCommand>(name => new(Id, Id, name, Line()), "RowName", "PlantingRow");
        yield return Case<UpdatePlantingRowCommand>(name => new(Id, Id, Id, name, Line(), RowVersion), "RowName", "PlantingRow");
        yield return Case<CreateFruitTypeCommand>(name => new(name, null), "Name", "FruitType");
        yield return Case<CreateFruitTypeByNameCommand>(name => new(name, null), "Name", "FruitType");
        yield return Case<UpdateFruitTypeCommand>(name => new(Id, name, null, new byte[8]), "Name", "FruitType");
        yield return Case<CreateVarietyCommand>(name => new(Id, name, null), "Name", "Variety");
        yield return Case<CreateVarietyByNameCommand>(name => new(Id, name, null), "Name", "Variety");
        yield return Case<UpdateVarietyCommand>(name => new(Id, name, null, new byte[8]), "Name", "Variety");
    }

    [TestCase(typeof(RegisterMemberOrchardCommand), "OrchardCode")]
    [TestCase(typeof(CreateZoneCommand), "ZoneCode")]
    [TestCase(typeof(CreatePlantingRowCommand), "RowCode")]
    [TestCase(typeof(CreateFruitTypeCommand), "Code")]
    [TestCase(typeof(CreateVarietyCommand), "Code")]
    public void CreateCommand_ExposesNoLegacyCode(Type command, string property)
    {
        Assert.That(command.GetProperty(property), Is.Null);
        Assert.That(command.GetConstructors().SelectMany(constructor => constructor.GetParameters())
            .Any(parameter => string.Equals(parameter.Name, property, StringComparison.OrdinalIgnoreCase)), Is.False);
    }

    [TestCaseSource(nameof(NameCommands))]
    public void Validate_WhenNameContainsUfffe_RejectsOnlyTheNameField(
        Func<IServiceProvider, string, FluentValidation.Results.ValidationResult> validate,
        string field,
        string aggregate)
    {
        using var services = new ServiceCollection().AddApplication().BuildServiceProvider();
        using var scope = services.CreateScope();
        var provider = scope.ServiceProvider;
        var invalid = validate(provider, $"A{(char)0xFFFE}Z");

        Assert.Multiple(() =>
        {
            foreach (var name in ValidNames)
            {
                Assert.That(validate(provider, name).Errors, Is.Empty);
            }

            Assert.That(invalid.Errors.Select(error => (error.PropertyName, error.ErrorCode)),
                Is.EqualTo(new[] { (field, $"{aggregate}.{field}.InvalidUnicode") }));
        });
    }

    private static TestCaseData Case<T>(Func<string, T> command, string field, string aggregate)
    {
        FluentValidation.Results.ValidationResult Validate(IServiceProvider provider, string name) =>
            provider.GetRequiredService<IValidator<T>>().Validate(command(name));

        return new TestCaseData(
            (Func<IServiceProvider, string, FluentValidation.Results.ValidationResult>)Validate, field, aggregate)
            .SetName($"Validate_WhenNameContainsUfffe_RejectsOnlyTheNameField_{typeof(T).Name}");
    }

    private static GeoJsonPolygon Polygon() =>
        new("Polygon", [[[105, 10], [106, 10], [106, 11], [105, 10]]]);

    private static GeoJsonLineString Line() => new("LineString", [[105, 10], [106, 10]]);
}
