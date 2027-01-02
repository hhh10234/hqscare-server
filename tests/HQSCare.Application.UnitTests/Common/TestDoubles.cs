using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Security;
using HQSCare.Application.Common.Models;
#if !NAME_KEY_DROP
using HQSCare.Application.Features.MemberOrchards;
#endif
using HQSCare.Application.Features.CropSeasons;
using HQSCare.Application.Features.CropSeasons.Contracts;
using HQSCare.Application.Features.CropSeasons.Queries.GetCropSeasonsPaged;
using HQSCare.Application.Features.Orchards;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;

namespace HQSCare.Application.UnitTests.Common;

public sealed class FakeUserRepository : IUserRepository
{
    public List<User> Users { get; } = [];

    public Task<User?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return Task.FromResult(Users.FirstOrDefault(u => u.Id == id && !u.IsDeleted));
    }

    public Task<User?> GetByIdAsync(Guid id, byte[]? originalRowVersion, CancellationToken ct = default)
    {
        return GetByIdAsync(id, ct);
    }

    public Task<User?> GetByUsernameAsync(string username, CancellationToken ct = default)
    {
        return Task.FromResult(Users.FirstOrDefault(u => u.Username == username && !u.IsDeleted));
    }

    public Task<User?> GetByEmailAsync(string email, CancellationToken ct = default)
    {
        return Task.FromResult(Users.FirstOrDefault(u => u.Email == email && !u.IsDeleted));
    }

    public Task<User?> GetByRefreshTokenHashAsync(string tokenHash, CancellationToken ct = default)
    {
        return Task.FromResult(Users.FirstOrDefault(u => u.RefreshTokens.Any(rt => rt.TokenHash == tokenHash) && !u.IsDeleted));
    }

    public Task<bool> ExistsByUsernameAsync(string username, CancellationToken ct = default)
    {
        return Task.FromResult(Users.Any(u => u.Username == username && !u.IsDeleted));
    }

    public Task<bool> ExistsByEmailAsync(string email, CancellationToken ct = default)
    {
        return Task.FromResult(Users.Any(u => u.Email == email && !u.IsDeleted));
    }

    public Task<bool> ExistsByEmailAsync(string email, Guid? excludeUserId, CancellationToken ct = default)
    {
        return Task.FromResult(Users.Any(u => u.Email == email && !u.IsDeleted && (excludeUserId == null || u.Id != excludeUserId.Value)));
    }

    public int ExistsByPhoneNumberCallCount { get; set; }

    public Task<bool> ExistsByPhoneNumberAsync(string phoneNumber, Guid? excludeUserId = null, CancellationToken ct = default)
    {
        ExistsByPhoneNumberCallCount++;
        return Task.FromResult(Users.Any(u => u.PhoneNumber == phoneNumber && !u.IsDeleted && (excludeUserId == null || u.Id != excludeUserId.Value)));
    }

    public Task AddAsync(User user, CancellationToken ct = default)
    {
        Users.Add(user);
        return Task.CompletedTask;
    }
}

#if NAME_KEY_DROP
public sealed class FakeMemberOrchardRepository : IMemberOrchardRepository
#else
public sealed class FakeMemberOrchardRepository : IMemberOrchardRepository, IMemberOrchardLegacyCodes
#endif
{
    public List<MemberOrchard> Orchards { get; } = [];
    public Dictionary<Guid, string> LegacyCodes { get; } = [];
    public Dictionary<Guid, byte[]> OriginalRowVersions { get; } = [];

    public Task<bool> HasConflictingBoundaryAsync(
        Guid excludedOrchardId, NetTopologySuite.Geometries.Polygon candidateBoundary, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(Orchards.Any(o => o.Id != excludedOrchardId && o.Boundary != null
            && o.Boundary.Intersects(candidateBoundary) && !o.Boundary.Touches(candidateBoundary)));
    }

    public Dictionary<Guid, MemberOrchard> OrchardsByPlantId { get; } = [];

    public Dictionary<Guid, MemberOrchard> OrchardsByPlantPositionId { get; } = [];

    public Task<MemberOrchard?> GetForUpdateAsync(
        Guid id, byte[] originalRowVersion, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        LastOriginalRowVersion = originalRowVersion;
        return GetByIdAsync(id, ct);
    }

    public byte[]? LastOriginalRowVersion { get; private set; }

#if !NAME_KEY_DROP
    public Task<string?> FindNameByCodeAsync(string code, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(Orchards.FirstOrDefault(o => LegacyCodes.GetValueOrDefault(o.Id) == code)?.OrchardName);
    }
#endif

    public Task AddAsync(MemberOrchard orchard, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Orchards.Add(orchard);
        return Task.CompletedTask;
    }

#if !NAME_KEY_DROP
    Task IMemberOrchardLegacyCodes.AddAsync(MemberOrchard orchard, string code, bool codeWasSupplied, CancellationToken ct) =>
        AddAsync(orchard, code, ct);

    public Task AddAsync(MemberOrchard orchard, string code, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Orchards.Add(orchard);
        LegacyCodes.Add(orchard.Id, code);
        return Task.CompletedTask;
    }
#endif

    public Task<MemberOrchard?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return Task.FromResult(Orchards.FirstOrDefault(o => o.Id == id));
    }

    public Guid? LegacyOwnerOrchardId { get; set; }

    public Task<MemberOrchard?> GetByOwnerIdAsync(Guid ownerId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var owned = Orchards.Where(o => o.OwnerId == ownerId).ToArray();
        return Task.FromResult(owned.Length == 1 ? owned[0] :
            owned.SingleOrDefault(o => o.Id == LegacyOwnerOrchardId));
    }

    public Task<IReadOnlyList<MemberOrchard>> GetByIdsAsync(IEnumerable<Guid> ids, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var idSet = ids.Where(id => id != Guid.Empty).ToHashSet();
        IReadOnlyList<MemberOrchard> result = Orchards.Where(o => idSet.Contains(o.Id)).ToList();
        return Task.FromResult(result);
    }

    public Task<IReadOnlyList<MemberOrchard>> GetActiveOrchardsByVarietyAsync(Guid varietyId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        IReadOnlyList<MemberOrchard> result = Orchards
            .Where(o => o.Status == OrchardStatus.Active)
            .Where(o => o.Zones.SelectMany(z => z.PlantingRows).Where(r => !r.IsDeleted)
                .SelectMany(r => r.Positions).Where(p => !p.IsDeleted)
                .SelectMany(p => p.Plants)
                .Any(p => p.VarietyId == varietyId && p.LifecycleStatus == PlantLifecycleStatus.Active))
            .OrderBy(o => o.OrchardName)
            .ToList();
        return Task.FromResult(result);
    }

    public void SetOriginalRowVersion(MemberOrchard orchard, byte[] rowVersion)
    {
        OriginalRowVersions[orchard.Id] = rowVersion;
    }

    public Task<MemberOrchard?> GetByPlantIdAsync(Guid plantId, CancellationToken ct = default)
    {
        return Task.FromResult(OrchardsByPlantId.GetValueOrDefault(plantId));
    }

    public Task<MemberOrchard?> GetByPlantPositionIdAsync(Guid plantPositionId, CancellationToken ct = default)
    {
        return Task.FromResult(OrchardsByPlantPositionId.GetValueOrDefault(plantPositionId));
    }
}

