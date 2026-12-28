namespace KRAFT.Results.Contracts.Platforms;

// A lifter coming after the current one, with the weight and lift of that attempt and the rack settings for it.
public sealed record class DisplayUpcomingLifter(int ParticipationId, string Name, string Gender, decimal Weight, Discipline Discipline, RackSettings Settings);
