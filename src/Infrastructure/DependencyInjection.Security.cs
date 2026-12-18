using HQSCare.Application.Common.Interfaces;
using HQSCare.Infrastructure.Authentication;
using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Security;
using HQSCare.Infrastructure.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace HQSCare.Infrastructure;

public static partial class DependencyInjection
{
    private static void AddRequestIdentity(IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, CurrentUser>();
        services.AddScoped<IClientIpProvider, ClientIpProvider>();
    }

    private static void AddAccountAuthentication(IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<IPasswordHasher, PasswordHasher>();
        services.AddSingleton<IDummyHashProvider, DummyHashProvider>();
        services.AddSingleton<IJwtTokenGenerator, JwtTokenGenerator>();
        services.AddJwtAuthentication(configuration);
    }

    private static void AddRedisAndAccountSecurity(IServiceCollection services, IConfiguration configuration, IHostEnvironment? environment)
    {
        services.AddSingleton<IConnectionMultiplexer>(sp =>
        {
            var config = sp.GetRequiredService<IConfiguration>();
            var redisConnectionString = config.GetConnectionString("Redis")
                ?? config["Redis:ConnectionString"];

            if (string.IsNullOrWhiteSpace(redisConnectionString))
            {
                throw new InvalidOperationException(
                    "Redis connection string is missing. Configure 'ConnectionStrings:Redis' or refer to 'docs/redis-setup.md'.");
            }

            var redisConfigOptions = ConfigurationOptions.Parse(redisConnectionString);
            redisConfigOptions.AbortOnConnectFail = true;
            redisConfigOptions.ConnectTimeout = 5000;
            var endpoints = string.Join(", ", redisConfigOptions.EndPoints);

            try
            {
                return ConnectionMultiplexer.Connect(redisConfigOptions);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException(
                    $"Failed to connect to Redis at '{endpoints}'. Ensure Redis is running or refer to 'docs/redis-setup.md'.", ex);
            }
        });

        services.Configure<RedisOptions>(options =>
        {
            configuration.GetSection(RedisOptions.SectionName).Bind(options);
            if (string.IsNullOrWhiteSpace(options.KeyPrefix))
            {
                var envName = environment?.EnvironmentName ?? "Development";
                options.KeyPrefix = $"hqscare:{envName}";
            }
        });

        services.Configure<SecurityOperationOptions>(configuration.GetSection(SecurityOperationOptions.SectionName));
        services.AddSingleton<IValidateOptions<SecurityOperationOptions>, SecurityOperationOptionsValidator>();
        services.AddOptions<SecurityOperationOptions>().ValidateOnStart();

        services.Configure<LockoutOptions>(configuration.GetSection(LockoutOptions.SectionName));
        services.AddSingleton<IValidateOptions<LockoutOptions>, LockoutOptionsValidator>();
        services.AddOptions<LockoutOptions>().ValidateOnStart();

        services.Configure<SmtpOptions>(configuration.GetSection(SmtpOptions.SectionName));
        services.AddSingleton<IValidateOptions<SmtpOptions>, SmtpOptionsValidator>();
        services.AddOptions<SmtpOptions>().ValidateOnStart();

        services.Configure<FrontendOptions>(configuration.GetSection(FrontendOptions.SectionName));
        services.AddSingleton<IValidateOptions<FrontendOptions>, FrontendOptionsValidator>();
        services.AddOptions<FrontendOptions>().ValidateOnStart();

        services.Configure<SeedAdminOptions>(configuration.GetSection(SeedAdminOptions.SectionName));

        services.AddScoped<ILoginAttemptService, RedisLoginAttemptService>();
        services.AddScoped<ITokenRevocationService, RedisTokenRevocationService>();
        services.AddScoped<IPasswordResetCodeService, RedisPasswordResetCodeService>();
        services.AddSingleton<RedisEmailCodeChallengeStore>();
        services.AddScoped<IRecoveryEmailChangeService, RedisRecoveryEmailChangeService>();
        services.AddScoped<IEmailVerificationService, RedisEmailVerificationService>();
        services.AddScoped<IPasswordChangeGateService, RedisPasswordChangeGateService>();
    }
}
