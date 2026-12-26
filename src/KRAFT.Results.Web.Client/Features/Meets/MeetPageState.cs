namespace KRAFT.Results.Web.Client.Features.Meets;

internal enum MeetPageState
{
    Results,
    RegistrationOpen,

    // Only global admins (KRAFT) see who is registered while registration is open.
    RegistrationOpenForAdmin,
    Upcoming,
    Registrations,
    Unpublished,
    NoResults,
}
