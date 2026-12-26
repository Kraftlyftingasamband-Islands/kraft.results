using KRAFT.Results.Contracts.Meets;

namespace KRAFT.Results.Web.Client.Features.Meets.Components.Header;

// The meet's dates, then its place when it has one, as in "15.03.2025, Reykjavík".
public static class MeetWhereLine
{
    public static string For(MeetDetails meet)
    {
        ArgumentNullException.ThrowIfNull(meet);

        return WithLocation(Dates(meet), meet.Location);
    }

    public static string WithLocation(string dates, string? location) =>
        string.IsNullOrWhiteSpace(location) ? dates : $"{dates}, {location}";

    private static string Dates(MeetDetails meet) =>
        meet.EndDate is DateOnly endDate && endDate != meet.StartDate
            ? $"{DisplayFormat.Date(meet.StartDate)} - {DisplayFormat.Date(endDate)}"
            : DisplayFormat.Date(meet.StartDate);
}
