using HQSCare.Domain.Common;

namespace HQSCare.Application.Common.Interfaces;

public interface IIngressUploadConcurrencyGate
{
    Task<Result<IAsyncDisposable>> TryEnterAsync(CancellationToken ct = default);
}
