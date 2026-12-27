using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.ValueObjects;

namespace KRAFT.Results.WebApi.Features.Platforms;

// CurrentResult is the best result of the 12 months before the meet (RegisteredLifterBestResults), null without one.
internal sealed record class ProposalLifter(int AthleteId, string Name, LifterClass Class, decimal? CurrentResult)
{
    internal Gender Gender => Class.Gender;

    // Only a result from the 12 months before the meet counts; an older one carries its year.
    internal static decimal? CurrentResultOf(MeetRegisteredLifterBestResult? best) => best is { Year: null } ? best.Value : null;
}
