using KRAFT.Results.WebApi.Features.Attempts;
using KRAFT.Results.WebApi.Features.Meets.GetMeetStream;
using KRAFT.Results.WebApi.Features.Participations;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace KRAFT.Results.WebApi.Features.Platforms.Live;

// Raises the platform signal for each meet whose platforms, sessions, groups, participations, attempts or requested
// weights a committed save changed.
internal sealed class PlatformChangeInterceptor(PlatformChangeSignal signal) : CommittedChangeInterceptor
{
    protected override void Note(DbContext context, EntityEntry entry)
    {
        switch (entry.Entity)
        {
            case Platform platform:
                NoteMeet(platform.MeetId);
                break;
            case LiftingSession session:
                NoteMeet(session.MeetId);
                break;
            case LiftingGroup group:
                NoteMeet(group.MeetId);
                break;
            case Participation participation:
                NoteMeet(participation.MeetId);
                break;
            case Attempt attempt:
                NoteParticipation(context, attempt.ParticipationId);
                break;
            case RequestedWeight requested:
                NoteParticipation(context, requested.ParticipationId);
                break;
        }
    }

    protected override void Raise(int meetId) => signal.Raise(meetId);

    protected override void RaiseAll() => signal.RaiseAll();
}
