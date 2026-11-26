using System.Reflection;
using HQSCare.Application.Common.Interfaces;
using NUnit.Framework;

namespace HQSCare.ArchitectureTests;

[TestFixture]
public sealed class StagedUploadRecoveryPolicyTests
{
    private static readonly Type _policy = typeof(HQSCare.Infrastructure.AssemblyMarker).Assembly
        .GetType("HQSCare.Infrastructure.Storage.StagedUploadRecoveryPolicy", throwOnError: true)!;

    [TestCase("valid", true)]
    [TestCase("missing", false)]
    [TestCase("weak", false)]
    [TestCase("size", false)]
    [TestCase("type", false)]
    [TestCase("key", false)]
    [TestCase("etag", false)]
    public void Matches_Metadata_RejectsUnverifiedObject(string variant, bool expected)
    {
        var metadata = variant == "missing" ? null : new ContractFileMetadata(
            variant == "key" ? "foreign" : "key", variant == "weak" ? "W/\"value\"" : "\"value\"",
            variant == "size" ? 101 : 100, variant == "type" ? "image/png" : "application/pdf");
        var actual = _policy.GetMethod("Matches", BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, [metadata, "key", 100L, "application/pdf", variant == "etag" ? "\"other\"" : null]);
        Assert.That(actual, Is.EqualTo(expected));
    }

    [TestCase("foreign", false)]
    [TestCase("invalid", false)]
    [TestCase("zero", false)]
    [TestCase("valid", true)]
    public void OwnsKey_RequiresExactGeneratedGuidSuffix(string variant, bool expected)
    {
        const string prefix = "fe02-qa/test/";
        var key = variant switch
        {
            "foreign" => "foreign/" + Guid.NewGuid().ToString("N"),
            "invalid" => prefix + "../invalid",
            "zero" => prefix + Guid.Empty.ToString("N"),
            _ => prefix + Guid.NewGuid().ToString("N")
        };
        var actual = _policy.GetMethod("OwnsKey", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, [prefix, key]);
        Assert.That(actual, Is.EqualTo(expected));
    }
}
