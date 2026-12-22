namespace HQSCare.Application.Common.Options;

public sealed class AutoMapperLicenseOptions
{
    public const string SectionName = "AutoMapper";

    // Missing key is allowed: AutoMapper only logs a license warning (ADR-002)
    public string? LicenseKey { get; set; }
}
