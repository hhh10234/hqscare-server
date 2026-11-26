using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using HQSCare.Api.Errors;
using HQSCare.Api.ForwardedHeaders;
using HQSCare.Api.Middlewares;
using HQSCare.Api.OpenApi;
using HQSCare.Api.RateLimiting;
using HQSCare.Api.Serialization;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Logging;
using HQSCare.Application.Common.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace HQSCare.Api;

public static class DependencyInjection
{
    public static IServiceCollection AddPresentation(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.Configure<RouteOptions>(options => options.LowercaseUrls = true);
        services.Configure<RequestLoggingOptions>(configuration.GetSection(RequestLoggingOptions.SectionName));
        services.Configure<TokenOptions>(configuration.GetSection(TokenOptions.SectionName));
        services.Configure<AutoMapperLicenseOptions>(configuration.GetSection(AutoMapperLicenseOptions.SectionName));

        services.Configure<KnownProxiesOptions>(configuration.GetSection(KnownProxiesOptions.SectionName));
        services.AddSingleton<IValidateOptions<KnownProxiesOptions>, KnownProxiesOptionsValidator>();
        services.AddOptions<KnownProxiesOptions>().ValidateOnStart();

        services.AddOptions<ForwardedHeadersOptions>()
            .Configure<IOptions<KnownProxiesOptions>>((options, knownProxiesOptions) =>
            {
                var proxies = knownProxiesOptions.Value.KnownProxies;
                if (proxies.Count > 0)
                {
                    options.ForwardedHeaders = Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedFor
                        | Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedProto;
                    options.KnownProxies.Clear();
                    options.KnownIPNetworks.Clear();
                    foreach (var proxy in proxies)
                    {
                        if (IPAddress.TryParse(proxy, out var ip))
                        {
                            options.KnownProxies.Add(ip);
                        }
                    }
                }
            });

        services.Configure<RateLimitingOptions>(configuration.GetSection(RateLimitingOptions.SectionName));
        services.AddSingleton<IValidateOptions<RateLimitingOptions>, RateLimitingOptionsValidator>();
        services.AddOptions<RateLimitingOptions>().ValidateOnStart();

        services.AddRateLimiter();
        services.AddOptions<RateLimiterOptions>()
            .Configure<IOptions<RateLimitingOptions>>((options, rateLimitingOptions) =>
            {
                var settings = rateLimitingOptions.Value;
                options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
                options.OnRejected = RateLimitRejectedHandler.HandleAsync;

                AddIpFixedWindowPolicy(options, RateLimitPolicyNames.AuthLogin, settings.Policies.Login.PermitLimit, settings.Policies.Login.WindowSeconds);
                AddIpFixedWindowPolicy(options, RateLimitPolicyNames.AuthRefreshToken, settings.Policies.RefreshToken.PermitLimit, settings.Policies.RefreshToken.WindowSeconds);
                AddIpFixedWindowPolicy(options, RateLimitPolicyNames.AuthPasswordResetRequest, settings.Policies.PasswordResetRequest.PermitLimit, settings.Policies.PasswordResetRequest.WindowSeconds);
                AddIpFixedWindowPolicy(options, RateLimitPolicyNames.AuthPasswordResetConfirm, settings.Policies.PasswordResetConfirm.PermitLimit, settings.Policies.PasswordResetConfirm.WindowSeconds);
                AddIpFixedWindowPolicy(options, RateLimitPolicyNames.RecoveryEmailRequest, settings.Policies.RecoveryEmailRequest.PermitLimit, settings.Policies.RecoveryEmailRequest.WindowSeconds);
                AddIpFixedWindowPolicy(options, RateLimitPolicyNames.RecoveryEmailConfirm, settings.Policies.RecoveryEmailConfirm.PermitLimit, settings.Policies.RecoveryEmailConfirm.WindowSeconds);
                AddIpFixedWindowPolicy(options, RateLimitPolicyNames.AccessResetConfirm, settings.Policies.AccessResetConfirm.PermitLimit, settings.Policies.AccessResetConfirm.WindowSeconds);
            });

        services.AddControllers(options =>
            {
                options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;
            })
            .AddJsonOptions(options => ConfigureJsonSerializerOptions(options.JsonSerializerOptions))
            .ConfigureApiBehaviorOptions(options =>
            {
                options.InvalidModelStateResponseFactory = InvalidModelStateResponseFactory.CreateResponse;
            });

        services.AddSingleton<IAuthorizationMiddlewareResultHandler, ProblemDetailsAuthorizationMiddlewareResultHandler>();
        services.AddSingleton<IZoneMapPayloadBudgetGuard, ZoneMapPayloadBudgetGuard>();

        services.AddOpenApi(options =>
        {
            options.AddDocumentTransformer<OpenApiSecuritySchemeTransformer>();
            options.AddDocumentTransformer<OpenApiContractDocumentTransformer>();
            options.AddDocumentTransformer<OpenApiErrorCatalogDocumentTransformer>();
            options.AddDocumentTransformer<OpenApiProfileSchemaTransformer>();
            options.AddOperationTransformer<OpenApiOperationSecurityTransformer>();
            options.AddOperationTransformer<OpenApiOperationIdTransformer>();
            options.AddOperationTransformer<OpenApiErrorMappingOperationTransformer>();
            options.AddDocumentTransformer((document, _, _) =>
            {
                if (document.Components?.Schemas != null)
                {
                    if (document.Components.Schemas.TryGetValue("CreateZoneRequest", out var zoneSchema) &&
                        zoneSchema is Microsoft.OpenApi.OpenApiSchema zoneReqSchema)
                    {
                        zoneReqSchema.Required?.Remove("zoneCode");
                    }

                    if (document.Components.Schemas.TryGetValue("UpdateVarietyLifecycleRequest", out var lifecycleSchema) &&
                        lifecycleSchema is Microsoft.OpenApi.OpenApiSchema lifecycleReqSchema)
                    {
                        lifecycleReqSchema.Required?.Remove("reason");
                    }
                }

                return Task.CompletedTask;
            });
        });

        services.ConfigureHttpJsonOptions(options => ConfigureJsonSerializerOptions(options.SerializerOptions));

        var allowedOrigins = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
            ?? ["http://localhost:4200"];

        services.AddCors(options =>
        {
            options.AddPolicy("FrontendPolicy", policy =>
            {
                policy.WithOrigins(allowedOrigins)
                    .AllowAnyHeader()
                    .AllowAnyMethod()
                    .AllowCredentials()
                    .WithExposedHeaders("Retry-After", "Location", "X-Task-RowVersion", "X-History-RowVersion");
            });
        });

        services.AddProblemDetails(options =>
        {
            options.CustomizeProblemDetails = context =>
            {
                ProblemDetailsDefaults.Apply(context.ProblemDetails, context.HttpContext);
            };
        });
        services.AddExceptionHandler<GlobalExceptionHandler>();

        return services;
    }

    private static void ConfigureJsonSerializerOptions(JsonSerializerOptions options)
    {
        options.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        options.Converters.Add(new JsonStringEnumConverter());
        options.NumberHandling = JsonNumberHandling.Strict;
    }

    private static void AddIpFixedWindowPolicy(
        RateLimiterOptions options,
        string policyName,
        int permitLimit,
        int windowSeconds)
    {
        options.AddPolicy(policyName, httpContext =>
            RateLimitPartition.GetFixedWindowLimiter(
                ClientIpFormatter.Format(httpContext.Connection.RemoteIpAddress),
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = permitLimit,
                    Window = TimeSpan.FromSeconds(windowSeconds),
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    QueueLimit = 0
                }));
    }
}
