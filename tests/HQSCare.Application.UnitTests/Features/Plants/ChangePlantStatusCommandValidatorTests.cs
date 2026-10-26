using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Plants.Commands.ChangePlantStatus;
using HQSCare.Domain.Enums;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Plants;

[TestFixture]
public class ChangePlantStatusCommandValidatorTests
{
    // 10:00 in Vietnam on 2026-10-26.
    private static readonly DateTimeOffset UtcNow = new(2026, 10, 26, 3, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly VietnamToday = new(2026, 10, 26);

    private ChangePlantStatusCommandValidator _validator = null!;

    [SetUp]
    public void SetUp()
    {
        _validator = new ChangePlantStatusCommandValidator(new FakeTimeProvider(UtcNow));
    }

    private static ChangePlantStatusCommand ValidCommand() =>
        new(Guid.NewGuid(), PlantLifecycleStatus.Dead, VietnamToday, "Killed by frost", ConfirmOpenTasks: false);

    private static string? FirstErrorCode(FluentValidation.Results.ValidationResult result, string propertyName) =>
        result.Errors.FirstOrDefault(e => e.PropertyName == propertyName)?.ErrorCode;

    [TestCase(PlantLifecycleStatus.Dead)]
    [TestCase(PlantLifecycleStatus.Removed)]
    [TestCase(PlantLifecycleStatus.Ended)]
    public void Validate_WhenTerminalStatusAndValidData_IsValid(PlantLifecycleStatus status)
    {
        var result = _validator.Validate(ValidCommand() with { Status = status });

        Assert.That(result.IsValid, Is.True);
    }

    [Test]
    public void PlantId_WhenEmpty_ReturnsPlantIdRequired()
    {
        var result = _validator.Validate(ValidCommand() with { PlantId = Guid.Empty });

        Assert.That(FirstErrorCode(result, "PlantId"), Is.EqualTo(PlantValidationCodes.PlantIdRequired));
    }

    [Test]
    public void Status_WhenNull_ReturnsStatusRequired()
    {
        var result = _validator.Validate(ValidCommand() with { Status = null });

        Assert.Multiple(() =>
        {
            Assert.That(FirstErrorCode(result, "Status"), Is.EqualTo(PlantValidationCodes.StatusRequired));
            Assert.That(result.Errors.Count(e => e.PropertyName == "Status"), Is.EqualTo(1));
        });
    }

    [TestCase(PlantLifecycleStatus.Active)]
    [TestCase((PlantLifecycleStatus)99)]
    public void Status_WhenNotTerminal_ReturnsStatusInvalidValue(PlantLifecycleStatus status)
    {
        var result = _validator.Validate(ValidCommand() with { Status = status });

        Assert.That(FirstErrorCode(result, "Status"), Is.EqualTo(PlantValidationCodes.StatusInvalidValue));
    }

    [Test]
    public void EffectiveDate_WhenNull_ReturnsEffectiveDateRequired()
    {
        var result = _validator.Validate(ValidCommand() with { EffectiveDate = null });

        Assert.Multiple(() =>
        {
            Assert.That(FirstErrorCode(result, "EffectiveDate"), Is.EqualTo(PlantValidationCodes.EffectiveDateRequired));
            Assert.That(result.Errors.Count(e => e.PropertyName == "EffectiveDate"), Is.EqualTo(1));
        });
    }

    [Test]
    public void EffectiveDate_WhenTomorrowInVietnam_ReturnsEffectiveDateOutOfRange()
    {
        var result = _validator.Validate(ValidCommand() with { EffectiveDate = VietnamToday.AddDays(1) });

        Assert.That(FirstErrorCode(result, "EffectiveDate"), Is.EqualTo(PlantValidationCodes.EffectiveDateOutOfRange));
    }

    [Test]
    public void EffectiveDate_WhenVietnamDayIsAheadOfUtcDay_AcceptsVietnamToday()
    {
        // 17:00 UTC on 2026-10-26 is already 00:00 on 2026-10-27 in Vietnam.
        var validator = new ChangePlantStatusCommandValidator(
            new FakeTimeProvider(new DateTimeOffset(2026, 10, 26, 17, 0, 0, TimeSpan.Zero)));

        var result = validator.Validate(ValidCommand() with { EffectiveDate = new DateOnly(2026, 10, 27) });

        Assert.That(result.IsValid, Is.True);
    }

    [Test]
    public void EffectiveDate_WhenOneTickBeforeVietnamMidnight_RejectsNextVietnamDay()
    {
        // 16:59:59 UTC on 2026-10-26 is still 2026-10-26 in Vietnam.
        var validator = new ChangePlantStatusCommandValidator(
            new FakeTimeProvider(new DateTimeOffset(2026, 10, 26, 16, 59, 59, TimeSpan.Zero)));

        var result = validator.Validate(ValidCommand() with { EffectiveDate = new DateOnly(2026, 10, 27) });

        Assert.That(FirstErrorCode(result, "EffectiveDate"), Is.EqualTo(PlantValidationCodes.EffectiveDateOutOfRange));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void Reason_WhenMissing_ReturnsReasonRequired(string? reason)
    {
        var result = _validator.Validate(ValidCommand() with { Reason = reason });

        Assert.That(FirstErrorCode(result, "Reason"), Is.EqualTo(PlantValidationCodes.ReasonRequired));
    }

    [Test]
    public void Reason_WhenExceeds500Characters_ReturnsReasonTooLong()
    {
        var result = _validator.Validate(ValidCommand() with { Reason = new string('a', 501) });

        Assert.That(FirstErrorCode(result, "Reason"), Is.EqualTo(PlantValidationCodes.ReasonTooLong));
    }

    [Test]
    public void Reason_WhenExactly500Characters_IsValid()
    {
        var result = _validator.Validate(ValidCommand() with { Reason = new string('a', 500) });

        Assert.That(result.IsValid, Is.True);
    }
}
