using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace HQSCare.Infrastructure.Services;

internal sealed class PasswordHasher : IPasswordHasher
{
    private const int _iterationCount = 210_000;
    private readonly PasswordHasher<object> _hasher = new(new OptionsWrapper<PasswordHasherOptions>(new PasswordHasherOptions
    {
        CompatibilityMode = PasswordHasherCompatibilityMode.IdentityV3,
        IterationCount = _iterationCount
    }));
    private static readonly object _dummyUser = new();

    public string HashPassword(string password)
    {
        return _hasher.HashPassword(_dummyUser, password);
    }

    public PasswordCheckResult VerifyHashedPassword(string hashedPassword, string providedPassword)
    {
        var result = _hasher.VerifyHashedPassword(_dummyUser, hashedPassword, providedPassword);
        return result switch
        {
            PasswordVerificationResult.Success => PasswordCheckResult.Success,
            PasswordVerificationResult.SuccessRehashNeeded => PasswordCheckResult.SuccessRehashNeeded,
            _ => PasswordCheckResult.Failed
        };
    }
}
