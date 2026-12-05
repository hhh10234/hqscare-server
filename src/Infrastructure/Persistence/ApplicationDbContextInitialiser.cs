using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Logging;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
#if !NAME_KEY_DROP
using HQSCare.Infrastructure.Services;
#endif
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HQSCare.Infrastructure.Persistence;

public sealed class ApplicationDbContextInitialiser(
    ApplicationDbContext context,
    IPasswordHasher passwordHasher,
    IOptions<SeedAdminOptions> seedAdminOptions,
    ILogger<ApplicationDbContextInitialiser> logger)
{
    public async Task InitialiseAsync(CancellationToken cancellationToken = default)
    {
#if !NAME_KEY_DROP
        await NameKeyBridgeStartup.VerifyBeforeMigrateAsync(context, cancellationToken);
#endif
        try
        {
            if (context.Database.IsSqlServer())
            {
                await context.Database.MigrateAsync(cancellationToken);
            }
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException("An error occurred while applying database migrations.", ex);
        }

#if !NAME_KEY_DROP
        await NameKeyBridgeStartup.VerifyAfterMigrateAsync(context, cancellationToken);
#endif
        await SeedAsync(cancellationToken);
    }

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        var options = seedAdminOptions.Value;
        var email = options.Email;
        var password = options.Password;

        if (!string.IsNullOrWhiteSpace(password) && !PasswordValidationExtensions.ValidatePassword(password, out var errors))
        {
            throw new InvalidOperationException(
                $"SeedAdmin:Password does not meet registration password policy: {string.Join("; ", errors)}");
        }

        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            logger.LogWarning("Admin seed skipped: SeedAdmin:Email or SeedAdmin:Password is not configured.");
            return;
        }

        try
        {
            var hasAdmin = await context.Users.AnyAsync(u => u.Role == Roles.CooperativeRepresentative, cancellationToken);
            if (!hasAdmin)
            {
                var username = !string.IsNullOrWhiteSpace(options.Username) ? options.Username : "admin";
                var passwordHash = passwordHasher.HashPassword(password);
                var admin = User.Create(
                    username,
                    email,
                    passwordHash,
                    "HQSCare Administrator",
                    null,
                    Roles.CooperativeRepresentative);

                await context.Users.AddAsync(admin, cancellationToken);
                await context.SaveChangesAsync(cancellationToken);

                if (logger.IsEnabled(LogLevel.Information))
                {
                    logger.LogInformation("Default Admin account seeded successfully: {MaskedEmail}", EmailMasker.Mask(email));
                }
            }
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException("An error occurred while seeding the database.", ex);
        }
    }
}
