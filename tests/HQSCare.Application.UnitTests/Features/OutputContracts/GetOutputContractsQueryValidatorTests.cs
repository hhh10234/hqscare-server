using FluentValidation.TestHelper;
using HQSCare.Application.Features.OutputContracts.Queries.GetOutputContracts;
using HQSCare.Application.Features.OutputContracts.Validation;
using HQSCare.Domain.Enums;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.OutputContracts;

[TestFixture]
public sealed class GetOutputContractsQueryValidatorTests
{
    private static readonly GetOutputContractsQueryValidator _validator = new();

    [Test]
    public void Filters_WhenOptionalOrWellFormed_AreAccepted()
    {
        _validator.TestValidate(new GetOutputContractsQuery()).ShouldNotHaveAnyValidationErrors();
        _validator.TestValidate(new GetOutputContractsQuery(1, 25, new string('a', 200), OutputContractStatus.Open, new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 1)))
            .ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void SearchTerm_WhenLongerThanABuyerName_IsRejected() =>
        _validator.TestValidate(new GetOutputContractsQuery(SearchTerm: new string('a', 201)))
            .ShouldHaveValidationErrorFor(x => x.SearchTerm).WithErrorCode(OutputContractValidationCodes.SearchTermTooLong);

    [Test]
    public void Status_WhenNotDefined_IsRejected() =>
        _validator.TestValidate(new GetOutputContractsQuery(Status: (OutputContractStatus)99))
            .ShouldHaveValidationErrorFor(x => x.Status).WithErrorCode(OutputContractValidationCodes.StatusInvalidValue);

    [Test]
    public void SigningPeriod_WhenItEndsBeforeItStarts_IsRejected() =>
        _validator.TestValidate(new GetOutputContractsQuery(SignedFrom: new DateOnly(2026, 12, 2), SignedTo: new DateOnly(2026, 12, 1)))
            .ShouldHaveValidationErrorFor(x => x.SignedTo).WithErrorCode(OutputContractValidationCodes.SignedToBeforeSignedFrom);
}
