using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Users.DTOs;

namespace HQSCare.Application.Features.Users;

public interface IUserQueries
{
    Task<UserProfileDto?> GetProfileAsync(Guid userId, CancellationToken ct = default);

    Task<UserDto?> GetByIdAsync(Guid id, CancellationToken ct = default);

    Task<PaginatedList<UserDto>> GetPagedListAsync(
        int pageNumber,
        int pageSize,
        string? searchTerm = null,
        CancellationToken ct = default);
}
