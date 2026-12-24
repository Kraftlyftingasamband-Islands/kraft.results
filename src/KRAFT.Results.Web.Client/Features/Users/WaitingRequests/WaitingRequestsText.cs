namespace KRAFT.Results.Web.Client.Features.Users.WaitingRequests;

public static class WaitingRequestsText
{
    public static string Waiting(int count) =>
        count == 1 ? "1 beiðni bíður" : $"{count} beiðnir bíða";

    public static string TogglerLabel(bool isOpen, int total)
    {
        if (isOpen)
        {
            return "Loka valmynd";
        }

        return total > 0 ? $"Opna valmynd, {Waiting(total)}" : "Opna valmynd";
    }

    public static string Notice(WaitingRequestKind kind, int count) =>
        $"{Waiting(count)} svars {(kind == WaitingRequestKind.Club ? "í þínu félagi" : "frá KRAFT")}";

    public static string NextDeadline(DateOnly deadline) =>
        $"Sú næsta rennur út {DisplayFormat.Date(deadline)}";
}
