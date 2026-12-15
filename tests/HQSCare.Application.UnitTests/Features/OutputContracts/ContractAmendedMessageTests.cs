using HQSCare.Application.Features.OutputContracts;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.OutputContracts;

// AMENDMENT-v0.6 §6 (F6, GBR-135): template text only, no reason and no contract code.
[TestFixture]
public class ContractAmendedMessageTests
{
    [Test]
    public void Create_ListsDistinctSortedRequestCodes()
    {
        var text = ContractAmendedMessage.Create(2, ["YC-0002", "YC-0001", "YC-0002"]);
        Assert.That(text, Is.EqualTo("The cooperative has amended an output contract: 2 item(s) you supply changed in supply request(s) " +
            "YC-0001, YC-0002. Check the supply request for the current terms."));
    }
}
