#:sdk Microsoft.NET.Sdk.Web

// Each meet serves the same participations: a domestic meet with results, an international
// meet with results, an upcoming international meet with registered lifters and an old domestic
// meet whose body weights are unknown.
(string Slug, string Fixture)[] meets =
[
    ("visual-review-meet", "meet.json"),
    ("visual-review-international", "meet-international.json"),
    ("visual-review-registrations", "meet-registrations.json"),
    ("visual-review-old-meet", "meet-old.json"),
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

foreach ((string slug, string fixture) in meets)
{
    app.MapGet($"/meets/{slug}", () => Fixture(fixture));
    app.MapGet($"/meets/{slug}/participations", () => Fixture("participations.json"));
    app.MapGet($"/meets/{slug}/team-points", () => Results.Text("{\"women\":[],\"men\":[],\"combined\":[]}", "application/json"));
}

app.MapGet("/athletes", () => Results.Text("[]", "application/json"));
app.MapGet("/meets", () => Results.Text("[]", "application/json"));
app.MapFallback(() => Results.NotFound());

await app.RunAsync();
