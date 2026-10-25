using Microsoft.Extensions.Logging;

namespace HQSCare.Application.Common.Logging;

public static partial class SecurityLogMessages
{
    [LoggerMessage(
        EventId = 9001,
        EventName = "LoginFailed",
        Level = LogLevel.Warning,
        Message = "Login failed for identifier {MaskedIdentifier} from client IP {ClientIp}.")]
    public static partial void LoginFailed(ILogger logger, string maskedIdentifier, string clientIp);

    [LoggerMessage(
        EventId = 9002,
        EventName = "LoginLockedOut",
        Level = LogLevel.Warning,
        Message = "Account locked out for identifier {MaskedIdentifier} until {LockoutEnd} from client IP {ClientIp}.")]
    public static partial void LoginLockedOut(ILogger logger, string maskedIdentifier, DateTimeOffset lockoutEnd, string clientIp);

    [LoggerMessage(
        EventId = 9003,
        EventName = "LoginRejectedLockedOut",
        Level = LogLevel.Warning,
        Message = "Login rejected for locked out identifier {MaskedIdentifier} from client IP {ClientIp}.")]
    public static partial void LoginRejectedLockedOut(ILogger logger, string maskedIdentifier, string clientIp);

    [LoggerMessage(
        EventId = 9004,
        EventName = "LoginRejectedInactive",
        Level = LogLevel.Warning,
        Message = "Login rejected for inactive user {UserId} from client IP {ClientIp}.")]
    public static partial void LoginRejectedInactive(ILogger logger, Guid userId, string clientIp);

    [LoggerMessage(
        EventId = 9005,
        EventName = "LoginSucceeded",
        Level = LogLevel.Information,
        Message = "User {UserId} logged in successfully from client IP {ClientIp}.")]
    public static partial void LoginSucceeded(ILogger logger, Guid userId, string clientIp);

    [LoggerMessage(
        EventId = 9006,
        EventName = "RefreshTokenReused",
        Level = LogLevel.Warning,
        Message = "Revoked refresh token reused for user {UserId} from client IP {ClientIp}.")]
    public static partial void RefreshTokenReused(ILogger logger, Guid userId, string clientIp);

    [LoggerMessage(
        EventId = 9007,
        EventName = "UserRegistered",
        Level = LogLevel.Information,
        Message = "User {UserId} registered successfully from client IP {ClientIp}.")]
    public static partial void UserRegistered(ILogger logger, Guid userId, string clientIp);

    [LoggerMessage(
        EventId = 9008,
        EventName = "PasswordChanged",
        Level = LogLevel.Information,
        Message = "Password changed for user {UserId} from client IP {ClientIp}.")]
    public static partial void PasswordChanged(ILogger logger, Guid userId, string clientIp);

    [LoggerMessage(
        EventId = 9009,
        EventName = "PasswordChangeRejected",
        Level = LogLevel.Warning,
        Message = "Password change rejected for user {UserId} from client IP {ClientIp}.")]
    public static partial void PasswordChangeRejected(ILogger logger, Guid userId, string clientIp);

    [LoggerMessage(
        EventId = 9010,
        EventName = "UserStatusChanged",
        Level = LogLevel.Information,
        Message = "User {TargetUserId} status changed to active={IsActive} by actor {ActorId} from client IP {ClientIp}.")]
    public static partial void UserStatusChanged(ILogger logger, Guid actorId, Guid targetUserId, bool isActive, string clientIp);

    [LoggerMessage(
        EventId = 9011,
        EventName = "UserDeleted",
        Level = LogLevel.Information,
        Message = "User {TargetUserId} deleted by actor {ActorId} from client IP {ClientIp}.")]
    public static partial void UserDeleted(ILogger logger, Guid actorId, Guid targetUserId, string clientIp);

    [LoggerMessage(
        EventId = 9012,
        EventName = "AccessDenied",
        Level = LogLevel.Warning,
        Message = "Access denied for user {UserId} on path {Path} from client IP {ClientIp}.")]
    public static partial void AccessDenied(ILogger logger, Guid userId, string path, string clientIp);

    [LoggerMessage(
        EventId = 9013,
        EventName = "RateLimitRejected",
        Level = LogLevel.Warning,
        Message = "Rate limit rejected for policy {Policy} on path {Path} from client IP {ClientIp}.")]
    public static partial void RateLimitRejected(ILogger logger, string policy, string path, string clientIp);
}
