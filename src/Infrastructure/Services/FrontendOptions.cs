namespace HQSCare.Infrastructure.Services;

public sealed class FrontendOptions
{
    public const string SectionName = "Frontend";

    // Origin of the web app that serves /auth/reset-access; links sent by email are built from it.
    public string BaseUrl { get; set; } = string.Empty;
}
