namespace HQSCare.Application.Common.Interfaces;

public interface ISecurityLogCollector
{
    void Enqueue(Action logAction);

    void Execute();

    void Clear();
}
