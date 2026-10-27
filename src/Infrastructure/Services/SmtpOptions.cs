namespace HQSCare.Infrastructure.Services;

public sealed class SmtpOptions
{
    public const string SectionName = "Smtp";

    public string Host { get; set; } = "localhost";

    public int Port { get; set; } = 25;

    public bool EnableSsl { get; set; }

    public string SenderEmail { get; set; } = "no-reply@hqscare.com";

    public string SenderName { get; set; } = "HQSCare Support";

    public string? UserName { get; set; }

    public string? Password { get; set; }
}
