namespace KRAFT.Results.Contracts.Clubs;

public sealed record class ClubRecords(IReadOnlyList<ClubRecordHolder> Holders)
{
    public int RecordCount => Holders.Sum(h => h.Records.Count);
}
