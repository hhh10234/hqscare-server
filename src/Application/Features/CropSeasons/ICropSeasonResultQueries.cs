using HQSCare.Application.Features.CropSeasons.DTOs;

namespace HQSCare.Application.Features.CropSeasons;

/// <summary>
/// Queries for crop season production results.
/// Returns null when the crop season does not exist; asOfDate is today in Vietnam time and closes the tool-spending period of a season that is not closed.
/// </summary>
public interface ICropSeasonResultQueries
{
    Task<CropSeasonProductionResultsDto?> GetResultsAsync(Guid cropSeasonId, DateOnly asOfDate, CancellationToken ct = default);
}
