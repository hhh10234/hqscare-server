using System.Text.Json;
using HQSCare.Application.Features.Plants.Contracts;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Plants;

[TestFixture]
public sealed class PlantInformationDtoTests
{
    [Test]
    public void RowVersion_DeferredProviderReflectsCommittedValueWithoutLeakingProvider()
    {
        var version = "AQIDBAUGBwg=";
        var dto = new PlantInformationResponse(() => version);
        Assert.That(dto.RowVersion, Is.EqualTo(version));
        version = "CAcGBQQDAgE=";

        using var document = JsonDocument.Parse(JsonSerializer.Serialize(dto, JsonSerializerOptions.Web));
        Assert.Multiple(() =>
        {
            Assert.That(document.RootElement.GetProperty("rowVersion").GetString(), Is.EqualTo(version));
            Assert.That(document.RootElement.EnumerateObject().Count(), Is.EqualTo(10));
            Assert.That(document.RootElement.TryGetProperty("clientIp", out _), Is.False);
        });
    }

    [Test]
    public void RowVersion_MaterializedReadRetainsSuppliedToken()
    {
        var dto = new PlantInformationResponse { RowVersion = "AQIDBAUGBwg=" };
        Assert.That(dto.RowVersion, Is.EqualTo("AQIDBAUGBwg="));
    }
}
