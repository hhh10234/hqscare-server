using FluentValidation.TestHelper;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.OrchardMap.Queries.SearchOrchardObjects;
using HQSCare.Domain.Enums;
using NUnit.Framework;
using HQSCare.Application.Features.OrchardMap.Common;
using HQSCare.Application.Features.OrchardMap.Validation;

namespace HQSCare.Application.UnitTests.Features.OrchardMap;

[TestFixture]
public class SearchOrchardObjectsQueryValidatorTests
{
    private SearchOrchardObjectsQueryValidator _validator = null!;

    [SetUp]
    public void SetUp()
    {
        _validator = new SearchOrchardObjectsQueryValidator();
    }

    private static SearchOrchardObjectsQuery NoCriteria() => new(null, null, null, null, null, null);

    [Test]
    public void Validate_WithOnlySearchTerm_IsValid()
    {
        var result = _validator.TestValidate(NoCriteria() with { SearchTerm = "ROW" });

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_WithOnlyZoneId_IsValid()
    {
        var result = _validator.TestValidate(NoCriteria() with { ZoneId = Guid.NewGuid() });

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_WithOnlyLifecycleStatuses_IsValid()
    {
        var result = _validator.TestValidate(NoCriteria() with { LifecycleStatuses = [PlantLifecycleStatus.Dead] });

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_WithNoCriteria_ReturnsSearchTermRequired()
    {
        var result = _validator.TestValidate(NoCriteria());

        result.ShouldHaveValidationErrorFor(x => x.SearchTerm)
            .WithErrorCode(OrchardMapValidationCodes.SearchTermRequired);
        Assert.That(result.Errors, Has.Count.EqualTo(1));
    }

    [Test]
    public void Validate_WithWhitespaceSearchTermOnly_ReturnsSearchTermRequired()
    {
        var result = _validator.TestValidate(NoCriteria() with { SearchTerm = "   " });

        result.ShouldHaveValidationErrorFor(x => x.SearchTerm)
            .WithErrorCode(OrchardMapValidationCodes.SearchTermRequired);
        Assert.That(result.Errors, Has.Count.EqualTo(1));
    }

    [Test]
    public void Validate_WithOnlyObjectTypes_ReturnsSearchTermRequired()
    {
        var result = _validator.TestValidate(NoCriteria() with { ObjectTypes = [OrchardObjectType.Zone] });

        result.ShouldHaveValidationErrorFor(x => x.SearchTerm)
            .WithErrorCode(OrchardMapValidationCodes.SearchTermRequired);
        Assert.That(result.Errors, Has.Count.EqualTo(1));
    }

    [Test]
    public void Validate_WithEmptyLifecycleStatusesOnly_ReturnsSearchTermRequired()
    {
        var result = _validator.TestValidate(NoCriteria() with { LifecycleStatuses = [] });

        result.ShouldHaveValidationErrorFor(x => x.SearchTerm)
            .WithErrorCode(OrchardMapValidationCodes.SearchTermRequired);
        Assert.That(result.Errors, Has.Count.EqualTo(1));
    }

    [Test]
    public void Validate_WithSearchTermOf100Characters_IsValid()
    {
        var result = _validator.TestValidate(NoCriteria() with { SearchTerm = new string('a', 100) });

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validate_WithSearchTermOf101Characters_ReturnsSearchTermTooLong()
    {
        var result = _validator.TestValidate(NoCriteria() with { SearchTerm = new string('a', 101) });

        result.ShouldHaveValidationErrorFor(x => x.SearchTerm)
            .WithErrorCode(CommonValidationCodes.SearchTermTooLong);
        Assert.That(result.Errors, Has.Count.EqualTo(1));
    }

    [Test]
    public void Validate_WithUndefinedLifecycleStatus_ReturnsLifecycleStatusesInvalidValue()
    {
        var result = _validator.TestValidate(NoCriteria() with
        {
            SearchTerm = "ROW",
            LifecycleStatuses = [(PlantLifecycleStatus)99]
        });

        result.ShouldHaveValidationErrorFor("LifecycleStatuses[0]")
            .WithErrorCode(OrchardMapValidationCodes.LifecycleStatusesInvalidValue);
        Assert.That(result.Errors, Has.Count.EqualTo(1));
    }

    [Test]
    public void Validate_WithUndefinedObjectType_ReturnsObjectTypesInvalidValue()
    {
        var result = _validator.TestValidate(NoCriteria() with
        {
            SearchTerm = "ROW",
            ObjectTypes = [(OrchardObjectType)99]
        });

        result.ShouldHaveValidationErrorFor("ObjectTypes[0]")
            .WithErrorCode(OrchardMapValidationCodes.ObjectTypesInvalidValue);
        Assert.That(result.Errors, Has.Count.EqualTo(1));
    }
}
