namespace HQSCare.Application.Features.CareTasks.DTOs;

public sealed class CareTaskActionResponseDto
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

    public CareTaskActionResponseDto()
    {
    }

    public CareTaskActionResponseDto(Func<string> rowVersionProvider)
    {
        _rowVersionProvider = rowVersionProvider;
    }
}
