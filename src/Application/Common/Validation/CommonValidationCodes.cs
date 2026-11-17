using HQSCare.Domain.Common;

namespace HQSCare.Application.Common.Validation;

public static class CommonValidationCodes
{
    [ValidationCodeMetadata(
        Description = "Page is required.",
        Conditions = "The pagination object is null.",
        Distinctions = "Applied to query requests with a required pagination object.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PageRequired = "Common.Page.Required";

    [ValidationCodeMetadata(
        Description = "Page number must be greater than or equal to 1 and offset must not overflow.",
        Conditions = "Query parameter pageNumber is less than 1 or causes integer overflow when calculating offset.",
        Distinctions = "Applied to paginated query requests.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PageNumberOutOfRange = "Common.PageNumber.OutOfRange";

    [ValidationCodeMetadata(
        Description = "Page size must be between 1 and 100.",
        Conditions = "Query parameter pageSize is less than 1 or greater than 100.",
        Distinctions = "Applied to paginated query requests.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PageSizeOutOfRange = "Common.PageSize.OutOfRange";

    [ValidationCodeMetadata(
        Description = "Search term must not exceed 100 characters.",
        Conditions = "Query parameter searchTerm exceeds the maximum length of 100 characters.",
        Distinctions = "Applied to search query requests.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string SearchTermTooLong = "Common.SearchTerm.TooLong";
}
