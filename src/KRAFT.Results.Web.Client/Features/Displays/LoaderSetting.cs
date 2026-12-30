namespace KRAFT.Results.Web.Client.Features.Displays;

// One setting under the current lifter's weight; one that stands out is drawn as a yellow block.
internal sealed record class LoaderSetting(string Label, string Value, bool StandsOut = false);
