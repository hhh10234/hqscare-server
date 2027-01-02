namespace HQSCare.Application.Common.Interfaces;

public interface IOrchardBoundaryLock
{
    Task<bool> AcquireAsync(CancellationToken ct = default);
}
