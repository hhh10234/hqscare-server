using HQSCare.Application.Features.Dashboards.Common.DTOs;

namespace HQSCare.Application.Features.Dashboards.Common;

public interface IRecordDetailQueries
{
    Task<SafeRecordDetailDto?> GetRecordDetailAsync(
        string recordType,
        Guid recordId,
        Guid userId,
        bool isCooperativeRepresentative,
        CancellationToken ct = default);
}
