namespace KRAFT.Results.Contracts.Platforms;

// The group goes last in the session; a null SessionId makes a new session directly after the group's current one.
public sealed record class ChangeGroupCommand(int PlatformId, int? SessionId);
