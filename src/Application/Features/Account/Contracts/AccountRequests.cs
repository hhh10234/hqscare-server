namespace HQSCare.Application.Features.Account.Contracts;

public sealed record UpdateProfileRequest(
    string FullName,
    string? PhoneNumber,
    byte[]? RowVersion = null);

public sealed record RequestRecoveryEmailChangeRequest(string Email, byte[] RowVersion);

public sealed record ConfirmRecoveryEmailChangeRequest(string Email, string Code, byte[] RowVersion);

public sealed record RequestEmailVerificationRequest(byte[] RowVersion);

public sealed record ConfirmEmailVerificationRequest(string Code, byte[] RowVersion);

public sealed record ChangePasswordRequest(
    string CurrentPassword,
    string NewPassword);
