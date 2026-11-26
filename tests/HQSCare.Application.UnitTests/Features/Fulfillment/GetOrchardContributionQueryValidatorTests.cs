using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Fulfillment.Queries.GetOrchardContribution;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Fulfillment;

[TestFixture]
public class GetOrchardContributionQueryValidatorTests
{
    [Test]
    public void EmptyOrchard_Fails()
        => Assert.That(new GetOrchardContributionQueryValidator().Validate(new GetOrchardContributionQuery(Guid.Empty)).Errors
            .Select(x => x.ErrorCode), Does.Contain(MemberOrchardValidationCodes.OrchardIdRequired));

    [Test]
    public void EmptyItem_Fails()
        => Assert.That(new GetOrchardContributionQueryValidator().Validate(new GetOrchardContributionQuery(Guid.NewGuid(), Guid.Empty)).Errors
            .Select(x => x.ErrorCode), Does.Contain(FulfillmentValidationCodes.ItemIdRequired));

    [Test]
    public void ValidBoundary_Succeeds()
        => Assert.That(new GetOrchardContributionQueryValidator().Validate(new GetOrchardContributionQuery(Guid.NewGuid(), PageSize: 100)).IsValid, Is.True);

    [TestCase(0, 20, CommonValidationCodes.PageNumberOutOfRange)]
    [TestCase(1, 101, CommonValidationCodes.PageSizeOutOfRange)]
    [TestCase(int.MaxValue, 100, CommonValidationCodes.PageNumberOutOfRange)]
    public void InvalidPaging_Fails(int page, int size, string code)
        => Assert.That(new GetOrchardContributionQueryValidator().Validate(new GetOrchardContributionQuery(Guid.NewGuid(), PageNumber: page, PageSize: size)).Errors
            .Select(x => x.ErrorCode), Does.Contain(code));
}
