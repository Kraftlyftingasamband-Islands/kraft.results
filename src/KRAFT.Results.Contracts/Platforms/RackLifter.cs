namespace KRAFT.Results.Contracts.Platforms;

// Settings are those of the participation once the lifter is weighed in, until then those of the registration.
public sealed record class RackLifter(
    string AthleteSlug,
    string Name,
    int? LotNo,
    string ClassLabel,
    bool IsWeighedIn,
    RackSettings Settings);
