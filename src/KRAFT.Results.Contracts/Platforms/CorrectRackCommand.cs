namespace KRAFT.Results.Contracts.Platforms;

// Only the settings named in Changed are read from Settings; the lifter's others stay as they are.
public sealed record class CorrectRackCommand(int ParticipationId, RackSettings Settings, IReadOnlyList<RackSetting> Changed);
