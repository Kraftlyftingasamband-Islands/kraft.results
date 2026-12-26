using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.Enums;
using KRAFT.Results.WebApi.Features.Photos;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Meets.GetDetails;

internal sealed class GetMeetDetailsHandler(ResultsDbContext dbContext)
{
    public async Task<MeetDetails?> Handle(string slug, CancellationToken cancellationToken)
    {
        var raw = await dbContext.Set<Meet>()
            .Where(x => x.Slug == slug)
            .Select(x => new
            {
                MeetId = EF.Property<int>(x, "MeetId"),
                x.Title,
                x.Slug,
                Location = x.Location ?? string.Empty,
                Text = x.Text ?? string.Empty,
                x.StartDate,
                x.EndDate,
                x.Category,
                x.ResultModeId,
                x.CalcPlaces,
                x.IsInTeamCompetition,
                x.ShowBodyWeight,
                x.PublishedInCalendar,
                x.PublishedResults,
                x.RecordsPossible,
                x.IsRaw,
                x.ShowTeamPoints,
                x.IsInternational,
                x.RegistrationOpensOn,
                x.IsChampionship,
                x.AgeGroups,
                HasResults = x.Participations.Any(p => p.Attempts.Count > 0),
                PhotoCount = dbContext.Set<Photo>()
                    .Where(p => p.Meet!.Slug == slug)
                    .Where(p => p.ImageFilename != null)
                    .Count(p => p.ImageFilename != string.Empty),
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (raw is null)
        {
            return null;
        }

        DateOnly startDate = DateOnly.FromDateTime(raw.StartDate);
        DateOnly today = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        MeetRegistrationWindow registrationWindow = new(startDate, raw.RegistrationOpensOn);
        MeetDays days = new(startDate, DateOnly.FromDateTime(raw.EndDate));

        return new MeetDetails(
            raw.MeetId,
            raw.Title,
            raw.Slug,
            raw.Location,
            raw.Text,
            startDate,
            DateOnly.FromDateTime(raw.EndDate),
            raw.Category.ToDisplayName(),
            (int)raw.Category,
            ((ResultMode)raw.ResultModeId).ToString(),
            raw.CalcPlaces,
            raw.IsInTeamCompetition,
            raw.ShowBodyWeight,
            raw.PublishedInCalendar,
            raw.PublishedResults,
            raw.RecordsPossible,
            raw.IsRaw,
            raw.ShowTeamPoints,
            raw.Category.GetDisciplines(),
            raw.PhotoCount,
            days.IsUpcomingOn(today),
            raw.IsInternational,
            raw.RegistrationOpensOn,
            raw.IsChampionship,
            raw.AgeGroups,
            registrationWindow.IsOpenOn(today),
            registrationWindow.ShowsRegistrationsOn(today, raw.HasResults),
            days.IsOngoingOn(today));
    }
}
