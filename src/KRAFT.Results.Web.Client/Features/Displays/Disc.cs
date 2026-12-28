namespace KRAFT.Results.Web.Client.Features.Displays;

// One disc of a drawn bar: its weight, colour and size in the drawing's units.
public sealed record class Disc(decimal Weight, string Color, double Height, double Width);
