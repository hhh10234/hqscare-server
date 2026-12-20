using HQSCare.Application.Features.Dashboards.Contracts;

namespace HQSCare.Application.Features.Dashboards;

public interface IRecordDetailQueries
{
    Task<SafeRecordDetailResponse?> GetRecordDetailAsync(
        string recordType,
        Guid recordId,
        Guid userId,
        bool isCooperativeRepresentative,
        CancellationToken ct = default);
}
