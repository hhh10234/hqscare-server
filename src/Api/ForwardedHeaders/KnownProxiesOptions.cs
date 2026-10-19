namespace HQSCare.Api.ForwardedHeaders;

public sealed class KnownProxiesOptions
{
    public const string SectionName = "ForwardedHeaders";
    public const string KnownProxiesSectionPath = $"{SectionName}:KnownProxies";

    public List<string> KnownProxies { get; set; } = [];
}
