namespace HQSCare.Application.Common.Interfaces;

public interface IPasswordChangeGateService
{
    Task SetMustChangePasswordAsync(Guid userId, CancellationToken ct = default);

    Task<bool> MustChangePasswordAsync(Guid userId, CancellationToken ct = default);

    Task ClearMustChangePasswordAsync(Guid userId, CancellationToken ct = default);
}
