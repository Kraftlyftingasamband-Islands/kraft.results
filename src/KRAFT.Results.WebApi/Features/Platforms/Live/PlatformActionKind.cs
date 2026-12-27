namespace KRAFT.Results.WebApi.Features.Platforms.Live;

internal enum PlatformActionKind
{
    Mark,
    Weight,
    BarReady,
    LiftStarted,
    Skip,
    Withdraw,
    Resume,
    ExtraAttempt,
    CorrectAttempt,
    CorrectRack,
}