#if NAME_KEY_DROP
public sealed class FakeZoneRepository : IZoneRepository
#else
public sealed class FakeZoneRepository : IZoneRepository, IZoneLegacyCodes
#endif
{
    public List<Zone> Zones { get; } = [];
    public Dictionary<Guid, string> LegacyCodes { get; } = [];
    public Dictionary<Guid, byte[]> OriginalRowVersions { get; } = [];
    public bool HasHistoryResponse { get; set; }
    public int? CustomVertexCount { get; set; }

    public Task<Zone?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return Task.FromResult(Zones.FirstOrDefault(z => z.Id == id));
    }

    public Task<Zone?> GetByIdWithoutRowsAsync(Guid id, CancellationToken ct = default)
    {
        return Task.FromResult(Zones.FirstOrDefault(z => z.Id == id));
    }

    public Task<IReadOnlyList<Zone>> GetByMemberOrchardIdAsync(Guid memberOrchardId, CancellationToken ct = default)
    {
        IReadOnlyList<Zone> list = Zones.Where(z => z.MemberOrchardId == memberOrchardId).ToList();
        return Task.FromResult(list);
    }

#if !NAME_KEY_DROP
    public Task<bool> ExistsByCodeAsync(Guid memberOrchardId, string normalizedCode, CancellationToken ct = default)
    {
        var exists = Zones.Any(z =>
            z.MemberOrchardId == memberOrchardId &&
            LegacyCodes.GetValueOrDefault(z.Id) == normalizedCode);
        return Task.FromResult(exists);
    }
#endif

    public Task<bool> HasAssociatedHistoryAsync(Guid zoneId, CancellationToken ct = default)
    {
        return Task.FromResult(HasHistoryResponse);
    }

    public Task<int?> GetVertexCountByIdAsync(Guid zoneId, Guid? memberOrchardId = null, CancellationToken ct = default)
    {
        if (CustomVertexCount.HasValue)
        {
            return Task.FromResult(CustomVertexCount);
        }

        var zone = Zones.FirstOrDefault(z => z.Id == zoneId && (!memberOrchardId.HasValue || z.MemberOrchardId == memberOrchardId.Value));
        return Task.FromResult(zone?.ZonePolygon?.NumPoints);
    }

    public Task AddAsync(Zone zone, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Zones.Add(zone);
        return Task.CompletedTask;
    }

#if !NAME_KEY_DROP
    public Task AddAsync(Zone zone, string code, bool codeWasSupplied, CancellationToken ct)
    {
        Seed(zone, code);
        return Task.CompletedTask;
    }

    public string GetTrackedCode(Zone zone) => LegacyCodes[zone.Id];
#endif

    public void Seed(Zone zone, string code)
    {
        Zones.Add(zone);
        LegacyCodes.Add(zone.Id, code);
    }

    public void Remove(Zone zone)
    {
        Zones.Remove(zone);
        LegacyCodes.Remove(zone.Id);
    }

    public void SetOriginalRowVersion(Zone zone, byte[] rowVersion)
    {
        OriginalRowVersions[zone.Id] = rowVersion;
    }
}

public sealed class FakeChangeHistoryRepository : IChangeHistoryRepository
{
    public List<ChangeHistory> Histories { get; } = [];
    public List<ChangeHistory> Entries => Histories;
    public List<ChangeHistory> ChangeHistories => Histories;

    public Task AddAsync(ChangeHistory history, CancellationToken ct = default)
    {
        Histories.Add(history);
        return Task.CompletedTask;
    }

    public Task AddRangeAsync(IEnumerable<ChangeHistory> histories, CancellationToken ct = default)
    {
        Histories.AddRange(histories);
        return Task.CompletedTask;
    }
}

