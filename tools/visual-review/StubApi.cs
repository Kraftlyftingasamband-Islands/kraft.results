#:sdk Microsoft.NET.Sdk.Web

// The first four meets serve the same participations: a domestic meet with results, an international
// meet with results, an upcoming international meet with registered lifters and an old domestic
// meet whose body weights are unknown. The last is a meet with open and age classes.
(string Slug, string Fixture, string Participations)[] meets =
[
    ("visual-review-meet", "meet.json", "participations.json"),
    ("visual-review-international", "meet-international.json", "participations.json"),
    ("visual-review-registrations", "meet-registrations.json", "participations.json"),
    ("visual-review-old-meet", "meet-old.json", "participations.json"),
    ("visual-review-open-and-age-classes", "meet-open-and-age-classes.json", "participations-open-and-age-classes.json"),
];

string fixtures = Path.Combine(AppContext.BaseDirectory, "fixtures");
if (!Directory.Exists(fixtures))
{
    fixtures = Path.Combine(Directory.GetCurrentDirectory(), "tools", "visual-review", "fixtures");
}

WebApplicationBuilder builder = WebApplication.CreateSlimBuilder(args);
#pragma warning disable S1075 // Dev-only stub; the port is documented in docs/visual-review.md
builder.WebHost.UseUrls("http://localhost:5199");
#pragma warning restore S1075
WebApplication app = builder.Build();

IResult Fixture(string name) =>
    Results.Text(File.ReadAllText(Path.Combine(fixtures, name)), "application/json");

foreach ((string slug, string fixture, string participations) in meets)
{
    app.MapGet($"/meets/{slug}", () => Fixture(fixture));
    app.MapGet($"/meets/{slug}/participations", () => Fixture(participations));
    app.MapGet($"/meets/{slug}/team-points", () => Results.Text("{\"women\":[],\"men\":[],\"combined\":[]}", "application/json"));
}

app.MapGet("/athletes", () => Results.Text("[]", "application/json"));
app.MapGet("/meets", () => Results.Text("[]", "application/json"));
app.MapFallback(() => Results.NotFound());

await app.RunAsync();
