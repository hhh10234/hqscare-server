using AutoMapper;
using AutoMapper.QueryableExtensions;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Users;
using HQSCare.Application.Features.Users.Contracts;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class UserRepository(
    ApplicationDbContext context,
    IMapper mapper,
    ILoginAttemptService loginAttemptService)
    : IUserRepository, IUserQueries, IPasswordChangeRequirementQueries
{
    // Write-side (IUserRepository)
    public async Task<User?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.Users
            .Include(u => u.RefreshTokens)
            .FirstOrDefaultAsync(u => u.Id == id, ct);
    }

    public async Task<User?> GetByIdAsync(Guid id, byte[]? originalRowVersion, CancellationToken ct = default)
    {
        var user = await context.Users
            .Include(u => u.RefreshTokens)
            .FirstOrDefaultAsync(u => u.Id == id, ct);

        if (user is not null && originalRowVersion is not null && originalRowVersion.Length > 0)
        {
            context.Entry(user).Property(x => x.RowVersion).OriginalValue = originalRowVersion;
        }

        return user;
    }

    public async Task<User?> GetByUsernameAsync(string username, CancellationToken ct = default)
    {
        return await context.Users
            .Include(u => u.RefreshTokens)
            .FirstOrDefaultAsync(u => u.Username == username, ct);
    }

    public async Task<User?> GetByEmailAsync(string email, CancellationToken ct = default)
    {
        return await context.Users
            .Include(u => u.RefreshTokens)
            .FirstOrDefaultAsync(u => u.Email == email, ct);
    }

    public async Task<User?> GetByRefreshTokenHashAsync(string tokenHash, CancellationToken ct = default)
    {
        return await context.Users
            .Include(u => u.RefreshTokens)
            .FirstOrDefaultAsync(u => u.RefreshTokens.Any(rt => rt.TokenHash == tokenHash), ct);
    }

    public async Task<bool> ExistsByUsernameAsync(string username, CancellationToken ct = default)
    {
        return await context.Users.AnyAsync(u => u.Username == username, ct);
    }

    public async Task<bool> ExistsByEmailAsync(string email, CancellationToken ct = default)
    {
        return await context.Users.AnyAsync(u => u.Email == email, ct);
    }

    public async Task<bool> ExistsByEmailAsync(string email, Guid? excludeUserId, CancellationToken ct = default)
    {
        var normalizedEmail = User.NormalizeEmail(email);
        var query = context.Users.Where(u => !u.IsDeleted && u.Email == normalizedEmail);
        if (excludeUserId.HasValue)
        {
            query = query.Where(u => u.Id != excludeUserId.Value);
        }

        return await query.AnyAsync(ct);
    }

    public async Task<bool> ExistsByPhoneNumberAsync(string phoneNumber, Guid? excludeUserId = null, CancellationToken ct = default)
    {
        var trimmedPhone = phoneNumber.Trim();
        var query = context.Users.Where(u => !u.IsDeleted && u.PhoneNumber != null && u.PhoneNumber == trimmedPhone);
        if (excludeUserId.HasValue)
        {
            query = query.Where(u => u.Id != excludeUserId.Value);
        }

        return await query.AnyAsync(ct);
    }

    public async Task AddAsync(User user, CancellationToken ct = default)
    {
        await context.Users.AddAsync(user, ct);
    }

    public async Task<IReadOnlyList<Guid>> GetActiveCooperativeRepresentativeIdsAsync(CancellationToken ct = default)
    {
        return await context.Users
            .AsNoTracking()
            .Where(u => !u.IsDeleted && u.IsActive && u.Role == Roles.CooperativeRepresentative)
            .Select(u => u.Id)
            .ToListAsync(ct);
    }

    public async Task<bool?> GetRequirementAsync(Guid userId, CancellationToken ct = default)
    {
        return await context.Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => (bool?)u.MustChangePassword)
            .FirstOrDefaultAsync(ct);
    }

    // Read-side (IUserQueries)
    public async Task<UserProfileResponse?> GetProfileAsync(Guid userId, CancellationToken ct = default)
    {
        var legacyId = await LegacyOwnerOrchard.ResolveIdAsync(context, userId, ct);
        return await (from u in context.Users.AsNoTracking()
                      where u.Id == userId
                      let orchardCount = context.MemberOrchards.Count(o => o.OwnerId == u.Id)
                      select new UserProfileResponse(
                          u.Id,
                          u.Username,
                          u.Email,
                          u.FullName,
                          u.PhoneNumber,
                          u.Role,
                          u.RowVersion,
                          false,
                          context.MemberOrchards.Where(o => o.OwnerId == u.Id && o.Id == legacyId).Select(o => (Guid?)o.Id).FirstOrDefault(),
                          context.MemberOrchards.Where(o => o.OwnerId == u.Id && o.Id == legacyId).Select(o => o.OrchardName).FirstOrDefault(),
                          context.MemberOrchards.Where(o => o.OwnerId == u.Id && o.Id == legacyId).Select(o => o.Address).FirstOrDefault(),
                          u.EmailVerifiedAt != null,
                          orchardCount))
            .FirstOrDefaultAsync(ct);
    }

    async Task<UserResponse?> IUserQueries.GetByIdAsync(Guid id, CancellationToken ct)
    {
        return await context.Users
            .AsNoTracking()
            .Where(u => u.Id == id)
            .ProjectTo<UserResponse>(mapper.ConfigurationProvider)
            .FirstOrDefaultAsync(ct);
    }

    public async Task<PaginatedList<UserResponse>> GetPagedListAsync(
        int pageNumber,
        int pageSize,
        string? searchTerm = null,
        CancellationToken ct = default)
    {
        if (pageNumber < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(pageNumber), "Page number must be at least 1.");
        }

        if (pageSize < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(pageSize), "Page size must be at least 1.");
        }

        var offsetLong = checked(((long)pageNumber - 1) * pageSize);

        if (offsetLong > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(pageNumber), "Page offset exceeds maximum supported value.");
        }

        var offset = (int)offsetLong;

        var query = context.Users.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            var term = searchTerm.Trim();
            query = query.Where(u => u.Email.Contains(term) || u.FullName.Contains(term));
        }

        var totalCount = await query.CountAsync(ct);

        var items = await query
            .OrderByDescending(u => u.CreatedAt)
            .ThenBy(u => u.Id)
            .Skip(offset)
            .Take(pageSize)
            .ProjectTo<UserResponse>(mapper.ConfigurationProvider)
            .ToListAsync(ct);

        return new PaginatedList<UserResponse>(items, totalCount, pageNumber, pageSize);
    }

    public async Task<OrchardOwnerResponse?> GetOrchardOwnerByIdAsync(Guid id, CancellationToken ct = default)
    {
        var raw = await (from u in context.Users.AsNoTracking()
                         where u.Id == id && u.Role == Roles.OrchardOwner && !u.IsDeleted
                         let orchardCount = context.MemberOrchards.Count(o => o.OwnerId == u.Id)
                         select new
                         {
                             u.Id,
                             u.Username,
                             u.Email,
                             u.FullName,
                             u.PhoneNumber,
                             u.Role,
                             u.IsActive,
                             u.CreatedAt,
                             u.RowVersion,
                             EmailVerified = u.EmailVerifiedAt != null,
                             OrchardCount = orchardCount,
                             OrchardId = orchardCount == 1 ? context.MemberOrchards.Where(o => o.OwnerId == u.Id).Select(o => (Guid?)o.Id).FirstOrDefault() : null,
                             OrchardName = orchardCount == 1 ? context.MemberOrchards.Where(o => o.OwnerId == u.Id).Select(o => o.OrchardName).FirstOrDefault() : null,
                             OrchardAddress = orchardCount == 1 ? context.MemberOrchards.Where(o => o.OwnerId == u.Id).Select(o => o.Address).FirstOrDefault() : null
                         })
                         .FirstOrDefaultAsync(ct);

        if (raw is null)
        {
            return null;
        }

        string effectiveStatus;
        if (!raw.IsActive)
        {
            effectiveStatus = "Inactive";
        }
        else
        {
            var isLocked = await loginAttemptService.IsLockedOutAsync(raw.Username, ct);
            effectiveStatus = isLocked ? "Locked" : "Active";
        }

        return new OrchardOwnerResponse(
            raw.Id,
            raw.Username,
            raw.Email,
            raw.FullName,
            raw.PhoneNumber ?? string.Empty,
            raw.Role,
            raw.IsActive,
            raw.CreatedAt,
            Convert.ToBase64String(raw.RowVersion),
            raw.OrchardId,
            raw.OrchardName,
            raw.OrchardAddress,
            effectiveStatus,
            raw.EmailVerified,
            raw.OrchardCount);
    }

    public async Task<PaginatedList<OrchardOwnerResponse>> GetOrchardOwnersPagedAsync(
        int pageNumber,
        int pageSize,
        bool availableOnly = false,
        CancellationToken ct = default)
    {
        if (pageNumber < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(pageNumber), "Page number must be at least 1.");
        }

        if (pageSize < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(pageSize), "Page size must be at least 1.");
        }

        var offsetLong = checked(((long)pageNumber - 1) * pageSize);
        if (offsetLong > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(pageNumber), "Page offset exceeds maximum supported value.");
        }

        var offset = (int)offsetLong;

        var baseQuery = from u in context.Users.AsNoTracking()
                        where u.Role == Roles.OrchardOwner && !u.IsDeleted
                        select u;

        if (availableOnly)
        {
            baseQuery = baseQuery.Where(u => u.IsActive);
        }

        var totalCount = await baseQuery.CountAsync(ct);

        var rawList = await (from u in baseQuery
                             let orchardCount = context.MemberOrchards.Count(o => o.OwnerId == u.Id)
                             orderby u.CreatedAt descending, u.Id
                             select new
                             {
                                 u.Id,
                                 u.Username,
                                 u.Email,
                                 u.FullName,
                                 u.PhoneNumber,
                                 u.Role,
                                 u.IsActive,
                                 u.CreatedAt,
                                 u.RowVersion,
                                 EmailVerified = u.EmailVerifiedAt != null,
                                 OrchardCount = orchardCount,
                                 OrchardId = orchardCount == 1 ? context.MemberOrchards.Where(o => o.OwnerId == u.Id).Select(o => (Guid?)o.Id).FirstOrDefault() : null,
                                 OrchardName = orchardCount == 1 ? context.MemberOrchards.Where(o => o.OwnerId == u.Id).Select(o => o.OrchardName).FirstOrDefault() : null,
                                 OrchardAddress = orchardCount == 1 ? context.MemberOrchards.Where(o => o.OwnerId == u.Id).Select(o => o.Address).FirstOrDefault() : null
                             })
                             .Skip(offset)
                             .Take(pageSize)
                             .ToListAsync(ct);

        var dtos = new List<OrchardOwnerResponse>(rawList.Count);
        foreach (var raw in rawList)
        {
            string effectiveStatus;
            if (!raw.IsActive)
            {
                effectiveStatus = "Inactive";
            }
            else
            {
                var isLocked = await loginAttemptService.IsLockedOutAsync(raw.Username, ct);
                effectiveStatus = isLocked ? "Locked" : "Active";
            }

            dtos.Add(new OrchardOwnerResponse(
                raw.Id,
                raw.Username,
                raw.Email,
                raw.FullName,
                raw.PhoneNumber ?? string.Empty,
                raw.Role,
                raw.IsActive,
                raw.CreatedAt,
                Convert.ToBase64String(raw.RowVersion),
                raw.OrchardId,
                raw.OrchardName,
                raw.OrchardAddress,
                effectiveStatus,
                raw.EmailVerified,
                raw.OrchardCount));
        }

        return new PaginatedList<OrchardOwnerResponse>(dtos, totalCount, pageNumber, pageSize);
    }
}
