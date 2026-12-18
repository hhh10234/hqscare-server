using System.Reflection;
using HQSCare.Api.Errors;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;

namespace HQSCare.Api.OpenApi;

public static class OpenApiErrorCatalogDiscovery
{
    public static Dictionary<string, ErrorCatalogCodeEntry> DiscoverAllCodes()
    {
        var dict = new Dictionary<string, ErrorCatalogCodeEntry>(StringComparer.Ordinal);

        // 1. Domain
        var domainAssembly = typeof(HQSCare.Domain.AssemblyMarker).Assembly;
        var domainTypes = domainAssembly.GetTypes()
            .Where(t => t.IsClass && t.Name.EndsWith("Errors", StringComparison.Ordinal));

        foreach (var type in domainTypes)
        {
            foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Static).Where(f => f.FieldType == typeof(Error)))
            {
                if (field.GetValue(null) is Error err && err != Error.None)
                {
                    var attr = field.GetCustomAttribute<ErrorMetadataAttribute>();
                    dict[err.Code] = new ErrorCatalogCodeEntry
                    {
                        Code = err.Code,
                        Layer = "Domain",
                        DefaultHttpStatus = attr?.DefaultHttpStatus != 0 ? attr!.DefaultHttpStatus : (err.Type switch
                        {
                            ErrorType.NotFound => 404,
                            ErrorType.Conflict => 409,
                            ErrorType.Unauthorized => 401,
                            ErrorType.Forbidden => 403,
                            ErrorType.Validation => 400,
                            ErrorType.Unavailable => 503,
                            _ => 500
                        }),
                        DefaultLocation = FormatLocation(attr?.Location ?? ErrorPayloadLocation.ErrorCode),
                        Description = attr?.Description ?? err.Description,
                        Conditions = attr?.Conditions ?? string.Empty,
                        Distinctions = attr?.Distinctions ?? string.Empty
                    };
                }
            }

            foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.Static).Where(m => m.ReturnType == typeof(Error) && !m.IsSpecialName))
            {
                var attr = method.GetCustomAttribute<ErrorMetadataAttribute>();
                if (attr?.Code != null)
                {
                    dict[attr.Code] = new ErrorCatalogCodeEntry
                    {
                        Code = attr.Code,
                        Layer = "Domain",
                        DefaultHttpStatus = attr.DefaultHttpStatus != 0 ? attr.DefaultHttpStatus : 400,
                        DefaultLocation = FormatLocation(attr.Location),
                        Description = attr.Description,
                        Conditions = attr.Conditions,
                        Distinctions = attr.Distinctions
                    };
                }
            }
        }

        // 2. Application
        var appAssembly = typeof(HQSCare.Application.AssemblyMarker).Assembly;
        var appTypes = appAssembly.GetTypes()
            .Where(t => t.IsClass && (t.Name.EndsWith("ValidationCodes", StringComparison.Ordinal) || t.Name.EndsWith("ErrorCodes", StringComparison.Ordinal)));

        foreach (var type in appTypes)
        {
            foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy).Where(f => f.IsLiteral && !f.IsInitOnly && f.FieldType == typeof(string)))
            {
                if (field.GetRawConstantValue() is string code)
                {
                    var attr = field.GetCustomAttribute<ValidationCodeMetadataAttribute>();
                    dict[code] = new ErrorCatalogCodeEntry
                    {
                        Code = code,
                        Layer = "Application",
                        DefaultHttpStatus = attr?.DefaultHttpStatus ?? 400,
                        DefaultLocation = FormatLocation(attr?.Location ?? ErrorPayloadLocation.ValidationErrorItem),
                        Description = attr?.Description ?? string.Empty,
                        Conditions = attr?.Conditions ?? string.Empty,
                        Distinctions = attr?.Distinctions ?? string.Empty
                    };
                }
            }
        }

        // 3. Api
        var apiAssembly = typeof(HQSCare.Api.AssemblyMarker).Assembly;
        var apiTypes = apiAssembly.GetTypes()
            .Where(t => t.IsClass && t.Name.EndsWith("ErrorCodes", StringComparison.Ordinal));

        foreach (var type in apiTypes)
        {
            foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy).Where(f => f.IsLiteral && !f.IsInitOnly && f.FieldType == typeof(string)))
            {
                if (field.GetRawConstantValue() is string code)
                {
                    var attr = field.GetCustomAttribute<ApiErrorMetadataAttribute>();
                    dict[code] = new ErrorCatalogCodeEntry
                    {
                        Code = code,
                        Layer = "Api",
                        DefaultHttpStatus = attr?.DefaultHttpStatus ?? 400,
                        DefaultLocation = FormatLocation(attr?.Location ?? ErrorPayloadLocation.ErrorCode),
                        Description = attr?.Description ?? string.Empty,
                        Conditions = attr?.Conditions ?? string.Empty,
                        Distinctions = attr?.Distinctions ?? string.Empty
                    };
                }
            }
        }

        return dict;
    }

    public static string FormatLocation(ErrorPayloadLocation location) => location switch
    {
        ErrorPayloadLocation.ErrorCode => "errorCode",
        ErrorPayloadLocation.ValidationErrorItem => "validationErrorItem",
        ErrorPayloadLocation.Both => "both",
        _ => "errorCode"
    };
}
