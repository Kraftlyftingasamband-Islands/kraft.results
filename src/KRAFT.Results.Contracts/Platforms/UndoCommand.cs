namespace KRAFT.Results.Contracts.Platforms;

// Names the action the press is meant to take back, so nothing is undone once another one is the newest.
public sealed record class UndoCommand(int PlatformActionId);
