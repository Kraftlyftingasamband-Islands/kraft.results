using System.Diagnostics.CodeAnalysis;

namespace KRAFT.Results.WebApi.IntegrationTests.Collections;

// Own database: the record chains asserted here must not compete with lifts from other test classes.
[CollectionDefinition(nameof(MeetParticipationRecordsTestsCollection))]
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = "xUnit collection definition")]
public sealed class MeetParticipationRecordsTestsCollection : ICollectionFixture<CollectionFixture>
{
}
