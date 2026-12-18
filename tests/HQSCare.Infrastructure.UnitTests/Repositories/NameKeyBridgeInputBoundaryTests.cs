using System.Text;
using System.Text.Json;
using FluentValidation;
using HQSCare.Application;
using HQSCare.Application.Features.FruitTypes.Commands.CreateFruitTypeByName;
using HQSCare.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Infrastructure.UnitTests.Repositories;

[TestFixture]
public sealed class NameKeyBridgeInputBoundaryTests
{
    [TestCase(0xFFFE, false, false)]
    [TestCase(0xFFFE, true, false)]
    [TestCase(0xFFFD, true, true)]
    public void FruitTypeByName_WhenParsedAndValidated_CharacterizesV1InputDomain(
        int codeUnit, bool escape, bool canEncode)
    {
        var expectedName = $"A{(char)codeUnit}Z";
        var command = Deserialize(escape ? FormattableString.Invariant($"A\\u{codeUnit:X4}Z") : expectedName);
        using var services = new ServiceCollection().AddApplication().BuildServiceProvider();
        using var scope = services.CreateScope();
        var validator = scope.ServiceProvider.GetRequiredService<IValidator<CreateFruitTypeByNameCommand>>();

        Assert.Multiple(() =>
        {
            Assert.That(command.Name, Is.EqualTo(expectedName));
            Assert.That(validator.Validate(command).Errors.Select(error => error.ErrorCode),
                Is.EqualTo(canEncode ? Array.Empty<string>() : ["FruitType.Name.InvalidUnicode"]));
            if (canEncode)
            {
                Assert.That(Convert.ToHexString(NormalizedNameKey.Encode(command.Name)), Is.EqualTo("6100FDFF7A0001"));
            }
            else
            {
                Assert.That(() => NormalizedNameKey.Encode(command.Name), Throws.TypeOf<ArgumentException>());
            }
        });
    }

    [TestCase("A\\uD800Z")]
    [TestCase("A\\uDC00Z")]
    public void FruitTypeByName_WhenJsonContainsUnpairedSurrogate_RejectsInputWithoutReplacement(string jsonName)
    {
        Assert.That(() => Deserialize(jsonName), Throws.TypeOf<JsonException>());
    }

    private static CreateFruitTypeByNameCommand Deserialize(string jsonName) =>
        JsonSerializer.Deserialize<CreateFruitTypeByNameCommand>(
            Encoding.UTF8.GetBytes($$"""{"name":"{{jsonName}}"}"""), JsonSerializerOptions.Web)!;
}
