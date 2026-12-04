using System.Globalization;
using System.Text;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.InputCoordination;
using HQSCare.Application.Features.InputCoordination.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Errors;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class InputCoordinationExportQueries(ApplicationDbContext context, ICurrentUser currentUser)
    : IInputCoordinationExports
{
    public async Task<Result<CampaignExportDto>> ExportDemandSummaryAsync(Guid campaignId, CancellationToken ct)
    {
        if (!currentUser.IsInRole(Roles.CooperativeRepresentative) ||
            !await context.InputCampaigns.AsNoTracking().AnyAsync(c => c.Id == campaignId, ct))
        {
            return Result.Failure<CampaignExportDto>(InputCampaignErrors.NotFound(campaignId));
        }

        var file = new FileStream(Path.Combine(Path.GetTempPath(), $"hqscare-export-{Guid.NewGuid():N}.csv"),
            FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 4096, FileOptions.Asynchronous | FileOptions.DeleteOnClose);
        try
        {
            await using (var writer = new StreamWriter(file, new UTF8Encoding(true), leaveOpen: true))
            {
                await writer.WriteLineAsync("ItemId,ProductName,Unit,RequestedTotal,AllocatedTotal,PurchasedQuantity,SupplierReceivedTotal,HandedOverTotal,ConfirmedReceivedTotal,UnallocatedQuantity,RemainingSupplierStock".AsMemory(), ct);
                const int batchSize = 100;
                for (var offset = 0; ; offset += batchSize)
                {
                    var items = await context.CampaignItems.AsNoTracking().Where(x => x.InputCampaignId == campaignId)
                        .OrderBy(x => x.Id).Skip(offset).Take(batchSize)
                        .Select(InputCoordinationQueries.SummaryProjection).ToListAsync(ct);
                    foreach (var item in items)
                    {
                        var columns = new[] { item.Id.ToString(), Escape(item.ProductName), Escape(item.UnitName),
                            Number(item.RequestedTotal), Number(item.AllocatedTotal), Number(item.PurchasedQuantity),
                            Number(item.SupplierReceivedTotal), Number(item.HandedOverTotal), Number(item.ConfirmedReceivedTotal),
                            Number(item.UnallocatedQuantity), Number(item.RemainingSupplierStock) };
                        await writer.WriteLineAsync(string.Join(',', columns).AsMemory(), ct);
                    }
                    if (items.Count < batchSize)
                    {
                        break;
                    }
                }
                await writer.FlushAsync(ct);
            }
            file.Position = 0;
            return Result.Success(new CampaignExportDto(file, $"campaign-{campaignId}-demand-summary.csv", "text/csv; charset=utf-8"));
        }
        catch
        {
            await file.DisposeAsync();
            throw;
        }
    }

    private static string Number(decimal? value) => value?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;

    internal static string Escape(string value)
    {
        var trimmed = value.TrimStart();
        if (trimmed.Length > 0 && ("=+-@".Contains(trimmed[0]) || value[0] is '\t' or '\r' or '\n'))
        {
            value = "'" + value;
        }
        return "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
    }
}
