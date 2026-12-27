using KRAFT.Results.WebApi.Features.Attempts;
using KRAFT.Results.WebApi.Features.Participations;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace KRAFT.Results.WebApi.Features.Meets.GetMeetStream;

// Raises the meet signal for each meet whose meet row, participations or attempts a committed save changed.
internal sealed class MeetChangeInterceptor(MeetChangeSignal signal) : CommittedChangeInterceptor
{
    protected override void Note(DbContext context, EntityEntry entry)
    {
        switch (entry.Entity)
        {
            // An added meet has no key yet, and no stream can be open for it.
            case Meet meet when entry.State is not EntityState.Added:
                NoteMeet(meet.MeetId);
                break;
            case Participation participation:
                NoteMeet(participation.MeetId);
                break;
            case Attempt attempt:
                NoteParticipation(context, attempt.ParticipationId);
                break;
        }
    }

    protected override void Raise(int meetId) => signal.Raise(meetId);

    protected override void RaiseAll() => signal.RaiseAll();
}
