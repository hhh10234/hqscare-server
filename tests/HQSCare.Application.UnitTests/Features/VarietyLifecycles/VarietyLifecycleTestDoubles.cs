using HQSCare.Domain.Errors;
using HQSCare.Domain.Common;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Varieties;
using HQSCare.Application.Features.Varieties.Contracts;
using HQSCare.Application.Features.VarietyLifecycles;
using HQSCare.Application.Features.VarietyLifecycles.Contracts;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Repositories;

namespace HQSCare.Application.UnitTests.Features.VarietyLifecycles;

public sealed class FakeVarietyLifecycleRepository(FakeProtocolAdoptionRepository? adoptions = null) : IVarietyLifecycleRepository
{
    public List<VarietyLifecycle> Lifecycles { get; } = [];
    public Dictionary<Guid, byte[]> OriginalRowVersions { get; } = [];

    public Task AddAsync(VarietyLifecycle lifecycle, CancellationToken ct = default)
    {
        Lifecycles.Add(lifecycle);
        return Task.CompletedTask;
    }

    public Task<VarietyLifecycle?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return Task.FromResult(Lifecycles.FirstOrDefault(l => l.Id == id));
    }

    public Task<VarietyLifecycle?> GetWithStagesByIdAsync(Guid id, CancellationToken ct = default)
    {
        return Task.FromResult(Lifecycles.FirstOrDefault(l => l.Id == id));
    }

    public Task<bool> IsVisibleToOrchardAsync(Guid id, Guid orchardId, CancellationToken ct) =>
        Task.FromResult(Lifecycles.Any(protocol => protocol.Id == id
            && protocol.Status == ProtocolLifecycleStatus.Published
            && adoptions?.Adoptions.Any(adoption => adoption.MemberOrchardId == orchardId
                && ProtocolEligibility.IsDelivered(protocol, adoption)) == true));

    public Task<VarietyLifecycle?> GetCurrentByVarietyAsync(Guid varietyId, CancellationToken ct = default)
    {
        return Task.FromResult(Lifecycles.FirstOrDefault(l =>
            l.VarietyId == varietyId &&
            l.Status == ProtocolLifecycleStatus.Published &&
            l.IsCurrent));
    }

    public Task<bool> ExistsByVarietyAsync(Guid varietyId, CancellationToken ct = default)
    {
        return Task.FromResult(Lifecycles.Any(l => l.VarietyId == varietyId));
    }

    public Task<bool> ExistsVersionAsync(Guid varietyId, int version, CancellationToken ct = default)
    {
        return Task.FromResult(Lifecycles.Any(l =>
            l.VarietyId == varietyId &&
            l.Version == version));
    }

    public Task<IReadOnlyList<VarietyLifecycle>> GetDueScheduledVersionsAsync(DateOnly todayInVietnam, CancellationToken ct = default)
    {
        IReadOnlyList<VarietyLifecycle> result = Lifecycles
            .Where(l => l.Status == ProtocolLifecycleStatus.Published && !l.IsCurrent && l.EffectiveDate <= todayInVietnam)
            .ToList();
        return Task.FromResult(result);
    }

    public Task<bool> HasOtherPublishedVersionOnOrAfterAsync(Guid varietyId, Guid id, DateOnly effectiveDate, CancellationToken ct) =>
        Task.FromResult(Lifecycles.Any(protocol => protocol.VarietyId == varietyId && protocol.Id != id
            && protocol.Status == ProtocolLifecycleStatus.Published && protocol.EffectiveDate >= effectiveDate));

    public Task<Result> CheckCurrentForOrchardAsync(VarietyLifecycle protocol, Guid orchardId, DateOnly today, CancellationToken ct) =>
        Task.FromResult(Lifecycles.Any(other => other.Id != protocol.Id && other.VarietyId == protocol.VarietyId
            && other.Status == ProtocolLifecycleStatus.Published && other.EffectiveDate <= today
            && other.EffectiveDate > protocol.EffectiveDate)
            ? Result.Failure(CropSeasonErrors.ProtocolNotEffective) : Result.Success());

    public void SetOriginalRowVersion(VarietyLifecycle lifecycle, byte[] rowVersion)
    {
        OriginalRowVersions[lifecycle.Id] = rowVersion;
    }

    public void TrackDraftStageReplacement(VarietyLifecycle lifecycle)
    {
        // The fake already stores the updated aggregate by reference.
    }
}

public sealed class FakeProtocolAdoptionRepository : IProtocolAdoptionRepository
{
    public List<ProtocolAdoption> Adoptions { get; } = [];

    public Task<ProtocolAdoption?> GetByLifecycleAndOrchardAsync(
        Guid varietyLifecycleId,
        Guid memberOrchardId,
        CancellationToken ct = default)
    {
        return Task.FromResult(Adoptions.FirstOrDefault(a =>
            a.VarietyLifecycleId == varietyLifecycleId &&
            a.MemberOrchardId == memberOrchardId));
    }