public sealed class FakeOrchardQueries : IOrchardQueries
{
    public BoundaryResponse? BoundaryResponse { get; set; }
    public ZoneResponse? ZoneResponse { get; set; }
    public PaginatedList<ZoneResponse>? ZonesPagedResponse { get; set; }
    public PaginatedList<ZoneNameOptionResponse>? ZoneNameOptionsResponse { get; set; }
    public (Guid OrchardId, Guid OwnerId, string? SearchTerm, int PageNumber, int PageSize, CancellationToken Ct)? LastZoneNameOptionsRequest { get; private set; }
    public Result<ZoneMapListResponse>? AllZonesResponse { get; set; }
    public Guid LastRequestedOrchardId { get; private set; }
    public Guid LastRequestedOwnerId { get; private set; }
    public bool OrchardBelongsToOwnerResult { get; set; } = true;
    public IReadOnlyCollection<MemberOrchard>? OwnershipOrchards { get; init; }
    public Guid? LastOwnershipCheckOwnerId { get; private set; }
    public int OwnershipCheckCount { get; private set; }
    public int ZoneCheckCount { get; private set; }
    public Guid? LastZoneCheckZoneId { get; private set; }
    public PlantingRowResponse? PlantingRowResponse { get; set; }
    public PaginatedList<PlantingRowResponse>? PlantingRowsPagedResponse { get; set; }
    public PaginatedList<PlantingRowNameOptionResponse>? PlantingRowNameOptionsResponse { get; set; }
    public (Guid OrchardId, Guid ZoneId, Guid OwnerId, string? SearchTerm, int PageNumber, int PageSize, CancellationToken Ct)? LastPlantingRowNameOptionsRequest { get; private set; }
    public bool ZoneBelongsToOrchardResult { get; set; } = true;
    public Result<OrchardSpatialSummaryResponse>? SpatialSummaryResponse { get; set; }
    public int SpatialSummaryCallCount { get; private set; }
    public Guid? LastSpatialSummaryOrchardId { get; private set; }
    public Guid? LastSpatialSummaryOwnerId { get; private set; }
    public Guid? LastSpatialSummaryZoneId { get; private set; }
    public Guid? LastSpatialSummaryVarietyId { get; private set; }
    public Guid? LastSpatialSummaryFruitTypeId { get; private set; }
    public bool? LastSpatialSummaryIncludeRowBreakdown { get; private set; }
    public CancellationToken LastSpatialSummaryCancellationToken { get; private set; }

    public PaginatedList<OrchardLayoutVersionSummaryResponse>? LayoutVersionsPagedResponse { get; set; }
    public Result<OrchardLayoutVersionDetailResponse>? LayoutVersionDetailResponse { get; set; }
    public (Guid OrchardId, int PageNumber, int PageSize, Guid? CropSeasonId, string? SourceType)? LastLayoutVersionsPagedRequest { get; private set; }

    public Task<BoundaryResponse?> GetBoundaryAsync(Guid orchardId, Guid ownerId, CancellationToken ct = default)
    {
        return Task.FromResult(BoundaryResponse);
    }

    public Task<ZoneResponse?> GetZoneByIdAsync(Guid orchardId, Guid zoneId, Guid ownerId, CancellationToken ct = default)
    {
        return Task.FromResult(ZoneResponse);
    }

    public Task<PaginatedList<ZoneResponse>> GetZonesPagedAsync(Guid orchardId, Guid ownerId, int pageNumber, int pageSize, CancellationToken ct = default)
    {
        return Task.FromResult(ZonesPagedResponse ?? new PaginatedList<ZoneResponse>([], 0, pageNumber, pageSize));
    }

    public Task<PaginatedList<ZoneNameOptionResponse>> GetZoneNameOptionsAsync(
        Guid orchardId, Guid ownerId, string? searchTerm, int pageNumber, int pageSize, CancellationToken ct = default)
    {
        LastZoneNameOptionsRequest = (orchardId, ownerId, searchTerm, pageNumber, pageSize, ct);
        return Task.FromResult(ZoneNameOptionsResponse ?? new PaginatedList<ZoneNameOptionResponse>([], 0, pageNumber, pageSize));
    }

    public Task<Result<ZoneMapListResponse>> GetAllZonesAsync(
        Guid orchardId,
        Guid ownerId,
        CancellationToken ct = default)
    {
        LastRequestedOrchardId = orchardId;
        LastRequestedOwnerId = ownerId;
        if (!OrchardBelongsToOwnerResult)
        {
            return Task.FromResult(Result.Failure<ZoneMapListResponse>(MemberOrchardErrors.NotFound(orchardId)));
        }

        return Task.FromResult(AllZonesResponse ?? Result.Success(new ZoneMapListResponse([])));
    }

    public Task<bool> OrchardBelongsToOwnerAsync(Guid orchardId, Guid ownerId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        OwnershipCheckCount++;
        LastOwnershipCheckOwnerId = ownerId;
        var owned = OwnershipOrchards?.Any(orchard => orchard.Id == orchardId && orchard.OwnerId == ownerId)
            ?? OrchardBelongsToOwnerResult;
        return Task.FromResult(owned);
    }

    public Task<PlantingRowResponse?> GetPlantingRowByIdAsync(Guid orchardId, Guid zoneId, Guid rowId, Guid ownerId, CancellationToken ct = default)
    {
        return Task.FromResult(PlantingRowResponse);
    }

    public Task<PaginatedList<PlantingRowResponse>> GetPlantingRowsPagedAsync(Guid orchardId, Guid zoneId, Guid ownerId, int pageNumber, int pageSize, CancellationToken ct = default)
    {
        return Task.FromResult(PlantingRowsPagedResponse ?? new PaginatedList<PlantingRowResponse>([], 0, pageNumber, pageSize));
    }

    public Task<PaginatedList<PlantingRowNameOptionResponse>> GetPlantingRowNameOptionsAsync(
        Guid orchardId, Guid zoneId, Guid ownerId, string? searchTerm, int pageNumber, int pageSize, CancellationToken ct = default)
    {
        LastPlantingRowNameOptionsRequest = (orchardId, zoneId, ownerId, searchTerm, pageNumber, pageSize, ct);
        return Task.FromResult(PlantingRowNameOptionsResponse ?? new PaginatedList<PlantingRowNameOptionResponse>([], 0, pageNumber, pageSize));
    }

