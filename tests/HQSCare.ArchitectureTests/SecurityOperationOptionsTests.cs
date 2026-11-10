using HQSCare.Infrastructure.Security;
using NUnit.Framework;

namespace HQSCare.ArchitectureTests;

[TestFixture]
public sealed class SecurityOperationOptionsTests
{
    [Test]
    public void Defaults_ProvideBoundedCompletionAndSevenDayReceipts()
    {
        var options = new SecurityOperationOptions();
        var result = new SecurityOperationOptionsValidator().Validate(null, options);
        Assert.Multiple(() =>
        {
            Assert.That(result.Succeeded, Is.True);
            Assert.That(options.ReceiptTtlDays, Is.EqualTo(7));
            Assert.That(options.CompletionBudgetSeconds, Is.EqualTo(10));
            Assert.That(options.SqlCommandTimeoutSeconds, Is.EqualTo(5));
            Assert.That(options.ScanIntervalSeconds, Is.EqualTo(30));
            Assert.That(options.BatchSize, Is.EqualTo(50));
        });
    }

    [TestCase(0)]
    [TestCase(31)]
    public void ReceiptTtl_OutsideBounds_IsRejected(int value)
    {
        var options = new SecurityOperationOptions { ReceiptTtlDays = value };
        AssertInvalid(options, "ReceiptTtlDays");
    }

    [TestCase(1)]
    [TestCase(61)]
    public void CompletionBudget_OutsideBounds_IsRejected(int value)
    {
        var options = new SecurityOperationOptions { CompletionBudgetSeconds = value };
        AssertInvalid(options, "CompletionBudgetSeconds");
    }

    [TestCase(0)]
    [TestCase(10)]
    [TestCase(11)]
    public void SqlTimeout_NotStrictlyBelowCompletionBudget_IsRejected(int value)
    {
        var options = new SecurityOperationOptions { SqlCommandTimeoutSeconds = value };
        AssertInvalid(options, "SqlCommandTimeoutSeconds");
    }

    [TestCase(0)]
    [TestCase(3601)]
    public void ScanInterval_OutsideBounds_IsRejected(int value)
    {
        var options = new SecurityOperationOptions { ScanIntervalSeconds = value };
        AssertInvalid(options, "ScanIntervalSeconds");
    }

    [TestCase(0)]
    [TestCase(201)]
    public void BatchSize_OutsideBounds_IsRejected(int value)
    {
        var options = new SecurityOperationOptions { BatchSize = value };
        AssertInvalid(options, "BatchSize");
    }

    private static void AssertInvalid(SecurityOperationOptions options, string key)
    {
        var result = new SecurityOperationOptionsValidator().Validate(null, options);
        Assert.Multiple(() =>
        {
            Assert.That(result.Failed, Is.True);
            Assert.That(result.Failures!.Any(f => f.Contains($"Security:Operations:{key}", StringComparison.Ordinal)), Is.True);
        });
    }
}
