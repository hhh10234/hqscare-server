using HQSCare.Application.Features.Plants.Commands.UpdatePlantInformation;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Plants;

[TestFixture]
public sealed class UpdatePlantInformationCommandValidatorTests
{
    private static readonly string[] _requiredCodes = ["Plant.Id.Required", "Plant.VarietyId.Required", "Plant.PlantingDate.Required"];
    private static readonly string[] _invalidBusinessCodes = ["Plant.PlantingDate.InFuture", "Plant.Notes.TooLong"];

    private static UpdatePlantInformationCommand Valid() =>
        new(Guid.NewGuid(), Guid.NewGuid(), new DateOnly(2026, 11, 6), null, "AQIDBAUGBwg=");

    private static UpdatePlantInformationCommandValidator Validator() =>
        new(new FakeTimeProvider(new DateTimeOffset(2026, 11, 5, 17, 0, 0, TimeSpan.Zero)));

    [TestCase(null, "Plant.RowVersion.Required")]
    [TestCase("", "Plant.RowVersion.Required")]
    [TestCase(" ", "Plant.RowVersion.Required")]
    [TestCase("invalid", "Plant.RowVersion.InvalidFormat")]
    [TestCase("AQID", "Plant.RowVersion.InvalidFormat")]
    public async Task Validate_InvalidVersion_ReturnsSingleFieldError(string? version, string code)
    {
        var result = await Validator().ValidateAsync(Valid() with { RowVersion = version });
        Assert.That(result.Errors.Select(e => e.ErrorCode), Is.EqualTo(new[] { code }));
    }

    [Test]
    public async Task Validate_MissingRequiredValues_UsesCatalogCodes()
    {
        var result = await Validator().ValidateAsync(Valid() with { Id = Guid.Empty, VarietyId = null, PlantingDate = null });
        Assert.That(result.Errors.Select(e => e.ErrorCode), Is.EquivalentTo(_requiredCodes));
    }

    [Test]
    public async Task Validate_VietnamTodayAndTrimmedNotesLimit_AreAccepted()
    {
        var result = await Validator().ValidateAsync(Valid() with { Notes = " " + new string('x', 500) + " " });
        Assert.That(result.IsValid, Is.True);
    }

    [Test]
    public async Task Validate_FutureDateAndLongNotes_AreRejected()
    {
        var result = await Validator().ValidateAsync(Valid() with { PlantingDate = new DateOnly(2026, 11, 7), Notes = new string('x', 501) });
        Assert.That(result.Errors.Select(e => e.ErrorCode), Is.EquivalentTo(_invalidBusinessCodes));
    }
}
