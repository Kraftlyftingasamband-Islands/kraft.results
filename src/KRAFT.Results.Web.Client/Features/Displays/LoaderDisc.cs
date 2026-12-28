namespace KRAFT.Results.Web.Client.Features.Displays;

// A disc of the loaders' drawing: its weight, colour, the colour of the weight written on it, and its size in the
// drawing's units.
public sealed record class LoaderDisc(decimal Weight, string Color, string Ink, double Height, double Width)
{
    public string Label => DisplayFormat.DiscWeight(Weight);
}
