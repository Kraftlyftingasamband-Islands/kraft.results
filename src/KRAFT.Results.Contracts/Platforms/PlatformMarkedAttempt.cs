namespace KRAFT.Results.Contracts.Platforms;

// A judged attempt in any lift, for the correction dialog.
public sealed record class PlatformMarkedAttempt(Discipline Discipline, short Round, decimal Weight, bool Good, bool ExtraAttemptOffered = false);