    public Task<bool> ZoneBelongsToOrchardAsync(Guid orchardId, Guid zoneId, CancellationToken ct = default)
    {
        ZoneCheckCount++;
        LastZoneCheckZoneId = zoneId;
        return Task.FromResult(ZoneBelongsToOrchardResult);
    }

    public Task<Result<OrchardSpatialSummaryResponse>> GetSpatialSummaryAsync(
        Guid orchardId,
        Guid ownerId,
        Guid? zoneId,
        Guid? varietyId,
        bool includeRowBreakdown,
        Guid? fruitTypeId,
        CancellationToken ct = default)
    {
        SpatialSummaryCallCount++;
        LastRequestedOrchardId = orchardId;
        LastRequestedOwnerId = ownerId;
        LastSpatialSummaryOrchardId = orchardId;
        LastSpatialSummaryOwnerId = ownerId;
        LastSpatialSummaryZoneId = zoneId;
        LastSpatialSummaryVarietyId = varietyId;
        LastSpatialSummaryFruitTypeId = fruitTypeId;
        LastSpatialSummaryIncludeRowBreakdown = includeRowBreakdown;
        LastSpatialSummaryCancellationToken = ct;

        if (!OrchardBelongsToOwnerResult)
        {
            return Task.FromResult(Result.Failure<OrchardSpatialSummaryResponse>(MemberOrchardErrors.NotFound(orchardId)));
        }

        return Task.FromResult(
            SpatialSummaryResponse
            ?? Result.Success(OrchardSpatialSummaryCalculator.BuildUnboundedSummary(
                orchardId,
                "Test Orchard",
                zoneId,
                varietyId,
                fruitTypeId)));
    }

    public Task<PaginatedList<OrchardLayoutVersionSummaryResponse>> GetLayoutVersionsPagedAsync(
        Guid orchardId, int pageNumber, int pageSize, Guid? cropSeasonId, string? sourceType, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        LastLayoutVersionsPagedRequest = (orchardId, pageNumber, pageSize, cropSeasonId, sourceType);
        return Task.FromResult(LayoutVersionsPagedResponse ?? new PaginatedList<OrchardLayoutVersionSummaryResponse>([], 0, pageNumber, pageSize));
    }

    public Task<Result<OrchardLayoutVersionDetailResponse>> GetLayoutVersionDetailByIdAsync(
        Guid orchardId, Guid versionId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(LayoutVersionDetailResponse ?? Result.Failure<OrchardLayoutVersionDetailResponse>(OrchardLayoutVersionErrors.NotFound(versionId)));
    }
}

public sealed class FakeZoneMapPayloadBudgetGuard : IZoneMapPayloadBudgetGuard
{
    public Result BudgetResult { get; set; } = Result.Success();
    public ZoneMapListResponse? LastPayload { get; private set; }
    public int CallCount { get; private set; }

    public Result EnsureWithinBudget(ZoneMapListResponse payload, CancellationToken ct = default)
    {
        CallCount++;
        LastPayload = payload;
        return BudgetResult;
    }
}

#if NAME_KEY_DROP
public sealed class FakePlantingRowRepository : IPlantingRowRepository
#else
public sealed class FakePlantingRowRepository : IPlantingRowRepository, IPlantingRowLegacyCodes
#endif
{
    public List<PlantingRow> PlantingRows { get; } = [];
    public Dictionary<Guid, string> LegacyCodes { get; } = [];
    public Dictionary<Guid, byte[]> OriginalRowVersions { get; } = [];
    public bool HasHistoryResponse { get; set; }
    public int? CustomVertexCount { get; set; }
    public int GetByIdCallCount { get; private set; }
    public int ExistsInZoneCallCount { get; private set; }

    public Task<PlantingRow?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        GetByIdCallCount++;
        return Task.FromResult(PlantingRows.FirstOrDefault(r => !r.IsDeleted && r.Id == id));
    }

    public Task<bool> ExistsInZoneAsync(Guid plantingRowId, Guid zoneId, CancellationToken ct = default)
    {
        ExistsInZoneCallCount++;
        var exists = PlantingRows.Any(r => !r.IsDeleted && r.Id == plantingRowId && r.ZoneId == zoneId);
        return Task.FromResult(exists);
    }

    public Task<IReadOnlyList<PlantingRow>> GetByZoneIdAsync(Guid zoneId, CancellationToken ct = default)
    {
        IReadOnlyList<PlantingRow> list = PlantingRows.Where(r => !r.IsDeleted && r.ZoneId == zoneId).ToList();
        return Task.FromResult(list);
    }

#if !NAME_KEY_DROP
    public Task<bool> ExistsByCodeAsync(Guid zoneId, string normalizedCode, CancellationToken ct = default)
    {
        var exists = PlantingRows.Any(r => r.ZoneId == zoneId && LegacyCodes.GetValueOrDefault(r.Id) == normalizedCode);
        return Task.FromResult(exists);
    }
#endif

    public Task<bool> HasAssociatedHistoryAsync(Guid plantingRowId, CancellationToken ct = default)
    {
        return Task.FromResult(HasHistoryResponse);
    }

    public Task<int?> GetVertexCountByIdAsync(Guid plantingRowId, Guid? zoneId = null, CancellationToken ct = default)
    {
        if (CustomVertexCount.HasValue)
        {
            return Task.FromResult(CustomVertexCount);
        }

        var row = PlantingRows.FirstOrDefault(r => r.Id == plantingRowId && (!zoneId.HasValue || r.ZoneId == zoneId.Value));
        return Task.FromResult(row?.RowLineGeometry?.NumPoints);
    }

    public Task AddAsync(PlantingRow plantingRow, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        PlantingRows.Add(plantingRow);
        return Task.CompletedTask;
    }

