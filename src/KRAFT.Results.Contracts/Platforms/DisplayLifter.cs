using System.Text.Json.Serialization;

namespace KRAFT.Results.Contracts.Platforms;

// A lifter on a display with the three attempts of the lift. CurrentRecord is the highest current Icelandic record the
// weight would beat in a slot the lift counts for (DOMAIN.md § Record cascade), null when the lift is not a record
// attempt. PlaceIfGood is the place a good lift would give, null when it would give no total or places are not
// calculated. Gender is "m" or "f", for "Næstur" or "Næst". Settings tell the loaders how to set the racks for the lift.
public sealed record class DisplayLifter(
    int ParticipationId,
    string Name,
    string Gender,
    string? Club,
    string? ClubShort,
    string? ClubLogo,
    string WeightClass,
    Discipline Discipline,
    short Round,
    decimal Weight,
    IReadOnlyList<DisplayAttemptMark> Attempts,
    decimal? CurrentRecord,
    int? PlaceIfGood,
    RackSettings Settings)
{
    [JsonIgnore]
    public bool IsRecordAttempt => CurrentRecord is not null;
}
