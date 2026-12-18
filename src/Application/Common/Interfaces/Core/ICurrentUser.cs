using HQSCare.Application.Common.Security;
namespace HQSCare.Application.Common.Interfaces;

public interface ICurrentUser
{
    Guid Id { get; }
    Guid? IdOrNull { get; }
    Guid SessionId { get; }
    ActorContext ActorContext => IdOrNull.HasValue ? ActorContext.User(IdOrNull.Value, SessionId) : ActorContext.Anonymous;
    bool IsInRole(string role);
}
