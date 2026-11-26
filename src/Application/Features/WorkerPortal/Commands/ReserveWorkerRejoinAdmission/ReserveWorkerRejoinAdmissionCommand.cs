using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.WorkerPortal.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.WorkerPortal.Commands.ReserveWorkerRejoinAdmission;

public sealed record ReserveWorkerRejoinAdmissionCommand(
    Guid TaskId,
    string AdmissionReceiptId,
    string TaskRowVersion) : ICommand<Result<WorkerRejoinAdmissionReservationDto>>;
