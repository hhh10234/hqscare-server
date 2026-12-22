using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.CareTasks.Contracts;

public sealed class CancelCareTaskResponse
{
    private readonly Func<string>? _rowVersionProvider;
    private string _rowVersion = string.Empty;

    public Guid Id { get; init; }
    public CareTaskStatus Status { get; init; }
    public string CancellationReason { get; init; } = string.Empty;
    public string RowVersion
    {
        get => _rowVersionProvider is null ? _rowVersion : _rowVersionProvider();
        init => _rowVersion = value;
    }

    public CancelCareTaskResponse()
    {
    }

    public CancelCareTaskResponse(Func<string> rowVersionProvider)
    {
        _rowVersionProvider = rowVersionProvider;
    }
}

public sealed class CareTaskActionResponse
{
    private readonly Func<string>? _rowVersionProvider;
    private string _rowVersion = string.Empty;

    public Guid Id { get; init; }
    public string Status { get; init; } = string.Empty;
    public DateTimeOffset? StartedAt { get; init; }
    public DateTimeOffset? CompletedAt { get; init; }
    public DateTimeOffset? VerifiedAt { get; init; }
    public DateOnly? NextExpectedDate { get; init; }

    public string RowVersion
    {
        get => _rowVersionProvider is null ? _rowVersion : _rowVersionProvider();
        init => _rowVersion = value;
    }

    public CareTaskActionResponse()
    {
    }

    public CareTaskActionResponse(Func<string> rowVersionProvider)
    {
        _rowVersionProvider = rowVersionProvider;
    }
}

public sealed class CreateCareTaskResponse
{
    private readonly Func<string>? _rowVersionProvider;
    private string _rowVersion = string.Empty;

    public Guid Id { get; init; }
    public CareTaskStatus Status { get; init; }
    public IReadOnlyList<TaskResourceShortageWarningResponse> ShortageWarnings { get; init; } = [];
    public string RowVersion
    {
        get => _rowVersionProvider is null ? _rowVersion : _rowVersionProvider();
        init => _rowVersion = value;
    }

    public CreateCareTaskResponse()
    {
    }

    public CreateCareTaskResponse(Func<string> rowVersionProvider)
    {
        _rowVersionProvider = rowVersionProvider;
    }
}

public sealed class RescheduleCareTaskResponse
{
    private readonly Func<string>? _rowVersionProvider;
    private string _rowVersion = string.Empty;

    public Guid Id { get; init; }
    public DateOnly ExecutionDate { get; init; }
    public string RowVersion
    {
        get => _rowVersionProvider is null ? _rowVersion : _rowVersionProvider();
        init => _rowVersion = value;
    }

    public RescheduleCareTaskResponse()
    {
    }

    public RescheduleCareTaskResponse(Func<string> rowVersionProvider)
    {
        _rowVersionProvider = rowVersionProvider;
    }
}

public sealed record TaskResourceShortageWarningResponse
{
    public Guid InventoryItemId { get; init; }
    public decimal ShortageQuantity { get; init; }
}

public sealed class UpdateCareTaskDetailsResponse
{
    private readonly Func<string>? _rowVersionProvider;
    private string _rowVersion = string.Empty;

    public Guid Id { get; init; }
    public IReadOnlyList<TaskResourceShortageWarningResponse> ShortageWarnings { get; init; } = [];
    public string RowVersion
    {
        get => _rowVersionProvider is null ? _rowVersion : _rowVersionProvider();
        init => _rowVersion = value;
    }

    public UpdateCareTaskDetailsResponse()
    {
    }

    public UpdateCareTaskDetailsResponse(Func<string> rowVersionProvider)
    {
        _rowVersionProvider = rowVersionProvider;
    }
}

public sealed class UpdateCareTaskNotesResponse
{
    private readonly Func<string>? _rowVersionProvider;
    private string _rowVersion = string.Empty;

    public Guid Id { get; init; }
    public string? Notes { get; init; }
    public string RowVersion
    {
        get => _rowVersionProvider is null ? _rowVersion : _rowVersionProvider();
        init => _rowVersion = value;
    }

    public UpdateCareTaskNotesResponse()
    {
    }

    public UpdateCareTaskNotesResponse(Func<string> rowVersionProvider)
    {
        _rowVersionProvider = rowVersionProvider;
    }
}
