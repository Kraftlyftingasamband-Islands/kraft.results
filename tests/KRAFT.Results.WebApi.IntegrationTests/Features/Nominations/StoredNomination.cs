using KRAFT.Results.WebApi.Features.Nominations;

namespace KRAFT.Results.WebApi.IntegrationTests.Features.Nominations;

internal sealed record class StoredNomination(string AthleteSlug, Nomination Nomination);
