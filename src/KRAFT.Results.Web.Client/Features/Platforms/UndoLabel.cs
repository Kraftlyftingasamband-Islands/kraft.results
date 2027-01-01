namespace KRAFT.Results.Web.Client.Features.Platforms;

// The text of "Afturkalla" in its parts, as only the name may be shortened when the button lacks room.
internal sealed record class UndoLabel(string Before, string Name, string After)
{
    public override string ToString() => Before + Name + After;
}