#if !NAME_KEY_DROP
    public Task AddAsync(PlantingRow plantingRow, string code, bool codeWasSupplied, CancellationToken ct)
    {
        Seed(plantingRow, code);
        return Task.CompletedTask;
    }

    public string GetTrackedCode(PlantingRow plantingRow) => LegacyCodes[plantingRow.Id];

    public bool ArchiveCodeConflict { get; set; }

    public Task<bool> ArchiveSoftDeletedCodeAsync(PlantingRow plantingRow, byte[] expectedRowVersion, CancellationToken ct)
    {
        if (ArchiveCodeConflict)
        {
            return Task.FromResult(false);
        }

        LegacyCodes[plantingRow.Id] = HQSCare.Application.Common.Helpers.LegacyCatalogCode.Normalize($"DEL_{plantingRow.Id:N}");
        return Task.FromResult(true);
    }
#endif

    public void Seed(PlantingRow plantingRow, string code)
    {
        PlantingRows.Add(plantingRow);
        LegacyCodes.Add(plantingRow.Id, code);
    }

    public void Remove(PlantingRow plantingRow)
    {
        PlantingRows.Remove(plantingRow);
        LegacyCodes.Remove(plantingRow.Id);
    }

    public void SetOriginalRowVersion(PlantingRow plantingRow, byte[] rowVersion)
    {
        OriginalRowVersions[plantingRow.Id] = rowVersion;
    }
}

public sealed class FakeGeodeticDistanceCalculator : HQSCare.Application.Features.Orchards.IGeodeticDistanceCalculator
{
    public HQSCare.Domain.Common.Result<IReadOnlyList<HQSCare.Application.Features.Orchards.Common.PlantPositionDistanceResult>> Response { get; set; } =
        HQSCare.Domain.Common.Result.Success<IReadOnlyList<HQSCare.Application.Features.Orchards.Common.PlantPositionDistanceResult>>([]);

    public Task<HQSCare.Domain.Common.Result<IReadOnlyList<HQSCare.Application.Features.Orchards.Common.PlantPositionDistanceResult>>> CalculateDistancesAsync(
        NetTopologySuite.Geometries.LineString rowLineGeometry,
        IReadOnlyList<(Guid PositionId, int PositionCode, NetTopologySuite.Geometries.Point Coordinates)> positions,
        CancellationToken ct = default)
    {
        return Task.FromResult(Response);
    }
}

public sealed class FakePasswordHasher : IPasswordHasher
{
    public Func<string, string, PasswordCheckResult>? CustomVerification { get; set; }

    public string HashPassword(string password) => "hashed_" + password;

    public PasswordCheckResult VerifyHashedPassword(string hashedPassword, string providedPassword)
    {
        if (CustomVerification is not null)
        {
            return CustomVerification(hashedPassword, providedPassword);
        }

        return hashedPassword == "hashed_" + providedPassword
            ? PasswordCheckResult.Success
            : PasswordCheckResult.Failed;
    }
}

public sealed class FakeJwtTokenGenerator : IJwtTokenGenerator
{
    public Guid LastGeneratedSessionId { get; private set; }

    public (string Token, DateTimeOffset ExpiresAt) GenerateAccessToken(User user, Guid sessionId = default)
    {
        LastGeneratedSessionId = sessionId;
        return ("test_access_token_" + user.Id, DateTimeOffset.UtcNow.AddMinutes(15));
    }

    public string GenerateRefreshToken() => "raw_refresh_token_" + Guid.NewGuid();

    public string HashRefreshToken(string token) => "hash_" + token;
}

public sealed class FakeCurrentUser(Guid? userId = null, Guid? sessionId = null, IEnumerable<string>? roles = null) : ICurrentUser
{
    private readonly HashSet<string> _roles = new(roles ?? [], StringComparer.OrdinalIgnoreCase);

    public Guid Id => userId ?? throw new InvalidOperationException("User is not authenticated.");

    public Guid? IdOrNull => userId;

    public Guid SessionId { get; set; } = sessionId ?? Guid.NewGuid();

    public bool IsInRole(string role) => _roles.Contains(role);

    public void AddRole(string role) => _roles.Add(role);
}

public sealed class FakeLoginAttemptService : ILoginAttemptService
{
    public int LockoutMinutes { get; set; } = 15;
    public HashSet<string> LockedUsernames { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, int> FailCounts { get; } = new(StringComparer.OrdinalIgnoreCase);
    public int MaxAttempts { get; set; } = 5;
    public bool LockedByConcurrentRequest { get; set; }

    public Task<bool> IsLockedOutAsync(string normalizedUsername, CancellationToken ct = default)
    {
        return Task.FromResult(LockedUsernames.Contains(normalizedUsername));
    }

    public Task<LoginFailureResult> RecordFailureAsync(string normalizedUsername, CancellationToken ct = default)
    {
        var lockoutEnd = DateTimeOffset.UtcNow.AddMinutes(LockoutMinutes);

        if (LockedUsernames.Contains(normalizedUsername))
        {
            return Task.FromResult(LoginFailureResult.AlreadyLocked(lockoutEnd));
        }

        if (LockedByConcurrentRequest)
        {
            LockedUsernames.Add(normalizedUsername);
            return Task.FromResult(LoginFailureResult.AlreadyLocked(lockoutEnd));
        }

        FailCounts.TryGetValue(normalizedUsername, out var count);
        count++;
        FailCounts[normalizedUsername] = count;

        if (count >= MaxAttempts)
        {
            LockedUsernames.Add(normalizedUsername);
            return Task.FromResult(LoginFailureResult.LockedNow(lockoutEnd));
        }

        return Task.FromResult(LoginFailureResult.Counted());
    }

    public Task ResetAsync(string normalizedUsername, CancellationToken ct = default)
    {
        FailCounts.Remove(normalizedUsername);
        return Task.CompletedTask;
    }

    public Task<bool> TryUnlockAsync(string normalizedUsername, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (!LockedUsernames.Remove(normalizedUsername))
        {
            return Task.FromResult(false);
        }

        FailCounts.Remove(normalizedUsername);
        return Task.FromResult(true);
    }
}

public sealed class FakePasswordChangeGateService : IPasswordChangeGateService
{
    public HashSet<Guid> UsersMustChange { get; } = [];

