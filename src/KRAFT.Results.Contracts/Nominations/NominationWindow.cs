namespace KRAFT.Results.Contracts.Nominations;

public enum NominationWindow
{
    // No opening day, or an international meet.
    NotTaken = 0,
    NotOpenYet = 1,
    Open = 2,
    Closed = 3,
}
