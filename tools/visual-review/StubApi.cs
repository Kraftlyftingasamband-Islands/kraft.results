#:sdk Microsoft.NET.Sdk.Web

const string MeetSlug = "visual-review-meet";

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

app.MapGet($"/meets/{MeetSlug}", () => Fixture("meet.json"));
app.MapGet($"/meets/{MeetSlug}/participations", () => Fixture("participations.json"));
app.MapGet($"/meets/{MeetSlug}/records", () => Fixture("records.json"));
app.MapGet($"/meets/{MeetSlug}/team-points", () => Results.Text("{\"women\":[],\"men\":[],\"combined\":[]}", "application/json"));
app.MapGet("/athletes", () => Results.Text("[]", "application/json"));
app.MapGet("/meets", () => Results.Text("[]", "application/json"));
app.MapFallback(() => Results.NotFound());

await app.RunAsync();
