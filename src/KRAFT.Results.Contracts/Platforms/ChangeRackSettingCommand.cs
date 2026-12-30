namespace KRAFT.Results.Contracts.Platforms;

// Changes the one setting named by Setting; the others in Settings are not read. A null value clears the setting.
// Setting is nullable so that a request without it is refused instead of read as the first setting.
public sealed record class ChangeRackSettingCommand(RackSetting? Setting, RackSettings Settings);
