using KRAFT.Results.Contracts.Meets;

namespace KRAFT.Results.Web.Client.Features.Meets;

internal static class AgeGroupsField
{
    internal const string FieldId = "age-groups";

    internal const string ErrorId = "age-groups-error";

    internal const string RequiredMessage = "Veldu að minnsta kosti einn hóp.";

    // A title that names no group leaves the usual open meet.
    internal static MeetAgeGroups SuggestedFor(string title) =>
        MeetAgeGroupsExtensions.FromTitle(title) is MeetAgeGroups named and not MeetAgeGroups.None
            ? named
            : MeetAgeGroups.Open;
}