    public Task SetMustChangePasswordAsync(Guid userId, CancellationToken ct = default)
    {
        UsersMustChange.Add(userId);
        return Task.CompletedTask;
    }

    public Task<bool> MustChangePasswordAsync(Guid userId, CancellationToken ct = default)
    {
        return Task.FromResult(UsersMustChange.Contains(userId));
    }

    public Task ClearMustChangePasswordAsync(Guid userId, CancellationToken ct = default)
    {
        UsersMustChange.Remove(userId);
        return Task.CompletedTask;
    }
}

public sealed class FakeTokenRevocationService : ITokenRevocationService
{
    public Dictionary<Guid, DateTimeOffset> RevocationCutoffs { get; } = [];
    public Dictionary<(Guid UserId, Guid SessionId), DateTimeOffset> RevokedSessions { get; } = [];

    public Task<bool> IsRevokedAsync(Guid userId, DateTimeOffset tokenCreatedAt, CancellationToken ct = default)
    {
        if (RevocationCutoffs.TryGetValue(userId, out var cutoff))
        {
            return Task.FromResult(tokenCreatedAt <= cutoff);
        }

        return Task.FromResult(false);
    }

    public Task RevokeAllAsync(Guid userId, DateTimeOffset revokedAt, CancellationToken ct = default)
    {
        RevocationCutoffs[userId] = revokedAt;
        return Task.CompletedTask;
    }

    public Task RevokeSessionAsync(Guid userId, Guid sessionId, DateTimeOffset revokedAt, CancellationToken ct = default)
    {
        RevokedSessions[(userId, sessionId)] = revokedAt;
        return Task.CompletedTask;
    }

    public Task<bool> IsSessionRevokedAsync(Guid userId, Guid sessionId, CancellationToken ct = default)
    {
        return Task.FromResult(RevokedSessions.ContainsKey((userId, sessionId)));
    }

    public Task<bool> IsAccessTokenRevokedAsync(Guid userId, Guid sessionId, long iatMs, CancellationToken ct = default)
    {
        if (RevokedSessions.ContainsKey((userId, sessionId)))
        {
            return Task.FromResult(true);
        }

        if (RevocationCutoffs.TryGetValue(userId, out var cutoff))
        {
            return Task.FromResult(iatMs <= cutoff.ToUnixTimeMilliseconds());
        }

        return Task.FromResult(false);
    }
}

public sealed class FakeDummyHashProvider : IDummyHashProvider
{
    public string DummyHash { get; set; } = "hashed_dummy_hash";
}

public sealed class FakeClientIpProvider(string clientIp = "127.0.0.1") : IClientIpProvider
{
    public string ClientIp { get; set; } = clientIp;
}

public sealed class FakePasswordResetRepository : IPasswordResetRepository
{
    public List<PasswordResetCoordination> Coordinations { get; } = [];
    public List<PasswordResetDelivery> Deliveries { get; } = [];

    public Task<PasswordResetCoordination?> GetCoordinationByUserIdAsync(Guid userId, CancellationToken ct = default)
    {
        return Task.FromResult(Coordinations.FirstOrDefault(c => c.UserId == userId));
    }

    public Task AddCoordinationAsync(PasswordResetCoordination coordination, CancellationToken ct = default)
    {
        Coordinations.Add(coordination);
        return Task.CompletedTask;
    }

    public Task AddDeliveryAsync(PasswordResetDelivery delivery, CancellationToken ct = default)
    {
        Deliveries.Add(delivery);
        return Task.CompletedTask;
    }

    public Task<PasswordResetDelivery?> GetPendingOrExpiredLeaseDeliveryAsync(DateTimeOffset utcNow, CancellationToken ct = default)
    {
        return Task.FromResult(Deliveries.FirstOrDefault(d =>
            d.Status == PasswordResetDeliveryStatus.Pending ||
            (d.Status == PasswordResetDeliveryStatus.Claimed && d.LeaseExpiresAtUtc < utcNow)));
    }

    public Task<PasswordResetDelivery?> GetDeliveryByIdAsync(Guid deliveryId, CancellationToken ct = default)
    {
        return Task.FromResult(Deliveries.FirstOrDefault(d => d.Id == deliveryId));
    }

    public Task<int> PurgeDiscardedDeliveriesAsync(DateTimeOffset olderThanUtc, int batchSize, CancellationToken ct = default)
    {
        var toRemove = Deliveries
            .Where(d => d.Status == PasswordResetDeliveryStatus.Discarded && d.CreatedAt < olderThanUtc)
            .OrderBy(d => d.CreatedAt)
            .Take(batchSize)
            .ToList();

        foreach (var item in toRemove)
        {
            Deliveries.Remove(item);
        }

        return Task.FromResult(toRemove.Count);
    }

