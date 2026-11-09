namespace HQSCare.Application.Features.CareTasks.DTOs;

public sealed class UpdateCareTaskNotesResponseDto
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

    public UpdateCareTaskNotesResponseDto()
    {
    }

    public UpdateCareTaskNotesResponseDto(Func<string> rowVersionProvider)
    {
        _rowVersionProvider = rowVersionProvider;
    }
}
