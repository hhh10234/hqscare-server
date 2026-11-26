using System.IdentityModel.Tokens.Jwt;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace HQSCare.Infrastructure.Authentication;

/// <summary>
/// Registers the three segregated Worker Portal JWT bearer authentication schemes
/// (WorkerJoin, WorkerRecovery, WorkerTask) and their matching authorization policies.
/// </summary>
internal static class WorkerPortalAuthenticationExtensions
{
    public static IServiceCollection AddWorkerPortalAuthentication(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddOptions<WorkerJwtOptions>()
            .Bind(configuration.GetSection(WorkerJwtOptions.SectionName))
            .ValidateOnStart();

        services.AddSingleton<IValidateOptions<WorkerJwtOptions>, WorkerJwtOptionsValidator>();

        var authBuilder = services.AddAuthentication();
        AddWorkerScheme(services, authBuilder, WorkerPortalSchemes.WorkerJoin, static o => o.WorkerJoin);
        AddWorkerScheme(services, authBuilder, WorkerPortalSchemes.WorkerRecovery, static o => o.WorkerRecovery);
        AddWorkerScheme(services, authBuilder, WorkerPortalSchemes.WorkerTask, static o => o.WorkerTask);

        services.AddAuthorizationBuilder()
            .AddPolicy(WorkerPortalSchemes.PolicyRequireWorkerJoin, policy =>
                policy.RequireAuthenticatedUser()
                    .RequireClaim("purpose", WorkerPortalSchemes.WorkerJoin))
            .AddPolicy(WorkerPortalSchemes.PolicyRequireWorkerRecovery, policy =>
                policy.RequireAuthenticatedUser()
                    .RequireClaim("purpose", WorkerPortalSchemes.WorkerRecovery))
            .AddPolicy(WorkerPortalSchemes.PolicyRequireWorkerTask, policy =>
                policy.RequireAuthenticatedUser()
                    .RequireClaim("purpose", WorkerPortalSchemes.WorkerTask));

        return services;
    }

    private static void AddWorkerScheme(
        IServiceCollection services,
        Microsoft.AspNetCore.Authentication.AuthenticationBuilder authBuilder,
        string schemeName,
        Func<WorkerJwtOptions, WorkerJwtSchemeOptions> schemeSelector)
    {
        authBuilder.AddJwtBearer(schemeName, static _ => { });

        services.AddOptions<JwtBearerOptions>(schemeName)
            .Configure<IOptionsMonitor<WorkerJwtOptions>, TimeProvider>((jwtOptions, workerJwtMonitor, timeProvider) =>
            {
                jwtOptions.MapInboundClaims = false;
                jwtOptions.SaveToken = false;

                var initial = workerJwtMonitor.CurrentValue;
                var initialScheme = schemeSelector(initial);

                jwtOptions.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = initial.Issuer,
                    ValidateAudience = true,
                    ValidAudience = initialScheme.Audience,
                    ValidateIssuerSigningKey = true,
                    RequireSignedTokens = true,
                    RequireExpirationTime = true,
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.Zero,
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    IssuerValidator = (issuer, _, _) =>
                    {
                        var expectedIssuer = workerJwtMonitor.CurrentValue.Issuer;
                        if (string.IsNullOrWhiteSpace(expectedIssuer)
                            || !string.Equals(issuer, expectedIssuer, StringComparison.Ordinal))
                        {
                            throw new SecurityTokenInvalidIssuerException("Invalid worker token issuer.");
                        }

                        return issuer;
                    },
                    AudienceValidator = (audiences, _, _) =>
                    {
                        var expectedAudience = schemeSelector(workerJwtMonitor.CurrentValue).Audience;
                        return !string.IsNullOrWhiteSpace(expectedAudience)
                            && audiences.Any(a => string.Equals(a, expectedAudience, StringComparison.Ordinal));
                    },
                    LifetimeValidator = (notBefore, expires, _, _) =>
                    {
                        if (!expires.HasValue)
                        {
                            return false;
                        }

                        var now = timeProvider.GetUtcNow().UtcDateTime;
                        return now < expires.Value && (!notBefore.HasValue || notBefore.Value <= now);
                    },
                    IssuerSigningKeyResolver = (_, _, kid, _) =>
                    {
                        if (string.IsNullOrWhiteSpace(kid))
                        {
                            return [];
                        }

                        var current = workerJwtMonitor.CurrentValue;
                        if (current.EmergencyRejectedKids.Contains(kid, StringComparer.Ordinal))
                        {
                            return [];
                        }

                        var schemeOptions = schemeSelector(current);
                        var entry = schemeOptions.Keys.FirstOrDefault(k => string.Equals(k.Kid, kid, StringComparison.Ordinal));
                        if (entry is null)
                        {
                            return [];
                        }

                        if (entry.RetireAtUtc.HasValue && timeProvider.GetUtcNow() >= entry.RetireAtUtc.Value)
                        {
                            return [];
                        }

                        try
                        {
                            var keyBytes = Convert.FromBase64String(entry.Key);
                            if (keyBytes.Length < 32)
                            {
                                return [];
                            }

                            return [new SymmetricSecurityKey(keyBytes) { KeyId = entry.Kid }];
                        }
                        catch (FormatException)
                        {
                            return [];
                        }
                    },
                };

                jwtOptions.Events = new JwtBearerEvents
                {
                    OnTokenValidated = context =>
                    {
                        var alg = context.SecurityToken switch
                        {
                            JwtSecurityToken jwt => jwt.Header.Alg,
                            JsonWebToken jsonWebToken => jsonWebToken.Alg,
                            _ => null,
                        };

                        if (!string.Equals(alg, SecurityAlgorithms.HmacSha256, StringComparison.Ordinal))
                        {
                            context.Fail("Invalid worker token algorithm.");
                            return Task.CompletedTask;
                        }

                        var purpose = context.Principal?.FindFirst("purpose")?.Value;
                        if (!string.Equals(purpose, schemeName, StringComparison.Ordinal))
                        {
                            context.Fail("Invalid worker token purpose.");
                        }

                        return Task.CompletedTask;
                    },
                };
            });
    }
}