    public async Task<PasswordResetBarrierResult> ExecuteWithActivationLockAsync(
        Guid userId,
        Guid deliveryId,
        int generation,
        int attemptNumber,
        string leaseOwner,
        DateTimeOffset utcNow,
        Func<Task<bool>> onLockAcquiredAndVerified,
        Func<int, Task>? whileHoldingLockHook = null,
        CancellationToken ct = default)
    {
        if (whileHoldingLockHook is not null)
        {
            await whileHoldingLockHook(1);
        }

        var activated = await onLockAcquiredAndVerified();
        return activated
            ? PasswordResetBarrierResult.Succeeded()
            : PasswordResetBarrierResult.ActivationFailed("TestActivationFailed");
    }
}

public sealed class FakePasswordResetCodeService : IPasswordResetCodeService
{
    public bool CheckCooldownResult { get; set; } = true;
    public PasswordResetVerifyResult VerifyResult { get; set; } = PasswordResetVerifyResult.Success;
    public bool ActivateResult { get; set; } = true;
    public bool IsActiveOrConsumedResult { get; set; }
    public List<(string Email, int Generation, int Attempt, string Hash)> PendingCodes { get; } = [];
    public List<string> ConsumedHashes { get; } = [];

    public Task<bool> TryAcquireCooldownAsync(string normalizedEmail, CancellationToken ct = default)
    {
        return Task.FromResult(CheckCooldownResult);
    }

    public Task<bool> SetPendingCodeAsync(string normalizedEmail, int generation, int attemptNumber, string codeHash, CancellationToken ct = default)
    {
        PendingCodes.Add((normalizedEmail, generation, attemptNumber, codeHash));
        return Task.FromResult(true);
    }

    public Task ClearPendingCodeAsync(string normalizedEmail, int generation, int attemptNumber, CancellationToken ct = default)
    {
        PendingCodes.RemoveAll(x => x.Email == normalizedEmail && x.Generation == generation && x.Attempt == attemptNumber);
        return Task.CompletedTask;
    }

    public Task<bool> ActivateCodeAsync(string normalizedEmail, int generation, int attemptNumber, CancellationToken ct = default)
    {
        return Task.FromResult(ActivateResult);
    }

    public Task<PasswordResetVerifyResult> VerifyAndConsumeCodeAsync(string normalizedEmail, string codeHash, CancellationToken ct = default)
    {
        ConsumedHashes.Add(codeHash);
        return Task.FromResult(VerifyResult);
    }

    public Task<bool> IsGenerationActiveOrConsumedAsync(string normalizedEmail, int generation, CancellationToken ct = default)
    {
        return Task.FromResult(IsActiveOrConsumedResult);
    }
}

public sealed class FakePlantPositionRepository : IPlantPositionRepository
{
    public List<PlantPosition> Positions { get; } = [];
    public Dictionary<Guid, byte[]> OriginalRowVersions { get; } = [];
    public int GetByIdCallCount { get; private set; }
    public int GetByRowIdCallCount { get; private set; }

    public Task<PlantPosition?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        GetByIdCallCount++;
        return Task.FromResult(Positions.FirstOrDefault(p => !p.IsDeleted && p.Id == id));
    }

    public Task<IReadOnlyList<PlantPosition>> GetByRowIdAsync(Guid rowId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        GetByRowIdCallCount++;
        IReadOnlyList<PlantPosition> list = Positions.Where(p => !p.IsDeleted && p.PlantingRowId == rowId).OrderBy(p => p.PositionCode).ToList();
        return Task.FromResult(list);
    }

    public Task<int> GetCountByRowIdAsync(Guid rowId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(Positions.Count(p => !p.IsDeleted && p.PlantingRowId == rowId));
    }

    public Task<int> GetMaxPositionCodeByRowIdAsync(Guid rowId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var matching = Positions.Where(p => !p.IsDeleted && p.PlantingRowId == rowId).ToList();
        return Task.FromResult(matching.Count > 0 ? matching.Max(p => p.PositionCode) : 0);
    }

    public Task<bool> HasSoftDeletedByRowIdAsync(Guid rowId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(Positions.Any(p => p.PlantingRowId == rowId && p.IsDeleted));
    }

    public Task AddAsync(PlantPosition plantPosition, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        Positions.Add(plantPosition);
        return Task.CompletedTask;
    }

    public Task AddRangeAsync(IEnumerable<PlantPosition> plantPositions, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        Positions.AddRange(plantPositions);
        return Task.CompletedTask;
    }

    public void Remove(PlantPosition plantPosition)
    {
        Positions.Remove(plantPosition);
    }

    public void RemoveRange(IEnumerable<PlantPosition> plantPositions)
    {
        foreach (var position in plantPositions.ToList())
        {
            Positions.Remove(position);
        }
    }

    public void SetOriginalRowVersion(PlantPosition plantPosition, byte[] rowVersion)
    {
        OriginalRowVersions[plantPosition.Id] = rowVersion;
    }
}

public sealed class FakePlantPositionQueries : IPlantPositionQueries
{
    public HQSCare.Domain.Common.Result<RowPreviewSnapshot> PreviewSnapshotResult { get; set; } = null!;
    public HQSCare.Domain.Common.Result<PlantPositionListResponse> PositionsListResult { get; set; } = null!;

    public Task<HQSCare.Domain.Common.Result<RowPreviewSnapshot>> GetRowPreviewSnapshotAsync(
        Guid orchardId,
        Guid zoneId,
        Guid rowId,
        Guid ownerId,
        CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(PreviewSnapshotResult);
    }

    public Task<HQSCare.Domain.Common.Result<PlantPositionListResponse>> GetPositionsListAsync(
        Guid orchardId,
        Guid zoneId,
        Guid rowId,
        Guid ownerId,
        CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(PositionsListResult);
    }
}

public sealed class FakeOrchardLayoutVersionRepository : IOrchardLayoutVersionRepository
{
    public List<OrchardLayoutVersion> Versions { get; } = [];
    public int? NextVersionNumberOverride { get; set; }
    public int? ManualVersionCountOverride { get; set; }

    public Task<OrchardLayoutVersion?> GetByIdAsync(Guid orchardId, Guid versionId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(Versions.FirstOrDefault(v => v.Id == versionId && v.MemberOrchardId == orchardId));
    }

