namespace KRAFT.Results.Web.Client.Features.Athletes.Components.ClubHistory;

// KRAFT allows one club switch per calendar year unless the board grants an exemption
// ("Reglugerð um félagsaðild innan KRAFT", § Um félagaskipti). The oldest entry is joining, not a switch.
// Mirrors the API's rule so the dialog can ask for the exemption before saving.
internal static class ClubSwitchRule
{
    // The date of the latest other switch in the new entry's calendar year, when the new entry needs an exemption.
    internal static DateOnly? OtherSwitchInYear(IReadOnlyCollection<DateOnly> existingStartDates, DateOnly newStartDate)
    {
        if (!existingStartDates.Any(d => d < newStartDate))
        {
            return null;
        }

        DateOnly oldest = existingStartDates.Min();

        List<DateOnly> otherSwitches = existingStartDates
            .Where(d => d != oldest && d != newStartDate && d.Year == newStartDate.Year)
            .ToList();

        return otherSwitches.Count == 0 ? null : otherSwitches.Max();
    }
}
