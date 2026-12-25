using System.Globalization;

using KRAFT.Results.Contracts.Nominations;

namespace KRAFT.Results.Web.Client.Features.Meets.Registrations;

// One waiting request as a row shows it, on the registration page, "Mitt félag" and "Beiðnir". Each place words the
// meta line for what its heading leaves out; the classes and the answer are the same everywhere.
public sealed record class NominationRequestItem(
    int NominationId,
    string MeetSlug,
    string Name,
    string Meta,
    string AgeCategorySlug,
    int WeightCategoryId,
    IReadOnlyList<NominationAgeCategoryOption> Options)
{
    // "[{club} · ]{birth year} · Óskaði {date}": the page is one meet's, so the meet and its deadline go unsaid.
    internal static NominationRequestItem OnRegistrationPage(NominationRequest request, string meetSlug, bool showClub)
    {
        List<string> parts = [];

        if (showClub)
        {
            parts.Add(request.ClubTitle ?? NominationText.NoClub);
        }

        AddBirthYear(parts, request.BirthYear);
        parts.Add(NominationRequestText.RequestedOn(request.RequestedOn));

        return new(request.NominationId, meetSlug, request.Name, string.Join(" · ", parts), request.AgeCategorySlug, request.WeightCategoryId, request.Options);
    }

    // "{birth year} · {meet}, {date} · Svara í síðasta lagi {date}": every request is the club's own.
    internal static NominationRequestItem OnMyClub(WaitingNominationRequest request) =>
        FromWaiting(request, withClub: false);

    // "{birth year} · {club} · {meet}, {date} · Svara í síðasta lagi {date}"
    internal static NominationRequestItem OnClaims(WaitingNominationRequest request) =>
        FromWaiting(request, withClub: true);

    private static NominationRequestItem FromWaiting(WaitingNominationRequest request, bool withClub)
    {
        List<string> parts = [];
        AddBirthYear(parts, request.BirthYear);

        if (withClub && !string.IsNullOrEmpty(request.ClubTitle))
        {
            parts.Add(request.ClubTitle);
        }

        parts.Add($"{request.MeetTitle}, {DisplayFormat.Date(request.MeetStartDate)}");
        parts.Add(NominationRequestText.AnswerByLastDay(request.AnswerBy));

        return new(request.NominationId, request.MeetSlug, request.AthleteName, string.Join(" · ", parts), request.AgeCategorySlug, request.WeightCategoryId, request.Options);
    }

    private static void AddBirthYear(List<string> parts, int? birthYear)
    {
        if (birthYear is int year)
        {
            parts.Add(year.ToString(CultureInfo.InvariantCulture));
        }
    }
}
