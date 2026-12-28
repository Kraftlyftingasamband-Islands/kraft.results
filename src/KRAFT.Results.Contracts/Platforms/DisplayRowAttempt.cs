namespace KRAFT.Results.Contracts.Platforms;

// A round on the scoreboard: a judged attempt has Good set; a round not yet judged shows the weight handed in, if any.
// Weight is null for a skipped round or one with no weight.
public sealed record class DisplayRowAttempt(Discipline Discipline, short Round, decimal? Weight, bool? Good);
