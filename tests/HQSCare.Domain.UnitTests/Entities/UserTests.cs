using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

[TestFixture]
public class UserTests
{
    private DateTimeOffset _now;

    [SetUp]
    public void SetUp()
    {
        _now = new DateTimeOffset(2026, 9, 22, 12, 0, 0, TimeSpan.Zero);
    }

    [Test]
    public void Create_WithValidParameters_ShouldInitializeUserCorrectly()
    {
        // Arrange & Act
        var user = User.Create(
            "  John_Doe.01  ",
            "  Test@HQSCare.com  ",
            "hashed_password",
            "  John Doe  ",
            "  0901234567  ",
            Roles.OrchardOwner);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(user.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(user.Username, Is.EqualTo("john_doe.01"));
            Assert.That(user.Email, Is.EqualTo("test@hqscare.com"));
            Assert.That(user.FullName, Is.EqualTo("John Doe"));
            Assert.That(user.PhoneNumber, Is.EqualTo("0901234567"));
            Assert.That(user.Role, Is.EqualTo(Roles.OrchardOwner));
            Assert.That(user.IsActive, Is.True);
            Assert.That(user.IsDeleted, Is.False);
        });
    }

    [Test]
    public void SoftDelete_ShouldSetIsDeletedAndDeactivate()
    {
        // Arrange
        var user = User.Create("test_user", "user@test.com", "hash", "User");
        var adminId = Guid.NewGuid();
        var refreshToken = RefreshToken.Create(user.Id, "hash1", _now.AddDays(7), _now, sessionId: Guid.NewGuid());
        user.AddRefreshToken(refreshToken);

        // Act
        user.SoftDelete(adminId, _now);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(user.IsDeleted, Is.True);
            Assert.That(user.DeletedBy, Is.EqualTo(adminId));
            Assert.That(user.DeletedAt, Is.EqualTo(_now));
            Assert.That(user.IsActive, Is.False);
            Assert.That(refreshToken.IsRevoked, Is.True);
        });
    }

    [Test]
    public void ChangePassword_ShouldUpdatePasswordHashAndRevokeAllRefreshTokens()
    {
        // Arrange
        var user = User.Create("test_user", "user@test.com", "old_hash", "User");
        var refreshToken = RefreshToken.Create(user.Id, "token_hash", _now.AddDays(7), _now, sessionId: Guid.NewGuid());
        user.AddRefreshToken(refreshToken);

        // Act
        user.ChangePassword("new_hash", _now);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(user.PasswordHash, Is.EqualTo("new_hash"));
            Assert.That(refreshToken.IsRevoked, Is.True);
        });
    }

    [Test]
    public void RequirePasswordChange_ThenChangePassword_ClearsRequirementAndRevokesSessions()
    {
        var user = User.Create("test_user", "user@test.com", "old_hash", "User");
        var token = RefreshToken.Create(user.Id, "token_hash", _now.AddDays(7), _now, sessionId: Guid.NewGuid());
        user.AddRefreshToken(token);

        Assert.That(user.MustChangePassword, Is.False);
        user.RequirePasswordChange();
        Assert.That(user.MustChangePassword, Is.True);

        user.ChangePassword("new_hash", _now);

        Assert.Multiple(() =>
        {
            Assert.That(user.MustChangePassword, Is.False);
            Assert.That(user.PasswordHash, Is.EqualTo("new_hash"));
            Assert.That(token.IsRevoked, Is.True);
        });
    }

    [Test]
    public void TemporaryPassword_AllowsOneLoginUntilPasswordIsChanged()
    {
        var user = User.Create("test_user", "user@test.com", "old_hash", "User");
        user.SetTemporaryPassword("temporary_hash", _now);
        var sessionId = Guid.NewGuid();

        var first = user.RegisterSuccessfulLogin(sessionId);
        var replay = user.RegisterSuccessfulLogin(Guid.NewGuid());

        Assert.Multiple(() =>
        {
            Assert.That(first.IsSuccess, Is.True);
            Assert.That(replay.IsFailure, Is.True);
            Assert.That(user.LastAuthenticatedSessionId, Is.EqualTo(sessionId));
            Assert.That(user.TemporaryPasswordConsumed, Is.True);
            Assert.That(user.MustChangePassword, Is.True);
            Assert.That(user.PasswordHash, Is.EqualTo("temporary_hash"));
        });

        user.ChangePassword("permanent_hash", _now.AddMinutes(1));
        Assert.Multiple(() =>
        {
            Assert.That(user.HasTemporaryPassword, Is.False);
            Assert.That(user.TemporaryPasswordConsumed, Is.False);
            Assert.That(user.MustChangePassword, Is.False);
            Assert.That(user.RegisterSuccessfulLogin(Guid.NewGuid()).IsSuccess, Is.True);
        });
    }

    [Test]
    public void SetTemporaryPassword_AfterConsumption_AllowsNewTemporaryPasswordOnce()
    {
        var user = User.Create("test_user", "user@test.com", "old_hash", "User");
        user.SetTemporaryPassword("first_temporary_hash", _now);
        user.RegisterSuccessfulLogin(Guid.NewGuid());

        user.SetTemporaryPassword("second_temporary_hash", _now.AddMinutes(1));

        Assert.That(user.TemporaryPasswordConsumed, Is.False);
        Assert.That(user.RegisterSuccessfulLogin(Guid.NewGuid()).IsSuccess, Is.True);
        Assert.That(user.RegisterSuccessfulLogin(Guid.NewGuid()).IsFailure, Is.True);
    }

    [Test]
    public void RehashAndReactivate_WhenPasswordChangeRequired_PreserveRequirement()
    {
        var user = User.Create("test_user", "user@test.com", "old_hash", "User");
        user.RequirePasswordChange();

        user.RehashPassword("upgraded_hash");
        user.Deactivate(_now);
        user.Activate();

        Assert.Multiple(() =>
        {
            Assert.That(user.IsActive, Is.True);
            Assert.That(user.MustChangePassword, Is.True);
            Assert.That(user.PasswordHash, Is.EqualTo("upgraded_hash"));
        });
    }

    [Test]
    public void RemoveExpiredRefreshTokens_ShouldRemoveExpiredAndBoundaryTokens_AndKeepValidAndRevokedTokens()
    {
        // Arrange
        var user = User.Create("test_user", "user@test.com", "hash", "User");

        var expiredToken = RefreshToken.Create(user.Id, "expired", _now.AddSeconds(-1), _now.AddDays(-7), sessionId: Guid.NewGuid());
        var boundaryToken = RefreshToken.Create(user.Id, "boundary", _now, _now.AddDays(-7), sessionId: Guid.NewGuid()); // ExpiresAt == utcNow
        var validToken = RefreshToken.Create(user.Id, "valid", _now.AddDays(7), _now, sessionId: Guid.NewGuid());
        var revokedNonExpiredToken = RefreshToken.Create(user.Id, "revoked_valid", _now.AddDays(3), _now, sessionId: Guid.NewGuid());
        revokedNonExpiredToken.Revoke(_now);

        user.AddRefreshToken(expiredToken);
        user.AddRefreshToken(boundaryToken);
        user.AddRefreshToken(validToken);
        user.AddRefreshToken(revokedNonExpiredToken);

        // Act
        user.RemoveExpiredRefreshTokens(_now);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(user.RefreshTokens, Has.Count.EqualTo(2));
            Assert.That(user.RefreshTokens.Any(t => t.TokenHash == "expired"), Is.False);
            Assert.That(user.RefreshTokens.Any(t => t.TokenHash == "boundary"), Is.False);
            Assert.That(user.RefreshTokens.Any(t => t.TokenHash == "valid"), Is.True);
            Assert.That(user.RefreshTokens.Any(t => t.TokenHash == "revoked_valid"), Is.True);
        });
    }

    [Test]
    public void RefreshToken_Create_WithEmptySessionId_ThrowsArgumentException()
    {
        // Arrange
        var userId = Guid.NewGuid();

        // Act & Assert
        Assert.Throws<ArgumentException>(() =>
            RefreshToken.Create(userId, "token_hash", _now.AddDays(7), _now, sessionId: Guid.Empty));
    }

    [Test]
    public void RehashPassword_ShouldUpdatePasswordHash_WithoutRevokingRefreshTokens()
    {
        // Arrange
        var user = User.Create("test_user", "user@test.com", "old_hash", "User");
        var refreshToken = RefreshToken.Create(user.Id, "token_hash", _now.AddDays(7), _now, sessionId: Guid.NewGuid());
        user.AddRefreshToken(refreshToken);

        // Act
        user.RehashPassword("new_rehashed_hash");

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(user.PasswordHash, Is.EqualTo("new_rehashed_hash"));
            Assert.That(refreshToken.IsRevoked, Is.False, "RehashPassword must NOT revoke active refresh tokens.");
        });
    }

    [TestCase("")]
    [TestCase("   ")]
    public void Create_WithEmptyOrWhitespacePhoneNumber_ShouldStoreNull(string? phoneNumber)
    {
        // Arrange & Act
        var user = User.Create(
            "test_user",
            "test@hqscare.com",
            "hashed_password",
            "John Doe",
            phoneNumber,
            Roles.OrchardOwner);

        // Assert
        Assert.That(user.PhoneNumber, Is.Null);
    }

    [TestCase("")]
    [TestCase("   ")]
    public void UpdateProfile_WithEmptyOrWhitespacePhoneNumber_ShouldStoreNull(string? phoneNumber)
    {
        // Arrange
        var user = User.Create("test_user", "test@hqscare.com", "hashed_password", "John Doe", "0901234567");

        // Act
        user.UpdateProfile("John Doe", phoneNumber);

        // Assert
        Assert.That(user.PhoneNumber, Is.Null);
    }

    [Test]
    public void UpdateProfile_WithValidPhoneNumber_ShouldTrim()
    {
        // Arrange
        var user = User.Create("test_user", "test@hqscare.com", "hashed_password", "John Doe");

        // Act
        user.UpdateProfile("John Doe", "  0901234567  ");

        // Assert
        Assert.That(user.PhoneNumber, Is.EqualTo("0901234567"));
    }
}
