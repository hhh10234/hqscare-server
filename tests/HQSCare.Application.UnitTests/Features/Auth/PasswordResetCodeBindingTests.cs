using HQSCare.Application.Common.Security;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Auth;

[TestFixture]
public sealed class PasswordResetCodeBindingTests
{
    [Test]
    public void Hash_WhenInputsMatch_IsDeterministicAndTrimsCode()
    {
        var id = Guid.NewGuid();
        byte[] version = [1, 2, 3, 4, 5, 6, 7, 8];
        var first = PasswordResetCodeBinding.Hash(id, version, "123456");
        Assert.Multiple(() =>
        {
            Assert.That(first, Has.Length.EqualTo(64));
            Assert.That(PasswordResetCodeBinding.Hash(id, version, " 123456 ") == first, Is.True);
        });
    }

    [Test]
    public void Hash_WhenAccountVersionOrCodeChanges_DoesNotMatch()
    {
        var id = Guid.NewGuid();
        byte[] version = [1, 2, 3, 4, 5, 6, 7, 8];
        var original = PasswordResetCodeBinding.Hash(id, version, "123456");
        Assert.Multiple(() =>
        {
            Assert.That(PasswordResetCodeBinding.Hash(Guid.NewGuid(), version, "123456") == original, Is.False);
            Assert.That(PasswordResetCodeBinding.Hash(id, [1, 2, 3, 4, 5, 6, 7, 9], "123456") == original, Is.False);
            Assert.That(PasswordResetCodeBinding.Hash(id, version, "654321") == original, Is.False);
        });
    }
}
