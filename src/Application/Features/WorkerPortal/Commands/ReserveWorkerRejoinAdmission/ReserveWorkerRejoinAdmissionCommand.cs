using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.WorkerPortal.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.WorkerPortal.Commands.ReserveWorkerRejoinAdmission;

public sealed record ReserveWorkerRejoinAdmissionCommand(
    Guid TaskId,
    string AdmissionReceiptId,
    string TaskRowVersion) : ICommand<Result<WorkerRejoinAdmissionReservationResponse>>;
