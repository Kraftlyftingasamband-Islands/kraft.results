namespace KRAFT.Results.Contracts.Platforms;

// A platform's display key, for the "Skjáir" card on the meet page. Only those MeetOperatorAccess admits read it.
public sealed record class MeetDisplayLink(int PlatformNumber, string Key);