    public Task<IReadOnlyList<ProtocolAdoption>> GetByLifecycleIdAsync(
        Guid varietyLifecycleId,
        CancellationToken ct = default)
    {
        IReadOnlyList<ProtocolAdoption> result = Adoptions
            .Where(a => a.VarietyLifecycleId == varietyLifecycleId)
            .ToList();
        return Task.FromResult(result);
    }

    public Task AddAsync(ProtocolAdoption adoption, CancellationToken ct = default)
    {
        Adoptions.Add(adoption);
        return Task.CompletedTask;
    }

    public Task AddRangeAsync(IReadOnlyList<ProtocolAdoption> adoptions, CancellationToken ct = default)
    {
        Adoptions.AddRange(adoptions);
        return Task.CompletedTask;
    }
}

public sealed class FakeInputProductRepository : IInputProductRepository
{
    public List<InputProduct> Products { get; } = [];

    public Task<InputProduct?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return Task.FromResult(Products.FirstOrDefault(p => p.Id == id));
    }

    public Task<InputProduct?> GetByNameAndManufacturerAsync(
        string productName, string? manufacturer, Guid? excludedId = null, CancellationToken ct = default)
    {
        return Task.FromResult<InputProduct?>(null);
    }

    public Task<InputProduct?> GetForUpdateAsync(Guid id, byte[] originalRowVersion, CancellationToken ct = default)
    {
        return GetByIdAsync(id, ct);
    }

    public Task<bool> IsInUseAsync(Guid id, CancellationToken ct = default)
    {
        return Task.FromResult(false);
    }

    public Task AddAsync(InputProduct inputProduct, CancellationToken ct = default)
    {
        Products.Add(inputProduct);
        return Task.CompletedTask;
    }

    public void Remove(InputProduct inputProduct)
    {
        Products.Remove(inputProduct);
    }
}

public sealed class FakeLifecycleUserRepository : IUserRepository
{
    public List<User> Users { get; } = [];

    public Task<User?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return Task.FromResult(Users.FirstOrDefault(u => u.Id == id));
    }

    public Task<User?> GetByUsernameAsync(string username, CancellationToken ct = default) => Task.FromResult<User?>(null);
    public Task<User?> GetByEmailAsync(string email, CancellationToken ct = default) => Task.FromResult<User?>(null);
    public Task<User?> GetByRefreshTokenHashAsync(string tokenHash, CancellationToken ct = default) => Task.FromResult<User?>(null);
    public Task<bool> ExistsByUsernameAsync(string username, CancellationToken ct = default) => Task.FromResult(false);
    public Task<bool> ExistsByEmailAsync(string email, CancellationToken ct = default) => Task.FromResult(false);
    public Task<bool> ExistsByEmailAsync(string email, Guid? excludeUserId, CancellationToken ct = default) => Task.FromResult(false);
    public Task<bool> ExistsByPhoneNumberAsync(string phoneNumber, Guid? excludeUserId = null, CancellationToken ct = default) => Task.FromResult(false);
    public Task AddAsync(User user, CancellationToken ct = default)
    {
        Users.Add(user);
        return Task.CompletedTask;
    }
}

public sealed class FakeLifecycleNotificationRepository : INotificationRepository
{
    public List<Notification> Notifications { get; } = [];

    public Task<Notification?> GetByIdAsync(Guid id, CancellationToken ct = default)
        => Task.FromResult(Notifications.FirstOrDefault(n => n.Id == id));

    public Task AddAsync(Notification notification, CancellationToken ct = default)
    {
        Notifications.Add(notification);
        return Task.CompletedTask;
    }

    public Task AddRangeAsync(IReadOnlyList<Notification> notifications, CancellationToken ct)
    {
        Notifications.AddRange(notifications);
        return Task.CompletedTask;
    }
}

public sealed class FakeVarietyQueries : IVarietyQueries
{
    public Dictionary<Guid, VarietyResponse> Varieties { get; } = [];

    public Task<VarietyResponse?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return Task.FromResult(Varieties.GetValueOrDefault(id));
    }

    public Task<PaginatedList<VarietyResponse>> GetPagedListAsync(
        int pageNumber, int pageSize, string? searchTerm, MasterDataStatus? status, Guid? fruitTypeId,
        CancellationToken ct = default)
    {
        var items = Varieties.Values.ToList();
        return Task.FromResult(new PaginatedList<VarietyResponse>(items, items.Count, pageNumber, pageSize));
    }

    public Task<PaginatedList<VarietyNameOptionResponse>> GetNameOptionsAsync(
        int pageNumber, int pageSize, string? searchTerm, MasterDataStatus? status, Guid? fruitTypeId,
        CancellationToken ct) => throw new NotSupportedException();
}

public sealed class FakeInventoryItemRepository : IInventoryItemRepository
{
    public List<InventoryItem> Items { get; } = [];

