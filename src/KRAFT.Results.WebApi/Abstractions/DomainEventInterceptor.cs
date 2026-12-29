using System.Data.Common;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace KRAFT.Results.WebApi.Abstractions;

// Handlers run in their own scope and connection, so inside an explicit transaction they would wait on the rows the
// transaction holds; its events are published once it commits instead, and dropped when it rolls back.
internal sealed class DomainEventInterceptor(IDomainEventPublisher publisher) : SaveChangesInterceptor, IDbTransactionInterceptor
{
    private readonly List<IDomainEvent> _pending = [];

    public override async ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData,
        int result,
        CancellationToken cancellationToken = default)
    {
        if (eventData.Context is null)
        {
            return await base.SavedChangesAsync(eventData, result, cancellationToken);
        }

        List<IDomainEvent> domainEvents = eventData.Context.ChangeTracker
            .Entries<AggregateRoot>()
            .SelectMany(e => e.Entity.DomainEvents)
            .ToList();

        foreach (EntityEntry<AggregateRoot> entry in eventData.Context.ChangeTracker.Entries<AggregateRoot>())
        {
            entry.Entity.ClearDomainEvents();
        }

        _pending.AddRange(domainEvents);

        if (eventData.Context.Database.CurrentTransaction is null)
        {
            await PublishPendingAsync(cancellationToken);
        }

        return await base.SavedChangesAsync(eventData, result, cancellationToken);
    }

    // A transaction disposed without commit or rollback, as a retried one is, leaves nothing behind for the next.
    public ValueTask<DbTransaction> TransactionStartedAsync(DbConnection connection, TransactionEndEventData eventData, DbTransaction result, CancellationToken cancellationToken = default)
    {
        _pending.Clear();
        return ValueTask.FromResult(result);
    }

    public Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default) =>
        PublishPendingAsync(cancellationToken);

    public void TransactionRolledBack(DbTransaction transaction, TransactionEndEventData eventData) => _pending.Clear();

    public Task TransactionRolledBackAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        _pending.Clear();
        return Task.CompletedTask;
    }

    private async Task PublishPendingAsync(CancellationToken cancellationToken)
    {
        List<IDomainEvent> domainEvents = [.. _pending];
        _pending.Clear();

        foreach (IDomainEvent domainEvent in domainEvents)
        {
            await publisher.PublishAsync(domainEvent, cancellationToken);
        }
    }
}
