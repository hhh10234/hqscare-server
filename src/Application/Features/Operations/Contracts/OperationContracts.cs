using System.Text.Json.Serialization;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.Operations.Contracts;

public sealed record TaskChoice(Guid TaskId, Guid? TargetActionId, string? CancellationReason);

public sealed record ActionDueDate(Guid ActionId, DateOnly DueDate);
public sealed record ClauseSource(string Code, string Clause, bool Mandatory);
public sealed record OperationInput(
    Guid RequestId, string Kind, string Reference,
    Guid? ParentId = null, Guid? SubjectId = null, Guid? DestinationId = null,
    Guid? AssignedVerifierId = null, string? Scope = null, string? Version = null,
    string? Code = null, string? Detail = null, DateOnly? From = null, DateOnly? Through = null,
    bool Required = false, decimal? Kilograms = null, decimal? Amount = null, decimal? UnitPrice = null,
    string? Revision = null, IReadOnlyList<TaskChoice>? Choices = null,
    IReadOnlyList<ActionDueDate>? Dates = null, Guid? HandlerId = null, string? Severity = null,
    string? GroupCode = null, IReadOnlyList<ClauseSource>? Clauses = null, Guid? SourceId = null);

public sealed record OperationOption(Guid Id, string Caption);
public sealed record OperationReceipt(Guid RequestId, string Kind, DateTimeOffset RecordedAt, string Outcome);
public sealed record OperationRow(Guid Id, string Kind, DateTimeOffset RecordedAt, string Reference,
    string Outcome, Guid? ParentId, Guid? SubjectId, string? Version, string? Code,
    DateOnly? From, DateOnly? Through, decimal? Kilograms, bool CanVerify, string? Detail,
    string? Severity, bool CanHandle, string? GroupCode, string? Scope, bool Required, Guid? DestinationId)
{
    public string? CertificateStatus { get; init; }
    public bool? CurrentMayClaim { get; init; }
}
public sealed record OperationTask(Guid Id, string Status, string Caption, bool CanCancel, bool NeedsMapping);
public sealed record OperationAction(Guid Id, Guid ProtocolId, string Caption);
public sealed record TraceNode(Guid Id, string Caption, decimal AvailableKg, bool Held, Guid[] Sources,
    [property: JsonConverter(typeof(JsonStringEnumConverter<PhiAssessmentStatus>))] PhiAssessmentStatus PhiStatus);
public sealed record Investigation(Guid AlertId, Guid LotId, string LotCode, bool Completed);
public sealed record SeasonWorkspace(
    string Season, bool IsCooperative, string Revision, string CurrentProtocol,
    IReadOnlyList<OperationOption> Protocols, IReadOnlyList<OperationAction> Actions,
    IReadOnlyList<OperationTask> Tasks, IReadOnlyList<OperationOption> Reviewers,
    IReadOnlyList<OperationOption> Harvests, IReadOnlyList<OperationOption> Deliveries,
    IReadOnlyList<OperationOption> Grades, IReadOnlyList<OperationOption> Products,
    IReadOnlyList<OperationRow> History, decimal? Revenue, bool OnHold,
    IReadOnlyList<TraceNode> Trace, IReadOnlyList<Investigation> Investigations,
    IReadOnlyList<OperationOption> OtherSources, IReadOnlyList<OperationOption> DueActions,
    int VerifiedCount, int MandatoryCount, IReadOnlyList<OperationOption>? Successors = null);
