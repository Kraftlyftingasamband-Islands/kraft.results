using KRAFT.Results.Contracts.Platforms;

namespace KRAFT.Results.Web.Client.Features.Platforms;

// What a field on "Statíf" holds when it is left, or a choice when it is made.
public sealed record class RackChange(RackSetting Setting, string Text);
