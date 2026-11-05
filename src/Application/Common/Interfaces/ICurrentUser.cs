namespace HQSCare.Application.Common.Interfaces;

public interface ICurrentUser
{
    Guid Id { get; }
    Guid? IdOrNull { get; }
    Guid SessionId { get; }
    bool IsInRole(string role);
}
