using System.Data;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace HQSCare.Infrastructure.Persistence.Services;

internal sealed class InputCoordinationTransactionManager(ApplicationDbContext context) : IInputCoordinationTransactionManager
{
    public async Task<Result<IInputCoordinationTransactionScope>> BeginAsync(Guid? campaignId, Guid? handoverId, CancellationToken ct)
    {
        if (handoverId.HasValue)
        {
            campaignId = await context.InputHandovers.AsNoTracking().Where(x => x.Id == handoverId.Value)
                .Select(x => (Guid?)x.InputCampaignId).FirstOrDefaultAsync(ct);
            if (!campaignId.HasValue)
            {
                return Result.Failure<IInputCoordinationTransactionScope>(InputHandoverErrors.NotFound(handoverId.Value));
            }
        }
        if (!campaignId.HasValue)
        {
            return Result.Failure<IInputCoordinationTransactionScope>(InputCoordinationErrors.InvalidRequest);
        }

        var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var previousTimeout = context.Database.GetCommandTimeout();
        try
        {
            // All FE-01 writers take the same parent lock before loading any decision-making data.
            context.Database.SetCommandTimeout(5);
            await context.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT 1 FROM InputCampaigns WITH (UPDLOCK, HOLDLOCK) WHERE Id = {campaignId.Value}", ct);
            return Result.Success<IInputCoordinationTransactionScope>(new Scope(transaction));
        }
        catch (SqlException ex) when (ex.Number is 1205 or 1222 or -2)
        {
            try
            {
                if (transaction.GetDbTransaction().Connection is not null)
                {
                    await transaction.RollbackAsync(CancellationToken.None);
                }
            }
            finally
            {
                await transaction.DisposeAsync();
            }
            return Result.Failure<IInputCoordinationTransactionScope>(CommonErrors.ConcurrencyConflict);
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
        finally
        {
            context.Database.SetCommandTimeout(previousTimeout);
        }
    }

    private sealed class Scope(IDbContextTransaction transaction) : IInputCoordinationTransactionScope
    {
        private bool _finished;
        public async Task<Result> CommitAsync(CancellationToken ct)
        {
            try
            {
                await transaction.CommitAsync(ct);
                _finished = true;
                return Result.Success();
            }
            catch (SqlException ex) when (ex.Number is 1205 or 1222)
            {
                return Result.Failure(CommonErrors.ConcurrencyConflict);
            }
        }
        public async Task RollbackAsync(CancellationToken ct)
        {
            if (_finished)
            {
                return;
            }

            try
            {
                if (transaction.GetDbTransaction().Connection is not null)
                {
                    await transaction.RollbackAsync(ct);
                }
            }
            finally
            {
                _finished = true;
            }
        }
        public async ValueTask DisposeAsync()
        {
            try
            {
                if (!_finished)
                {
                    await RollbackAsync(CancellationToken.None);
                }
            }
            finally
            {
                await transaction.DisposeAsync();
            }
        }
    }
}
