using HQSCare.Application.Common.Interfaces;

namespace HQSCare.Application.UnitTests.Features.Users;

internal sealed class RecordingAccessResetTokens : IAccessResetTokenService
{
    public Dictionary<Guid, (string Hash, string Binding, bool Active)> Challenges { get; } = [];
    public List<string> Calls { get; } = [];

    public Task IssueAsync(Guid userId, string tokenHash, string binding, CancellationToken ct = default)
    {
        Calls.Add("issue");
        Challenges[userId] = (tokenHash, binding, false);
        return Task.CompletedTask;
    }

    public Task ActivateAsync(Guid userId, string tokenHash, CancellationToken ct = default)
    {
        Calls.Add("activate");
        if (Challenges.TryGetValue(userId, out var c) && c.Hash == tokenHash)
        {
            Challenges[userId] = c with { Active = true };
        }

        return Task.CompletedTask;
    }

    public Task DiscardAsync(Guid userId, string tokenHash, CancellationToken ct = default)
    {
        Calls.Add("discard");
        if (Challenges.TryGetValue(userId, out var c) && c.Hash == tokenHash)
        {
            Challenges.Remove(userId);
        }

        return Task.CompletedTask;
    }

    public Task<string?> FindActiveBindingAsync(Guid userId, string tokenHash, CancellationToken ct = default)
    {
        Calls.Add("find");
        return Task.FromResult(Challenges.TryGetValue(userId, out var c) && c.Active && c.Hash == tokenHash ? c.Binding : null);
    }

    public Task<bool> TryConsumeAsync(Guid userId, string tokenHash, CancellationToken ct = default)
    {
        Calls.Add("consume");
        if (Challenges.TryGetValue(userId, out var c) && c.Active && c.Hash == tokenHash)
        {
            Challenges.Remove(userId);
            return Task.FromResult(true);
        }

        return Task.FromResult(false);
    }
}

internal sealed class RecordingAccessResetMail : IAccessResetMail
{
    public bool Deliver { get; set; } = true;
    public List<(string Email, string Link)> Sent { get; } = [];

    public Task<bool> TrySendLinkAsync(string toEmail, string token, CancellationToken ct = default)
    {
        Sent.Add((toEmail, "https://app.test/auth/reset-access?token=" + token));
        return Task.FromResult(Deliver);
    }
}
