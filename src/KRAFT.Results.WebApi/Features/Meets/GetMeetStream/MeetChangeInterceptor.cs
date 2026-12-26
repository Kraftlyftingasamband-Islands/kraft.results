using System.Data.Common;

using KRAFT.Results.WebApi.Features.Attempts;
using KRAFT.Results.WebApi.Features.Participations;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace KRAFT.Results.WebApi.Features.Meets.GetMeetStream;

// Raises the meet signal for each meet a save changed, once the save is committed: after the save itself, or,
// inside an explicit transaction, after its commit. A rolled back transaction raises nothing.
internal sealed class MeetChangeInterceptor(MeetChangeSignal signal) : ISaveChangesInterceptor, IDbTransactionInterceptor
{
    private readonly HashSet<int> _pendingMeetIds = [];
    private bool _pendingAll;

    public InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        NoteChanges(eventData.Context);
        return result;
    }

    public ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        NoteChanges(eventData.Context);
        return ValueTask.FromResult(result);
    }

    public int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        RaiseUnlessInTransaction(eventData.Context);
        return result;
    }

    public ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData,
        int result,
        CancellationToken cancellationToken = default)
    {
        RaiseUnlessInTransaction(eventData.Context);
        return ValueTask.FromResult(result);
    }

    public void SaveChangesFailed(DbContextErrorEventData eventData) => DropUnlessInTransaction(eventData.Context);

    public Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        DropUnlessInTransaction(eventData.Context);
        return Task.CompletedTask;
    }

    public void TransactionCommitted(DbTransaction transaction, TransactionEndEventData eventData) => RaisePending();

    public Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        RaisePending();
        return Task.CompletedTask;
    }

    public void TransactionRolledBack(DbTransaction transaction, TransactionEndEventData eventData) => DropPending();

    public Task TransactionRolledBackAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        DropPending();
        return Task.CompletedTask;
    }

    private static bool IsChange(EntityEntry entry) =>
        entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted;

    private static int? TrackedMeetIdOf(DbContext context, int participationId) =>
        context.ChangeTracker.Entries<Participation>()
            .Where(p => p.Entity.ParticipationId == participationId)
            .Select(p => (int?)p.Entity.MeetId)
            .FirstOrDefault();

    private void NoteChanges(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        foreach (EntityEntry entry in context.ChangeTracker.Entries().Where(IsChange))
        {
            switch (entry.Entity)
            {
                // An added meet has no key yet, and no stream can be open for it.
                case Meet meet when entry.State is not EntityState.Added:
                    _pendingMeetIds.Add(meet.MeetId);
                    break;
                case Participation participation:
                    _pendingMeetIds.Add(participation.MeetId);
                    break;
                case Attempt attempt:
                    NoteAttempt(context, attempt);
                    break;
            }
        }
    }

    private void NoteAttempt(DbContext context, Attempt attempt)
    {
        if (TrackedMeetIdOf(context, attempt.ParticipationId) is int meetId)
        {
            _pendingMeetIds.Add(meetId);
            return;
        }

        // Without its participation the attempt's meet is unknown, so every open meet stream is told.
        _pendingAll = true;
    }

    // A save outside an explicit transaction may commit in its own transaction, which TransactionCommitted
    // already raised for, or in a single statement without one.
    private void RaiseUnlessInTransaction(DbContext? context)
    {
        if (context?.Database.CurrentTransaction is null)
        {
            RaisePending();
        }
    }

    private void DropUnlessInTransaction(DbContext? context)
    {
        if (context?.Database.CurrentTransaction is null)
        {
            DropPending();
        }
    }

    private void DropPending()
    {
        _pendingMeetIds.Clear();
        _pendingAll = false;
    }

    private void RaisePending()
    {
        if (_pendingAll)
        {
            signal.RaiseAll();
        }
        else
        {
            foreach (int meetId in _pendingMeetIds)
            {
                signal.Raise(meetId);
            }
        }

        DropPending();
    }
}
