using KRAFT.Results.Contracts.Records;
using KRAFT.Results.Web.Client.Features.Records.History;

namespace KRAFT.Results.Web.Client.Features.Records.Board;

/// <summary>
/// One weight class and lift on the board: the full-meet record and, for bench and deadlift, the single-lift record when it tells something the full-meet record does not.
/// </summary>
/// <param name="Record">The full-meet record, or null when no record or a standard of 0 kg or less holds the slot.</param>
/// <param name="SingleLift">The single-lift record, shown only when it differs from the full-meet record in weight, holder or date, or there is no full-meet record.</param>
public sealed record class RecordBoardSlot(RecordLift Lift, RecordEntry? Record, RecordEntry? SingleLift)
{
    public bool IsStandard => Record is { Athlete: null };

    public static RecordBoardSlot Create(RecordLift lift, RecordEntry? record, RecordEntry? singleLift)
    {
        RecordEntry? held = Holds(record) ? record : null;
        RecordEntry? shownSingleLift = singleLift is { Weight: > 0 } && !SameRecord(held, singleLift) ? singleLift : null;

        return new RecordBoardSlot(lift, held, shownSingleLift);
    }

    // A standard of 0 kg or less is a placeholder and reads as no record.
    private static bool Holds(RecordEntry? entry) => entry is { Weight: > 0 };

    private static bool SameRecord(RecordEntry? record, RecordEntry singleLift) =>
        record is not null
        && record.Weight == singleLift.Weight
        && record.AthleteSlug == singleLift.AthleteSlug
        && record.Date == singleLift.Date;
}
