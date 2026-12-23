using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Athletes.ClubHistory;
using KRAFT.Results.WebApi.Features.Clubs;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.ValueObjects;

namespace KRAFT.Results.WebApi.Features.Athletes;

internal sealed class Athlete : AggregateRoot
{
    // For EF core
    private Athlete()
    {
    }

    public int AthleteId { get; private set; }

    public string Firstname { get; private set; } = default!;

    public string Lastname { get; private set; } = default!;

    public string Slug { get; private set; } = default!;

    public DateOnly? DateOfBirth { get; private set; } = default!;

    public Gender Gender { get; private set; } = default!;

    public DateTime CreatedOn { get; private set; }

    public DateTime ModifiedOn { get; private set; }

    public string? ProfileImageFilename { get; private set; }

    public string ModifiedBy { get; private set; } = default!;

    public string CreatedBy { get; private set; } = default!;

    public Country Country { get; private set; } = Country.Iceland;

    public ICollection<Participation> Participations { get; } = [];

    public ICollection<Ban> Bans { get; } = [];

    public ICollection<ClubHistoryEntry> ClubHistory { get; } = [];

    internal static Result<Athlete> Create(User creator, string firstName, string lastName, string gender, Country country, DateOnly? dateOfBirth, Club club)
    {
        if (string.IsNullOrWhiteSpace(firstName))
        {
            return AthleteErrors.FirstNameIsEmpty;
        }

        if (string.IsNullOrWhiteSpace(lastName))
        {
            return AthleteErrors.LastNameIsEmpty;
        }

        if (!Gender.TryParse(gender, out Gender? parsedGender))
        {
            return AthleteErrors.InvalidGender;
        }

        if (dateOfBirth.HasValue && dateOfBirth.Value > DateOnly.FromDateTime(DateTime.UtcNow))
        {
            return AthleteErrors.DateOfBirthInFuture;
        }

        Athlete athlete = new()
        {
            Firstname = firstName,
            Lastname = lastName,
            Gender = parsedGender,
            DateOfBirth = dateOfBirth,
            Country = country,
            Slug = ValueObjects.Slug.Create($"{firstName} {lastName}"),
            CreatedOn = DateTime.UtcNow,
            CreatedBy = creator.Username,
        };

        athlete.ClubHistory.Add(ClubHistoryEntry.Create(club, new DateOnly(DateTime.UtcNow.Year, 1, 1)));

        athlete.Raise(new AthleteCreatedEvent(athlete));

        return athlete;
    }

    internal void AddBan(Ban ban)
    {
        Bans.Add(ban);
        Raise(new BanAddedEvent(AthleteId, ban.FromDate, ban.ToDate));
    }

    internal bool HasActiveBan(DateOnly date)
    {
        return Bans.Any(ban =>
            date >= DateOnly.FromDateTime(ban.FromDate)
            && date <= DateOnly.FromDateTime(ban.ToDate));
    }

    internal bool IsEligibleForRecord(DateOnly meetDate)
    {
        return !HasActiveBan(meetDate);
    }

    internal Result Update(User modifier, string firstName, string lastName, string gender, Country country, DateOnly? dateOfBirth, Club? club)
    {
        if (string.IsNullOrWhiteSpace(firstName))
        {
            return AthleteErrors.FirstNameIsEmpty;
        }

        if (string.IsNullOrWhiteSpace(lastName))
        {
            return AthleteErrors.LastNameIsEmpty;
        }

        if (!Gender.TryParse(gender, out Gender? parsedGender))
        {
            return AthleteErrors.InvalidGender;
        }

        if (dateOfBirth.HasValue && dateOfBirth.Value > DateOnly.FromDateTime(DateTime.UtcNow))
        {
            return AthleteErrors.DateOfBirthInFuture;
        }

        bool resultInputsChanged = DateOfBirth != dateOfBirth
            || Country != country
            || Gender != parsedGender;

        Firstname = firstName;
        Lastname = lastName;
        Slug = ValueObjects.Slug.Create($"{firstName} {lastName}");
        Gender = parsedGender;
        DateOfBirth = dateOfBirth;
        Country = country;
        ModifiedOn = DateTime.UtcNow;
        ModifiedBy = modifier.Username;

        if (club is not null)
        {
            ChangeClub(club, DateOnly.FromDateTime(DateTime.UtcNow));
        }

        if (resultInputsChanged)
        {
            Raise(new AthleteResultInputsChangedEvent(AthleteId));
        }

        return Result.Success();
    }

    internal int? ClubIdOn(DateOnly date) =>
        ClubHistory
            .Where(e => e.StartDate <= date)
            .OrderByDescending(e => e.StartDate)
            .Select(e => (int?)e.ClubId)
            .FirstOrDefault();

    // Records the club from today without leaving two entries in a row with the same club.
    internal void ChangeClub(Club club, DateOnly today)
    {
        if (ClubIdOn(today) == club.ClubId)
        {
            return;
        }

        ClubHistoryEntry? entryToday = ClubHistory.FirstOrDefault(e => e.StartDate == today);

        if (entryToday is null)
        {
            ClubHistory.Add(ClubHistoryEntry.Create(club, today));
        }
        else
        {
            entryToday.ChangeClub(club);
        }

        if (ClubIdOn(today.AddDays(-1)) == club.ClubId)
        {
            ClubHistory.Remove(ClubHistory.Single(e => e.StartDate == today));
        }

        ClubHistoryEntry? next = ClubHistory
            .Where(e => e.StartDate > today)
            .OrderBy(e => e.StartDate)
            .FirstOrDefault();

        if (next is not null && next.ClubId == club.ClubId)
        {
            ClubHistory.Remove(next);
        }
    }
}
