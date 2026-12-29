using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Enums;
using KRAFT.Results.WebApi.Features.Participations;
using KRAFT.Results.WebApi.Features.Photos;
using KRAFT.Results.WebApi.Features.Users;

namespace KRAFT.Results.WebApi.Features.Meets;

internal sealed class Meet : AggregateRoot
{
    internal const int TitleMaxLength = 100;
    internal const int LocationMaxLength = 50;
    internal const int TextMaxLength = 8000;
    internal const int StartDateMinimumYear = 1900;
    internal const int SlugMaxLength = 100;

    // For EF core
    private Meet()
    {
    }

    public int MeetId { get; private set; }

    public string Title { get; private set; } = null!;

    public string Slug { get; private set; } = null!;

    public DateTime StartDate { get; private set; }

    public DateTime EndDate { get; private set; }

    public bool CalcPlaces { get; private set; }

    public string? Text { get; private set; }

    public string? Location { get; private set; }

    public bool PublishedResults { get; private set; }

    public int ResultModeId { get; private set; }

    public bool PublishedInCalendar { get; private set; }

    public bool IsInTeamCompetition { get; private set; }

    public bool ShowTeamPoints { get; private set; }

    public bool ShowBodyWeight { get; private set; }

    public bool RecordsPossible { get; private set; }

    public bool IsRaw { get; private set; }

    public bool IsInternational { get; private set; }

    public DateOnly? RegistrationOpensOn { get; private set; }

    public bool IsChampionship { get; private set; }

    public MeetAgeGroups AgeGroups { get; private set; }

    public DateTime CreatedOn { get; private set; }

    public DateTime ModifiedOn { get; private set; }

    public string ModifiedBy { get; private set; } = null!;

    public string CreatedBy { get; private set; } = null!;

    public MeetCategory Category { get; private set; }

    // When the schedule (DOMAIN.md § Schedule) became public; null while only admins and meet operators see it.
    public DateTime? SchedulePublishedAt { get; private set; }

    // The "Síðast uppfært" stamp of a public schedule.
    public DateTime? ScheduleUpdatedAt { get; private set; }

    public ICollection<Participation> Participations { get; } = [];

    public ICollection<Photo> Photos { get; } = [];

    internal MeetDays Days => new(DateOnly.FromDateTime(StartDate), DateOnly.FromDateTime(EndDate));

    internal MeetRegistrationWindow RegistrationWindow => new(DateOnly.FromDateTime(StartDate), RegistrationOpensOn);

    internal bool IsSchedulePublished => SchedulePublishedAt is not null;

