using HQSCare.Domain.Errors;
using HQSCare.Infrastructure.Persistence.Services;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Persistence;

[TestFixture]
public class ContractLockResultTests
{
    [Test]
    public void Classify_ImmediateAcquire_Succeeds()
        => Assert.That(ContractLockResult.Classify(0).IsSuccess, Is.True);

    [Test]
    public void Classify_AcquiredAfterWaiting_Succeeds()
        => Assert.That(ContractLockResult.Classify(1).IsSuccess, Is.True);

    [Test]
    public void Classify_Timeout_ReturnsConflict()
        => Assert.That(ContractLockResult.Classify(-1).Error, Is.EqualTo(CommonErrors.ConcurrencyConflict));

    [Test]
    public void Classify_Deadlock_ReturnsConflict()
        => Assert.That(ContractLockResult.Classify(-3).Error, Is.EqualTo(CommonErrors.ConcurrencyConflict));

    [Test]
    public void Classify_ProviderCancellation_ThrowsCancellation()
        => Assert.Throws<OperationCanceledException>(() => ContractLockResult.Classify(-2));

    [Test]
    public void Classify_ParameterFailure_Throws()
        => Assert.Throws<InvalidOperationException>(() => ContractLockResult.Classify(-999));

    [Test]
    public void Classify_UnknownFailure_Throws()
        => Assert.Throws<InvalidOperationException>(() => ContractLockResult.Classify(-99));

    [Test]
    public void Classify_CanceledTokenOverridesSuccess()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var exception = Assert.Throws<OperationCanceledException>(() => ContractLockResult.Classify(0, cancellation.Token));
        Assert.That(exception!.CancellationToken, Is.EqualTo(cancellation.Token));
    }
}
