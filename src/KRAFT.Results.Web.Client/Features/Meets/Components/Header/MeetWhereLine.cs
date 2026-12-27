using KRAFT.Results.Contracts.Meets;

namespace KRAFT.Results.Web.Client.Features.Meets.Components.Header;

// The meet's dates, then its place when it has one, as in "15.03.2025, Reykjavík". Once a published schedule sets
// the first start, the start date carries its time, as in "24.04.2027 kl. 11:00, Digranes".
public static class MeetWhereLine
{
    public static string For(MeetDetails meet) => For(meet, firstStart: null);

    public static string For(MeetDetails meet, DateTime? firstStart)
    {
        ArgumentNullException.ThrowIfNull(meet);

        return WithLocation(Dates(meet, firstStart), meet.Location);
    }

    public static string WithLocation(string dates, string? location) =>
        string.IsNullOrWhiteSpace(location) ? dates : $"{dates}, {location}";

    private static string Dates(MeetDetails meet, DateTime? firstStart)
    {
        string start = firstStart is DateTime startsAt
            ? $"{DisplayFormat.Date(meet.StartDate)} kl. {DisplayFormat.Time(startsAt)}"
            : DisplayFormat.Date(meet.StartDate);

        return meet.EndDate is DateOnly endDate && endDate != meet.StartDate
            ? $"{start} - {DisplayFormat.Date(endDate)}"
            : start;
    }
}
