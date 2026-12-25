using System.Net.Http.Json;

using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Nominations;

namespace KRAFT.Results.Web.Client.Features.Meets.Registrations;

// The words a lifter and the club see on a request to be registered (DOMAIN.md § Registration).
internal static class NominationRequestText
{
    internal const string Ask = "Óska eftir skráningu";
    internal const string WantToCompete = "Viltu keppa?";
    internal const string CannotCompete = "Þú getur ekki keppt á þessu móti";
    internal const string Waiting = "Bíður samþykkis félags";
    internal const string Lapsed = "Rann út";
    internal const string Declined = "Hafnað";
    internal const string Withdraw = "Draga til baka";
    internal const string Change = "Breyta";
    internal const string ChangeTitle = "Breyta beiðni";
    internal const string KennitalaHint = "Aðeins beðið um hana í fyrsta sinn. KRAFT og stjórnendur félagsins sjá hana.";
    internal const string Failed = "Villa kom upp. Reyndu aftur síðar.";
    internal const string RequestsHeading = "Beiðnir frá keppendum";
    internal const string Approve = "Samþykkja";
    internal const string Decline = "Hafna";
    internal const string NoClub = "Þú ert ekki í félagi á mótsdegi.";
    internal const string Banned = "Þú ert í keppnisbanni á mótsdegi.";
    internal const string TooYoung = "Þú verður 13 ára eða yngri á mótsárinu.";
    internal const string DateOfBirthMissing = "Fæðingardag þinn vantar. Skráðu kennitöluna þína fyrst.";
    internal const string AlreadyRegistered = "Þú ert þegar skráð(ur) á mótið eða hefur óskað eftir skráningu.";
    internal const string KennitalaInvalid = "Kennitalan er ekki gild.";
    internal const string KennitalaMismatch = "Kennitalan passar ekki við fæðingardaginn þinn.";
    internal const string KennitalaTaken = "Kennitalan er skráð á annan keppanda. Hafðu samband við KRAFT.";
    internal const string RegistrationClosed = "Skráningu er lokið.";
    internal const string SignInToAsk = "Skráðu þig inn til að óska eftir skráningu.";
    internal const string SignIn = "Skrá inn";
    internal const string FindYourself = "Finndu þig á listanum til að byrja.";
    internal const string SearchLabel = "Leita að nafni";
    internal const string NotFoundHint = "Finnurðu þig ekki? Biddu félagið þitt að bæta þér við.";
    internal const string ThisIsMe = "Þetta er ég";
    internal const string SendClaim = "Senda beiðni";
    internal const string CannotClaim = "Ekki er hægt að tengjast þessum keppanda. Hafðu samband við KRAFT.";
    internal const string ClaimConflict = "Ekki er hægt að senda beiðnina. Keppandinn er þegar tengdur notanda eða þú átt aðra beiðni.";

    // Who answers the caller's waiting claim before the lifter can ask to compete (DOMAIN.md § Athlete claims).
    internal static string ClaimApprover(bool waitsOnClub) => waitsOnClub ? "Félagið þitt" : "KRAFT";

    internal static string ClubAnswers(RequestableMeet meet) =>
        meet.ClubTitle is null
            ? $"Félagið þitt samþykkir og skráir þig í síðasta lagi {DisplayFormat.Date(meet.AnswerBy)}."
            : $"Félagið þitt, {meet.ClubTitle}, samþykkir og skráir þig í síðasta lagi {DisplayFormat.Date(meet.AnswerBy)}.";

    internal static string FromLatestMeet(DateOnly meetOn) => $"Úr síðasta mótinu þínu, {DisplayFormat.Date(meetOn)}.";

    internal static string OpenUntil(RequestableMeet meet) => $"Skráning er opin til {DisplayFormat.Date(meet.AnswerBy)}";

    internal static string AnswerBy(DateOnly lastDay) => $"félagið þarf að svara í síðasta lagi {DisplayFormat.Date(lastDay)}";

    internal static string NotAnsweredBy(DateOnly lastDay) => $"félagið svaraði ekki í síðasta lagi {DisplayFormat.Date(lastDay)}";

    internal static string AnswerByLastDay(DateOnly lastDay) => $"Svara í síðasta lagi {DisplayFormat.Date(lastDay)}";

    internal static string RequestedOn(DateOnly day) => $"Óskaði {DisplayFormat.Date(day)}";

    internal static string Count(int count) => count % 10 == 1 && count % 100 != 11 ? $"{count} beiðni" : $"{count} beiðnir";

    internal static string Refusals(RequestableMeet meet) =>
        string.Join(" · ", meet.Refusals.Select(code => Refusal(code, meet.JoinedOn, meet.MemberRequiredFrom, meet.IsChampionship, meet.AgeGroups)));

    internal static string Refusal(string code, DateOnly? joinedOn, DateOnly memberRequiredFrom, bool isChampionship, MeetAgeGroups ageGroups) =>
        code switch
        {
            ErrorCodes.NominationsNoClub => NoClub,
            ErrorCodes.NominationsMembershipTooShort => Membership(joinedOn, memberRequiredFrom, isChampionship),
            ErrorCodes.NominationsAthleteBanned => Banned,
            ErrorCodes.NominationsTooYoung => TooYoung,
            ErrorCodes.NominationsDateOfBirthMissing => DateOfBirthMissing,
            ErrorCodes.NominationsAgeGroupNotOffered => ageGroups.OnlyForSentence(),
            ErrorCodes.NominationsAlreadyRegistered => AlreadyRegistered,
            ErrorCodes.NominationsRegistrationClosed => RegistrationClosed,
            ErrorCodes.KennitalaInvalid => KennitalaInvalid,
            ErrorCodes.KennitalaDateOfBirthMismatch => KennitalaMismatch,
            ErrorCodes.KennitalaTaken => KennitalaTaken,
            _ => Failed,
        };

    internal static async Task<string> ErrorMessageForAsync(HttpResponseMessage response, RequestableMeet meet)
    {
        try
        {
            ErrorResponse? error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
            return error is null ? Failed : Refusal(error.Code, meet.JoinedOn, meet.MemberRequiredFrom, meet.IsChampionship, meet.AgeGroups);
        }
        catch (System.Text.Json.JsonException)
        {
            return Failed;
        }
    }

    private static string Membership(DateOnly? joinedOn, DateOnly memberRequiredFrom, bool isChampionship)
    {
        string required = isChampionship
            ? $"Á meistaramóti þarf að hafa verið í félagi frá {DisplayFormat.Date(memberRequiredFrom)}."
            : $"Þarf að hafa verið í félagi frá {DisplayFormat.Date(memberRequiredFrom)}.";
        return joinedOn is DateOnly joined
            ? $"Þú byrjaðir í félagi {DisplayFormat.Date(joined)}. {required}"
            : required;
    }
}
