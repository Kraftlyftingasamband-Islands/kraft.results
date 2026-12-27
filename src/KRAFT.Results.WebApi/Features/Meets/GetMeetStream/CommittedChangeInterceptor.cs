using System.Data.Common;

using KRAFT.Results.WebApi.Features.Participations;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace KRAFT.Results.WebApi.Features.Meets.GetMeetStream;

// Notes the meets a save changed and raises them once the save is committed: after the save itself, or, inside an
// explicit transaction, after its commit. A rolled back transaction raises nothing.
internal abstract class CommittedChangeInterceptor : ISaveChangesInterceptor, IDbTransactionInterceptor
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

    // Notes the meet of a changed entity, through NoteMeet, NoteParticipation or NoteAll.
    protected abstract void Note(DbContext context, EntityEntry entry);

    protected abstract void Raise(int meetId);

    protected abstract void RaiseAll();

    protected void NoteMeet(int meetId) => _pendingMeetIds.Add(meetId);

    // Without its participation tracked, the meet of a row that refers to it is unknown, so every open stream is told.
    protected void NoteParticipation(DbContext context, int participationId)
    {
        int? meetId = context.ChangeTracker.Entries<Participation>()
            .Where(p => p.Entity.ParticipationId == participationId)
            .Select(p => (int?)p.Entity.MeetId)
            .FirstOrDefault();

        if (meetId is int id)
        {
            _pendingMeetIds.Add(id);
            return;
        }

        _pendingAll = true;
    }

    private static bool IsChange(EntityEntry entry) =>
        entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted;

    private void NoteChanges(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        foreach (EntityEntry entry in context.ChangeTracker.Entries().Where(IsChange))
        {
            Note(context, entry);
        }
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
            RaiseAll();
        }
        else
        {
            foreach (int meetId in _pendingMeetIds)
            {
                Raise(meetId);
            }
        }

        DropPending();
    }
}
