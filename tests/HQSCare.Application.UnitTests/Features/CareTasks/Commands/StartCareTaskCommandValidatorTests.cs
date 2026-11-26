using FluentValidation.TestHelper;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.CareTasks.Commands.StartCareTask;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.CareTasks.Commands;

[TestFixture]
public class StartCareTaskCommandValidatorTests
{
    private static readonly string ValidRowVersion = Convert.ToBase64String(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });
    private StartCareTaskCommandValidator _validator = null!;

    [SetUp]
    public void SetUp()
    {
        _validator = new StartCareTaskCommandValidator();
    }

    [Test]
    public void Validate_WhenCommandIsValid_ShouldPassValidation()
    {
        var command = new StartCareTaskCommand(Guid.NewGuid(), ValidRowVersion);

        var result = _validator.TestValidate(command);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_WhenIdIsEmpty_ShouldFailWithIdRequired()
    {
        var command = new StartCareTaskCommand(Guid.Empty, ValidRowVersion);

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.Id)
            .WithErrorCode(CareTaskValidationCodes.IdRequired);
    }

    [TestCase("")]
    [TestCase("   ")]
    public void Validate_WhenRowVersionIsEmptyOrWhitespace_ShouldFailWithRowVersionRequired(string rowVersion)
    {
        // UT-EXV-001: RowVersion empty or whitespace-only fails with CareTask.RowVersion.Required per SPEC §3.1 API-02, ERR-01
        var command = new StartCareTaskCommand(Guid.NewGuid(), rowVersion);

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(CareTaskValidationCodes.RowVersionRequired);
    }

    [TestCase("InvalidBase64!#$")]
    [TestCase("AAAA")] // 3 bytes decoded
    [TestCase("AQIDBAUGBwgJCgs=")] // 11 bytes decoded
    public void Validate_WhenRowVersionIsMalformedOrNotEightBytes_ShouldFailWithRowVersionInvalidFormat(string rowVersion)
    {
        // UT-EXV-002: RowVersion non-Base64 or not 8 bytes fails with CareTask.RowVersion.InvalidFormat per SPEC §3.1 API-02, ERR-01
        var command = new StartCareTaskCommand(Guid.NewGuid(), rowVersion);

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(CareTaskValidationCodes.RowVersionInvalidFormat);
    }
}
