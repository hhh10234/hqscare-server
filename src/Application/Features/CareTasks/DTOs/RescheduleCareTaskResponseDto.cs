namespace HQSCare.Application.Features.CareTasks.DTOs;

public sealed class RescheduleCareTaskResponseDto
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

    public RescheduleCareTaskResponseDto()
    {
    }

    public RescheduleCareTaskResponseDto(Func<string> rowVersionProvider)
    {
        _rowVersionProvider = rowVersionProvider;
    }
}
