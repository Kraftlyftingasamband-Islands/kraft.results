namespace KRAFT.Results.Web.Client.Features.Meets.Registrations;

// Where a club's lifter shows on the registration page (DOMAIN.md § Registration).
internal enum ClubLifterList
{
    // Listed under "Keppendur í félaginu".
    Open = 0,

    // Under the fold "Hafa ekki keppt nýlega".
    NotRecent = 1,

    // Shown only when searched for.
    Hidden = 2,
}
