using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.Entities;

public sealed class User : BaseAuditableEntity, ISoftDeletable
{
    private readonly List<RefreshToken> _refreshTokens = [];

    private User()
    {
    }

    private User(
        Guid id,
        string username,
        string email,
        string passwordHash,
        string fullName,
        string? phoneNumber,
        string role)
        : base(id)
    {
        Username = username;
        Email = email;
        PasswordHash = passwordHash;
        FullName = fullName;
        PhoneNumber = phoneNumber;
        Role = role;
        IsActive = true;
    }

    public const int MinUsernameLength = 3;
    public const int MaxUsernameLength = 50;
    public const int MaxEmailLength = 256;
    public const int MaxFullNameLength = 100;
    public const int MaxPhoneNumberLength = 20;
    public const int MaxRoleLength = 50;

    public string Username { get; private set; } = string.Empty;

    public string Email { get; private set; } = string.Empty;

    // Null means the current mailbox has never been proven; it is cleared whenever the email changes.
    public DateTimeOffset? EmailVerifiedAt { get; private set; }

    public string PasswordHash { get; private set; } = string.Empty;

    public string FullName { get; private set; } = string.Empty;

    public string? PhoneNumber { get; private set; }

    public string Role { get; private set; } = Roles.OrchardOwner;

    public bool MustChangePassword { get; private set; }

    public bool HasTemporaryPassword { get; private set; }

    public bool TemporaryPasswordConsumed { get; private set; }

    public Guid? LastAuthenticatedSessionId { get; private set; }

    public bool IsActive { get; private set; }

    public bool IsDeleted { get; private set; }

    public DateTimeOffset? DeletedAt { get; private set; }

    public Guid? DeletedBy { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public IReadOnlyCollection<RefreshToken> RefreshTokens => _refreshTokens.AsReadOnly();

    public static string NormalizeUsername(string username) => username.Trim().ToLowerInvariant();

    public static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

    private static string? NormalizePhoneNumber(string? phoneNumber) =>
        string.IsNullOrWhiteSpace(phoneNumber) ? null : phoneNumber.Trim();

    public static User Create(
        string username,
        string email,
        string passwordHash,
        string fullName,
        string? phoneNumber = null,
        string role = Roles.OrchardOwner)
    {
        return new User(
            Guid.NewGuid(),
            NormalizeUsername(username),
            NormalizeEmail(email),
            passwordHash,
            fullName.Trim(),
            NormalizePhoneNumber(phoneNumber),
            role);
    }

    public void UpdateProfile(string fullName, string? phoneNumber)
    {
        FullName = fullName.Trim();
        PhoneNumber = NormalizePhoneNumber(phoneNumber);
    }

    public void UpdateDetails(string fullName, string email, string? phoneNumber)
    {
        FullName = fullName.Trim();
        SetEmail(email);
        PhoneNumber = NormalizePhoneNumber(phoneNumber);
    }

    public void MarkEmailVerified(DateTimeOffset verifiedAt) => EmailVerifiedAt = verifiedAt;

    public void ChangeEmailVerified(string email, DateTimeOffset verifiedAt)
    {
        SetEmail(email);
        EmailVerifiedAt = verifiedAt;
    }

    private void SetEmail(string email)
    {
        var normalized = NormalizeEmail(email);
        if (!string.Equals(Email, normalized, StringComparison.Ordinal))
        {
            Email = normalized;
            EmailVerifiedAt = null;
        }
    }

    public void RequirePasswordChange()
    {
        MustChangePassword = true;
    }

    // Legacy state only: no flow issues temporary passwords since DELTA-UC007-009 §5; login still enforces one-time use for old rows.
    public void SetTemporaryPassword(string passwordHash, DateTimeOffset utcNow)
    {
        PasswordHash = passwordHash;
        MustChangePassword = true;
        HasTemporaryPassword = true;
        TemporaryPasswordConsumed = false;
        RevokeAllRefreshTokens(utcNow);
    }

    public Result RegisterSuccessfulLogin(Guid sessionId)
    {
        if (HasTemporaryPassword && TemporaryPasswordConsumed)
        {
            return Result.Failure(UserErrors.InvalidCredentials);
        }

        TemporaryPasswordConsumed = HasTemporaryPassword;
        // Updating the user row serializes login against password resets and deactivation.
        LastAuthenticatedSessionId = sessionId;
        return Result.Success();
    }

    public void ChangePassword(string newPasswordHash, DateTimeOffset utcNow)
    {
        PasswordHash = newPasswordHash;
        MustChangePassword = false;
        HasTemporaryPassword = false;
        TemporaryPasswordConsumed = false;
        RevokeAllRefreshTokens(utcNow);
    }

    public void RehashPassword(string newPasswordHash)
    {
        PasswordHash = newPasswordHash;
    }

    public void Activate()
    {
        IsActive = true;
    }

    public void Deactivate(DateTimeOffset utcNow)
    {
        IsActive = false;
        RevokeAllRefreshTokens(utcNow);
    }

    public void SoftDelete(Guid deletedBy, DateTimeOffset deletedAt)
    {
        IsDeleted = true;
        DeletedBy = deletedBy;
        DeletedAt = deletedAt;
        IsActive = false;
        RevokeAllRefreshTokens(deletedAt);
    }

    public void AddRefreshToken(RefreshToken refreshToken)
    {
        _refreshTokens.Add(refreshToken);
    }

    public void RemoveExpiredRefreshTokens(DateTimeOffset utcNow)
    {
        _refreshTokens.RemoveAll(t => t.IsExpired(utcNow));
    }

    public void RevokeAllRefreshTokens(DateTimeOffset utcNow)
    {
        foreach (var token in _refreshTokens.Where(t => !t.IsRevoked))
        {
            token.Revoke(utcNow);
        }
    }
}
