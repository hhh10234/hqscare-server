using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Fulfillment.Queries.GetFulfillmentContributions;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Fulfillment;

[TestFixture]
public class GetFulfillmentContributionsQueryValidatorTests
{
    private static void AssertCode(GetFulfillmentContributionsQuery query, string code)
        => Assert.That(new GetFulfillmentContributionsQueryValidator().Validate(query).Errors.Select(x => x.ErrorCode), Does.Contain(code));

    [Test]
    public void EmptyContractId_Fails() => AssertCode(new(Guid.Empty), FulfillmentValidationCodes.ContractIdRequired);

    [Test]
    public void EmptyItemId_Fails() => AssertCode(new(Guid.NewGuid(), ItemId: Guid.Empty), FulfillmentValidationCodes.ItemIdRequired);

    [Test]
    public void EmptyOrchardId_Fails() => AssertCode(new(Guid.NewGuid(), OrchardId: Guid.Empty), MemberOrchardValidationCodes.OrchardIdRequired);

    [Test]
    public void InvalidPageNumber_Fails() => AssertCode(new(Guid.NewGuid(), PageNumber: 0), CommonValidationCodes.PageNumberOutOfRange);

    [TestCase(0)]
    [TestCase(101)]
    public void InvalidPageSize_Fails(int size) => AssertCode(new(Guid.NewGuid(), PageSize: size), CommonValidationCodes.PageSizeOutOfRange);

    [Test]
    public void OverflowingOffset_Fails() => AssertCode(new(Guid.NewGuid(), PageNumber: int.MaxValue, PageSize: 100), CommonValidationCodes.PageNumberOutOfRange);

    [Test]
    public void ValidBoundary_Succeeds()
        => Assert.That(new GetFulfillmentContributionsQueryValidator().Validate(new GetFulfillmentContributionsQuery(Guid.NewGuid(), PageSize: 100)).IsValid, Is.True);
}
