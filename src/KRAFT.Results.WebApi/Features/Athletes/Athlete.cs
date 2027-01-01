using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Athletes.ClubHistory;
using KRAFT.Results.WebApi.Features.Clubs;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.Features.Users;
using KRAFT.Results.WebApi.ValueObjects;

namespace KRAFT.Results.WebApi.Features.Athletes;

internal sealed class Athlete : AggregateRoot
{
    internal const int SlugMaxLength = 50;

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

    public Kennitala? Kennitala { get; private set; }

    public ICollection<Participation> Participations { get; } = [];

    public ICollection<Ban> Bans { get; } = [];

    public ICollection<ClubHistoryEntry> ClubHistory { get; } = [];

    internal static Result<Athlete> Create(User creator, string firstName, string lastName, string gender, Country country, DateOnly? dateOfBirth, Club club, DateOnly clubStartDate) =>
        Create(creator, firstName, lastName, gender, country, dateOfBirth, kennitala: null, club, clubStartDate, clubEnteredStartDate: false, takenSlugs: new HashSet<string>());

    // A lifter added to a club with a kennitala: the date of birth comes from the kennitala. A joining date a club
    // admin entered is marked for KRAFT (DOMAIN.md § Club history).
    // A lifter may share a name with an athlete born on another day, so the slug takes the first free suffix.
    internal static Result<Athlete> CreateForClub(User creator, Kennitala kennitala, string firstName, string lastName, string gender, Country country, Club club, DateOnly clubStartDate, bool enteredByClub, IReadOnlySet<string> takenSlugs) =>
        Create(creator, firstName, lastName, gender, country, kennitala.DateOfBirth, kennitala, club, clubStartDate, clubEnteredStartDate: enteredByClub, takenSlugs);

    internal static ValueObjects.Slug BaseSlug(string firstName, string lastName) =>
        ValueObjects.Slug.Create($"{firstName} {lastName}");

    internal Result<Ban> AddBan(User modifier, DateOnly from, DateOnly to)
    {
        Result<Ban> result = Ban.Create(AthleteId, from, to);

        if (result.IsFailure)
        {
            return result;
        }

        if (Bans.Any(b => b.HasPeriod(from, to)))
        {
            return BanErrors.Duplicate;
        }

        Bans.Add(result.FromResult());
        MarkModified(modifier);
        Raise(new BansChangedEvent(AthleteId, from, to));

        return result;
    }

    // An unchanged period is raised too, which applies a ban that never recalculated any results.
    internal Result CorrectBan(User modifier, int banId, DateOnly from, DateOnly to)
    {
        Ban? ban = Bans.FirstOrDefault(b => b.BanId == banId);

        if (ban is null)
        {
            return BanErrors.NotFound;
        }

        Result period = Ban.CheckPeriod(from, to);

        if (period.IsFailure)
        {
            return period;
        }

        if (Bans.Any(b => b != ban && b.HasPeriod(from, to)))
        {
            return BanErrors.Duplicate;
        }

        BansChangedEvent before = new(AthleteId, ban.From, ban.To);
        BansChangedEvent after = new(AthleteId, from, to);
        Result corrected = ban.Correct(from, to);

        if (corrected.IsFailure)
        {
            return corrected;
        }

        MarkModified(modifier);
        Raise(before);

        if (after != before)
        {
            Raise(after);
        }

        return Result.Success();
    }

    internal Result RemoveBan(User modifier, int banId)
    {
        Ban? ban = Bans.FirstOrDefault(b => b.BanId == banId);

        if (ban is null)
        {
            return BanErrors.NotFound;
        }

        Bans.Remove(ban);
        MarkModified(modifier);
        Raise(new BansChangedEvent(AthleteId, ban.From, ban.To));

        return Result.Success();
    }

    internal bool HasActiveBan(DateOnly date)
    {
        return Bans.Any(ban => date >= ban.From && date <= ban.To);
    }

    internal bool IsEligibleForRecord(DateOnly meetDate)
    {
        return !HasActiveBan(meetDate);
    }

    internal Result Update(User modifier, string firstName, string lastName, string gender, Country country, DateOnly? dateOfBirth)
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

        if (resultInputsChanged)
        {
            Raise(new AthleteResultInputsChangedEvent(AthleteId));
        }

