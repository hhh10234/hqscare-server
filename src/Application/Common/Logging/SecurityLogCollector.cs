using HQSCare.Application.Common.Interfaces;

namespace HQSCare.Application.Common.Logging;

internal sealed class SecurityLogCollector : ISecurityLogCollector
{
    private readonly List<Action> _actions = [];

    public void Enqueue(Action logAction)
    {
        ArgumentNullException.ThrowIfNull(logAction);
        _actions.Add(logAction);
    }

    public void Execute()
    {
        var actionsToRun = _actions.ToArray();
        _actions.Clear();
        foreach (var action in actionsToRun)
        {
            action();
        }
    }

    public void Clear()
    {
        _actions.Clear();
    }
}
