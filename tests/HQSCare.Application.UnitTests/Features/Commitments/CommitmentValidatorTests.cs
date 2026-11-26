using HQSCare.Application.Features.Commitments.Commands.SubmitCommitments;
using HQSCare.Application.Features.Commitments.Commands.ReviseCommitment;
using HQSCare.Application.Features.Commitments.Commands.WithdrawCommitment;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Commitments;

[TestFixture]
public class CommitmentValidatorTests
{
    [TestCase("0")]
    [TestCase("-1")]
    [TestCase("1.00001")]
    [TestCase("100000000000000")]
    public void SubmitAndRevise_InvalidQuantity_ReturnFieldErrors(string input)
    {
        var quantity = decimal.Parse(input, System.Globalization.CultureInfo.InvariantCulture);
        var submit = new SubmitCommitmentsCommandValidator().Validate(new SubmitCommitmentsCommand(Guid.NewGuid(),
            [new SubmitCommitmentItem(Guid.NewGuid(), quantity, null)]));
        var revise = new ReviseCommitmentCommandValidator().Validate(new ReviseCommitmentCommand(Guid.NewGuid(), Guid.NewGuid(), quantity, null, null, new byte[8]));
        Assert.Multiple(() =>
        {
            Assert.That(submit.IsValid, Is.False);
            Assert.That(submit.Errors.Select(e => e.ErrorCode), Does.Contain("OutputCommitment.Items.InvalidValue"));
            Assert.That(revise.IsValid, Is.False);
            Assert.That(revise.Errors.Select(e => e.ErrorCode), Does.Contain("OutputCommitment.Update.InvalidValue"));
        });
    }

    [Test]
    public void Submit_DuplicateItemIds_ReturnValidation()
    {
        var id = Guid.NewGuid();
        var result = new SubmitCommitmentsCommandValidator().Validate(new SubmitCommitmentsCommand(Guid.NewGuid(),
            [new SubmitCommitmentItem(id, 10m, null), new SubmitCommitmentItem(id, 20m, null)]));
        Assert.That(result.IsValid, Is.False);
        Assert.That(result.Errors.Select(e => e.ErrorCode), Does.Contain("OutputCommitment.Items.InvalidValue"));
    }

    [TestCase(0)]
    [TestCase(7)]
    [TestCase(9)]
    public void WithdrawAndRevise_InvalidTokenLength_ReturnValidation(int length)
    {
        Assert.That(new WithdrawCommitmentCommandValidator().Validate(new WithdrawCommitmentCommand(Guid.NewGuid(), Guid.NewGuid(), null, new byte[length])).IsValid, Is.False);
        Assert.That(new ReviseCommitmentCommandValidator().Validate(new ReviseCommitmentCommand(Guid.NewGuid(), Guid.NewGuid(), 10m, null, null, new byte[length])).IsValid, Is.False);
    }
}