        return Result.Success();
    }

    // Who may set, change or remove the kennitala is decided by the caller (DOMAIN.md § Kennitala).
    internal Result SetKennitala(User modifier, Kennitala? kennitala)
    {
        if (kennitala is not null && DateOfBirth is DateOnly dateOfBirth && dateOfBirth != kennitala.DateOfBirth)
        {
            return KennitalaErrors.DateOfBirthMismatch;
        }

        bool fillsDateOfBirth = kennitala is not null && DateOfBirth is null;

        Kennitala = kennitala;
        ModifiedOn = DateTime.UtcNow;
        ModifiedBy = modifier.Username;

        if (fillsDateOfBirth)
        {
            DateOfBirth = kennitala!.DateOfBirth;
            Raise(new AthleteResultInputsChangedEvent(AthleteId));
        }

        return Result.Success();
    }

    // KRAFT's "Reglugerð um félagsaðild innan KRAFT" (§ Um félagaskipti) allows one switch per
    // calendar year unless the board grants an exemption. The oldest entry is joining, not a switch.
    internal Result<ClubHistoryEntry> AddClubHistoryEntry(User creator, Club club, DateOnly startDate, bool hasBoardExemption)
    {
        if (ClubHistory.Any(e => e.StartDate == startDate))
        {
            return ClubHistoryErrors.DuplicateStartDate;
        }

        if (HasSameClubInARow(ClubHistory.Select(e => (e.ClubId, e.StartDate)).Append((club.ClubId, startDate))))
        {
            return ClubHistoryErrors.SameClubInARow;
        }

        ClubHistoryEntry? oldest = ClubHistory.MinBy(e => e.StartDate);
        bool isSwitch = oldest is not null && oldest.StartDate < startDate;
        int switchesInYear = isSwitch
            ? 1 + ClubHistory.Count(e => e != oldest && e.StartDate.Year == startDate.Year)
            : 0;
        bool needsExemption = switchesInYear > 1;

        if (needsExemption && !hasBoardExemption)
        {
            return ClubHistoryErrors.OneSwitchPerYear;
        }

        ClubHistoryEntry entry = ClubHistoryEntry.Create(creator, club, startDate, needsExemption);
        ClubHistory.Add(entry);

        return entry;
    }

    internal Result CorrectClubHistoryEntry(User modifier, int clubHistoryEntryId, Club club, DateOnly startDate, bool byClub)
    {
        ClubHistoryEntry? entry = ClubHistory.FirstOrDefault(e => e.ClubHistoryEntryId == clubHistoryEntryId);

        if (entry is null)
        {
            return ClubHistoryErrors.EntryNotFound;
        }

        List<ClubHistoryEntry> others = ClubHistory.Where(e => e != entry).ToList();

        if (others.Any(e => e.StartDate == startDate))
        {
            return ClubHistoryErrors.DuplicateStartDate;
        }

        if (HasSameClubInARow(others.Select(e => (e.ClubId, e.StartDate)).Append((club.ClubId, startDate))))
        {
            return ClubHistoryErrors.SameClubInARow;
        }

        entry.Correct(modifier, club, startDate, byClub);

        return Result.Success();
    }

    // Removing an entry between two of the same club joins them into the older one.
    internal Result RemoveClubHistoryEntry(int clubHistoryEntryId)
    {
        ClubHistoryEntry? entry = ClubHistory.FirstOrDefault(e => e.ClubHistoryEntryId == clubHistoryEntryId);

        if (entry is null)
        {
            return ClubHistoryErrors.EntryNotFound;
        }

        if (ClubHistory.Count == 1)
        {
            return ClubHistoryErrors.OnlyEntry;
        }

        ClubHistoryEntry? previous = ClubHistory
            .Where(e => e.StartDate < entry.StartDate)
            .MaxBy(e => e.StartDate);
        ClubHistoryEntry? next = ClubHistory
            .Where(e => e.StartDate > entry.StartDate)
            .MinBy(e => e.StartDate);

        ClubHistory.Remove(entry);

        if (previous is not null && next is not null && previous.ClubId == next.ClubId)
        {
            ClubHistory.Remove(next);
        }

        return Result.Success();
    }

    private static bool HasSameClubInARow(IEnumerable<(int ClubId, DateOnly StartDate)> entries)
    {
        List<int> clubIds = entries.OrderBy(e => e.StartDate).Select(e => e.ClubId).ToList();

        return clubIds.Zip(clubIds.Skip(1)).Any(pair => pair.First == pair.Second);
    }

    private static Result<Athlete> Create(
        User creator,
        string firstName,
        string lastName,
        string gender,
        Country country,
        DateOnly? dateOfBirth,
        Kennitala? kennitala,
        Club club,
        DateOnly clubStartDate,
        bool clubEnteredStartDate,
        IReadOnlySet<string> takenSlugs)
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
            Kennitala = kennitala,
            Country = country,
            Slug = BaseSlug(firstName, lastName).WithFirstFreeSuffix(takenSlugs, SlugMaxLength),
            CreatedOn = DateTime.UtcNow,
            CreatedBy = creator.Username,
        };

        athlete.ClubHistory.Add(ClubHistoryEntry.Create(creator, club, clubStartDate, enteredByClub: clubEnteredStartDate));

        athlete.Raise(new AthleteCreatedEvent(athlete));

        return athlete;
    }

    private void MarkModified(User modifier)
    {
        ModifiedOn = DateTime.UtcNow;
        ModifiedBy = modifier.Username;
    }
}
