using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface IUserRepository
{
    Task<User?> GetByIdAsync(Guid id, CancellationToken ct = default);

    Task<User?> GetByIdAsync(Guid id, byte[]? originalRowVersion, CancellationToken ct = default)
        => GetByIdAsync(id, ct);

    Task<User?> GetByUsernameAsync(string username, CancellationToken ct = default);

    Task<User?> GetByEmailAsync(string email, CancellationToken ct = default);

    Task<User?> GetByRefreshTokenHashAsync(string tokenHash, CancellationToken ct = default);

    Task<bool> ExistsByUsernameAsync(string username, CancellationToken ct = default);

    Task<bool> ExistsByEmailAsync(string email, CancellationToken ct = default);

    Task<bool> ExistsByEmailAsync(string email, Guid? excludeUserId, CancellationToken ct = default);

    Task<bool> ExistsByPhoneNumberAsync(string phoneNumber, Guid? excludeUserId = null, CancellationToken ct = default);

    Task AddAsync(User user, CancellationToken ct = default);

    Task<IReadOnlyList<Guid>> GetActiveCooperativeRepresentativeIdsAsync(CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<Guid>>([]);
}
