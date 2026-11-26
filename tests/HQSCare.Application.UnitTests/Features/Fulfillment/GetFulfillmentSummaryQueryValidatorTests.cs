using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Fulfillment.Queries.GetFulfillmentSummary;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Fulfillment;

[TestFixture]
public class GetFulfillmentSummaryQueryValidatorTests
{
    [Test]
    public void EmptyContractId_Fails()
    {
        var result = new GetFulfillmentSummaryQueryValidator().Validate(new GetFulfillmentSummaryQuery(Guid.Empty));
        Assert.That(result.Errors.Select(x => x.ErrorCode), Does.Contain(FulfillmentValidationCodes.ContractIdRequired));
    }

    [Test]
    public void EmptyItemId_Fails()
    {
        var result = new GetFulfillmentSummaryQueryValidator().Validate(new GetFulfillmentSummaryQuery(Guid.NewGuid(), Guid.Empty));
        Assert.That(result.Errors.Select(x => x.ErrorCode), Does.Contain(FulfillmentValidationCodes.ItemIdRequired));
    }

    [Test]
    public void ValidContractWithoutItem_Succeeds()
        => Assert.That(new GetFulfillmentSummaryQueryValidator().Validate(new GetFulfillmentSummaryQuery(Guid.NewGuid())).IsValid, Is.True);
}
