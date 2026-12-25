using HQSCare.Application.Features.SupplyRequests.Commands.ChangeSupplyRequest;
using HQSCare.Application.Features.SupplyRequests.Commands.CreateSupplyRequest;
using HQSCare.Application.Features.SupplyRequests.Commands.UpdateSupplyRequest;

namespace HQSCare.Application.Features.SupplyRequests.Contracts;

public sealed record ChangeSupplyRequestBody(byte[] RowVersion, string? Reason, IReadOnlyList<ChangeSupplyRequestItem> Items);

public sealed record CloseSupplyRequestBody(byte[] RowVersion, string? Reason);

public sealed record CreateSupplyRequestBody(string RequestCode, string? Notes, IReadOnlyList<CreateSupplyRequestItem> Items);

public sealed record PublishSupplyRequestBody(byte[] RowVersion);

// RemovedItemIds: draft rows to delete; a row that is neither listed nor removed stays as it is.
public sealed record UpdateSupplyRequestBody(byte[] RowVersion, string? Notes, IReadOnlyList<UpdateSupplyRequestItem> Items,
    IReadOnlyList<Guid>? RemovedItemIds = null);
