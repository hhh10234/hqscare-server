namespace HQSCare.Application.Features.CareTasks.DTOs;

public sealed class UpdateCareTaskDetailsResponseDto
{
    private readonly Func<string>? _rowVersionProvider;
    private string _rowVersion = string.Empty;

    public Guid Id { get; init; }
    public IReadOnlyList<TaskResourceShortageWarningDto> ShortageWarnings { get; init; } = [];
    public string RowVersion
    {
        get => _rowVersionProvider is null ? _rowVersion : _rowVersionProvider();
        init => _rowVersion = value;
    }

    public UpdateCareTaskDetailsResponseDto()
    {
    }

    public UpdateCareTaskDetailsResponseDto(Func<string> rowVersionProvider)
    {
        _rowVersionProvider = rowVersionProvider;
    }
}
