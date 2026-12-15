using HQSCare.Application.Common.Messaging;
using HQSCare.Domain.Common;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace HQSCare.Infrastructure.Persistence.Interceptors;

internal sealed class DispatchDomainEventsInterceptor(IPublisher publisher) : SaveChangesInterceptor
{
    private readonly List<IDomainEvent> _pendingEvents = [];
    private bool _contractTransactionActive;

    public void BeginContractTransaction()
    {
        if (_contractTransactionActive)
        {
            throw new InvalidOperationException("A contract transaction is already active in this scope.");
        }
        _pendingEvents.Clear();
        _contractTransactionActive = true;
    }

    public Task CompleteContractTransactionAsync(CancellationToken ct = default)
    {
        _contractTransactionActive = false;
        return DispatchPendingEventsAsync(ct);
    }

    public void DiscardContractTransaction()
    {
        _contractTransactionActive = false;
        _pendingEvents.Clear();
    }

    public override InterceptionResult<int> SavingChanges(
        DbContextEventData eventData,
        InterceptionResult<int> result)
    {
        if (!_contractTransactionActive)
        {
            _pendingEvents.Clear();
        }
        CollectDomainEvents(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        if (!_contractTransactionActive)
        {
            _pendingEvents.Clear();
        }
        CollectDomainEvents(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD002:Avoid problematic synchronous waits", Justification = "Synchronous SaveChanges fallback in EF Core interceptor")]
    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        if (!_contractTransactionActive)
        {
            DispatchPendingEventsAsync(CancellationToken.None).GetAwaiter().GetResult();
        }
        return base.SavedChanges(eventData, result);
    }

    public override async ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData,
        int result,
        CancellationToken cancellationToken = default)
    {
        if (!_contractTransactionActive)
        {
            await DispatchPendingEventsAsync(cancellationToken);
        }
        return await base.SavedChangesAsync(eventData, result, cancellationToken);
    }

    public override void SaveChangesFailed(DbContextErrorEventData eventData)
    {
        _pendingEvents.Clear();
        base.SaveChangesFailed(eventData);
    }

    public override Task SaveChangesFailedAsync(
        DbContextErrorEventData eventData,
        CancellationToken cancellationToken = default)
    {
        _pendingEvents.Clear();
        return base.SaveChangesFailedAsync(eventData, cancellationToken);
    }

    public override InterceptionResult ThrowingConcurrencyException(
        ConcurrencyExceptionEventData eventData,
        InterceptionResult result)
    {
        _pendingEvents.Clear();
        return base.ThrowingConcurrencyException(eventData, result);
    }

    public override ValueTask<InterceptionResult> ThrowingConcurrencyExceptionAsync(
        ConcurrencyExceptionEventData eventData,
        InterceptionResult result,
        CancellationToken cancellationToken = default)
    {
        _pendingEvents.Clear();
        return base.ThrowingConcurrencyExceptionAsync(eventData, result, cancellationToken);
    }

    private void CollectDomainEvents(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        var entities = context.ChangeTracker
            .Entries<IHasDomainEvents>()
            .Where(e => e.Entity.DomainEvents.Count > 0)
            .Select(e => e.Entity)
            .ToList();

        foreach (var entity in entities)
        {
            _pendingEvents.AddRange(entity.DomainEvents);
            entity.ClearDomainEvents();
        }
    }

    private async Task DispatchPendingEventsAsync(CancellationToken cancellationToken)
    {
        if (_pendingEvents.Count == 0)
        {
            return;
        }

        var eventsToDispatch = _pendingEvents.ToList();
        _pendingEvents.Clear();

        foreach (var domainEvent in eventsToDispatch)
        {
            var notificationType = typeof(DomainEventNotification<>).MakeGenericType(domainEvent.GetType());
            var notification = Activator.CreateInstance(notificationType, domainEvent);

            if (notification is INotification mediatrNotification)
            {
                await publisher.Publish(mediatrNotification, cancellationToken);
            }
        }
    }
}
