using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Users.Contracts;

namespace HQSCare.Application.Features.Users;

public interface IUserQueries
{
    Task<UserProfileResponse?> GetProfileAsync(Guid userId, CancellationToken ct = default);

    Task<UserResponse?> GetByIdAsync(Guid id, CancellationToken ct = default);

    Task<PaginatedList<UserResponse>> GetPagedListAsync(
        int pageNumber,
        int pageSize,
        string? searchTerm = null,
        CancellationToken ct = default);

    Task<OrchardOwnerResponse?> GetOrchardOwnerByIdAsync(Guid id, CancellationToken ct = default);

    Task<PaginatedList<OrchardOwnerResponse>> GetOrchardOwnersPagedAsync(
        int pageNumber,
        int pageSize,
        bool availableOnly = false,
        CancellationToken ct = default);
}
