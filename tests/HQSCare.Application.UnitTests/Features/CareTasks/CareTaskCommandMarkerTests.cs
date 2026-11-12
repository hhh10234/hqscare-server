using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.CareTasks.Commands.CancelCareTask;
using HQSCare.Application.Features.CareTasks.Commands.CreateRoutineCareTask;
using HQSCare.Application.Features.CareTasks.Commands.RescheduleCareTask;
using HQSCare.Application.Features.CareTasks.Commands.UpdateCareTaskDetails;
using HQSCare.Application.Features.CareTasks.Commands.UpdateCareTaskNotes;
using HQSCare.Application.Features.CareTasks.DTOs;
using HQSCare.Domain.Common;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.CareTasks;

[TestFixture]
public sealed class CareTaskCommandMarkerTests
{
    [Test]
    public void CareTaskMutationCommands_ShouldImplementICommand()
    {
        Assert.Multiple(() =>
        {
            Assert.That(typeof(ICommand<Result<CreateCareTaskResponseDto>>).IsAssignableFrom(typeof(CreateRoutineCareTaskCommand)), Is.True);
            Assert.That(typeof(ICommand<Result<UpdateCareTaskDetailsResponseDto>>).IsAssignableFrom(typeof(UpdateCareTaskDetailsCommand)), Is.True);
            Assert.That(typeof(ICommand<Result<UpdateCareTaskNotesResponseDto>>).IsAssignableFrom(typeof(UpdateCareTaskNotesCommand)), Is.True);
            Assert.That(typeof(ICommand<Result<RescheduleCareTaskResponseDto>>).IsAssignableFrom(typeof(RescheduleCareTaskCommand)), Is.True);
            Assert.That(typeof(ICommand<Result<CancelCareTaskResponseDto>>).IsAssignableFrom(typeof(CancelCareTaskCommand)), Is.True);
        });
    }
}
