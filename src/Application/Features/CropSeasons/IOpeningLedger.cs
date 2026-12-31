using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.CropSeasons;

public interface IOpeningLedger
{
    Task<SeasonOperation?> FindAsync(Guid key, CancellationToken ct);
    void Add(SeasonOperation operation);
}
