using KRAFT.Results.Contracts.Users;
using KRAFT.Results.Web.Client.Features.Meets.Registrations;

namespace KRAFT.Results.Web.Client.Features.Users.WaitingRequests;

public static class WaitingRequestsText
{
    public const string MyRegistrationsLink = "Mínar skráningar";
    public const string MyPageLink = "Mín síða";
    public const string ClaimedAthleteLink = "Skoða keppanda";

    public static string Waiting(int count) =>
        count == 1 ? "1 beiðni bíður" : $"{count} beiðnir bíða";

    public static string NewAnswers(int count) =>
        count == 1 ? "1 nýtt svar" : $"{count} ný svör";

    public static string TogglerLabel(bool isOpen, int requests, int answers)
    {
        if (isOpen)
        {
            return "Loka valmynd";
        }

        List<string> parts = ["Opna valmynd"];

        if (requests > 0)
        {
            parts.Add(Waiting(requests));
        }

        if (answers > 0)
        {
            parts.Add(NewAnswers(answers));
        }

        return string.Join(", ", parts);
    }

    public static string Notice(WaitingRequestKind kind, int count) =>
        $"{Waiting(count)} svars {(kind == WaitingRequestKind.Club ? "í þínu félagi" : "frá KRAFT")}";

    public static string NextDeadline(DateOnly deadline) =>
        $"Sú næsta rennur út {DisplayFormat.Date(deadline)}";

    public static string AnswerTitle(UnseenAnswer answer)
    {
        ArgumentNullException.ThrowIfNull(answer);

        return answer.Kind switch
        {
            UnseenAnswerKind.Registered => $"Þú ert skráð(ur) á {answer.MeetTitle}",
            UnseenAnswerKind.Declined => "Félagið hafnaði beiðni þinni",
            UnseenAnswerKind.Lapsed => "Beiðnin rann út",
            UnseenAnswerKind.RemovedByKraft => "KRAFT fjarlægði skráningu þína",
            UnseenAnswerKind.WithdrawnByClub => "Félagið afturkallaði skráningu þína",
            UnseenAnswerKind.ClaimApproved => $"Þú ert tengd(ur) við {answer.AthleteName}",
            _ => $"Beiðni þinni um að vera {answer.AthleteName} var hafnað",
        };
    }

    // Null for a claim answer, whose title says it all.
    public static string? AnswerDetail(UnseenAnswer answer)
    {
        ArgumentNullException.ThrowIfNull(answer);

        if (answer.StartDate is not DateOnly startDate)
        {
            return null;
        }

        string meet = $"{answer.MeetTitle}, {DisplayFormat.Date(startDate)}";

        return answer.Kind switch
        {
            UnseenAnswerKind.Registered => $"{answer.AgeCategory} · {NominationText.WeightClass(answer.WeightCategory ?? string.Empty)} · {DisplayFormat.Date(startDate)}",
            UnseenAnswerKind.Lapsed when answer.AnswerBy is DateOnly answerBy => $"{meet} · {NominationRequestText.NotAnsweredBy(answerBy)}",
            _ when answer.Reason is not null => $"{meet} · {answer.Reason}",
            _ => meet,
        };
    }

    public static string AnswerLinkText(UnseenAnswer answer)
    {
        ArgumentNullException.ThrowIfNull(answer);

        return answer.Kind switch
        {
            UnseenAnswerKind.ClaimApproved => MyPageLink,
            UnseenAnswerKind.ClaimRejected => ClaimedAthleteLink,
            _ => MyRegistrationsLink,
        };
    }

    public static string AnswerHref(UnseenAnswer answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        return $"/athletes/{answer.AthleteSlug}";
    }
}
