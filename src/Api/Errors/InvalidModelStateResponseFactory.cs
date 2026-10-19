using HQSCare.Api.Extensions;
using HQSCare.Application.Common.Validation;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Errors;

public static class InvalidModelStateResponseFactory
{
    public static IActionResult CreateResponse(ActionContext context)
    {
        var entriesWithErrors = context.ModelState
            .Where(kvp => kvp.Value is not null && kvp.Value.Errors.Count > 0)
            .Select(kvp => (Key: kvp.Key, Entry: kvp.Value!))
            .ToList();

        var errorItems = new List<ValidationErrorItem>();

        foreach (var (key, entry) in entriesWithErrors)
        {
            foreach (var error in entry.Errors)
            {
                string field;
                string code;
                string message;

                if (key.StartsWith('$'))
                {
                    field = PropertyPathNormalizer.Normalize(key);
                    if (error.ErrorMessage.Contains("could not be converted", StringComparison.OrdinalIgnoreCase))
                    {
                        code = ApiErrorCodes.InvalidInputType;
                        message = "The value has an invalid type.";
                    }
                    else
                    {
                        code = ApiErrorCodes.InvalidJsonFormat;
                        message = error.ErrorMessage;
                    }
                }
                else if (!string.IsNullOrEmpty(entry.AttemptedValue))
                {
                    field = PropertyPathNormalizer.Normalize(key);
                    code = ApiErrorCodes.InvalidInputType;
                    message = "The value has an invalid type.";
                }
                else if (string.IsNullOrEmpty(key) || error.ErrorMessage.Contains("A non-empty request body is required", StringComparison.OrdinalIgnoreCase))
                {
                    field = string.Empty;
                    code = ApiErrorCodes.InvalidInput;
                    message = error.ErrorMessage;
                }
                else
                {
                    field = PropertyPathNormalizer.Normalize(key);
                    code = ApiErrorCodes.InvalidInput;
                    message = error.ErrorMessage;
                }

                errorItems.Add(new ValidationErrorItem(field, code, message));
            }
        }

        var validationError = ValidationError.FromItems(errorItems);

        return ResultExtensions.CreateProblemResult(validationError, context.HttpContext);
    }
}