    public Task<int> GetNextVersionNumberAsync(Guid orchardId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (NextVersionNumberOverride.HasValue)
        {
            return Task.FromResult(NextVersionNumberOverride.Value);
        }

        var existing = Versions.Where(v => v.MemberOrchardId == orchardId).Select(v => (int?)v.VersionNumber).Max() ?? 0;
        return Task.FromResult(existing + 1);
    }

    public Task<int> CountManualVersionsAsync(Guid orchardId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (ManualVersionCountOverride.HasValue)
        {
            return Task.FromResult(ManualVersionCountOverride.Value);
        }

        return Task.FromResult(Versions.Count(v =>
            v.MemberOrchardId == orchardId
            && v.SourceType == OrchardLayoutVersion.SourceTypeManual));
    }

    public Task AddAsync(OrchardLayoutVersion version, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        Versions.Add(version);
        return Task.CompletedTask;
    }

    public void Remove(OrchardLayoutVersion version)
    {
        Versions.Remove(version);
    }
}

public sealed class FakeOrchardLayoutSnapshotService(FakeOrchardLayoutVersionRepository? repository = null)
    : IOrchardLayoutSnapshotService
{
    public Result<OrchardLayoutVersion>? ForcedResult { get; set; }
    public List<OrchardLayoutVersion> CapturedVersions { get; } = [];
    public OrchardLayoutSnapshotPayload? PayloadTemplate { get; set; }
    public int CallCount { get; private set; }

    public async Task<Result<OrchardLayoutVersion>> CaptureAndStageSnapshotAsync(
        Guid orchardId,
        string versionName,
        string? notes,
        string sourceType,
        Guid? cropSeasonId,
        string? cropSeasonName,
        Guid? capturedByUserId,
        DateTimeOffset capturedAt,
        CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        CallCount++;

        if (ForcedResult is not null)
        {
            return ForcedResult;
        }

        var nextVersion = repository is not null
            ? await repository.GetNextVersionNumberAsync(orchardId, ct)
            : CapturedVersions.Count(v => v.MemberOrchardId == orchardId) + 1;

        var payload = PayloadTemplate ?? new OrchardLayoutSnapshotPayload(null, null, []);
        var bytes = OrchardLayoutSnapshotSerializer.Compress(payload);

        var version = OrchardLayoutVersion.Create(
            orchardId,
            nextVersion,
            versionName,
            notes,
            sourceType,
            cropSeasonId,
            cropSeasonName,
            capturedAt,
            capturedByUserId,
            zoneCount: payload.Zones.Count,
            rowCount: payload.Zones.Sum(z => z.RowCount),
            positionCount: payload.Zones.Sum(z => z.PositionCount),
            activePlantCount: payload.Zones.Sum(z => z.ActivePlantCount),
            boundaryAreaSquareMeters: payload.BoundaryAreaSquareMeters,
            compressedPayload: bytes);

        CapturedVersions.Add(version);
        if (repository is not null)
        {
            await repository.AddAsync(version, ct);
        }

        return Result.Success(version);
    }
}

public sealed class FakeCropSeasonQueries : ICropSeasonQueries
{
    public bool HasActivePlantsResult { get; set; } = true;
    public bool HasUnfinishedTasksForStageResult { get; set; }
    public CropSeasonDetailResponse? DetailResponse { get; set; }
    public PaginatedList<CropSeasonSummaryResponse>? PagedResponse { get; set; }

    public Task<CropSeasonDetailResponse?> GetByIdAsync(Guid id, Guid ownerId, CancellationToken ct = default) =>
        Task.FromResult(DetailResponse);

    public Task<PaginatedList<CropSeasonSummaryResponse>> GetPagedAsync(
        GetCropSeasonsPagedQuery query,
        Guid ownerId,
        CancellationToken ct = default) =>
        Task.FromResult(PagedResponse ?? new PaginatedList<CropSeasonSummaryResponse>([], 0, query.PageNumber, query.PageSize));

    public Task<bool> HasActivePlantsInZoneAsync(Guid zoneId, Guid varietyId, CancellationToken ct = default) =>
        Task.FromResult(HasActivePlantsResult);

    public Task<bool> HasUnfinishedTasksForStageAsync(Guid cropSeasonStageId, CancellationToken ct = default) =>
        Task.FromResult(HasUnfinishedTasksForStageResult);

    public Task<Guid?> GetOrchardOwnerIdByZoneAsync(Guid zoneId, CancellationToken ct = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<Guid>> GetSeasonIdsBelongingToZoneAsync(Guid zoneId, IReadOnlyList<Guid> seasonIds, CancellationToken ct = default) =>
        throw new NotSupportedException();

    public Task<CropSeasonComparisonResponse?> CompareSeasonsAsync(Guid zoneId, IReadOnlyList<Guid> seasonIds, CancellationToken ct = default) =>
        throw new NotSupportedException();

    public Task<CropSeasonProductionResultsResponse?> GetResultsAsync(Guid cropSeasonId, DateOnly asOfDate, CancellationToken ct = default) =>
        throw new NotSupportedException();

    public Task<Result<SeasonalCarePlanDetailResponse>> GetCarePlanOverviewAsync(
        Guid cropSeasonId, Guid ownerId, DateOnly todayVn, int maxExpectedCares = ICropSeasonQueries.OverviewExpectedCaresHardLimit, CancellationToken ct = default) =>
        throw new NotSupportedException();

    public Task<Result<PagedAdjustmentsResponse>> GetAdjustmentsHistoryAsync(
        Guid cropSeasonId, Guid ownerId, int limit, AdjustmentHistoryCursor? cursor, CancellationToken ct = default) =>
        throw new NotSupportedException();
}
