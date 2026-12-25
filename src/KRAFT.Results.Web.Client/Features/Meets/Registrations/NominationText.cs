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
    internal const string RegisteredAfterDeadline = "Skráð eftir frest";
    internal const string NoRecentResult = "Engin nýleg úrslit, veldu þyngdarflokk";
    internal const string ChooseWeightClass = "Veldu þyngdarflokk";
    internal const string BoardExemption = "Undanþága stjórnar";
    internal const string KennitalaMissingMark = "Kennitölu vantar";
    internal const string NoLongerEligible = "Ekki lengur hlutgengur";
    internal const string DidNotCompete = "Keppti ekki";
    internal const string NoClub = "Ekkert félag";
    internal const string RemovedByKraft = "Fjarlægð af KRAFT";
    internal const string RegisterLifter = "Skrá keppanda";
    internal const string RegisterLifterLate = "Skrá keppanda eftir frest";
    internal const string Registered = "Skráð";
    internal const string HasRequested = "Hefur óskað eftir skráningu";
    internal const string MembersHeading = "Keppendur í félaginu";
    internal const string NobodyToRegister = "Engir keppendur til að skrá";
    internal const string NeedsAttention = "Þarf að skoða";
    internal const string SearchByName = "Leita að nafni";

    internal static string? WindowStatus(MeetNominations page) =>
        page.Window switch
        {
            NominationWindow.NotTaken => NotTaken,
            NominationWindow.NotOpenYet => $"Skráning opnar {DisplayFormat.Date(page.RegistrationOpensOn!.Value)}",
            NominationWindow.Closed => $"Skráningu lauk {DisplayFormat.Date(page.Deadlines.RegistrationCloses)}",
            _ => null,
        };

    internal static string Reason(string code, ClubLifter lifter, MeetAgeGroups ageGroups) =>
        Reason(code, lifter.JoinedOn, lifter.MemberRequiredFrom!.Value, ageGroups);

    internal static string Reason(string code, DateOnly? joinedOn, DateOnly memberRequiredFrom, MeetAgeGroups ageGroups) =>
        code switch
        {
            ErrorCodes.NominationsMembershipTooShort => Membership(joinedOn, memberRequiredFrom),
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

    internal static string Reasons(NominationCandidateCheck check, MeetAgeGroups ageGroups) =>
        string.Join(" · ", check.Refusals.Select(code => Reason(code, check.JoinedOn, check.MemberRequiredFrom, ageGroups)));

    internal static string Ineligibility(NominationMarks marks, MeetAgeGroups ageGroups) =>
        string.Join(" · ", marks.Ineligibility.Select(code => Reason(code, marks.JoinedOn, marks.MemberRequiredFrom, ageGroups)));

    internal static string Ineligibility(MyRegistration registration) =>
        string.Join(" · ", registration.Ineligibility.Select(code => Reason(code, registration.JoinedOn, registration.MemberRequiredFrom, registration.AgeGroups)));

    internal static string RegisterLabel(NominationWindow window) =>
        window == NominationWindow.Closed ? RegisterLifterLate : RegisterLifter;

    internal static string WeightClassChangesClosed(DateOnly lastDay) => $"Þyngdarflokkum mátti breyta til {DisplayFormat.Date(lastDay)}";

    internal static string NotRecent(int count) => $"Hafa ekki keppt nýlega ({count})";

    internal static string WeightClass(string title) => $"{title} kg";

    internal static string WithdrawMessage(RegisteredLifter lifter, bool registrationClosed)
    {
        string who = $"{lifter.Name}, {WeightClass(lifter.WeightCategory)}.";
        return registrationClosed ? $"{who} {OnlyKraftRegistersAgain}" : who;
    }

    private static string Membership(DateOnly? joinedOn, DateOnly memberRequiredFrom)
    {
        string required = $"Þarf að hafa verið í félagi frá {DisplayFormat.Date(memberRequiredFrom)}.";
        return joinedOn is DateOnly joined
            ? $"Byrjaði í félagi {DisplayFormat.Date(joined)}. {required}"
            : required;
    }
}
