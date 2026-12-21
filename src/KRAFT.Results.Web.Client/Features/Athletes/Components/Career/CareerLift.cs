namespace KRAFT.Results.Web.Client.Features.Athletes.Components.Career;

public sealed record CareerLift(string Text, bool IsRecord)
{
    public string AccessibleText => IsRecord ? $"{Text}, íslandsmet" : Text;
}
