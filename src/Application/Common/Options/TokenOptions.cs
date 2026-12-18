namespace HQSCare.Application.Common.Options;

public sealed class TokenOptions
{
    public const string SectionName = "Auth:Tokens";

    public int AccessTokenMinutes { get; set; } = 15;

    public int RefreshTokenDays { get; set; } = 7;
}