    public Task<InventoryItem?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return Task.FromResult(Items.FirstOrDefault(i => i.Id == id));
    }

    public Task<IReadOnlyList<InventoryItem>> GetByIdsAsync(IEnumerable<Guid> ids, CancellationToken ct = default)
    {
        var idSet = ids.ToHashSet();
        IReadOnlyList<InventoryItem> result = Items.Where(i => idSet.Contains(i.Id)).ToList();
        return Task.FromResult(result);
    }

    public Task<InventoryItem?> GetWithMovementsByIdAsync(Guid id, CancellationToken ct = default)
    {
        return Task.FromResult(Items.FirstOrDefault(i => i.Id == id));
    }

    public Task<InventoryItem?> GetForUpdateAsync(Guid id, byte[] originalRowVersion, CancellationToken ct = default)
    {
        return GetByIdAsync(id, ct);
    }

    public Task<bool> HasMovementsAsync(Guid id, CancellationToken ct = default)
    {
        return Task.FromResult(Items.FirstOrDefault(i => i.Id == id)?.Movements.Count > 0);
    }

    public Task<bool> HasReceiptMovementsAsync(Guid id, CancellationToken ct = default)
    {
        return Task.FromResult(Items.FirstOrDefault(i => i.Id == id)?.Movements.Any(m => m.MovementType == MovementType.Receipt) == true);
    }

    public Task<bool> ExistsActiveWithNameAsync(
        Guid memberOrchardId, string normalizedName, Guid? excludedItemId = null, CancellationToken ct = default)
    {
        // Mirrors the case-insensitive SQL collation used in production.
        return Task.FromResult(Items.Any(i =>
            i.MemberOrchardId == memberOrchardId &&
            i.Status == InventoryItemStatus.Active &&
            string.Equals(i.ItemName, normalizedName, StringComparison.OrdinalIgnoreCase) &&
            (!excludedItemId.HasValue || i.Id != excludedItemId.Value)));
    }

    public Task<bool> ExistsForInputProductAsync(
        Guid memberOrchardId, Guid inputProductId, Guid? excludedItemId = null, CancellationToken ct = default)
    {
        return Task.FromResult(Items.Any(i =>
            i.MemberOrchardId == memberOrchardId &&
            i.InputProductId == inputProductId &&
            (!excludedItemId.HasValue || i.Id != excludedItemId.Value)));
    }

    public Task<InventoryItem?> GetByOrchardAndProductAsync(
        Guid memberOrchardId, Guid inputProductId, CancellationToken ct = default)
    {
        return Task.FromResult(Items.FirstOrDefault(i =>
            i.MemberOrchardId == memberOrchardId &&
            i.InputProductId == inputProductId));
    }

    public Task AddAsync(InventoryItem item, CancellationToken ct = default)
    {
        Items.Add(item);
        return Task.CompletedTask;
    }
}

public sealed class FakeVarietyLifecycleQueries : IVarietyLifecycleQueries
{
    public VarietyLifecycleDetailResponse? DetailByIdResult { get; set; }
    public VarietyLifecycleDetailResponse? CurrentByVarietyResult { get; set; }
    public PaginatedList<VarietyLifecycleSummaryResponse>? PagedSummaryResult { get; set; }
    public IReadOnlyList<VarietyLifecycleVersionResponse>? VersionsResult { get; set; }
    public PaginatedList<ProtocolExceptionItemResponse>? ExceptionsResult { get; set; }

    public Task<VarietyLifecycleDetailResponse?> GetDetailByIdAsync(
        Guid actorUserId, bool isCooperativeRepresentative, Guid id, Guid? orchardId = null, CancellationToken ct = default)
    {
        return Task.FromResult(DetailByIdResult);
    }

    public Task<Result<VarietyLifecycleDetailResponse>> GetCurrentByVarietyAsync(
        Guid actorUserId, bool isCooperativeRepresentative, Guid varietyId, Guid? orchardId = null, CancellationToken ct = default)
    {
        return Task.FromResult(CurrentByVarietyResult is { } current
            ? Result.Success(current) : Result.Failure<VarietyLifecycleDetailResponse>(VarietyLifecycleErrors.NotFound(varietyId)));
    }

    public Task<Result<PaginatedList<VarietyLifecycleSummaryResponse>>> GetPagedSummaryAsync(
        Guid actorUserId, bool isCooperativeRepresentative, Guid? varietyId, ProtocolLifecycleStatus? status,
        int pageNumber, int pageSize, Guid? orchardId = null, CancellationToken ct = default)
    {
        return Task.FromResult(Result.Success(PagedSummaryResult ?? new PaginatedList<VarietyLifecycleSummaryResponse>([], 0, pageNumber, pageSize)));
    }

    public Task<IReadOnlyList<VarietyLifecycleVersionResponse>?> GetVersionsByLifecycleIdAsync(
        Guid actorUserId, bool isCooperativeRepresentative, Guid id, Guid? orchardId = null, CancellationToken ct = default)
    {
        return Task.FromResult(VersionsResult);
    }

    public Task<PaginatedList<ProtocolExceptionItemResponse>> GetProtocolExceptionsPagedAsync(
        CarePlanAdjustmentApprovalStatus? approvalStatus, Guid? varietyId, Guid? memberOrchardId,
        int pageNumber, int pageSize, CancellationToken ct = default)
    {
        return Task.FromResult(ExceptionsResult ?? new PaginatedList<ProtocolExceptionItemResponse>([], 0, pageNumber, pageSize));
    }
}
