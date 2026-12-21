using KRAFT.Results.Contracts;

namespace KRAFT.Results.Web.Client.Features.Athletes.Components.Career;

public sealed record CareerTab(string MeetType, bool IsClassic)
{
    public string Label
    {
        get
        {
            if (MeetType != Constants.Powerlifting)
            {
                return $"{MeetType} · {CareerRow.EquipmentLabel(IsClassic)}";
            }

            return IsClassic ? "Klassískar kraftlyftingar" : "Kraftlyftingar með búnaði";
        }
    }
}
