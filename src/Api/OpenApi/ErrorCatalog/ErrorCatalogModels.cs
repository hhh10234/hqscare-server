using HQSCare.Domain.Common;

namespace HQSCare.Api.OpenApi;

public sealed class ErrorCatalogCodeEntry
{
    public string Code { get; set; } = string.Empty;
    public string Layer { get; set; } = string.Empty;
    public int DefaultHttpStatus { get; set; }
    public string DefaultLocation { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Conditions { get; set; } = string.Empty;
    public string Distinctions { get; set; } = string.Empty;
}

public sealed class ErrorCatalogProfileEntry
{
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public int? HttpStatus { get; set; }
    public List<ErrorCatalogProfileCodeRef> Codes { get; set; } = [];
}

public sealed class ErrorCatalogProfileCodeRef
{
    public string Code { get; set; } = string.Empty;
    public string Location { get; set; } = string.Empty;
    public int? DefaultHttpStatus { get; set; }
}

public sealed class OperationErrorCodeItem
{
    public string Code { get; set; } = string.Empty;
    public string Location { get; set; } = string.Empty;
    public string Source { get; set; } = "profile";
    public string Conditions { get; set; } = string.Empty;
}

public sealed class OperationMappingDefinition(Type controllerType, string actionMethodName, string expectedOperationId)
{
    public Type ControllerType { get; } = controllerType;
    public string ActionMethodName { get; } = actionMethodName;
    public string ExpectedOperationId { get; } = expectedOperationId;

    public List<string> AppliedProfiles { get; } = [];
    public List<OperationExplicitError> ExplicitErrors { get; } = [];

    public void ApplyProfile(string profileName)
    {
        if (!AppliedProfiles.Contains(profileName))
        {
            AppliedProfiles.Add(profileName);
        }
    }

    public void AddOperationError(int statusCode, string code, ErrorPayloadLocation location, string conditions)
    {
        ExplicitErrors.Add(new OperationExplicitError(statusCode, code, location, conditions));
    }

    public void AddOperationErrors(int statusCode, ErrorPayloadLocation location, params string[] codes)
    {
        foreach (var code in codes)
        {
            ExplicitErrors.Add(new OperationExplicitError(statusCode, code, location, string.Empty));
        }
    }
}

public sealed record OperationExplicitError(int StatusCode, string Code, ErrorPayloadLocation Location, string Conditions);
