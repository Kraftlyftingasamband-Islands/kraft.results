using KRAFT.Results.Contracts.Platforms;

namespace KRAFT.Results.WebApi.Features.Platforms;

// The times of a meet's groups (DOMAIN.md § Schedule): suggestions from the first start of each platform's part of the
// day, and the expected end. Each platform's part runs on its own; the weigh-in is shared by the whole part.
internal sealed class MeetTimetable(IReadOnlyList<LiftingGroup> groups, IReadOnlyDictionary<int, int> liftersByGroup, int lifts)
{
    private static readonly DayPart[] Parts = [DayPart.First, DayPart.Second];

    // The latest expected end across platforms and parts, from the stored starts.
    internal DateTime? ExpectedEnd =>
        Parts
            .SelectMany(OfPart)
            .Select(Timeline)
            .Where(t => t is not null)
            .Select(t => (DateTime?)t!.End)
            .Max();

    internal bool IsFirstOfItsPart(LiftingGroup group) =>
        OnPlatform(group.PlatformId, group.DayPart)[0].LiftingGroupId == group.LiftingGroupId;

    // The first group of a platform's part starts at a new time: the platform's part moves by the same amount, the
    // part's weigh-in and check follow its earliest start across platforms, and the times not set yet are suggested.
    internal void MoveFirstStart(LiftingGroup first, DateTime startsAt)
    {
        DateTime? partStartBefore = PartStart(first.DayPart);

        if (first.StartsAt is DateTime previous)
        {
            foreach (LiftingGroup group in OnPlatform(first.PlatformId, first.DayPart).Where(g => g != first))
            {
                group.ShiftStartBy(startsAt - previous);
            }
        }

        first.StartAt(startsAt);

        if (partStartBefore is DateTime before && PartStart(first.DayPart) is DateTime after && after != before)
        {
            foreach (LiftingGroup group in groups.Where(g => g.DayPart == first.DayPart))
            {
                group.ShiftPreparationBy(after - before);
            }
        }

        SuggestMissing();
    }

    // Fills every time not set yet from the first starts of the platforms' parts (DOMAIN.md § Schedule).
    internal void SuggestMissing()
    {
        DateTime? firstPartEnd = null;

        foreach (DayPart part in Parts)
        {
            DateTime? partEnd = null;

            foreach (IReadOnlyList<LiftingGroup> onPlatform in OfPart(part))
            {
                if (part == DayPart.Second && onPlatform[0].StartsAt is null && firstPartEnd is DateTime end)
                {
                    onPlatform[0].StartAt(end + PartTimeline.BetweenParts);
                }

                if (Timeline(onPlatform) is not PartTimeline timeline)
                {
                    continue;
                }

                for (int i = 0; i < onPlatform.Count; i++)
                {
                    if (onPlatform[i].StartsAt is null)
                    {
                        onPlatform[i].StartAt(timeline.Starts[i]);
                    }
                }

                partEnd = partEnd is DateTime latest && latest > timeline.End ? latest : timeline.End;
            }

            if (PartStart(part) is DateTime partStart)
            {
                PreparationTimes preparation = PreparationTimes.Before(partStart);

                foreach (LiftingGroup group in groups.Where(g => g.DayPart == part))
                {
                    group.SuggestPreparation(preparation);
                }
            }

            if (part == DayPart.First)
            {
                firstPartEnd = partEnd;
            }
        }
    }

    private DateTime? PartStart(DayPart part) =>
        groups.Where(g => g.DayPart == part).Select(g => g.StartsAt).Min();

    private PartTimeline? Timeline(IReadOnlyList<LiftingGroup> onPlatform) =>
        PartTimeline.Simulate([.. onPlatform.Select(g => new TimelineGroup(g.StartsAt, liftersByGroup.GetValueOrDefault(g.LiftingGroupId)))], lifts);

    private IEnumerable<IReadOnlyList<LiftingGroup>> OfPart(DayPart part) =>
        groups
            .Where(g => g.DayPart == part)
            .GroupBy(g => g.PlatformId)
            .Select(p => (IReadOnlyList<LiftingGroup>)[.. p.OrderBy(g => g.Number)]);

    private List<LiftingGroup> OnPlatform(int platformId, DayPart part) =>
        [.. groups.Where(g => g.PlatformId == platformId && g.DayPart == part).OrderBy(g => g.Number)];
}
