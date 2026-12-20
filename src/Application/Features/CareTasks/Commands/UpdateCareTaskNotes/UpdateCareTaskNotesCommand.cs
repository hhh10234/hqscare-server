using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.CareTasks.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.CareTasks.Commands.UpdateCareTaskNotes;

public sealed record UpdateCareTaskNotesCommand(
    Guid Id,
    string? Notes,
    string RowVersion
) : ICommand<Result<UpdateCareTaskNotesResponse>>;
