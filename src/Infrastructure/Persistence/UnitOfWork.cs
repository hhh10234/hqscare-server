using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence;

internal sealed class UnitOfWork(ApplicationDbContext context) : IUnitOfWork
{
    public async Task<Result> SaveChangesAsync(CancellationToken ct = default)
    {
        try
        {
            await context.SaveChangesAsync(ct);
            return Result.Success();
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }
        catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex))
        {
            return Result.Failure(await ResolveUniqueConflictAsync(ex, ct));
        }
    }

    private async Task<Error> ResolveUniqueConflictAsync(DbUpdateException exception, CancellationToken ct)
    {
        var sqlException = (SqlException)exception.InnerException!;
        if (sqlException.Message.Contains("'IX_FruitTypes_Code'", StringComparison.Ordinal))
        {
            var candidate = exception.Entries.Select(e => e.Entity).OfType<FruitType>().FirstOrDefault();
            if (candidate is not null)
            {
                var name = await context.FruitTypes.AsNoTracking()
                    .Where(f => f.Code == candidate.Code).Select(f => f.Name).FirstOrDefaultAsync(ct);
                if (name is not null)
                {
                    return FruitTypeErrors.CodeAlreadyExists(candidate.Code, name);
                }
            }
        }

        if (sqlException.Message.Contains("'IX_FruitTypes_Name'", StringComparison.Ordinal))
        {
            var candidate = exception.Entries.Select(e => e.Entity).OfType<FruitType>().FirstOrDefault();
            if (candidate is not null)
            {
                var existing = await context.FruitTypes.AsNoTracking()
                    .Where(f => f.Name == candidate.Name)
                    .Select(f => new { f.Name, f.Code }).FirstOrDefaultAsync(ct);
                if (existing is not null)
                {
                    return FruitTypeErrors.NameAlreadyExists(existing.Name, existing.Code);
                }
            }
        }

        if (sqlException.Message.Contains("'IX_MemberOrchards_OrchardCode'", StringComparison.Ordinal))
        {
            var candidate = exception.Entries.Select(e => e.Entity).OfType<MemberOrchard>().FirstOrDefault();
            if (candidate is not null)
            {
                var name = await context.MemberOrchards.AsNoTracking()
                    .Where(o => o.OrchardCode == candidate.OrchardCode)
                    .Select(o => o.OrchardName).FirstOrDefaultAsync(ct);
                if (name is not null)
                {
                    return MemberOrchardErrors.CodeAlreadyExists(candidate.OrchardCode, name);
                }
            }
        }

        if (sqlException.Message.Contains("'IX_Units_Code'", StringComparison.Ordinal))
        {
            var candidate = exception.Entries.Select(e => e.Entity).OfType<Unit>().FirstOrDefault();
            if (candidate is not null)
            {
                var name = await context.Units.AsNoTracking()
                    .Where(u => u.Code == candidate.Code).Select(u => u.Name).FirstOrDefaultAsync(ct);
                if (name is not null)
                {
                    return UnitErrors.CodeAlreadyExists(candidate.Code, name);
                }
            }
        }

        if (sqlException.Message.Contains("'UQ_Varieties_FruitType_Code'", StringComparison.Ordinal))
        {
            var candidate = exception.Entries.Select(e => e.Entity).OfType<Variety>().FirstOrDefault();
            if (candidate is not null)
            {
                var name = await context.Varieties.AsNoTracking()
                    .Where(v => v.FruitTypeId == candidate.FruitTypeId && v.Code == candidate.Code)
                    .Select(v => v.Name).FirstOrDefaultAsync(ct);
                if (name is not null)
                {
                    return VarietyErrors.CodeAlreadyExists(candidate.Code, name);
                }
            }
        }

        if (sqlException.Message.Contains("'IX_Zones_MemberOrchardId_ZoneCode'", StringComparison.Ordinal))
        {
            var candidate = exception.Entries.Select(e => e.Entity).OfType<Zone>().FirstOrDefault();
            if (candidate is not null)
            {
                return ZoneErrors.ZoneCodeAlreadyExists;
            }
        }

        if (sqlException.Message.Contains("'UQ_SeasonProductionSummaries_CropSeason'", StringComparison.Ordinal))
        {
            return SeasonProductionSummaryErrors.AlreadyPublished;
        }

        if (sqlException.Message.Contains("'UQ_Plants_ActivePlant_Per_Position'", StringComparison.Ordinal)
            && exception.Entries.Any(e => e.Entity is Plant))
        {
            return PlantErrors.ActivePlantAlreadyExistsAtPosition;
        }

        if (sqlException.Message.Contains("'UQ_Current_VarietyLifecycle_Orchard_Variety'", StringComparison.Ordinal))
        {
            var addedCandidate = exception.Entries
                .Where(e => e.State == EntityState.Added)
                .Select(e => e.Entity)
                .OfType<VarietyLifecycle>()
                .FirstOrDefault();

            if (addedCandidate is not null && addedCandidate.Version == 1)
            {
                return VarietyLifecycleErrors.ActiveLifecycleAlreadyExists;
            }

            return CommonErrors.ConcurrencyConflict;
        }

        if (sqlException.Message.Contains("'UQ_VarietyLifecycle_Orchard_Variety_Version'", StringComparison.Ordinal)
            && exception.Entries.Any(e => e.Entity is VarietyLifecycle))
        {
            return CommonErrors.ConcurrencyConflict;
        }

        return CommonErrors.UniqueConstraintViolation;
    }

    private static bool IsUniqueConstraintViolation(DbUpdateException ex)
    {
        if (ex.InnerException is SqlException sqlEx)
        {
            return sqlEx.Number is 2601 or 2627;
        }

        return false;
    }
}
