using System.Globalization;
using HQSCare.Application.Common.Interfaces;

namespace HQSCare.Api.IntegrationTests.Common;

public sealed class FakeSmtpEmailSender : ISmtpEmailSender
{
    public Task SendCampaignPublishedEmailAsync(string toEmail, string campaignName, DateOnly registrationDeadline, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (ShouldFail)
        {
            throw ExceptionToThrow ?? new InvalidOperationException("Simulated SMTP dispatch failure.");
        }
        return Task.CompletedTask;
    }

    private readonly object _lock = new();
    private readonly List<(string Email, string Code)> _sentEmails = [];

    public IReadOnlyList<(string Email, string Code)> SentEmails
    {
        get
        {
            lock (_lock)
            {
                return _sentEmails.ToList();
            }
        }
    }

    public bool ShouldFail { get; set; }
    public Exception? ExceptionToThrow { get; set; }
    public int SendCallCount { get; private set; }
    public Func<string, string, Task>? BeforeSendHook { get; set; }
    public Func<string, string, Task>? AfterSendHook { get; set; }

    public Task SendRecoveryEmailChangeEmailAsync(string toEmail, string code, CancellationToken ct = default)
        => SendPasswordResetEmailAsync(toEmail, code, ct);

    public Task SendEmailVerificationEmailAsync(string toEmail, string code, CancellationToken ct = default)
        => SendPasswordResetEmailAsync(toEmail, code, ct);

    // The link is recorded in the Code slot so tests can read it like the code-based mails.
    public Task SendAccessResetLinkEmailAsync(string toEmail, string link, CancellationToken ct = default)
        => SendPasswordResetEmailAsync(toEmail, link, ct);

    public async Task SendPasswordResetEmailAsync(string toEmail, string code, CancellationToken ct = default)
    {
        if (BeforeSendHook is not null)
        {
            await BeforeSendHook(toEmail, code);
        }

        lock (_lock)
        {
            SendCallCount++;

            if (ShouldFail)
            {
                throw ExceptionToThrow ?? new InvalidOperationException("Simulated SMTP dispatch failure.");
            }

            _sentEmails.Add((toEmail, code));
        }

        if (AfterSendHook is not null)
        {
            await AfterSendHook(toEmail, code);
        }
    }

    public async Task<(string Email, string Code)> WaitForEmailAsync(string email, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow.Add(timeout);
        while (DateTime.UtcNow < deadline)
        {
            lock (_lock)
            {
                var match = _sentEmails.LastOrDefault(e => string.Equals(e.Email, email, StringComparison.OrdinalIgnoreCase));
                if (match != default)
                {
                    return match;
                }
            }

            await Task.Delay(50);
        }

        throw new TimeoutException(string.Format(CultureInfo.InvariantCulture, "Timed out waiting for password reset email to '{0}'.", email));
    }

    public void Reset()
    {
        lock (_lock)
        {
            _sentEmails.Clear();
            ShouldFail = false;
            ExceptionToThrow = null;
            SendCallCount = 0;
            BeforeSendHook = null;
            AfterSendHook = null;
        }
    }
}