    internal static Result<Meet> Create(
        User creator,
        MeetCategory category,
        string title,
        DateOnly startDate,
        IReadOnlySet<string> takenSlugs,
        DateOnly? endDate = null,
        bool calcPlaces = true,
        string? text = null,
        string? location = null,
        bool publishedResults = true,
        int resultModeId = 1,
        bool publishedInCalendar = true,
        bool isInTeamCompetition = false,
        bool showTeamPoints = true,
        bool recordsPossible = true,
        bool isRaw = false,
        bool isInternational = false,
        DateOnly? registrationOpensOn = null,
        bool isChampionship = false,
        MeetAgeGroups ageGroups = MeetAgeGroups.Open)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return MeetErrors.EmptyTitle;
        }

        if (title.Length > TitleMaxLength)
        {
            return MeetErrors.TitleTooLong;
        }

        if (startDate.Year < StartDateMinimumYear)
        {
            return MeetErrors.InvalidStartDate(startDate);
        }

        DateOnly resolvedEndDate = endDate ?? startDate;

        if (resolvedEndDate < startDate)
        {
            return MeetErrors.EndDateBeforeStartDate;
        }

        if (!IsValidResultMode(resultModeId))
        {
            return MeetErrors.InvalidResultMode;
        }

        string? normalizedLocation = NormalizeOptionalString(location);

        if (normalizedLocation is not null && normalizedLocation.Length > LocationMaxLength)
        {
            return MeetErrors.LocationTooLong;
        }

        string? normalizedText = NormalizeOptionalString(text);

        if (normalizedText is not null && normalizedText.Length > TextMaxLength)
        {
            return MeetErrors.TextTooLong;
        }

        if (ContradictingTeamSettings(isInternational, calcPlaces, isInTeamCompetition, showTeamPoints) is Error teamSettingsError)
        {
            return teamSettingsError;
        }

        if (InvalidRegistrationOpening(isInternational, startDate, registrationOpensOn) is Error registrationError)
        {
            return registrationError;
        }

        if (!ageGroups.IsValid())
        {
            return MeetErrors.AgeGroupsRequired;
        }

        DateTime startDateTime = startDate.ToDateTime(TimeOnly.MinValue);

        Meet meet = new()
        {
            Category = category,
            Title = title,
            StartDate = startDateTime,
            EndDate = resolvedEndDate.ToDateTime(TimeOnly.MinValue),
            CalcPlaces = calcPlaces,
            Text = normalizedText,
            Location = normalizedLocation,
            PublishedResults = publishedResults,
            ResultModeId = resultModeId,
            PublishedInCalendar = publishedInCalendar,
            IsInTeamCompetition = isInTeamCompetition,
            ShowTeamPoints = showTeamPoints,
            ShowBodyWeight = true,
            RecordsPossible = recordsPossible,
            IsRaw = isRaw,
            IsInternational = isInternational,
            RegistrationOpensOn = registrationOpensOn,
            IsChampionship = isChampionship,
            AgeGroups = ageGroups,
            Slug = BaseSlug(title, startDate).WithFirstFreeSuffix(takenSlugs, SlugMaxLength),
            CreatedOn = DateTime.UtcNow,
            CreatedBy = creator.Username,
        };

        return meet;
    }

    internal static ValueObjects.Slug BaseSlug(string title, DateOnly startDate) =>
        ValueObjects.Slug.Create($"{title} {startDate.Year}");

    internal Result Update(
        User modifier,
        MeetCategory category,
        string title,
        DateOnly startDate,
        DateOnly? endDate = null,
        bool calcPlaces = true,
        string? text = null,
        string? location = null,
        bool publishedResults = true,
        int resultModeId = 1,
        bool publishedInCalendar = true,
        bool isInTeamCompetition = false,
        bool showTeamPoints = true,
        bool recordsPossible = true,
        bool isRaw = false,
        bool isInternational = false,
        DateOnly? registrationOpensOn = null,
        bool isChampionship = false,
        MeetAgeGroups ageGroups = MeetAgeGroups.Open)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return MeetErrors.EmptyTitle;
        }

        if (title.Length > TitleMaxLength)
        {
            return MeetErrors.TitleTooLong;
        }

        if (startDate.Year < StartDateMinimumYear)
        {
            return MeetErrors.InvalidStartDate(startDate);
        }

        DateOnly resolvedEndDate = endDate ?? startDate;

        if (resolvedEndDate < startDate)
        {
            return MeetErrors.EndDateBeforeStartDate;
        }

        if (!IsValidResultMode(resultModeId))
        {
            return MeetErrors.InvalidResultMode;
        }

        string? normalizedLocation = NormalizeOptionalString(location);

        if (normalizedLocation is not null && normalizedLocation.Length > LocationMaxLength)
        {
            return MeetErrors.LocationTooLong;
        }

        string? normalizedText = NormalizeOptionalString(text);

        if (normalizedText is not null && normalizedText.Length > TextMaxLength)
        {
            return MeetErrors.TextTooLong;
        }

        if (ContradictingTeamSettings(isInternational, calcPlaces, isInTeamCompetition, showTeamPoints) is Error teamSettingsError)
        {
            return teamSettingsError;
        }

        if (InvalidRegistrationOpening(isInternational, startDate, registrationOpensOn) is Error registrationError)
        {
            return registrationError;
        }

        if (!ageGroups.IsValid())
        {
            return MeetErrors.AgeGroupsRequired;
        }

        DateTime startDateTime = startDate.ToDateTime(TimeOnly.MinValue);

        bool calcPlacesTurnedOff = CalcPlaces && !calcPlaces;
        bool resultInputsChanged = Category != category
            || StartDate != startDateTime
            || IsRaw != isRaw
            || RecordsPossible != recordsPossible
            || PublishedResults != publishedResults
            || CalcPlaces != calcPlaces
            || ResultModeId != resultModeId;

        Title = title;
        StartDate = startDateTime;
        EndDate = resolvedEndDate.ToDateTime(TimeOnly.MinValue);
        Category = category;
        CalcPlaces = calcPlaces;
        Text = normalizedText;
        Location = normalizedLocation;
        PublishedResults = publishedResults;
        ResultModeId = resultModeId;
        PublishedInCalendar = publishedInCalendar;
        IsInTeamCompetition = isInTeamCompetition;
        ShowTeamPoints = showTeamPoints;
        RecordsPossible = recordsPossible;
        IsRaw = isRaw;
        IsInternational = isInternational;
        RegistrationOpensOn = registrationOpensOn;
        IsChampionship = isChampionship;
        AgeGroups = ageGroups;
        ModifiedOn = DateTime.UtcNow;
        ModifiedBy = modifier.Username;

        if (resultInputsChanged)
        {
            Raise(new MeetResultInputsChangedEvent(MeetId, calcPlacesTurnedOff));
        }

        return Result.Success();
    }

    // Publishing a published meet must not move its audit stamp or recompute its results.
    internal void PublishResults(User modifier)
    {
        if (PublishedResults)
        {
            return;
        }

        PublishedResults = true;
        ModifiedOn = DateTime.UtcNow;
        ModifiedBy = modifier.Username;
        Raise(new MeetResultInputsChangedEvent(MeetId, CalcPlacesTurnedOff: false));
    }

    internal void PublishSchedule(DateTime now)
    {
        SchedulePublishedAt = now;
        ScheduleUpdatedAt = now;
    }

    internal void UnpublishSchedule() => SchedulePublishedAt = null;

    // A change to a public schedule shows at once and moves its stamp.
    internal void TouchSchedule(DateTime now)
    {
        if (IsSchedulePublished)
        {
            ScheduleUpdatedAt = now;
        }
    }

    // Unpublished results stay visible to admins so they can review them before publishing, and so do the
    // participations of a meet open for registration, which the results entry page reads.
    internal bool WithholdsResultsFrom(bool isAdmin, DateOnly today) =>
        !isAdmin && (!PublishedResults || RegistrationWindow.IsOpenOn(today));

    // Team standings come from automatic places, and an international meet is not part of the Icelandic team competition.
    private static Error? ContradictingTeamSettings(bool isInternational, bool calcPlaces, bool isInTeamCompetition, bool showTeamPoints)
    {
        if (!isInTeamCompetition && !showTeamPoints)
        {
            return null;
        }

        if (isInternational)
        {
            return MeetErrors.TeamSettingsOnInternationalMeet;
        }

        return calcPlaces ? null : MeetErrors.TeamSettingsWithoutCalcPlaces;
    }

    private static Error? InvalidRegistrationOpening(bool isInternational, DateOnly startDate, DateOnly? registrationOpensOn)
    {
        if (registrationOpensOn is not DateOnly opensOn)
        {
            return null;
        }

        if (isInternational)
        {
            return MeetErrors.RegistrationOnInternationalMeet;
        }

        return opensOn > RegistrationDeadlines.For(startDate).RegistrationCloses
            ? MeetErrors.RegistrationOpensAfterDeadline
            : null;
    }

    private static bool IsValidResultMode(int resultModeId) =>
        resultModeId != (int)ResultMode.None && Enum.IsDefined(typeof(ResultMode), resultModeId);

    private static string? NormalizeOptionalString(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value;
}
