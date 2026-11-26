using FluentValidation.TestHelper;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.CareTasks.Commands.VerifyCareTask;
using HQSCare.Application.Features.CareTasks.DTOs;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.CareTasks.Commands;

[TestFixture]
public class VerifyCareTaskCommandValidatorTests
{
    private static readonly string ValidRowVersion = Convert.ToBase64String(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });
    private static readonly DateTimeOffset _nowInVietnam = new(2026, 11, 20, 10, 0, 0, TimeSpan.FromHours(7));
    private static readonly DateOnly _todayInVietnam = new(2026, 11, 20);

    private const string ResourceVerificationsItemInvalidCode = "CareTask.ResourceVerifications.ItemInvalid";
    private const string ActualVerifiedDateFutureDateCode = "CareTask.ActualVerifiedDate.FutureDate";

    private FakeTimeProvider _timeProvider = null!;
    private VerifyCareTaskCommandValidator _validator = null!;

    [SetUp]
    public void SetUp()
    {
        _timeProvider = new FakeTimeProvider(_nowInVietnam);
        _validator = new VerifyCareTaskCommandValidator(_timeProvider);
    }

    [Test]
    public void Validate_WhenCommandIsValid_ShouldPassValidation()
    {
        var resourceVerifications = new List<ResourceVerificationItemDto>
        {
            new(Guid.NewGuid(), ActualQuantityUsed: 5.25m, ReturnedQuantity: null, DamagedQuantity: null, LostQuantity: null),
            new(Guid.NewGuid(), ActualQuantityUsed: null, ReturnedQuantity: 4m, DamagedQuantity: 1m, LostQuantity: 0m)
        };

        var command = new VerifyCareTaskCommand(
            Guid.NewGuid(),
            resourceVerifications,
            ActualVerifiedDate: _todayInVietnam,
            TotalLaborCost: 150000.00m,
            RowVersion: ValidRowVersion);

        var result = _validator.TestValidate(command);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_WhenIdIsEmpty_ShouldFailWithIdRequired()
    {
        var command = new VerifyCareTaskCommand(
            Guid.Empty,
            ResourceVerifications: null,
            ActualVerifiedDate: _todayInVietnam,
            TotalLaborCost: null,
            RowVersion: ValidRowVersion);

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.Id)
            .WithErrorCode(CareTaskValidationCodes.IdRequired);
    }

    [TestCase(-1.5)]
    [TestCase(-0.0001)]
    public void Validate_WhenActualQuantityUsedIsNegative_ShouldFailWithItemInvalid(decimal negativeQuantity)
    {
        // UT-EXV-021: Negative material quantity ActualQuantityUsed = -1.5m fails with CareTask.ResourceVerifications.ItemInvalid per SPEC §3.3 ERR-07
        var items = new List<ResourceVerificationItemDto>
        {
            new(Guid.NewGuid(), ActualQuantityUsed: negativeQuantity, ReturnedQuantity: null, DamagedQuantity: null, LostQuantity: null)
        };

        var command = new VerifyCareTaskCommand(
            Guid.NewGuid(),
            items,
            ActualVerifiedDate: _todayInVietnam,
            TotalLaborCost: null,
            RowVersion: ValidRowVersion);

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.ResourceVerifications)
            .WithErrorCode(ResourceVerificationsItemInvalidCode);
    }

    [Test]
    public void Validate_WhenToolReconciliationQuantityIsNegative_ShouldFailWithItemInvalid()
    {
        // Variant of UT-EXV-021: Negative returned/damaged/lost tool quantities fail with CareTask.ResourceVerifications.ItemInvalid
        var items = new List<ResourceVerificationItemDto>
        {
            new(Guid.NewGuid(), ActualQuantityUsed: null, ReturnedQuantity: -1m, DamagedQuantity: 0m, LostQuantity: 0m)
        };

        var command = new VerifyCareTaskCommand(
            Guid.NewGuid(),
            items,
            ActualVerifiedDate: _todayInVietnam,
            TotalLaborCost: null,
            RowVersion: ValidRowVersion);

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.ResourceVerifications)
            .WithErrorCode(ResourceVerificationsItemInvalidCode);
    }

    [Test]
    public void Validate_WhenMaterialQuantityExceedsFourDecimalScale_ShouldFailWithItemInvalid()
    {
        // UT-EXV-022: Material quantity with 5 decimal places (exceeds 4 decimal scale limit per ADR-019) fails with CareTask.ResourceVerifications.ItemInvalid
        var items = new List<ResourceVerificationItemDto>
        {
            new(Guid.NewGuid(), ActualQuantityUsed: 1.12345m, ReturnedQuantity: null, DamagedQuantity: null, LostQuantity: null)
        };

        var command = new VerifyCareTaskCommand(
            Guid.NewGuid(),
            items,
            ActualVerifiedDate: _todayInVietnam,
            TotalLaborCost: null,
            RowVersion: ValidRowVersion);

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.ResourceVerifications)
            .WithErrorCode(ResourceVerificationsItemInvalidCode);
    }

    [Test]
    public void Validate_WhenToolQuantityIsNotWholeNumber_ShouldFailWithItemInvalid()
    {
        // Variant of UT-EXV-022: Reusable tool quantities must be integer values per SPEC §3.1 ACT-05
        var items = new List<ResourceVerificationItemDto>
        {
            new(Guid.NewGuid(), ActualQuantityUsed: null, ReturnedQuantity: 2.5m, DamagedQuantity: 0m, LostQuantity: 0m)
        };

        var command = new VerifyCareTaskCommand(
            Guid.NewGuid(),
            items,
            ActualVerifiedDate: _todayInVietnam,
            TotalLaborCost: null,
            RowVersion: ValidRowVersion);

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.ResourceVerifications)
            .WithErrorCode(ResourceVerificationsItemInvalidCode);
    }

    [TestCase(-100.00)]
    public void Validate_WhenTotalLaborCostIsNegative_ShouldFailWithInvalid(decimal negativeLaborCost)
    {
        // TotalLaborCost cannot be negative per SPEC §3.1 ACT-05, ERR-09
        var command = new VerifyCareTaskCommand(
            Guid.NewGuid(),
            ResourceVerifications: null,
            ActualVerifiedDate: _todayInVietnam,
            TotalLaborCost: negativeLaborCost,
            RowVersion: ValidRowVersion);

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.TotalLaborCost)
            .WithErrorCode(CareTaskValidationCodes.TotalLaborCostInvalid);
    }

    [Test]
    public void Validate_WhenTotalLaborCostExceedsTwoDecimalPlaces_ShouldFailWithInvalid()
    {
        // TotalLaborCost VND currency precision allows maximum 2 decimal places per ADR-019
        var command = new VerifyCareTaskCommand(
            Guid.NewGuid(),
            ResourceVerifications: null,
            ActualVerifiedDate: _todayInVietnam,
            TotalLaborCost: 150000.123m,
            RowVersion: ValidRowVersion);

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.TotalLaborCost)
            .WithErrorCode(CareTaskValidationCodes.TotalLaborCostInvalid);
    }

    [Test]
    public void Validate_WhenActualVerifiedDateIsInFutureRelativeVietnamTime_ShouldFailWithFutureDate()
    {
        // UT-EXV-023: ActualVerifiedDate set to tomorrow relative to Vietnam UTC+7 fails with CareTask.ActualVerifiedDate.FutureDate per SPEC §3.1 ACT-05, ERR-09
        var tomorrowInVietnam = _todayInVietnam.AddDays(1);

        var command = new VerifyCareTaskCommand(
            Guid.NewGuid(),
            ResourceVerifications: null,
            ActualVerifiedDate: tomorrowInVietnam,
            TotalLaborCost: null,
            RowVersion: ValidRowVersion);

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.ActualVerifiedDate)
            .WithErrorCode(ActualVerifiedDateFutureDateCode);
    }

    [TestCase("")]
    [TestCase("   ")]
    public void Validate_WhenRowVersionIsEmptyOrWhitespace_ShouldFailWithRowVersionRequired(string rowVersion)
    {
        var command = new VerifyCareTaskCommand(
            Guid.NewGuid(),
            ResourceVerifications: null,
            ActualVerifiedDate: _todayInVietnam,
            TotalLaborCost: null,
            RowVersion: rowVersion);

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(CareTaskValidationCodes.RowVersionRequired);
    }

    [TestCase("invalid-base64")]
    [TestCase("AAAA")] // 3 bytes
    public void Validate_WhenRowVersionIsMalformedOrNotEightBytes_ShouldFailWithRowVersionInvalidFormat(string rowVersion)
    {
        var command = new VerifyCareTaskCommand(
            Guid.NewGuid(),
            ResourceVerifications: null,
            ActualVerifiedDate: _todayInVietnam,
            TotalLaborCost: null,
            RowVersion: rowVersion);

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(CareTaskValidationCodes.RowVersionInvalidFormat);
    }
}
