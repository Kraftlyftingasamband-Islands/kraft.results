namespace KRAFT.Results.Contracts.Platforms;

// The API stores a kind by its name, so renaming one needs a migration.
public enum PlatformActionKind
{
    Mark = 0,
    Weight = 1,
    BarReady = 2,
    LiftStarted = 3,
    Skip = 4,
    Withdraw = 5,
    Resume = 6,
    ExtraAttempt = 7,
    CorrectAttempt = 8,
    CorrectRack = 9,
}
