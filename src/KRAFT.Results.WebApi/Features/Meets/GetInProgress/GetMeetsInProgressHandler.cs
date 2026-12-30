using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.Features.Nominations;
using KRAFT.Results.WebApi.Features.Platforms;
using KRAFT.Results.WebApi.Services;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Meets.GetInProgress;

// The front page's "Mót í vinnslu" (DOMAIN.md § Meets in progress). The endpoint admits only admins and meet operators.
internal sealed class GetMeetsInProgressHandler(ResultsDbContext dbContext, IHttpContextService httpContextService, TimeProvider timeProvider)
{
    internal const int FinishedDaysListed = 30;

    public async Task<IReadOnlyList<MeetInProgress>> Handle(CancellationToken cancellationToken)
    {
        bool isAdmin = httpContextService.IsInRole(MeetOperatorAccess.AdminRole);
        DateOnly today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        DateTime todayStart = today.ToDateTime(TimeOnly.MinValue);
        DateTime finishedSince = today.AddDays(-FinishedDaysListed).ToDateTime(TimeOnly.MinValue);
        IQueryable<Nomination> registrations = dbContext.ActiveNominations();

        // A loose cut in the database; the rows' own rules decide below.
        List<Candidate> candidates = await dbContext.Set<Meet>()
            .AsNoTracking()
            .Where(m =>
                (m.StartDate <= todayStart && (m.StartDate >= finishedSince || m.EndDate >= finishedSince))
                || (m.StartDate > todayStart && !m.IsInternational && m.RegistrationOpensOn != null && m.RegistrationOpensOn <= today))
            .Select(m => new Candidate(
                m.MeetId,
                m.Slug,
                m.Title,
                m.StartDate,
                m.EndDate,
                m.RegistrationOpensOn,
                m.IsInternational,
                m.Category,
                m.PublishedResults,
                registrations.Any(n => n.MeetId == m.MeetId),
                m.Participations.Any(),
                m.Participations.Any(p => p.Attempts.Count == 0)))
            .ToListAsync(cancellationToken);

        List<(int MeetId, MeetInProgress Meet)> meets = [];

        foreach (Candidate candidate in candidates)
        {
            if (candidate.StatusOn(today) is not MeetProgress status || !IsShown(status, candidate.IsInternational, isAdmin))
            {
                continue;
            }

            bool isRunHere = status == MeetProgress.Ongoing && !candidate.IsInternational;

            IReadOnlyList<int> platforms = isRunHere
                ? await dbContext.PlatformLinksAsync(candidate.MeetId, candidate.Days, today, cancellationToken)
                : [];

            meets.Add((candidate.MeetId, new MeetInProgress(
                candidate.Slug,
                candidate.Title,
                candidate.Days.StartDate,
                candidate.Days.LastDay > candidate.Days.StartDate ? candidate.Days.LastDay : null,
                candidate.IsInternational,
                status,
                platforms,
                isRunHere && candidate.Category.HasRackSettings())));
        }

        return meets
            .OrderBy(x => Stage(x.Meet.Status))
            .ThenBy(x => x.Meet.StartDate)
            .ThenBy(x => x.MeetId)
            .Select(x => x.Meet)
            .ToList();
    }

    // A meet operator sees the domestic meets held today and those whose registration closed: the pages open to them.
    private static bool IsShown(MeetProgress status, bool isInternational, bool isAdmin) =>
        isAdmin
        || (status == MeetProgress.Ongoing && !isInternational)
        || status == MeetProgress.RegistrationClosed;

    // Held today, then finished, then not started.
    private static int Stage(MeetProgress status) => status switch
    {
        MeetProgress.Ongoing => 0,
        MeetProgress.ResultsMissing or MeetProgress.ResultsUnpublished => 1,
        _ => 2,
    };

    private sealed record class Candidate(
        int MeetId,
        string Slug,
        string Title,
        DateTime StartDate,
        DateTime EndDate,
        DateOnly? RegistrationOpensOn,
        bool IsInternational,
        MeetCategory Category,
        bool PublishedResults,
        bool HasRegistration,
        bool HasParticipation,
        bool HasParticipationWithoutAttempt)
    {
        internal MeetDays Days => new(DateOnly.FromDateTime(StartDate), DateOnly.FromDateTime(EndDate));

        private MeetRegistrationWindow RegistrationWindow => new(DateOnly.FromDateTime(StartDate), RegistrationOpensOn);

        // The first matching row of DOMAIN.md § Meets in progress; null when none matches.
        internal MeetProgress? StatusOn(DateOnly today)
        {
            if (Days.IsOngoingOn(today))
            {
                return MeetProgress.Ongoing;
            }

            if (Days.LastDay < today)
            {
                return FinishedStatusOn(today);
            }

            if (IsInternational)
            {
                return null;
            }

            if (RegistrationWindow.HasClosedBy(today))
            {
                return MeetProgress.RegistrationClosed;
            }

            return RegistrationWindow.IsOpenOn(today) ? MeetProgress.RegistrationOpen : null;
        }

        // A registration without a participation counts only while nobody has one, since no-shows never get one.
        private MeetProgress? FinishedStatusOn(DateOnly today)
        {
            if (Days.LastDay < today.AddDays(-FinishedDaysListed))
            {
                return null;
            }

            if (HasParticipation ? HasParticipationWithoutAttempt : HasRegistration)
            {
                return MeetProgress.ResultsMissing;
            }

            return HasParticipation && !PublishedResults ? MeetProgress.ResultsUnpublished : null;
        }
    }
}
