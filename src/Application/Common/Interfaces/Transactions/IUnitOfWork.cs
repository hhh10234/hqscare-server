using HQSCare.Domain.Common;

namespace HQSCare.Application.Common.Interfaces;

public interface IUnitOfWork
{
    Task<Result> SaveChangesAsync(CancellationToken ct = default);
}
