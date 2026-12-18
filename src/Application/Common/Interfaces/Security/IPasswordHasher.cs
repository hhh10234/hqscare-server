using HQSCare.Application.Common.Security;

namespace HQSCare.Application.Common.Interfaces;

public interface IPasswordHasher
{
    string HashPassword(string password);

    PasswordCheckResult VerifyHashedPassword(string hashedPassword, string providedPassword);
}
