using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.Contracts.Nominations;

namespace KRAFT.Results.Web.Client.Features.Meets.Registrations;

// The words the registration page shows for the server's refusals (DOMAIN.md § Registration).
internal static class NominationText
{
    internal const string NotTaken = "Mótið tekur ekki við skráningum";
    internal const string Banned = "Í keppnisbanni á mótsdegi.";
    internal const string TooYoung = "Verður 13 ára eða yngri á mótsárinu.";
    internal const string DateOfBirthMissing = "Fæðingardag vantar";
    internal const string AlreadyRegistered = "Er þegar skráður á mótið.";
    internal const string KennitalaMissing = "Kennitala þarf að vera skráð";
    internal const string AssistantsReminder = "Sendu nöfn aðstoðarmanna í tölvupósti til mótshaldara, með afriti á kraft@kraft.is.";
    internal const string RefereesReminder = "Félög með 5 keppendur eða fleiri þurfa líka að útvega dómara.";
    internal const string OnlyKraftRegistersAgain = "Skráningu er lokið, svo aðeins KRAFT getur skráð keppandann aftur.";

    internal static string? WindowStatus(MeetNominations page) =>
        page.Window switch
        {
            NominationWindow.NotTaken => NotTaken,
            NominationWindow.NotOpenYet => $"Skráning opnar {DisplayFormat.Date(page.RegistrationOpensOn!.Value)}",
            NominationWindow.Closed => $"Skráningu lauk {DisplayFormat.Date(page.Deadlines.RegistrationCloses)}",
            _ => null,
        };

    internal static string Reason(string code, ClubLifter lifter, MeetAgeGroups ageGroups) =>
        code switch
        {
            ErrorCodes.NominationsMembershipTooShort => Membership(lifter),
            ErrorCodes.NominationsAthleteBanned => Banned,
            ErrorCodes.NominationsTooYoung => TooYoung,
            ErrorCodes.NominationsDateOfBirthMissing => DateOfBirthMissing,
            ErrorCodes.NominationsAgeGroupNotOffered => ageGroups.OnlyForSentence(),
            ErrorCodes.NominationsAlreadyRegistered => AlreadyRegistered,
            ErrorCodes.NominationsKennitalaMissing => KennitalaMissing,
            _ => code,
        };

    internal static string Reasons(ClubLifter lifter, MeetAgeGroups ageGroups) =>
        string.Join(" · ", lifter.Refusals.Select(code => Reason(code, lifter, ageGroups)));

    internal static string WeightClassChangesClosed(DateOnly lastDay) => $"Þyngdarflokkum mátti breyta til {DisplayFormat.Date(lastDay)}";

    internal static string WeightClass(string title) => $"{title} kg";

    internal static string WithdrawMessage(RegisteredLifter lifter, bool registrationClosed)
    {
        string who = $"{lifter.Name}, {WeightClass(lifter.WeightCategory)}.";
        return registrationClosed ? $"{who} {OnlyKraftRegistersAgain}" : who;
    }

    private static string Membership(ClubLifter lifter)
    {
        string required = $"Þarf að hafa verið í félagi frá {DisplayFormat.Date(lifter.MemberRequiredFrom!.Value)}.";
        return lifter.JoinedOn is DateOnly joinedOn
            ? $"Byrjaði í félagi {DisplayFormat.Date(joinedOn)}. {required}"
            : required;
    }
}
