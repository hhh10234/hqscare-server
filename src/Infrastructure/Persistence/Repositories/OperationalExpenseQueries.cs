using System.Linq.Expressions;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.OperationalExpenses;
using HQSCare.Application.Features.OperationalExpenses.DTOs;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class OperationalExpenseQueries(ApplicationDbContext context) : IOperationalExpenseQueries
{
    private static readonly Expression<Func<OperationalExpense, OperationalExpenseDto>> ToDto = x => new OperationalExpenseDto(
        x.Id,
        x.ExpenseDate,
        x.Amount,
        x.Category,
        x.Note,
        x.RelatedCareTaskId,
        x.RelatedCareTask != null ? (CareTaskType?)x.RelatedCareTask.TaskType : null,
        x.RelatedCareTask != null ? (DateOnly?)x.RelatedCareTask.ExecutionDate : null,
        x.RelatedZoneId,
        x.RelatedZone != null ? x.RelatedZone.ZoneName : null,
        x.RelatedCropSeasonId,
        x.RelatedCropSeason != null ? x.RelatedCropSeason.SeasonName : null,
        x.RowVersion);

    public async Task<PaginatedList<OperationalExpenseDto>> GetPagedAsync(
        Guid orchardId,
        DateOnly? fromDate,
        DateOnly? toDate,
        ExpenseCategory? category,
        int pageNumber,
        int pageSize,
        CancellationToken ct = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(pageNumber, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pageSize, 100);
        var offset = ((long)pageNumber - 1) * pageSize;
        if (offset > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(pageNumber), "Page offset exceeds the supported range.");
        }

        var query = context.OperationalExpenses
            .AsNoTracking()
            .Where(x => x.MemberOrchardId == orchardId);

        if (fromDate.HasValue)
        {
            query = query.Where(x => x.ExpenseDate >= fromDate.Value);
        }

        if (toDate.HasValue)
        {
            query = query.Where(x => x.ExpenseDate <= toDate.Value);
        }

        if (category.HasValue)
        {
            query = query.Where(x => x.Category == category.Value);
        }

        var count = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(x => x.ExpenseDate)
            .ThenByDescending(x => x.Id)
            .Skip((int)offset)
            .Take(pageSize)
            .Select(ToDto)
            .ToListAsync(ct);

        return new PaginatedList<OperationalExpenseDto>(items, count, pageNumber, pageSize);
    }

    public async Task<OperationalExpenseDto?> GetByIdAsync(
        Guid orchardId,
        Guid expenseId,
        CancellationToken ct = default)
    {
        return await context.OperationalExpenses
            .AsNoTracking()
            .Where(x => x.Id == expenseId && x.MemberOrchardId == orchardId)
            .Select(ToDto)
            .FirstOrDefaultAsync(ct);
    }
}
