using HQSCare.Domain.Entities;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

[TestFixture]
public sealed class UserEmailVerificationTests
{
    private static readonly DateTimeOffset _verifiedAt = new(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);

    private static User CreateUser() => User.Create("verify_user", "owner@example.com", "test_hash", "Owner Name", "0901234567");

    [Test]
    public void Create_StartsWithUnverifiedEmail()
    {
        Assert.That(CreateUser().EmailVerifiedAt, Is.Null);
    }

    [Test]
    public void MarkEmailVerified_RecordsVerificationTime()
    {
        var user = CreateUser();

        user.MarkEmailVerified(_verifiedAt);

        Assert.That(user.EmailVerifiedAt, Is.EqualTo(_verifiedAt));
    }

    [Test]
    public void UpdateDetails_WhenEmailChanges_ClearsVerification()
    {
        var user = CreateUser();
        user.MarkEmailVerified(_verifiedAt);

        user.UpdateDetails("Owner Name", "  Other@Example.com ", "0901234567");

        Assert.Multiple(() =>
        {
            Assert.That(user.Email, Is.EqualTo("other@example.com"));
            Assert.That(user.EmailVerifiedAt, Is.Null);
        });
    }

    [Test]
    public void UpdateDetails_WhenEmailOnlyDiffersByCaseOrSpaces_KeepsVerification()
    {
        var user = CreateUser();
        user.MarkEmailVerified(_verifiedAt);

        user.UpdateDetails("Renamed Owner", "  OWNER@example.COM  ", "0901234567");

        Assert.Multiple(() =>
        {
            Assert.That(user.FullName, Is.EqualTo("Renamed Owner"));
            Assert.That(user.EmailVerifiedAt, Is.EqualTo(_verifiedAt));
        });
    }

    [Test]
    public void ChangeEmailVerified_SetsNormalizedEmailAndVerificationTime()
    {
        var user = CreateUser();
        user.MarkEmailVerified(_verifiedAt.AddDays(-3));

        user.ChangeEmailVerified(" New@Example.com ", _verifiedAt);

        Assert.Multiple(() =>
        {
            Assert.That(user.Email, Is.EqualTo("new@example.com"));
            Assert.That(user.EmailVerifiedAt, Is.EqualTo(_verifiedAt));
            Assert.That(user.FullName, Is.EqualTo("Owner Name"));
            Assert.That(user.PhoneNumber, Is.EqualTo("0901234567"));
        });
    }
}
