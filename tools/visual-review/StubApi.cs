#:sdk Microsoft.NET.Sdk.Web
#:property RunAnalyzers=false

// The first four meets serve the same participations: a domestic meet with results, an international
// meet with results, an upcoming international meet with registered lifters and an old domestic
// meet whose body weights are unknown. Then a meet with open and age classes, an upcoming domestic meet
// open for registration, which shows visitors no lifters and global admins its registered lifters (the stub checks
// no roles; the page asks only for the Admin role), and a domestic meet whose registration has closed,
// which lists its registered lifters, and one whose published schedule ("Dagskrá") replaces that list.
// Then an international meet without automatic places, whose results entry page has a field for each place.
// Last a meet where only the women's session has started, so the men's body weights are withheld.
// The gallery serves many photos for the domestic meet, three for the international meet and
// none for the old meet; /images stands in for the external image host.
(string Slug, string Fixture, string Participations, string RegisteredLifters)[] meets =
[
    ("visual-review-meet", "meet.json", "participations.json", "participations-empty.json"),
    ("visual-review-international", "meet-international.json", "participations.json", "participations-empty.json"),
    ("visual-review-registrations", "meet-registrations.json", "participations.json", "registered-lifters-international.json"),
    ("visual-review-old-meet", "meet-old.json", "participations.json", "participations-empty.json"),
    ("visual-review-open-and-age-classes", "meet-open-and-age-classes.json", "participations-open-and-age-classes.json", "participations-empty.json"),
    ("visual-review-upcoming", "meet-upcoming.json", "participations-empty.json", "registered-lifters.json"),
    ("visual-review-registered", "meet-registered.json", "participations-empty.json", "registered-lifters.json"),
    ("visual-review-schedule", "meet-schedule.json", "participations-empty.json", "registered-lifters-schedule.json"),
    ("visual-review-masters", "meet-masters.json", "participations-masters.json", "participations-empty.json"),
    ("visual-review-unpublished", "meet-unpublished.json", "participations.json", "participations-empty.json"),
    ("visual-review-typed-places", "meet-typed-places.json", "participations-typed-places.json", "participations-empty.json"),
    ("visual-review-withheld-body-weights", "meet-withheld-body-weights.json", "participations-withheld-body-weights.json", "participations-empty.json"),
];

(string Slug, string Photos)[] galleries =
[
    ("visual-review-meet", "photos.json"),
    ("visual-review-international", "photos-few.json"),
    ("visual-review-old-meet", "photos-empty.json"),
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

// Answered requests leave "Mitt félag" and "Beiðnir" until /visual-review/club-admin/{state} or
// /visual-review/claims/empty/{empty} resets them.
HashSet<int> answeredRequests = [];

string WithoutAnswered(System.Text.Json.Nodes.JsonArray requests)
{
    foreach (System.Text.Json.Nodes.JsonNode? request in requests.Where(r => answeredRequests.Contains((int)r!["nominationId"]!)).ToList())
    {
        requests.Remove(request);
    }

    return requests.ToJsonString();
}

// "Live lists": POST /visual-review/live/added stands for someone else answering the last request of each list and
// another lifter asking, so an open "Mitt félag" or "Beiðnir" shows a grey answered row and an outlined new one
// once the waiting-requests stream sends the new revision; /visual-review/live/none resets.
bool liveAdded = false;
string LiveRevision() => liveAdded ? "visual-review-added" : "visual-review";

System.Text.Json.Nodes.JsonArray WithLiveChange(System.Text.Json.Nodes.JsonArray requests)
{
    if (!liveAdded || requests.Count == 0)
    {
        return requests;
    }

    System.Text.Json.Nodes.JsonNode arrived = requests[^1]!.DeepClone();
    arrived["nominationId"] = (int)arrived["nominationId"]! + 100;
    arrived["athleteSlug"] = "sunna-palsdottir";
    arrived["athleteName"] = "Sunna Pálsdóttir";
    arrived["birthYear"] = 2007;
    requests.RemoveAt(requests.Count - 1);
    requests.Add(arrived);
    return requests;
}

IResult RequestFixture(string name)
{
    System.Text.Json.Nodes.JsonNode root = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(fixtures, name)))!;

    if (root is System.Text.Json.Nodes.JsonArray list)
    {
        return Results.Text(WithoutAnswered(WithLiveChange(list)), "application/json");
    }

    root["waitingRequests"] = System.Text.Json.Nodes.JsonNode.Parse(WithoutAnswered(WithLiveChange(root["waitingRequests"]!.AsArray())));
    return Results.Text(root.ToJsonString(), "application/json");
}

// "Unpublished": a finished domestic meet whose results are not published, so an admin sees "Birta úrslit" in the
// notice. POST /meets/visual-review-unpublished/results/publish publishes it; POST /visual-review/meet-unpublished/reset
// unpublishes it again.
bool unpublishedPublished = false;

IResult UnpublishedMeet()
{
    System.Text.Json.Nodes.JsonNode meet = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(fixtures, "meet-unpublished.json")))!;
    meet["publishedResults"] = unpublishedPublished;
    return Results.Text(meet.ToJsonString(), "application/json");
}

foreach ((string slug, string fixture, string participations, string registeredLifters) in meets)
{
    app.MapGet($"/meets/{slug}", () => slug == "visual-review-unpublished" ? UnpublishedMeet() : Fixture(fixture));
    app.MapGet($"/meets/{slug}/participations", () => Fixture(participations));
    app.MapGet($"/meets/{slug}/registered-lifters", () => Fixture(registeredLifters));
    app.MapGet($"/meets/{slug}/team-points", () => Results.Text("{\"women\":[],\"men\":[],\"combined\":[]}", "application/json"));
}

app.MapPost("/meets/visual-review-unpublished/results/publish", () =>
{
    unpublishedPublished = true;
    return Results.NoContent();
});
app.MapPost("/visual-review/meet-unpublished/reset", () =>
{
    unpublishedPublished = false;
    return Results.NoContent();
});

// "Live meet": an ongoing meet whose page keeps itself live over GET /meets/visual-review-live/stream.
// POST /visual-review/meet-live/changed makes Birna Test's third squat good and sends "changed"; /reset undoes it.
int liveMeetChanges = 0;

string LiveMeetParticipations()
{
    System.Text.Json.Nodes.JsonArray participations = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(fixtures, "participations.json")))!.AsArray();

    if (liveMeetChanges > 0)
    {
        System.Text.Json.Nodes.JsonNode birna = participations.First(p => (int)p!["participationId"]! == 2)!;
        foreach (System.Text.Json.Nodes.JsonNode? attempt in birna["attempts"]!.AsArray())
        {
            if ((int)attempt!["discipline"]! == 1 && (int)attempt["round"]! == 3)
            {
                attempt["isGood"] = true;
            }
        }

        birna["total"] = (decimal)birna["total"]! + 5m;
    }

    return participations.ToJsonString();
}

async IAsyncEnumerable<System.Net.ServerSentEvents.SseItem<string>> LiveMeetEvents([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
{
    int sent = liveMeetChanges;
    yield return new System.Net.ServerSentEvents.SseItem<string>("visual-review-live", "connected");

    while (!cancellationToken.IsCancellationRequested)
    {
        try
        {
            await Task.Delay(TimeSpan.FromMilliseconds(250), cancellationToken);
        }
        catch (OperationCanceledException)
        {
            yield break;
        }

        if (liveMeetChanges != sent)
        {
            sent = liveMeetChanges;
            yield return new System.Net.ServerSentEvents.SseItem<string>("visual-review-live", "changed");
        }
    }
}

app.MapGet("/meets/visual-review-live", () => Fixture("meet-live.json"));
app.MapGet("/meets/visual-review-live/participations", () => Results.Text(LiveMeetParticipations(), "application/json"));
app.MapGet("/meets/visual-review-live/stream", (CancellationToken cancellationToken) => TypedResults.ServerSentEvents(LiveMeetEvents(cancellationToken)));
app.MapPost("/visual-review/meet-live/{state}", (string state) =>
{
    liveMeetChanges = state == "changed" ? liveMeetChanges + 1 : 0;
    return Results.NoContent();
});

foreach ((string slug, string photos) in galleries)
{
    app.MapGet($"/meets/{slug}/photos", () => Fixture(photos));
}

// A placeholder photo letterboxed in the requested box, like the image host's resized variants.
// "broken-" files answer 404 and the large variant of "slow-" files never arrives in time.
app.MapGet("/images/{file}", async (string file, int width, int height, CancellationToken cancellationToken) =>
{
    if (file.StartsWith("broken-", StringComparison.Ordinal))
    {
        return Results.NotFound();
    }

    if (file.StartsWith("slow-", StringComparison.Ordinal) && width > 75)
    {
        await Task.Delay(TimeSpan.FromSeconds(30), cancellationToken);
    }

    int hue = (file.Sum(c => c) * 37) % 360;
    int photoHeight = Math.Min(height, width * 3 / 4);
    int top = (height - photoHeight) / 2;
    string svg = $"""
        <svg xmlns="http://www.w3.org/2000/svg" width="{width}" height="{height}" viewBox="0 0 {width} {height}">
          <rect width="{width}" height="{height}" fill="#000"/>
          <rect y="{top}" width="{width}" height="{photoHeight}" fill="hsl({hue} 35% 45%)"/>
          <circle cx="{width / 2}" cy="{top + (photoHeight * 2 / 5)}" r="{photoHeight / 6}" fill="hsl({hue} 30% 75%)"/>
          <rect x="{width / 4}" y="{top + (photoHeight * 3 / 5)}" width="{width / 2}" height="{photoHeight / 3}" rx="{width / 20}" fill="hsl({hue} 30% 70%)"/>
        </svg>
        """;
    return Results.Text(svg, "image/svg+xml");
});

app.MapGet("/meets/types", () => Fixture("meet-types.json"));
app.MapGet("/meets/earlier", () => Fixture("earlier-meets.json"));

// "Vista" on /meets/create opens a meet the stub serves; the posted meet is not kept.
app.MapPost("/meets", () => Results.Text("{\"slug\":\"visual-review-meet\"}", "application/json", statusCode: StatusCodes.Status201Created));

// "Birta dagskrá" publishes the schedule until "Hætta við birtingu"; saved times and
// moved groups answer 204 and are not kept. POST /visual-review/sessions/{state} arranges the groups here and on "Dagskrá":
// "fixture" (as in the files), "one", "two", "two-days" or "untimed". On "Dagskrá", "late" and "late-estimate" are "two"
// with session 2 moved 35 minutes, as the session before runs late, and "running" is "fixture" with the squat done and
// the later lifts 15 minutes behind the plan.
bool preparationSchedulePublished = false;
string sessionState = "fixture";
app.MapPost("/visual-review/sessions/{state}", (string state) =>
{
    sessionState = state;
    return Results.NoContent();
});
app.MapGet("/meets/visual-review-meet/preparation", () =>
{
    System.Text.Json.Nodes.JsonNode root = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(fixtures, "meet-preparation.json")))!;
    SessionArrangement.Apply(root, sessionState);
    if (preparationSchedulePublished)
    {
        root["schedulePublishedAt"] = "2025-03-10T10:00:00";
        root["scheduleUpdatedAt"] = "2025-03-12T14:05:00";
    }

    return Results.Text(root.ToJsonString(), "application/json");
});
app.MapPost("/meets/visual-review-meet/preparation/schedule/publish", () =>
{
    preparationSchedulePublished = true;
    return Results.NoContent();
});
app.MapDelete("/meets/visual-review-meet/preparation/schedule/publish", () =>
{
    preparationSchedulePublished = false;
    return Results.NoContent();
});
app.MapPut("/meets/visual-review-meet/preparation/sessions/{sessionId:int}", (int sessionId) => Results.NoContent());
app.MapPut("/meets/visual-review-meet/preparation/groups/{groupId:int}", (int groupId) => Results.NoContent());
app.MapPost("/meets/visual-review-meet/preparation/groups/proposal", () => Results.NoContent());

// "Pallur 1": the operator screen of a running platform (GET /meets/visual-review-meet/platforms/1 and its stream).
// "Pallur 2" serves the same state under its own number, so the meet bar's switch between them can be tried.
// The lifter's minute started 18 seconds ago and Dagur's next-weight minute 22 seconds ago. Presses answer 204 and change
// nothing. POST /visual-review/platform/offline/true refuses the stream with 503, so the screen shows the connection lost.
// POST /visual-review/platform/group/2 moves the platform on to holl 2, so holl 1's lifters are listed under the table
// for correcting (platform-other-groups.json); /1 brings it back. With holl 1 lifting, holl 2 waits under the table
// (platform-waiting-group.json), with Sif Reyndar's opener missing. A reload shows the change.
// POST /visual-review/platform/wait/break shows the break before the bench press (9:42 left, openers locking in 6:42),
// /wait/session the wait before session 2 (start 16:00, the server's clock at 15:00), /wait/late the same with the start
// moved to 16:35, /wait/late-estimate while it can still move, and /wait/none the lift again.
// POST /visual-review/platform/undo/long makes the action "Afturkalla" names a corrected attempt of a lifter with a very
// long name, /undo/none leaves nothing to undo, and /undo/short brings back Birkir's "Stöng tilbúin".
// POST /visual-review/platform/finished/true finishes the platform: holl 1 is listed with its third round open to
// "Aukatilraun", and "Afturkalla" names the last lifter's third mark (/undo/long and /undo/none still apply); /false
// brings the running platform back.
string platformWait = "none";
string platformUndo = "short";
bool platformOffline = false;
bool platformFinished = false;
int platformGroup = 1;

string PlatformState(int number = 1)
{
    DateTime now = DateTime.UtcNow;
    string state = File.ReadAllText(Path.Combine(fixtures, "platform-state.json"))
        .Replace("__NOW__", now.ToString("O"), StringComparison.Ordinal)
        .Replace("__BAR_READY__", now.AddSeconds(-18).ToString("O"), StringComparison.Ordinal)
        .Replace("__MARKED__", now.AddSeconds(-22).ToString("O"), StringComparison.Ordinal);

    System.Text.Json.Nodes.JsonNode root = System.Text.Json.Nodes.JsonNode.Parse(state)!;
    root["platformNumber"] = number;

    if (platformWait != "none")
    {
        ApplyPlatformWait(root, platformWait, now);
    }

    if (platformFinished)
    {
        ApplyPlatformFinished(root, System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(fixtures, "platform-other-groups.json")))!);
    }

    if (platformUndo == "none")
    {
        root["undo"] = null;
    }
    else if (platformUndo == "long")
    {
        root["undo"] = System.Text.Json.Nodes.JsonNode.Parse("""
            {"platformActionId":42,"kind":8,"name":"Aðalheiður Guðbjörg Steinunn Vilhjálmsdóttir von Brandenburg-Schwerin","round":1,"weight":187.5,"good":true}
            """);
    }

    if (platformFinished)
    {
        return root.ToJsonString();
    }

    if (platformGroup == 1)
    {
        root["otherGroups"] = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(fixtures, "platform-waiting-group.json")));
        return root.ToJsonString();
    }

    root["position"]!["groupNumber"] = platformGroup;
    root["otherGroups"] = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(fixtures, "platform-other-groups.json")));
    return root.ToJsonString();
}

async IAsyncEnumerable<System.Net.ServerSentEvents.SseItem<string>> PlatformEvents(int number, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
{
    yield return new System.Net.ServerSentEvents.SseItem<string>(PlatformState(number), "state");

    while (!cancellationToken.IsCancellationRequested && !platformOffline)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);
        }
        catch (OperationCanceledException)
        {
            yield break;
        }

        yield return new System.Net.ServerSentEvents.SseItem<string>(string.Empty, "heartbeat");
    }
}

app.MapGet("/meets/visual-review-meet/platforms/{number:int:range(1,2)}", (int number) => Results.Text(PlatformState(number), "application/json"));
app.MapGet("/meets/visual-review-meet/platforms/{number:int:range(1,2)}/stream", (int number, CancellationToken cancellationToken) =>
    platformOffline ? Results.StatusCode(503) : TypedResults.ServerSentEvents(PlatformEvents(number, cancellationToken)));

// A weight of 187,5 for Dagur breaks the rule against going lighter than a failed lift until confirmed, as does a
// corrected weight that is not a multiple of 2.5 kg. Birkir (1002), whose clock runs, may not have his weight changed
// until confirmed.
app.MapPost("/meets/visual-review-meet/platforms/{number:int:range(1,2)}/{**action}", async (string action, HttpRequest request) =>
{
    if (action is "requested-weights" or "corrections/attempts")
    {
        using System.Text.Json.JsonDocument body = await System.Text.Json.JsonDocument.ParseAsync(request.Body);
        decimal weight = body.RootElement.GetProperty("weight").GetDecimal();
        bool confirmed = body.RootElement.TryGetProperty("confirmed", out System.Text.Json.JsonElement c) && c.GetBoolean();

        if (!confirmed && action == "requested-weights" && body.RootElement.GetProperty("participationId").GetInt32() == 1002 && weight != 200m)
        {
            return Results.Text("{\"code\":\"Platforms.WeightBreaksRule\",\"description\":\"Ekki má breyta þyngd eftir að stöngin er tilbúin.\"}", "application/json", statusCode: 409);
        }

        if (!confirmed && action == "requested-weights" && weight == 187.5m)
        {
            return Results.Text("{\"code\":\"Platforms.WeightBreaksRule\",\"description\":\"187,5 er léttara en síðasta tilraun, 190,0.\"}", "application/json", statusCode: 409);
        }

        if (!confirmed && action == "corrections/attempts" && weight % 2.5m != 0)
        {
            string text = weight.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',');
            return Results.Text("{\"code\":\"Platforms.WeightBreaksRule\",\"description\":\"" + text + " er ekki margfeldi af 2,5 kg.\"}", "application/json", statusCode: 409);
        }
    }

    return Results.NoContent();
});
// Session 2 starts 35 minutes late, and its lifts and expected end with it.
static void MoveSecondSession(System.Text.Json.Nodes.JsonNode root, bool isEstimate)
{
    System.Text.Json.Nodes.JsonNode session = root["sessions"]![1]!;
    TimeSpan delay = TimeSpan.FromMinutes(35);
    session["movedStart"] = Later(session["startsAt"]!, delay);
    session["isMovedStartEstimate"] = isEstimate;
    session["expectedEnd"] = Later(session["expectedEnd"]!, delay);

    foreach (System.Text.Json.Nodes.JsonNode? group in session["groups"]!.AsArray())
    {
        foreach (System.Text.Json.Nodes.JsonNode? lift in group!["lifts"]!.AsArray())
        {
            // The session's start is an estimate only while the moved start is.
            if (!(bool)lift!["isEstimate"]!)
            {
                lift["isEstimate"] = isEstimate;
            }

            lift["startsAt"] = Later(lift["startsAt"]!, delay);
        }
    }
}

// The squat is done by both groups, and its last mark leaves the later lifts 15 minutes behind the plan.
static void RunFirstSession(System.Text.Json.Nodes.JsonNode root)
{
    System.Text.Json.Nodes.JsonNode session = root["sessions"]![0]!;
    TimeSpan delay = TimeSpan.FromMinutes(15);
    session["expectedEnd"] = Later(session["expectedEnd"]!, delay);

    foreach (System.Text.Json.Nodes.JsonNode? group in session["groups"]!.AsArray())
    {
        System.Text.Json.Nodes.JsonArray lifts = group!["lifts"]!.AsArray();
        lifts.RemoveAt(0);

        foreach (System.Text.Json.Nodes.JsonNode? lift in lifts)
        {
            lift!["startsAt"] = Later(lift["startsAt"]!, delay);
        }
    }
}

static string Later(System.Text.Json.Nodes.JsonNode time, TimeSpan delay) =>
    DateTime.Parse(time.ToJsonString().Trim('"'), System.Globalization.CultureInfo.InvariantCulture)
        .Add(delay)
        .ToString("s", System.Globalization.CultureInfo.InvariantCulture);

// The wait before the first lift of a lift: nobody has lifted in it, and no clock runs.
static System.Text.Json.Nodes.JsonObject Wait(string state, DateTime now)
{
    bool isLate = state is "late" or "late-estimate";
    DateTime announced = now.Date.AddHours(16);
    DateTime until = state == "break" ? now.AddSeconds(582) : announced.AddMinutes(isLate ? 35 : 0);

    return new System.Text.Json.Nodes.JsonObject
    {
        ["kind"] = state == "break" ? 0 : 1,
        ["lift"] = state == "break" ? 2 : 1,
        ["sessionNumber"] = state == "break" ? null : 2,
        ["until"] = until.ToString("O"),
        ["openersLockAt"] = until.AddMinutes(-3).ToString("O"),
        ["announcedStart"] = isLate ? announced.ToString("O") : null,
        ["isEstimate"] = state == "late-estimate",
    };
}

static DateTime WaitClock(string state, DateTime now) => state is "session" or "late" or "late-estimate" ? now.Date.AddHours(15) : now;

static void ApplyPlatformWait(System.Text.Json.Nodes.JsonNode root, string state, DateTime now)
{
    DateTime serverNow = WaitClock(state, now);
    root["serverNow"] = serverNow.ToString("O");
    root["wait"] = Wait(state, serverNow);
    root["position"]!["discipline"] = state == "break" ? 2 : 1;
    root["position"]!["round"] = 1;
    root["clock"] = null;
    root["pendingWeights"] = new System.Text.Json.Nodes.JsonArray();
    root["nextRound"] = new System.Text.Json.Nodes.JsonArray();

    foreach (System.Text.Json.Nodes.JsonNode? row in root["table"]!.AsArray())
    {
        foreach (System.Text.Json.Nodes.JsonNode? marked in row!["marked"]!.AsArray())
        {
            marked!["extraAttemptOffered"] = false;
        }

        System.Text.Json.Nodes.JsonArray cells = row!["attempts"]!.AsArray();

        for (int i = 0; i < cells.Count; i++)
        {
            cells[i]!["good"] = null;
            cells[i]!["skipped"] = false;

            if (i > 0)
            {
                cells[i]!["weight"] = null;
            }
        }
    }

    // The order of the round: the table's openers, lightest first.
    System.Text.Json.Nodes.JsonObject[] order =
    [
        .. root["table"]!.AsArray()
            .Where(row => row!["attempts"]![0]!["weight"] is not null)
            .OrderBy(row => row!["attempts"]![0]!["weight"]!.GetValue<decimal>())
            .ThenBy(row => row!["lotNo"]?.GetValue<int>())
            .Select(row => new System.Text.Json.Nodes.JsonObject
            {
                ["participationId"] = row!["participationId"]!.DeepClone(),
                ["name"] = row["name"]!.DeepClone(),
                ["lotNo"] = row["lotNo"]?.DeepClone(),
                ["weight"] = row["attempts"]![0]!["weight"]!.DeepClone(),
                ["isWeightGiven"] = false,
                ["settings"] = row["settings"]!.DeepClone(),
            }),
    ];
    root["current"] = order[0];
    root["next"] = new System.Text.Json.Nodes.JsonArray([.. order.Skip(1)]);
}

// Every lift is done: nobody is on the platform, and only the third round can still be repeated.
static void ApplyPlatformFinished(System.Text.Json.Nodes.JsonNode root, System.Text.Json.Nodes.JsonNode otherGroups)
{
    foreach (string property in new[] { "position", "current", "clock", "wait" })
    {
        root[property] = null;
    }

    foreach (string property in new[] { "next", "nextRound", "missingOpeners", "pendingWeights", "table", "sessionGroups" })
    {
        root[property] = new System.Text.Json.Nodes.JsonArray();
    }

    System.Text.Json.Nodes.JsonNode[] rows = [.. otherGroups.AsArray().SelectMany(group => group!["rows"]!.AsArray()).Select(row => row!)];

    foreach (System.Text.Json.Nodes.JsonNode row in rows)
    {
        row["openers"] = new System.Text.Json.Nodes.JsonArray();

        foreach (System.Text.Json.Nodes.JsonNode? marked in row["marked"]!.AsArray())
        {
            marked!["extraAttemptOffered"] = (int)marked["round"]! == 3;
        }
    }

    root["otherGroups"] = otherGroups;

    System.Text.Json.Nodes.JsonNode last = rows[^1]["marked"]!.AsArray()[^1]!;
    root["undo"] = new System.Text.Json.Nodes.JsonObject
    {
        ["platformActionId"] = 43,
        ["kind"] = 0,
        ["name"] = rows[^1]["name"]!.DeepClone(),
        ["round"] = last["round"]!.DeepClone(),
        ["weight"] = last["weight"]!.DeepClone(),
        ["good"] = last["good"]!.DeepClone(),
    };
}

app.MapPost("/visual-review/platform/finished/{finished}", (bool finished) =>
{
    platformFinished = finished;
    return Results.NoContent();
});
app.MapPost("/visual-review/platform/wait/{state}", (string state) =>
{
    platformWait = state;
    return Results.NoContent();
});
app.MapPost("/visual-review/platform/undo/{action}", (string action) =>
{
    platformUndo = action;
    return Results.NoContent();
});
app.MapPost("/visual-review/platform/offline/{offline}", (bool offline) =>
{
    platformOffline = offline;
    return Results.NoContent();
});
app.MapPost("/visual-review/platform/group/{group:int}", (int group) =>
{
    platformGroup = group;
    return Results.NoContent();
});

// The venue's displays. GET /meets/{slug}/displays gives the "Skjáir" card two platforms ("Pallur 1", "Pallur 2");
// POST /visual-review/displays/platforms/1 gives one. /displays/visual-review-display serves the audience screen of a
// running platform, and /displays/visual-review-display/scoreboard its scoreboard with a group of 14 in a full meet;
// POST /visual-review/display/{state} changes what it shows at once, with state lift (Birkir at 262,5, his minute from
// 0:42), record (the same as a record attempt that would give 1st place), bench (the scoreboard of 20 lifters in a
// bench-only meet), good or bad (the white "Gild" or red "Ógild" screen
// after a new mark, for 5 seconds), long (a 28-character name at 80,0), name40 (a 40-character name), waiting (before the
// group starts, no clock), finished (the meet's title), gone (the key no longer works) or offline (the stream refused,
// so the screen keeps its picture with "Samband rofið"). /displays/visual-review-gone always answers 404. The same state
// holds the warm-up display's part: in lift, round 2 of the squat with group 2 after 14 lifts; locks, round 3 with the
// next lift's openers and group 2's openers locking after 1 lift; bench20, a bench-only meet with 20 lifters a column;
// lastlift, the platform's last lift with no group after it. /displays/{key}/loaders shows the same state to the loaders;
// squat, bench, deadlift and missing are the loaders' mock states (a squat at 200,0; a bench press with blocks, a
// note and no lift-off, which the first upcoming lifter does not want either; the heaviest deadlift; settings not filled in), heavy is 525 kg (ten 25 kg discs a side) and last has no one
// after the current lifter. break and session show the wait before a lift: the break before the bench press and the
// start of session 2 (the server's clock at 15:00), with group 1's openers on the warm-up display. late and late-estimate
// are session with the start moved to 16:35; next-late is lift with the next group's session moved to 16:35.
int displayPlatforms = 2;
string displayState = "lift";
int displayVersion = 0;
DateTime displayMarkAt = DateTime.UtcNow.AddMinutes(-5);

static string Link(int number) =>
    new System.Text.Json.Nodes.JsonObject { ["platformNumber"] = number, ["key"] = number == 1 ? "visual-review-display" : $"visual-review-display-{number}" }.ToJsonString();

app.MapGet("/meets/{slug}/displays", (string slug) =>
    Results.Text("[" + string.Join(",", Enumerable.Range(1, displayPlatforms).Select(Link)) + "]", "application/json"));
app.MapPost("/meets/{slug}/platforms/{number:int}/display-key/renewal", (string slug, int number) => Results.Text(Link(number), "application/json"));
app.MapPost("/visual-review/displays/platforms/{count:int}", (int count) =>
{
    displayPlatforms = count;
    return Results.NoContent();
});

static System.Text.Json.Nodes.JsonObject DisplayLifter(int id, string name, string gender, string club, string clubShort, string weightClass, int discipline, decimal weight, bool?[] marks, int round, bool current, decimal? record = null, int? place = null, System.Text.Json.Nodes.JsonObject? settings = null)
{
    System.Text.Json.Nodes.JsonArray attempts = [];

    for (int i = 0; i < marks.Length; i++)
    {
        attempts.Add((System.Text.Json.Nodes.JsonNode)new System.Text.Json.Nodes.JsonObject { ["round"] = i + 1, ["good"] = marks[i], ["isCurrent"] = current && i + 1 == round });
    }

    return new System.Text.Json.Nodes.JsonObject
    {
        ["participationId"] = id,
        ["name"] = name,
        ["gender"] = gender,
        ["club"] = club,
        ["clubShort"] = clubShort,
        ["clubLogo"] = null,
        ["weightClass"] = weightClass,
        ["discipline"] = discipline,
        ["round"] = round,
        ["weight"] = weight,
        ["attempts"] = attempts,
        ["currentRecord"] = record,
        ["placeIfGood"] = place,
        ["settings"] = settings ?? Rack(),
    };
}

// Squat position: 0 Inn, 1 Bein, 2 Vinstri inn, 3 Hægri inn. Discipline: 1 squat, 2 bench press, 3 deadlift.
static System.Text.Json.Nodes.JsonObject Rack(int? squat = null, int? position = null, string? squatNote = null, int? bench = null, int? safety = null, int? blocks = null, string? benchNote = null, bool liftOff = true) =>
    new()
    {
        ["squatRackHeight"] = squat,
        ["squatRackPosition"] = position,
        ["squatNote"] = squatNote,
        ["benchRackHeight"] = bench,
        ["benchSafetyHeight"] = safety,
        ["benchBlocksCm"] = blocks,
        ["benchNote"] = benchNote,
        ["benchLiftOff"] = liftOff,
    };

static System.Text.Json.Nodes.JsonObject Upcoming(int id, string name, string gender, decimal weight, int discipline, System.Text.Json.Nodes.JsonObject settings) =>
    new() { ["participationId"] = id, ["name"] = name, ["gender"] = gender, ["weight"] = weight, ["discipline"] = discipline, ["settings"] = settings };


static System.Text.Json.Nodes.JsonObject NextLifter(int id, string name, string gender, decimal weight) =>
    new() { ["participationId"] = id, ["name"] = name, ["gender"] = gender, ["weight"] = weight };

// Negative weights are failed attempts, null a round with no weight; pending weights are handed in, not yet judged.
static System.Text.Json.Nodes.JsonArray RowAttempts(params (int Discipline, decimal?[] Weights, bool Pending)[] lifts)
{
    System.Text.Json.Nodes.JsonArray attempts = [];

    foreach ((int discipline, decimal?[] weights, bool pending) in lifts)
    {
        for (int i = 0; i < 3; i++)
        {
            decimal? weight = i < weights.Length ? weights[i] : null;
            bool isPending = pending && i == weights.Length - 1;
            attempts.Add((System.Text.Json.Nodes.JsonNode)new System.Text.Json.Nodes.JsonObject
            {
                ["discipline"] = discipline,
                ["round"] = i + 1,
                ["weight"] = weight is decimal w ? Math.Abs(w) : null,
                ["good"] = weight is decimal g && !isPending ? g > 0 : null,
            });
        }
    }

    return attempts;
}

static decimal Best(IEnumerable<decimal?> weights) => weights.Select(w => w ?? 0m).Append(0m).Max();

static System.Text.Json.Nodes.JsonObject Row(int lot, string name, string gender, string club, string weightClass, System.Text.Json.Nodes.JsonArray attempts, decimal total, int place) =>
    new()
    {
        ["participationId"] = lot,
        ["lot"] = lot,
        ["name"] = name,
        ["gender"] = gender,
        ["clubShort"] = club,
        ["weightClass"] = weightClass,
        ["ageClass"] = "open",
        ["attempts"] = attempts,
        ["total"] = total,
        ["place"] = place,
    };

// The 14 lifters of a full meet in two classes; Birkir (lot 2) takes his second deadlift at 262,5. markGood is null
// while he lifts, or the verdict once marked.
static System.Text.Json.Nodes.JsonArray FullMeetRows(bool? markGood)
{
    (int Lot, string Name, string Club, string Class, decimal[] Squat, decimal[] Bench, decimal[] Deadlift)[] lifters =
    [
        (1, "Andri Steinarsson", "KFR", "83", [215m, 225m, -232.5m], [140m, 147.5m, -152.5m], [240m, 270m]),
        (2, "Birkir Hauksson", "BRE", "83", [205m, 215m, 220m], [135m, 142.5m, 145m], [245m, 262.5m]),
        (3, "Dagur Elíasson", "ÁRM", "83", [195m, -205m, 205m], [130m, 135m, -140m], [230m, 245m]),
        (4, "Fannar Gíslason", "MAS", "83", [190m, 200m, -207.5m], [125m, -130m, 130m], [220m, -235m]),
        (5, "Hákon Leifsson", "STJ", "83", [180m, 187.5m, 195m], [120m, 125m, 127.5m], [215m, 227.5m]),
        (6, "Jökull Pálsson", "KA", "83", [170m, 180m, 185m], [110m, 115m, -120m], [200m, 212.5m]),
        (7, "Kjartan Orri Bjarkason", "AKR", "83", [160m, 170m, -177.5m], [100m, 105m, 107.5m], [190m, 202.5m]),
        (8, "Logi Sverrisson", "KFR", "93", [235m, 245m, -252.5m], [155m, 162.5m, 165m], [270m, 285m]),
        (9, "Magni Þórarinsson", "ÁRM", "93", [225m, 237.5m, 242.5m], [150m, -157.5m, 157.5m], [260m, 275m]),
        (10, "Nökkvi Rúnarsson", "BRE", "93", [220m, 230m, -237.5m], [145m, 150m, -155m], [255m, 265m]),
        (11, "Ólafur Breki Jónasson", "STJ", "93", [210m, 220m, 225m], [140m, 145m, 147.5m], [240m, 255m]),
        (12, "Sindri Viðarsson", "MAS", "93", [200m, -210m, 210m], [130m, 137.5m, -142.5m], [235m, 250m]),
        (13, "Tómas Ingi Hilmarsson", "KA", "93", [190m, 200m, 205m], [125m, 130m, -135m], [225m, 237.5m]),
        (14, "Úlfur Atlason", "AKR", "93", [185m, 195m, -202.5m], [120m, 122.5m, 125m], [210m, 222.5m]),
    ];

    List<(int Index, decimal?[] Deadlift, bool Done, decimal Total)> rows = [];

    for (int i = 0; i < lifters.Length; i++)
    {
        decimal second = lifters[i].Deadlift[1];
        bool birkir = lifters[i].Lot == 2;
        bool done = Math.Abs(second) < 262.5m || (birkir && markGood is not null);
        decimal?[] deadlift = [lifters[i].Deadlift[0], birkir && markGood == false ? -Math.Abs(second) : second];
        decimal total = Best(lifters[i].Squat.Cast<decimal?>()) + Best(lifters[i].Bench.Cast<decimal?>()) + Best(done ? deadlift : deadlift.Take(1));
        rows.Add((i, deadlift, done, total));
    }

    System.Text.Json.Nodes.JsonArray result = [];

    foreach (string weightClass in new[] { "83", "93" })
    {
        int place = 1;

        foreach ((int index, decimal?[] deadlift, bool done, decimal total) in rows.Where(r => lifters[r.Index].Class == weightClass).OrderByDescending(r => r.Total))
        {
            (int lot, string name, string club, _, decimal[] squat, decimal[] bench, _) = lifters[index];
            System.Text.Json.Nodes.JsonArray attempts = RowAttempts((1, squat.Cast<decimal?>().ToArray(), false), (2, bench.Cast<decimal?>().ToArray(), false), (3, deadlift, !done));
            result.Add((System.Text.Json.Nodes.JsonNode)Row(lot, name, "m", club, weightClass, attempts, total, place++));
        }
    }

    return result;
}

// The largest group: 20 women in four classes of a bench-only meet; Móeiður (lot 12) takes her second attempt at 80,0.
static System.Text.Json.Nodes.JsonArray BenchRows()
{
    string[] names = ["Alda Sif Geirsdóttir", "Bergdís Ólafsdóttir", "Diljá Rós Hauksdóttir", "Edda Björk Jónsdóttir", "Freyja Pálsdóttir", "Gréta Snorradóttir", "Heiða Karlsdóttir", "Ísold Arnarsdóttir", "Jara Steinsdóttir", "Katla Bjarnadóttir", "Lilja Dögg Atladóttir", "Móeiður Hilmarsdóttir", "Nanna Leifsdóttir", "Ragna Viðarsdóttir", "Salka Þórsdóttir", "Signý Elíasdóttir", "Svala Gísladóttir", "Tinna Rúnarsdóttir", "Una Sverrisdóttir", "Þórdís Orradóttir"];
    string[] clubs = ["KFR", "BRE", "ÁRM", "MAS", "STJ", "KA", "AKR"];
    string[] classes = ["57", "63", "69", "76"];
    System.Text.Json.Nodes.JsonArray result = [];

    for (int i = 0; i < names.Length; i++)
    {
        decimal opener = 47.5m + (i / 5 * 7.5m) + ((4 - (i % 5)) * 5m);
        bool done = opener + 2.5m < 80m && i != 11;
        decimal second = done && i % 6 == 4 ? -(opener + 2.5m) : opener + 2.5m;
        decimal best = done && second > 0 ? second : opener;
        result.Add((System.Text.Json.Nodes.JsonNode)Row(i + 1, names[i], "f", clubs[i % 7], classes[i / 5], RowAttempts((2, [opener, second], !done)), best, (i % 5) + 1));
    }

    return result;
}

System.Text.Json.Nodes.JsonObject Mark(System.Text.Json.Nodes.JsonObject lifter, bool good) =>
    new() { ["lifter"] = lifter, ["good"] = good, ["judgedAt"] = displayMarkAt.ToString("O") };

static System.Text.Json.Nodes.JsonObject WarmupWeight(string name, decimal? weight, DateTime? owedSince) =>
    new() { ["name"] = name, ["weight"] = weight, ["owedSince"] = owedSince?.ToString("O") };

static System.Text.Json.Nodes.JsonObject WarmupOpeners(int group, int discipline, IEnumerable<System.Text.Json.Nodes.JsonObject> lifters) =>
    new() { ["groupNumber"] = group, ["discipline"] = discipline, ["lifters"] = new System.Text.Json.Nodes.JsonArray([.. lifters]) };

static System.Text.Json.Nodes.JsonArray LeftInRound(IEnumerable<(string Name, decimal Weight)> lifters) =>
    [.. lifters.Select((l, i) => (System.Text.Json.Nodes.JsonNode)new System.Text.Json.Nodes.JsonObject { ["name"] = l.Name, ["weight"] = l.Weight, ["liftsUntilTurn"] = i + 1 })];

static System.Text.Json.Nodes.JsonObject? Warmup(string state, DateTime now)
{
    (string Name, decimal Weight)[] groupTwo = [
        ("Magni Þórarinsson", 185m), ("Nökkvi Rúnarsson", 190m), ("Ólafur Breki Jónasson", 192.5m), ("Sindri Viðarsson", 200m),
        ("Tómas Ingi Hilmarsson", 205m), ("Úlfur Atlason", 210m), ("Viktor Snær Ómarsson", 217.5m), ("Þór Einarsson", 225m),
        ("Ægir Máni Stefánsson", 227.5m), ("Baldur Freyr Sigurjónsson", 230m), ("Egill Örn Kristinsson", 235m), ("Garðar Hólm Björnsson", 240m),
        ("Ívar Darri Guðmundsson", 247.5m), ("Orri Steinn Vilhjálmsson Kristjánsson", 260m),
    ];
    System.Text.Json.Nodes.JsonObject nextGroup = WarmupOpeners(2, 1, groupTwo.Select(l => WarmupWeight(l.Name, l.Weight, null)));

    switch (state)
    {
        case "finished":
            return null;
        case "locks":
            (string, decimal)[] bench = [("Andri Steinarsson", 110m), ("Dagur Elíasson", 115m), ("Hákon Leifsson", 120m), ("Birkir Hauksson", 122.5m), ("Fannar Gíslason", 127.5m), ("Jökull Pálsson", 130m), ("Kjartan Orri Bjarkason", 140m), ("Logi Sverrisson", 145m)];
            return new System.Text.Json.Nodes.JsonObject
            {
                ["groupNumber"] = 1, ["discipline"] = 1, ["round"] = 3,
                ["leftInRound"] = LeftInRound([("Jökull Pálsson", 217.5m), ("Kjartan Orri Bjarkason", 222.5m), ("Logi Sverrisson", 227.5m)]),
                ["nextRound"] = new System.Text.Json.Nodes.JsonArray(),
                ["nextLift"] = WarmupOpeners(1, 2, bench.Select(l => WarmupWeight(l.Item1, l.Item2, null))),
                ["nextGroup"] = nextGroup, ["liftsLeft"] = 4, ["liftsUntilLock"] = 1, ["isSingleLift"] = false,
            };
        case "bench20":
            IEnumerable<(string, decimal)> twenty = Enumerable.Range(0, 20).Select(i => (groupTwo[i % groupTwo.Length].Name, 100m + (2.5m * i)));
            return new System.Text.Json.Nodes.JsonObject
            {
                ["groupNumber"] = 1, ["discipline"] = 2, ["round"] = 1,
                ["leftInRound"] = LeftInRound(twenty.Take(19)),
                ["nextRound"] = new System.Text.Json.Nodes.JsonArray([.. twenty.Take(20).Select((l, i) => WarmupWeight(l.Item1, i < 18 ? l.Item2 + 5m : null, i < 18 ? null : now.AddSeconds(-30 - i)))]),
                ["nextLift"] = null,
                ["nextGroup"] = WarmupOpeners(2, 2, twenty.Select(l => WarmupWeight(l.Item1, l.Item2 + 10m, null))),
                ["liftsLeft"] = 60, ["liftsUntilLock"] = null, ["isSingleLift"] = true,
            };
        case "lastlift":
            return new System.Text.Json.Nodes.JsonObject
            {
                ["groupNumber"] = 2, ["discipline"] = 3, ["round"] = 3,
                ["leftInRound"] = LeftInRound([("Úlfur Atlason", 290m), ("Viktor Snær Ómarsson", 300m)]),
                ["nextRound"] = new System.Text.Json.Nodes.JsonArray(),
                ["nextLift"] = null, ["nextGroup"] = null, ["liftsLeft"] = 3, ["liftsUntilLock"] = null, ["isSingleLift"] = false,
            };
        default:
            return new System.Text.Json.Nodes.JsonObject
            {
                ["groupNumber"] = 1, ["discipline"] = 1, ["round"] = 2,
                ["leftInRound"] = LeftInRound([("Fannar Gíslason", 202.5m), ("Hákon Leifsson", 205m), ("Jökull Pálsson", 210m), ("Kjartan Orri Bjarkason", 215m), ("Logi Sverrisson", 220m)]),
                ["nextRound"] = new System.Text.Json.Nodes.JsonArray(WarmupWeight("Andri Steinarsson", 187.5m, null), WarmupWeight("Dagur Elíasson", null, now.AddSeconds(-22))),
                ["nextLift"] = null, ["nextGroup"] = nextGroup, ["liftsLeft"] = 14, ["liftsUntilLock"] = null, ["isSingleLift"] = false,
            };
    }
}

// The group's openers for a lift, lightest first, as the board holds them.
static (int Id, string Name, decimal Weight)[] Openers(System.Text.Json.Nodes.JsonArray rows, int discipline) =>
    [.. rows
        .Select(row => (
            Id: row!["participationId"]!.GetValue<int>(),
            Name: row["name"]!.GetValue<string>(),
            Weight: row["attempts"]!.AsArray().Single(a => a!["discipline"]!.GetValue<int>() == discipline && a["round"]!.GetValue<int>() == 1)!["weight"]!.GetValue<decimal>()))
        .OrderBy(l => l.Weight)
        .ThenBy(l => l.Id)];

// The warm-up part during a wait: group 1's openers in the first column, the next group's as they were.
static System.Text.Json.Nodes.JsonObject WaitingWarmup(System.Text.Json.Nodes.JsonObject warmup, int discipline, (int Id, string Name, decimal Weight)[] openers)
{
    warmup["discipline"] = discipline;
    warmup["round"] = 1;
    warmup["nextRound"] = new System.Text.Json.Nodes.JsonArray();
    warmup["liftsLeft"] = 3 * openers.Length;
    warmup["openers"] = WarmupOpeners(1, discipline, openers.Select(l => WarmupWeight(l.Name, l.Weight, null)));
    return warmup;
}

// The board during a wait: only openers are in, so no results, totals or places.
static System.Text.Json.Nodes.JsonArray WaitingRows(System.Text.Json.Nodes.JsonArray rows)
{
    foreach (System.Text.Json.Nodes.JsonNode? row in rows)
    {
        row!["total"] = 0;
        row["place"] = 0;

        foreach (System.Text.Json.Nodes.JsonNode? attempt in row["attempts"]!.AsArray())
        {
            attempt!["good"] = null;

            if (attempt["round"]!.GetValue<int>() > 1)
            {
                attempt["weight"] = null;
            }
        }
    }

    return rows;
}

string DisplayStateJson()
{
    DateTime now = DateTime.UtcNow;
    System.Text.Json.Nodes.JsonObject? current = DisplayLifter(2, "Birkir Hauksson", "m", "Breiðablik", "BRE", "83", 3, 262.5m, [true, null, null], 2, true, displayState == "record" ? 260m : null, displayState == "record" ? 1 : null, Rack(14, 0));
    System.Text.Json.Nodes.JsonObject? next = NextLifter(10, "Nökkvi Rúnarsson", "m", 265m);
    System.Text.Json.Nodes.JsonArray upcoming = [Upcoming(10, "Nökkvi Rúnarsson", "m", 265m, 3, Rack()), Upcoming(1, "Andri Steinarsson", "m", 270m, 3, Rack())];
    System.Text.Json.Nodes.JsonObject? clock = new() { ["startedAt"] = now.AddSeconds(-18).ToString("O"), ["stoppedAt"] = null };
    System.Text.Json.Nodes.JsonObject? mark = Mark(DisplayLifter(5, "Hákon Leifsson", "m", "Stjarnan", "STJ", "83", 3, 257.5m, [true, true, null], 2, false), true);
    System.Text.Json.Nodes.JsonArray rows = FullMeetRows(null);
    int[] disciplines = [1, 2, 3];
    bool waiting = false;
    DateTime serverNow = WaitClock(displayState, now);
    System.Text.Json.Nodes.JsonObject? wait = null;
    System.Text.Json.Nodes.JsonObject? warmup = Warmup(displayState, now);

    switch (displayState)
    {
        case "next-late":
            warmup!["nextGroupStart"] = new System.Text.Json.Nodes.JsonObject
            {
                ["movedStart"] = now.Date.AddHours(16).AddMinutes(35).ToString("O"),
                ["announcedStart"] = now.Date.AddHours(16).ToString("O"),
            };
            break;
        case "break" or "session" or "late" or "late-estimate":
            int lift = displayState == "break" ? 2 : 1;
            wait = Wait(displayState, serverNow);
            rows = WaitingRows(rows);
            (int Id, string Name, decimal Weight)[] openers = Openers(rows, lift);
            current = DisplayLifter(openers[0].Id, openers[0].Name, "m", "Ármann", "ÁRM", "93", lift, openers[0].Weight, [null, null, null], 1, true);
            next = NextLifter(openers[1].Id, openers[1].Name, "m", openers[1].Weight);
            clock = null;
            waiting = true;
            warmup = WaitingWarmup(warmup!, lift, openers);
            break;
        case "good" or "bad":
            bool good = displayState == "good";
            mark = Mark(DisplayLifter(2, "Birkir Hauksson", "m", "Breiðablik", "BRE", "83", 3, 262.5m, [true, good, null], 2, false), good);
            current = DisplayLifter(10, "Nökkvi Rúnarsson", "m", "Ármann", "ÁRM", "93", 3, 265m, [true, null, null], 2, true);
            next = NextLifter(8, "Logi Sverrisson", "m", 285m);
            upcoming = [Upcoming(8, "Logi Sverrisson", "m", 285m, 3, Rack()), Upcoming(2, "Birkir Hauksson", "m", 270m, 3, Rack())];
            rows = FullMeetRows(good);
            clock = null;
            break;
        case "board20":
            current = DisplayLifter(12, "Móeiður Hilmarsdóttir", "f", "Stjarnan", "STJ", "69", 2, 80m, [true, null, null], 2, true);
            next = NextLifter(18, "Tinna Rúnarsdóttir", "f", 82.5m);
            rows = BenchRows();
            disciplines = [2];
            break;
        case "long":
            current = DisplayLifter(30, "Kristjana Ósk Þorvaldsdóttir", "f", "Lyftingadeild Stjörnunnar", "STJ", "69", 3, 80m, [false, true, null], 3, true);
            next = NextLifter(31, "Tinna Rúnarsdóttir", "f", 82.5m);
            break;
        case "name40":
            current = DisplayLifter(32, "Guðmundur Sigurbjörn Þorvaldsson Hallgríms", "m", "Kraftlyftingadeild Breiðabliks", "BRE", "120+", 3, 330m, [true, true, null], 3, true);
            break;
        case "waiting":
            current = DisplayLifter(33, "Alda Sif Geirsdóttir", "f", "Ármann", "ÁRM", "57", 1, 67.5m, [null, null, null], 1, true);
            next = NextLifter(34, "Edda Björk Jónsdóttir", "f", 70m);
            clock = null;
            waiting = true;
            mark = null;
            rows = [];
            break;
        case "squat":
            current = DisplayLifter(2, "Birkir Hauksson", "m", "Breiðablik", "BRE", "83", 1, 200m, [true, null, null], 2, true, settings: Rack(14, 0));
            next = NextLifter(4, "Fannar Gíslason", "m", 202.5m);
            upcoming = [Upcoming(4, "Fannar Gíslason", "m", 202.5m, 1, Rack(12, 2)), Upcoming(5, "Hákon Leifsson", "m", 205m, 1, Rack(16, 1))];
            break;
        case "bench":
            current = DisplayLifter(4, "Fannar Gíslason", "m", "Ármann", "ÁRM", "93", 2, 132.5m, [true, null, null], 2, true, settings: Rack(bench: 7, safety: 3, blocks: 10, benchNote: "Fætur á kubbum", liftOff: false));
            next = NextLifter(5, "Hákon Leifsson", "m", 135m);
            upcoming = [Upcoming(5, "Hákon Leifsson", "m", 135m, 2, Rack(bench: 8, safety: 4, liftOff: false)), Upcoming(6, "Jökull Pálsson", "m", 135m, 2, Rack(bench: 6, safety: 3, blocks: 5))];
            break;
        case "deadlift":
            current = DisplayLifter(7, "Kjartan Orri Bjarkason", "m", "Stjarnan", "STJ", "93", 3, 327.5m, [true, null, null], 2, true, settings: Rack(14, 0, "Ekki sýnt"));
            next = NextLifter(8, "Logi Sverrisson", "m", 330m);
            upcoming = [Upcoming(8, "Logi Sverrisson", "m", 330m, 3, Rack()), Upcoming(9, "Magni Þórarinsson", "m", 335m, 3, Rack())];
            break;
        case "missing":
            current = DisplayLifter(33, "Alda Sif Geirsdóttir", "f", "Ármann", "ÁRM", "57", 1, 67.5m, [null, null, null], 1, true, settings: Rack());
            next = NextLifter(34, "Edda Björk Jónsdóttir", "f", 70m);
            upcoming = [Upcoming(34, "Edda Björk Jónsdóttir", "f", 70m, 1, Rack(8, 0)), Upcoming(35, "Freyja Pálsdóttir", "f", 72.5m, 1, Rack())];
            break;
        case "heavy":
            current = DisplayLifter(32, "Guðmundur Sigurbjörn Þorvaldsson Hallgríms", "m", "Breiðablik", "BRE", "93", 3, 525m, [true, true, null], 3, true, settings: Rack());
            next = NextLifter(7, "Kjartan Orri Bjarkason", "m", 340m);
            upcoming = [Upcoming(7, "Kjartan Orri Bjarkason", "m", 340m, 3, Rack()), Upcoming(33, "Alda Sif Geirsdóttir", "f", 70m, 1, Rack(8, 3))];
            break;
        case "last":
            current = DisplayLifter(2, "Birkir Hauksson", "m", "Breiðablik", "BRE", "83", 3, 280m, [true, true, null], 3, true, settings: Rack());
            next = null;
            upcoming = [];
            break;
        case "finished":
            current = null;
            next = null;
            upcoming = [];
            clock = null;
            rows = [];
            break;
        case "locks":
            current = DisplayLifter(5, "Hákon Leifsson", "m", "Stjarnan", "STJ", "83", 1, 212.5m, [true, true, null], 3, true);
            clock = new() { ["startedAt"] = now.AddSeconds(-5).ToString("O"), ["stoppedAt"] = null };
            break;
        case "bench20":
            current = DisplayLifter(1, "Alda Sif Geirsdóttir", "f", "Ármann", "ÁRM", "57", 2, 97.5m, [null, null, null], 1, true);
            rows = BenchRows();
            disciplines = [2];
            break;
        case "lastlift":
            current = DisplayLifter(13, "Tómas Ingi Hilmarsson", "m", "Ármann", "ÁRM", "93", 3, 285m, [true, true, null], 3, true);
            break;
    }

    return new System.Text.Json.Nodes.JsonObject
    {
        ["meetTitle"] = "Bikarmót í klassískum kraftlyftingum",
        ["platformNumber"] = 1,
        ["current"] = current,
        ["isWaiting"] = waiting,
        ["clock"] = clock,
        ["next"] = next,
        ["lastMark"] = mark,
        ["warmup"] = warmup,
        ["wait"] = wait,
        ["serverNow"] = serverNow.ToString("O"),
        ["upcoming"] = upcoming,
        ["disciplines"] = new System.Text.Json.Nodes.JsonArray([.. disciplines.Select(d => (System.Text.Json.Nodes.JsonNode)d)]),
        ["calcPlaces"] = true,
        ["rows"] = rows,
    }.ToJsonString();
}

async IAsyncEnumerable<System.Net.ServerSentEvents.SseItem<string>> DisplayEvents([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
{
    int sent = displayVersion;
    int quiet = 0;
    yield return new System.Net.ServerSentEvents.SseItem<string>(DisplayStateJson(), "state");

    while (!cancellationToken.IsCancellationRequested && displayState is not ("offline" or "gone"))
    {
        try
        {
            await Task.Delay(TimeSpan.FromMilliseconds(200), cancellationToken);
        }
        catch (OperationCanceledException)
        {
            yield break;
        }

        if (sent != displayVersion)
        {
            sent = displayVersion;
            if (displayState is "offline" or "gone")
            {
                yield break;
            }

            quiet = 0;
            yield return new System.Net.ServerSentEvents.SseItem<string>(DisplayStateJson(), "state");
        }
        else if (++quiet == 25)
        {
            quiet = 0;
            yield return new System.Net.ServerSentEvents.SseItem<string>(string.Empty, "heartbeat");
        }
    }
}

app.MapGet("/displays/visual-review-display", () => displayState == "gone" ? Results.NotFound() : Results.Text(DisplayStateJson(), "application/json"));
app.MapGet("/displays/visual-review-display/stream", (CancellationToken cancellationToken) =>
    displayState switch
    {
        "gone" => Results.Text("{\"code\":\"Displays.NotFound\",\"description\":\"The display link does not work.\"}", "application/json", statusCode: 404),
        "offline" => Results.StatusCode(503),
        _ => TypedResults.ServerSentEvents(DisplayEvents(cancellationToken)),
    });
app.MapGet("/displays/visual-review-gone/stream", () =>
    Results.Text("{\"code\":\"Displays.NotFound\",\"description\":\"The display link does not work.\"}", "application/json", statusCode: 404));
app.MapPost("/visual-review/display/{state}", (string state) =>
{
    if (state is "good" or "bad")
    {
        displayMarkAt = DateTime.UtcNow;
    }

    displayState = state;
    displayVersion++;
    return Results.NoContent();
});

// "Vigtun": a saved weigh-in is kept until the stub restarts, with the locked openers the request leaves out. A body
// weight above 200 is refused and keeps nothing, and so are a weigh-in changed since the form read it and a missing
// opener that is not confirmed.
System.Text.Json.Nodes.JsonNode meetWeighIn = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(fixtures, "meet-weigh-in.json")))!;
Lock weighInGate = new();

app.MapGet("/meets/visual-review-meet/preparation/weigh-in", () =>
{
    lock (weighInGate)
    {
        return Results.Text(meetWeighIn.ToJsonString(), "application/json");
    }
});
app.MapPut("/meets/visual-review-meet/preparation/weigh-in/{athleteSlug}", async (string athleteSlug, HttpRequest request) =>
{
    System.Text.Json.Nodes.JsonNode body = (await System.Text.Json.Nodes.JsonNode.ParseAsync(request.Body))!;

    if ((decimal)body["bodyWeight"]! > 200m)
    {
        return Results.Text("{\"code\":\"Meets.OutsideRegisteredWeightClass\",\"description\":\"Outside the registered class.\"}", "application/json", statusCode: StatusCodes.Status409Conflict);
    }

    lock (weighInGate)
    {
        System.Text.Json.Nodes.JsonNode lifter = meetWeighIn["groups"]!.AsArray()
            .SelectMany(g => g!["lifters"]!.AsArray())
            .Concat(meetWeighIn["unplaced"]!.AsArray())
            .Single(l => (string?)l!["athleteSlug"] == athleteSlug)!;

        int[] locked = [.. lifter["lockedOpeners"]!.AsArray().Select(d => (int)d!)];
        int[] given = [.. body["openers"]!.AsArray().Select(o => (int)o!["discipline"]!)];

        bool IsSaved(System.Text.Json.Nodes.JsonNode weighIn)
        {
            HashSet<(int Discipline, decimal Weight)> Free(System.Text.Json.Nodes.JsonNode of) => [.. of["openers"]!.AsArray()
                .Select(o => (Discipline: (int)o!["discipline"]!, Weight: (decimal)o["weight"]!))
                .Where(o => !locked.Contains(o.Discipline))];

            return (decimal?)weighIn["bodyWeight"] == (decimal?)lifter["bodyWeight"] && Free(weighIn).SetEquals(Free(lifter));
        }

        if (body["seen"] is System.Text.Json.Nodes.JsonNode seen && !IsSaved(seen) && !IsSaved(body))
        {
            return Results.Text("{\"code\":\"WeighIn.Changed\",\"description\":\"The weigh-in has changed.\"}", "application/json", statusCode: StatusCodes.Status409Conflict);
        }

        string[] missing = [.. meetWeighIn["disciplines"]!.AsArray()
            .Select(d => (int)d!)
            .Where(d => !locked.Contains(d) && !given.Contains(d))
            .Select(d => $"{(d == 1 ? "Hnébeygja" : d == 2 ? "Bekkpressa" : "Réttstöðulyfta")}: opnun vantar.")];

        if (missing.Length > 0 && body["confirmed"]?.GetValue<bool>() is not true)
        {
            return Results.Text($"{{\"code\":\"WeighIn.OpenersQuestionable\",\"description\":\"{string.Join(' ', missing)}\"}}", "application/json", statusCode: StatusCodes.Status409Conflict);
        }

        lifter["participationId"] ??= Random.Shared.Next(10_000, 100_000);
        lifter["bodyWeight"] = body["bodyWeight"]!.DeepClone();

        lifter["openers"] = new System.Text.Json.Nodes.JsonArray([.. lifter["openers"]!.AsArray()
            .Where(o => locked.Contains((int)o!["discipline"]!))
            .Concat(body["openers"]!.AsArray().Where(o => !locked.Contains((int)o!["discipline"]!)))
            .OrderBy(o => (int)o!["discipline"]!)
            .Select(o => o!.DeepClone())]);
    }

    return Results.NoContent();
});

// "Statíf": a saved setting is kept until /visual-review/racks/{all|bench|deadlift}, which reads the fixture again and
// sets the lifts the meet contests. A note "villa" is refused, so the page shows that the save failed.
System.Text.Json.Nodes.JsonNode ReadRacks() => System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(fixtures, "meet-racks.json")))!;
string[] rackSettings = ["squatRackHeight", "squatRackPosition", "squatNote", "benchRackHeight", "benchSafetyHeight", "benchBlocksCm", "benchNote", "benchLiftOff"];
System.Text.Json.Nodes.JsonNode meetRacks = ReadRacks();
Lock racksGate = new();

app.MapPost("/visual-review/racks/{lifts}", (string lifts) =>
{
    lock (racksGate)
    {
        meetRacks = ReadRacks();
        int[] disciplines = lifts switch { "bench" => [2], "deadlift" => [3], _ => [1, 2, 3] };
        meetRacks["disciplines"] = new System.Text.Json.Nodes.JsonArray([.. disciplines.Select(d => (System.Text.Json.Nodes.JsonNode?)d)]);
    }

    return Results.NoContent();
});
app.MapGet("/meets/visual-review-meet/preparation/racks", () =>
{
    lock (racksGate)
    {
        return Results.Text(meetRacks.ToJsonString(), "application/json");
    }
});
app.MapPut("/meets/visual-review-meet/preparation/racks/{athleteSlug}", async (string athleteSlug, HttpRequest request) =>
{
    System.Text.Json.Nodes.JsonNode body = (await System.Text.Json.Nodes.JsonNode.ParseAsync(request.Body))!;
    string setting = rackSettings[(int)body["setting"]!];

    if (body["settings"]![setting]?.ToString() == "villa")
    {
        return Results.StatusCode(StatusCodes.Status500InternalServerError);
    }

    lock (racksGate)
    {
        System.Text.Json.Nodes.JsonNode? lifter = meetRacks["groups"]!.AsArray()
            .SelectMany(g => g!["lifters"]!.AsArray())
            .Concat(meetRacks["unplaced"]!.AsArray())
            .FirstOrDefault(l => (string)l!["athleteSlug"]! == athleteSlug);

        if (lifter is null)
        {
            return Results.Text("{\"code\":\"Preparation.LifterNotFound\",\"description\":\"No such lifter.\"}", "application/json", statusCode: StatusCodes.Status404NotFound);
        }

        lifter["settings"]![setting] = body["settings"]![setting]?.DeepClone();
    }

    return Results.NoContent();
});

// The meet form: a save that leaves out juniors answers the refusal for five lifters registered as juniors; any other saves.
app.MapPut("/meets/visual-review-meet", async (HttpRequest request) =>
{
    using System.Text.Json.JsonDocument body = await System.Text.Json.JsonDocument.ParseAsync(request.Body);
    return (body.RootElement.GetProperty("ageGroups").GetInt32() & 1) == 0
        ? Results.Text("{\"code\":\"Meets.AgeGroupInUse\",\"description\":\"Lifters are in an age group the meet would no longer be for.\",\"groups\":[{\"group\":1,\"athleteCount\":5}]}", "application/json", statusCode: StatusCodes.Status409Conflict)
        : Results.Ok();
});

// Only visual-review-schedule has a published schedule; the other meets answer 404, as the API does for a visitor
// before publishing.
app.MapGet("/meets/visual-review-schedule/schedule", () =>
{
    System.Text.Json.Nodes.JsonNode root = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(fixtures, "schedule.json")))!;
    bool isLate = sessionState is "late" or "late-estimate";
    SessionArrangement.Apply(root, isLate ? "two" : sessionState);

    if (isLate)
    {
        MoveSecondSession(root, isEstimate: sessionState == "late-estimate");
    }

    if (sessionState == "running")
    {
        RunFirstSession(root);
    }

    return Results.Text(root.ToJsonString(), "application/json");
});

// The records board and its standards page ("Íslenskir staðlar"): the same answers for every board, with filled and empty
// standards and one that credits a lifter. A save is answered but nothing is kept.
app.MapGet("/eras", () => Fixture("eras.json"));
app.MapGet("/records", () => Fixture("records.json"));
app.MapGet("/records/standards", () => Fixture("record-standards.json"));
app.MapPut("/records/standards", () => Results.NoContent());

// GET /rankings: a fictional ranking of 40 lifters, paged as the real API pages it. The year is the
// one asked for, null for 'all', and 2026 standing in for the season year when none is given.
app.MapGet("/rankings", (int? page, int? pageSize, string? year) =>
{
    System.Text.Json.Nodes.JsonArray all = System.Text.Json.Nodes.JsonNode.Parse(
        File.ReadAllText(Path.Combine(fixtures, "rankings.json")))!.AsArray();
    int size = Math.Clamp(pageSize ?? 50, 1, 100);
    int current = Math.Max(1, page ?? 1);
    System.Text.Json.Nodes.JsonArray items = [.. all.Skip((current - 1) * size).Take(size).Select(e => e!.DeepClone())];
    int? shownYear = year switch
    {
        null => 2026,
        "all" => null,
        _ => int.Parse(year, System.Globalization.CultureInfo.InvariantCulture),
    };
    System.Text.Json.Nodes.JsonObject response = new()
    {
        ["entries"] = new System.Text.Json.Nodes.JsonObject
        {
            ["items"] = items,
            ["page"] = current,
            ["pageSize"] = size,
            ["totalCount"] = all.Count,
        },
        ["year"] = shownYear,
    };
    return Results.Text(response.ToJsonString(), "application/json");
});

// GET /rankings/map: the map of the same 40 lifters, total lines for classic lifting, genders as the
// names suggest. Lines are precomputed into the fixture; equipment 'all' answers 400 as the real API does.
app.MapGet("/rankings/map", (string? equipmentType, string? gender, string? year) =>
{
    if (equipmentType is not ("classic" or "equipped"))
    {
        return Results.BadRequest(new { code = "Rankings.MapNeedsEquipment", description = "The map needs equipmentType 'classic' or 'equipped'." });
    }

    System.Text.Json.Nodes.JsonArray genders = System.Text.Json.Nodes.JsonNode.Parse(
        File.ReadAllText(Path.Combine(fixtures, "rankings-map.json")))!.AsArray();
    System.Text.Json.Nodes.JsonArray shown = [];
    foreach (System.Text.Json.Nodes.JsonNode? node in genders.Where(g => gender is null || (string?)g!["gender"] == gender))
    {
        shown.Add(node!.DeepClone());
    }

    System.Text.Json.Nodes.JsonObject response = new()
    {
        ["genders"] = shown,
        ["year"] = year switch
        {
            null => 2026,
            "all" => null,
            _ => int.Parse(year, System.Globalization.CultureInfo.InvariantCulture),
        },
    };
    return Results.Text(response.ToJsonString(), "application/json");
});

// A search for a meet date (the results-entry add bar) answers two lifters: one with a club on the meet date, one
// without. A search without one (the meet page's "Viltu keppa?") answers visual-review-athlete and a lifter who
// cannot be claimed. A search for the masters-only meet answers a master with one category, an open lifter with none
// and a lifter without a date of birth.
app.MapGet("/athletes", (string? search, string? meetDate, string? meet) =>
{
    if (string.IsNullOrEmpty(search))
    {
        return Results.Text("[]", "application/json");
    }

    if (meet == "visual-review-masters")
    {
        return Fixture("athlete-search-masters.json");
    }

    return Fixture(meetDate is null ? "athlete-search-claim.json" : "athlete-search.json");
});

// POST /visual-review/club-admin-athlete/{bool} makes the lifter a club admin: the history previews answer
// 409 ClubHistory.AthleteIsClubAdmin and approving a claim answers 409 AthleteClaims.ClubAdminOfOtherClub.
bool clubAdminAthlete = false;
const string AthleteIsClubAdmin = "{\"code\":\"ClubHistory.AthleteIsClubAdmin\",\"description\":\"Sigríður Jónsdóttir er stjórnandi félagsins Stjarnan. Taka þarf það hlutverk af áður en skipt er um félag.\"}";
IResult Preview(int changed) => clubAdminAthlete
    ? Results.Text(AthleteIsClubAdmin, "application/json", statusCode: StatusCodes.Status409Conflict)
    : Results.Text($"{{\"changedResultCount\":{changed}}}", "application/json");
app.MapPost("/visual-review/club-admin-athlete/{on:bool}", (bool on) =>
{
    clubAdminAthlete = on;
    return Results.NoContent();
});
app.MapGet("/athletes/visual-review-athlete/clubhistory/preview", () => Preview(1));
app.MapGet("/athletes/visual-review-athlete/clubhistory/{id:int}/preview", (int id) => Preview(0));
app.MapGet("/athletes/visual-review-athlete/clubhistory/{id:int}/removal-preview", (int id) => Preview(2));
app.MapGet("/countries", () => Fixture("countries.json"));
app.MapGet("/teams/options", () => Fixture("club-options.json"));
app.MapGet("/athletes/visual-review-athlete/edit", () => Fixture("athlete-edit.json"));
app.MapGet("/athletes/visual-review-athlete", () => Fixture("athlete.json"));
app.MapGet("/athletes/visual-review-athlete/personalbests", () => Fixture("athlete-personal-bests.json"));
app.MapGet("/athletes/visual-review-athlete/records", () => Fixture("athlete-records.json"));
app.MapGet("/athletes/visual-review-athlete/participations", () => Fixture("athlete-participations.json"));
app.MapGet("/athletes/visual-review-athlete/clubhistory", () => Fixture("athlete-club-history.json"));
app.MapGet("/athletes/visual-review-athlete/clubhistory/entries", () => Fixture("athlete-club-history-entries.json"));
app.MapGet("/athletes/visual-review-athlete/bans", () => Fixture("athlete-bans.json"));
app.MapPost("/athletes/visual-review-athlete/bans", () => Results.Text("{\"banId\":3}", "application/json", statusCode: StatusCodes.Status201Created));
app.MapPut("/athletes/visual-review-athlete/bans/{id:int}", (int id) => Results.NoContent());
app.MapDelete("/athletes/visual-review-athlete/bans/{id:int}", (int id) => Results.NoContent());
app.MapGet("/teams/visual-review-club", () => Fixture("club.json"));
// The layout's site search lists visual-review-meet for any search; the meet list itself stays empty.
app.MapGet("/meets", (string? search) => string.IsNullOrEmpty(search)
    ? Results.Text("[]", "application/json")
    : Fixture("meet-search.json"));
app.MapGet("/users/1/edit", () => Fixture("user-edit.json"));
app.MapGet("/users/2/edit", () => Fixture("user-edit-linked.json"));
app.MapGet("/users/3/edit", () => Fixture("user-edit-future-switch.json"));
app.MapGet("/users/4/edit", () => Fixture("user-edit-no-club.json"));
app.MapPut("/users/{userId:int}", () => Results.Ok());

// Registration: username "tekid" or e-mail "tekid@example.com" is taken, username "margar" is rate limited,
// anyone else gets an unsigned token for a user without roles (the client only reads its claims).
app.MapPost("/users/register", async (HttpRequest request) =>
{
    using System.Text.Json.JsonDocument body = await System.Text.Json.JsonDocument.ParseAsync(request.Body);
    string userName = body.RootElement.GetProperty("userName").GetString() ?? string.Empty;
    string email = body.RootElement.GetProperty("email").GetString() ?? string.Empty;

    if (userName == "margar")
    {
        return Results.StatusCode(StatusCodes.Status429TooManyRequests);
    }

    if (userName == "tekid")
    {
        return Results.Text("{\"code\":\"Users.UserNameExists\",\"description\":\"User name already exists\"}", "application/json", statusCode: StatusCodes.Status409Conflict);
    }

    if (email == "tekid@example.com")
    {
        return Results.Text("{\"code\":\"Users.EmailExists\",\"description\":\"There is already a user with that e-mail\"}", "application/json", statusCode: StatusCodes.Status409Conflict);
    }

    static string Encode(string json) => Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(json)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    long expires = DateTimeOffset.UtcNow.AddHours(1).ToUnixTimeSeconds();
    string token = $"{Encode("{\"alg\":\"none\"}")}.{Encode($"{{\"sub\":\"99\",\"name\":\"{userName}\",\"exp\":{expires}}}")}.";
    return Results.Text($"{{\"accessToken\":\"{token}\",\"refreshToken\":\"\"}}", "application/json");
});
app.MapPatch("/users/{userId:int}/role", () => Results.Ok());
app.MapPut("/users/{userId:int}/club-admin", async (HttpRequest request) =>
{
    using StreamReader reader = new(request.Body);
    string body = await reader.ReadToEndAsync();
    return body.Contains("\"confirmed\":true", StringComparison.Ordinal)
        ? Results.Ok()
        : Results.Text("{\"code\":\"ClubAdmins.LastClubAdmin\",\"description\":\"The user is the club's last admin.\"}", "application/json", statusCode: StatusCodes.Status409Conflict);
});

// Password reset links: every user gets the same canned link; the token "visual-review-token" works and any
// other is dead, so both views of the reset page can be loaded.
const string ResetLinkDead = "{\"code\":\"Users.PasswordResetLinkDead\",\"description\":\"The password reset link has expired or has already been used.\"}";
app.MapPost("/users/{userId:int}/password-reset-link", () =>
    Results.Text("{\"token\":\"visual-review-token\",\"expiresAt\":\"2026-12-27T14:05:00Z\"}", "application/json"));
app.MapPost("/users/password-reset/check", async (HttpRequest request) =>
{
    using System.Text.Json.JsonDocument body = await System.Text.Json.JsonDocument.ParseAsync(request.Body);
    return body.RootElement.GetProperty("token").GetString() == "visual-review-token"
        ? Results.Ok()
        : Results.Text(ResetLinkDead, "application/json", statusCode: StatusCodes.Status400BadRequest);
});
app.MapPost("/users/password-reset", async (HttpRequest request) =>
{
    using System.Text.Json.JsonDocument body = await System.Text.Json.JsonDocument.ParseAsync(request.Body);
    return body.RootElement.GetProperty("token").GetString() == "visual-review-token"
        ? Results.Ok()
        : Results.Text(ResetLinkDead, "application/json", statusCode: StatusCodes.Status400BadRequest);
});

// The athlete page's claim card follows one claim on visual-review-athlete; POST /visual-review/claim/{offer}
// sets it directly (0 CanClaim, 1 Waiting, 2 Mine, 3 NotOffered) and POST /visual-review/claims/empty/{bool}
// empties "Beiðnir".
int claimOffer = 0;
bool claimsEmpty = false;
const string WaitingClaim = "{\"offer\":1,\"claimId\":11,\"requestedOn\":\"2027-01-04T12:00:00Z\"}";
IResult ClaimState() => claimOffer == 1
    ? Results.Text(WaitingClaim, "application/json")
    : Results.Text($"{{\"offer\":{claimOffer},\"claimId\":null,\"requestedOn\":null}}", "application/json");
app.MapGet("/athletes/visual-review-athlete/claim", ClaimState);
app.MapGet("/athletes/{slug}/claim", (string slug) => Results.Text("{\"offer\":3,\"claimId\":null,\"requestedOn\":null}", "application/json"));
app.MapPost("/athletes/visual-review-athlete/claims", () =>
{
    claimOffer = 1;
    return ClaimState();
});
app.MapPost("/claims/{claimId:int}/withdraw", (int claimId) =>
{
    claimOffer = 0;
    return Results.NoContent();
});
app.MapPost("/users/me/athlete/undo", () =>
{
    claimOffer = 0;
    return Results.NoContent();
});

// "Mitt félag": POST /visual-review/club-admin/{state} makes the signed-in user admin of Stjarnan with
// another admin (1), as its last admin (2), or of no club (0).
int clubAdminState = 0;
string AdministeredClub() => clubAdminState == 0 ? "null" : "{\"slug\":\"stjarnan\",\"title\":\"Stjarnan\"}";

// The waiting claim (/visual-review/claim/1) waits on the club unless POST /visual-review/claim-waits-on-club/false.
bool claimWaitsOnClub = true;
string WaitingClaimOfUser()
{
    if (claimOffer != 1)
    {
        return "null";
    }

    string waitsOnClub = claimWaitsOnClub ? "true" : "false";
    return $"{{\"athleteSlug\":\"visual-review-athlete\",\"athleteName\":\"Sigríður Jónsdóttir\",\"waitsOnClub\":{waitsOnClub}}}";
}

app.MapPost("/visual-review/claim-waits-on-club/{on:bool}", (bool on) =>
{
    claimWaitsOnClub = on;
    return Results.NoContent();
});
app.MapGet("/users/me", () => claimOffer == 2
    ? Results.Text($"{{\"athlete\":{{\"slug\":\"visual-review-athlete\",\"name\":\"Sigríður Jónsdóttir\"}},\"administeredClub\":{AdministeredClub()},\"waitingClaim\":null}}", "application/json")
    : Results.Text($"{{\"athlete\":null,\"administeredClub\":{AdministeredClub()},\"waitingClaim\":{WaitingClaimOfUser()}}}", "application/json"));
app.MapGet("/dashboard", () => Fixture("dashboard.json"));

// "Svör til keppanda": POST /visual-review/answers/{state} gives the user unseen answers: "two" (registered and
// declined, as on the mock), "all" (every kind: the five registration answers and both claim answers) or "none".
// POST /users/me/answers-seen clears them, as opening "Mínar skráningar" does.
string answersState = "none";
string Answers()
{
    System.Text.Json.Nodes.JsonArray all = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(fixtures, "answers.json")))!.AsArray();
    int take = answersState switch
    {
        "two" => 2,
        "all" => all.Count,
        _ => 0,
    };
    return new System.Text.Json.Nodes.JsonArray([.. all.Take(take).Select(a => a!.DeepClone())]).ToJsonString();
}

app.MapPost("/visual-review/answers/{state}", (string state) =>
{
    answersState = state;
    return Results.NoContent();
});
app.MapPost("/users/me/answers-seen", () =>
{
    answersState = "none";
    return Results.NoContent();
});

// The numbers in the menu and the notices on the front page: the club's while the user is a club admin,
// KRAFT's for the Admin role unless the claims are emptied, and the athlete's unseen answers. The stub verifies no
// token; it only looks for the Admin role in the caller's unsigned JWT.
static bool IsAdmin(HttpRequest request) => HasRole(request, "Admin");

static bool HasRole(HttpRequest request, string role)
{
    string[] parts = request.Headers.Authorization.ToString().Replace("Bearer ", string.Empty, StringComparison.Ordinal).Split('.');
    if (parts.Length < 2)
    {
        return false;
    }

    string payload = parts[1].Replace('-', '+').Replace('_', '/');
    payload = payload.PadRight(payload.Length + ((4 - (payload.Length % 4)) % 4), '=');
    return System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(payload)).Contains($"\"{role}\"", StringComparison.Ordinal);
}

string WaitingRequests(bool isAdmin)
{
    string club = clubAdminState == 0 ? "null" : "{\"count\":2,\"nextDeadline\":\"2027-01-16\"}";
    string kraft = claimsEmpty ? "{\"count\":0,\"nextDeadline\":null}" : "{\"count\":2,\"nextDeadline\":\"2027-01-20\"}";
    if (!isAdmin)
    {
        kraft = "null";
    }

    return $"{{\"club\":{club},\"kraft\":{kraft},\"revision\":\"{LiveRevision()}\",\"answers\":{Answers()}}}";
}

// The meet bar (GET /meets/{slug}/management) by the Admin role in the token, as the API would answer on 29.12.2026:
// the past meets give an admin "Skrá úrslit" and "Breyta" (with "Skráningar" where lifters were registered), the
// upcoming domestic ones also "Skráningar", "Holl og tímar", "Vigtun" and "Statíf", and the live meet "Pallur 1" and "Pallur 2".
// visual-review-meet, whose work pages the stub serves, answers as on its meet day: every link, with both platforms.
// Others get no links, except a club admin (/visual-review/club-admin/1) on a domestic meet with an opening date.
(bool Registrations, bool Preparation, int[] Platforms) AdminManagement(string slug) => slug switch
{
    "visual-review-meet" => (true, true, [1, 2]),
    "visual-review-upcoming" or "visual-review-registered" or "visual-review-schedule" => (true, true, []),
    "visual-review-live" => (false, true, [1, 2]),
    _ => (false, false, []),
};

string Management(string slug, bool isAdmin)
{
    bool clubOwn = clubAdminState != 0 && slug is "visual-review-upcoming" or "visual-review-registered" or "visual-review-schedule";
    (bool registrations, bool preparation, int[] platforms) = isAdmin ? AdminManagement(slug) : (clubOwn, false, []);
    return new System.Text.Json.Nodes.JsonObject
    {
        ["showsRegistrations"] = registrations,
        ["showsPreparation"] = preparation,
        ["showsRacks"] = preparation,
        ["platforms"] = new System.Text.Json.Nodes.JsonArray([.. platforms.Select(n => (System.Text.Json.Nodes.JsonNode?)n)]),
        ["showsResultsEntry"] = isAdmin,
        ["showsEdit"] = isAdmin,
    }.ToJsonString();
}

app.MapGet("/meets/{slug}/management", (string slug, HttpRequest request) => Results.Text(Management(slug, IsAdmin(request)), "application/json"));

// "Mót í vinnslu" (GET /meets/in-progress): fixtures/meets-in-progress.json, one meet of each status, for the Admin
// role; a MeetOperator gets only the meet held today and the one whose registration closed; anyone else 403.
app.MapGet("/meets/in-progress", (HttpRequest request) =>
{
    if (IsAdmin(request))
    {
        return Fixture("meets-in-progress.json");
    }

    if (!HasRole(request, "MeetOperator"))
    {
        return Results.StatusCode(StatusCodes.Status403Forbidden);
    }

    System.Text.Json.Nodes.JsonArray meets = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(fixtures, "meets-in-progress.json")))!.AsArray();
    System.Text.Json.Nodes.JsonArray shown = [.. meets.Where(m => (int)m!["status"]! is 0 or 3).Select(m => m!.DeepClone())];
    return Results.Text(shown.ToJsonString(), "application/json");
});

app.MapGet("/users/me/waiting-requests", (HttpRequest request) => Results.Text(WaitingRequests(IsAdmin(request)), "application/json"));

// The live numbers: one event at once, then one each time /visual-review/live/{state} changes the revision.
async IAsyncEnumerable<string> WaitingRequestEvents(bool isAdmin, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
{
    string sent = WaitingRequests(isAdmin);
    yield return sent;

    while (!cancellationToken.IsCancellationRequested)
    {
        try
        {
            await Task.Delay(TimeSpan.FromMilliseconds(250), cancellationToken);
        }
        catch (OperationCanceledException)
        {
            yield break;
        }

        string next = WaitingRequests(isAdmin);
        if (next != sent)
        {
            sent = next;
            yield return next;
        }
    }
}

app.MapGet("/users/me/waiting-requests/stream", (HttpRequest request, CancellationToken cancellationToken) => TypedResults.ServerSentEvents(WaitingRequestEvents(IsAdmin(request), cancellationToken)));
app.MapPost("/visual-review/live/{state}", (string state) =>
{
    liveAdded = state == "added";
    return Results.NoContent();
});
app.MapPost("/visual-review/club-admin/{state:int}", (int state) =>
{
    clubAdminState = state;
    answeredRequests.Clear();
    return Results.NoContent();
});
app.MapGet("/teams/stjarnan/admin-panel", () => clubAdminState switch
{
    0 => Results.StatusCode(StatusCodes.Status403Forbidden),
    1 => RequestFixture("club-admin-panel.json"),
    _ => RequestFixture("club-admin-panel-last.json"),
});

// The registration page of Stjarnan for visual-review-meet; POST /visual-review/nominations/closed/{true|false}
// shows it after the registration deadline. Eva and Embla have a suggested class the meet offers, Lilja Rós one it
// does not, and Nanna no recent result. Ragnheiður, Sólveig and Þóra have not competed recently, so they are folded;
// Freyja and Hildur are not recent either but can be fixed, so they stay open; Lilja and Anna show only when searched.
// Registering anyone answers 201 and the page then has Eva registered (nominations-registered.json), until
// POST /visual-review/nominations/closed/{true|false} resets it.
bool nominationsClosed = false;
bool evaRegistered = false;
app.MapGet("/meets/visual-review-meet/nominations", () =>
{
    if (nominationsClosed)
    {
        return Fixture("nominations-closed.json");
    }

    return Fixture(evaRegistered ? "nominations-registered.json" : "nominations.json");
});
app.MapPost("/meets/visual-review-meet/nominations", async () =>
{
    // Long enough to see that only the row being registered is busy.
    await Task.Delay(1500);
    evaRegistered = true;
    return Results.Text("{\"nominationId\":9}", "application/json", statusCode: StatusCodes.Status201Created);
});
app.MapGet("/meets/visual-review-upcoming/nominations", () => Fixture("nominations.json"));

// Every club's registrations for global admins (Admin role): late entries, an exemption, a lifter without a club
// and one who is no longer eligible. The check of Guðrún Helgadóttir fills in the class of her latest result, that of
// Jón Jónsson has no recent result, and that of anyone else needs the board's exemption.
app.MapGet("/meets/{slug}/nominations/all", (string slug) => Fixture("nominations-all.json"));
app.MapGet("/meets/{slug}/nominations/check", (string slug, string? athlete) => athlete switch
{
    "gudrun-helgadottir" => Fixture("nominations-check-suggested.json"),
    "jon-jonsson" => Fixture("nominations-check-no-result.json"),
    _ => Fixture("nominations-check.json"),
});

// "Mínar skráningar" on the user's own athlete (/visual-review/claim/2): removed by KRAFT, registered, no longer
// eligible and withdrawn by the club; POST /visual-review/my-registrations/empty/{true|false} shows none.
// POST /visual-review/my-registrations/upcoming-waiting/{true|false} turns the row of visual-review-upcoming into a
// waiting request, so its meet page card shows "Breyta" and "Draga til baka".
bool myRegistrationsEmpty = false;
bool upcomingWaiting = false;
app.MapGet("/users/me/nominations", () =>
{
    if (claimOffer != 2)
    {
        return Results.Text("{\"title\":\"Nominations.NoLinkedAthlete\"}", "application/problem+json", statusCode: StatusCodes.Status403Forbidden);
    }

    if (myRegistrationsEmpty)
    {
        return Results.Text("[]", "application/json");
    }

    if (!upcomingWaiting)
    {
        return Fixture("my-registrations.json");
    }

    System.Text.Json.Nodes.JsonArray rows = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(fixtures, "my-registrations.json")))!.AsArray();
    System.Text.Json.Nodes.JsonNode waiting = rows.First(r => (int)r!["status"]! == 3)!;
    System.Text.Json.Nodes.JsonNode upcoming = rows.First(r => (string)r!["meetSlug"]! == "visual-review-upcoming")!;
    upcoming["meetTitle"] = "Íslandsmeistaramót unglinga í klassískum kraftlyftingum";
    upcoming["startDate"] = "2027-02-06";
    upcoming["status"] = 3;
    upcoming["removalReason"] = null;
    upcoming["answerBy"] = "2027-01-16";
    upcoming["options"] = waiting["options"]!.DeepClone();
    return Results.Text(rows.ToJsonString(), "application/json");
});
app.MapPost("/visual-review/my-registrations/upcoming-waiting/{waiting:bool}", (bool waiting) =>
{
    upcomingWaiting = waiting;
    return Results.NoContent();
});

// The open meets the lifter may ask to be registered for (/visual-review/claim/2): the upcoming meet, with the
// class of the lifter's latest recent result suggested, and one more without a suggestion, both without a kennitala; POST /visual-review/requestable/refused/{true|false} shows both refused for time in a club.
bool requestableRefused = false;
app.MapGet("/users/me/nominations/requestable", () =>
{
    if (claimOffer != 2)
    {
        return Results.Text("{\"title\":\"Nominations.NoLinkedAthlete\"}", "application/problem+json", statusCode: StatusCodes.Status403Forbidden);
    }

    return Fixture(requestableRefused ? "my-requestable-refused.json" : "my-requestable.json");
});
app.MapPost("/visual-review/requestable/refused/{refused:bool}", (bool refused) =>
{
    requestableRefused = refused;
    return Results.NoContent();
});
app.MapPost("/meets/{slug}/nominations/requests", (string slug) => Results.Text("{\"nominationId\":91}", "application/json", statusCode: StatusCodes.Status201Created));
app.MapPut("/meets/{slug}/nominations/requests/{id:int}", (string slug, int id) => Results.NoContent());
app.MapDelete("/meets/{slug}/nominations/requests/{id:int}", (string slug, int id) => Results.NoContent());
app.MapPost("/meets/{slug}/nominations/{id:int}/approval", (string slug, int id) =>
{
    answeredRequests.Add(id);
    return Results.NoContent();
});
app.MapPost("/meets/{slug}/nominations/{id:int}/decline", (string slug, int id) =>
{
    answeredRequests.Add(id);
    return Results.NoContent();
});
app.MapGet("/nomination-requests/waiting-on-kraft", () => claimsEmpty ? Results.Text("[]", "application/json") : RequestFixture("nomination-requests-waiting.json"));
app.MapPost("/visual-review/my-registrations/empty/{empty:bool}", (bool empty) =>
{
    myRegistrationsEmpty = empty;
    return Results.NoContent();
});

// "Bíða vigtunar" on the results entry page; "Skrá vigt" for Óskar Ólafsson answers that the body weight is outside
// his registered class, the others are weighed in.
app.MapGet("/meets/visual-review-meet/nominations/awaiting-weigh-in", () => Fixture("awaiting-weigh-in.json"));
app.MapGet("/meets/{slug}/nominations/awaiting-weigh-in", (string slug) => Results.Text("[]", "application/json"));
app.MapPost("/meets/{meetId:int}/participants", async (int meetId, HttpRequest request) =>
{
    System.Text.Json.Nodes.JsonNode? body = await System.Text.Json.Nodes.JsonNode.ParseAsync(request.Body);
    return (string?)body?["athleteSlug"] == "oskar-olafsson"
        ? Results.Text("{\"code\":\"Meets.OutsideRegisteredWeightClass\",\"description\":\"error\"}", "application/json", statusCode: StatusCodes.Status409Conflict)
        : Results.Text("{\"participationId\":999}", "application/json", statusCode: StatusCodes.Status201Created);
});

// A typed place on the results entry page saves whatever it is; the page has checked it before it is sent.
app.MapPut("/meets/{meetId:int}/participants/{participationId:int}/place", (int meetId, int participationId) => Results.NoContent());
app.MapDelete("/meets/{meetId:int}/participants/{participationId:int}/place", (int meetId, int participationId) => Results.NoContent());

// "Bæta við nýjum keppanda" on the registration page: a kennitala starting 030303 belongs to a lifter in another
// club, any other is added. "Leiðrétta dagsetningu" for Hildur Björnsdóttir saves.
app.MapPost("/teams/stjarnan/athletes", async (HttpRequest request) =>
{
    System.Text.Json.Nodes.JsonNode? body = await System.Text.Json.Nodes.JsonNode.ParseAsync(request.Body);
    return ((string?)body?["kennitala"] ?? string.Empty).StartsWith("030303", StringComparison.Ordinal)
        ? Results.Text("{\"code\":\"Athletes.KennitalaInOtherClub\",\"description\":\"error\"}", "application/json", statusCode: StatusCodes.Status409Conflict)
        : Results.Text("{\"athleteId\":999,\"slug\":\"nanna-nylidadottir\"}", "application/json", statusCode: StatusCodes.Status201Created);
});
app.MapPut("/athletes/hildur/clubhistory/41", () => Results.Ok());

app.MapPost("/visual-review/nominations/closed/{closed:bool}", (bool closed) =>
{
    nominationsClosed = closed;
    evaRegistered = false;
    return Results.NoContent();
});
app.MapPost("/visual-review/claim/{offer:int}", (int offer) =>
{
    claimOffer = offer;
    return Results.NoContent();
});
app.MapPost("/visual-review/claims/empty/{empty:bool}", (bool empty) =>
{
    claimsEmpty = empty;
    answeredRequests.Clear();
    return Results.NoContent();
});
app.MapGet("/claims/waiting", () => claimsEmpty ? Results.Text("[]", "application/json") : Fixture("claims-waiting.json"));
app.MapGet("/claims/answered", () => claimsEmpty
    ? Results.Text("{\"items\":[],\"page\":1,\"pageSize\":20,\"totalCount\":0}", "application/json")
    : Fixture("claims-answered.json"));
app.MapPost("/claims/{claimId:int}/{action}", (int claimId, string action) => clubAdminAthlete && action == "approve"
    ? Results.Text("{\"code\":\"AthleteClaims.ClubAdminOfOtherClub\",\"description\":\"error\"}", "application/json", statusCode: StatusCodes.Status409Conflict)
    : Results.NoContent());

// The kennitala card on visual-review-athlete (born 15.03.1994). PUT answers 409 for 010190-…, 400
// Kennitala.DateOfBirthMismatch for any other date than 150394, and saves the rest; null removes it.
// POST /visual-review/kennitala/clear removes the saved one.
string? kennitala = null;
IResult KennitalaBody() => Results.Text(
    kennitala is null ? "{\"kennitala\":null}" : $"{{\"kennitala\":\"{kennitala}\"}}",
    "application/json");
app.MapGet("/athletes/visual-review-athlete/kennitala", KennitalaBody);
app.MapPut("/athletes/visual-review-athlete/kennitala", async (HttpRequest request) =>
{
    System.Text.Json.Nodes.JsonNode? body = await System.Text.Json.Nodes.JsonNode.ParseAsync(request.Body);
    string? value = (string?)body?["kennitala"];

    if (value is null)
    {
        kennitala = null;
        return KennitalaBody();
    }

    string digits = value.Trim().Replace("-", string.Empty, StringComparison.Ordinal);

    if (digits.StartsWith("010190", StringComparison.Ordinal))
    {
        return Results.Text("{\"code\":\"Kennitala.Taken\",\"description\":\"Another athlete has this kennitala.\"}", "application/json", statusCode: 409);
    }

    if (digits.Length != 10 || !digits.StartsWith("150394", StringComparison.Ordinal))
    {
        return Results.Text("{\"code\":\"Kennitala.DateOfBirthMismatch\",\"description\":\"The kennitala does not match the athlete's date of birth.\"}", "application/json", statusCode: 400);
    }

    kennitala = $"{digits[..6]}-{digits[6..]}";
    return KennitalaBody();
});
// "Kennitala" in "Breyta skráningu" for any other lifter: 123456-7890 answers 400 Kennitala.Invalid, a kennitala
// starting 030303 answers 403 Kennitala.Forbidden (the lifter moved to another club), and anything else saves.
app.MapPut("/athletes/{slug}/kennitala", async (HttpRequest request) =>
{
    System.Text.Json.Nodes.JsonNode? body = await System.Text.Json.Nodes.JsonNode.ParseAsync(request.Body);
    string digits = ((string?)body?["kennitala"] ?? string.Empty).Trim().Replace("-", string.Empty, StringComparison.Ordinal);

    if (digits == "1234567890")
    {
        return Results.Text("{\"code\":\"Kennitala.Invalid\",\"description\":\"The kennitala is not valid.\"}", "application/json", statusCode: 400);
    }

    if (digits.StartsWith("030303", StringComparison.Ordinal))
    {
        return Results.Text("{\"title\":\"Kennitala.Forbidden\",\"status\":403}", "application/problem+json", statusCode: 403);
    }

    return Results.Text($"{{\"kennitala\":\"{digits[..Math.Min(6, digits.Length)]}-{digits[Math.Min(6, digits.Length)..]}\"}}", "application/json");
});
app.MapPost("/visual-review/kennitala/clear", () =>
{
    kennitala = null;
    return Results.NoContent();
});
app.MapFallback(() => Results.NotFound());

await app.RunAsync();

// Arranges the groups of a preparation or schedule fixture in sessions, with the times the API works out for them in a
// meet of three lifts (DOMAIN.md § Schedule). Every group has at least six lifters, so no group gets extra minutes.
internal static class SessionArrangement
{
    internal static void Apply(System.Text.Json.Nodes.JsonNode root, string state)
    {
        // A running session changes only "Dagskrá", after this.
        if (state is "fixture" or "running")
        {
            return;
        }

        List<System.Text.Json.Nodes.JsonNode> groups = [.. root["sessions"]!.AsArray().SelectMany(s => s!["groups"]!.AsArray()).Select(g => g!.DeepClone())];
        DateOnly day = DateOnly.Parse((string)root["days"]![0]!, System.Globalization.CultureInfo.InvariantCulture);
        bool twoDays = state == "two-days";
        int inFirst = state is "one" or "untimed" ? groups.Count : groups.Count - 1;
        DateTime first = day.ToDateTime(new TimeOnly(9, 0));
        bool isPreparation = root["meetSlug"] is not null;
        System.Text.Json.Nodes.JsonObject firstSession = Session(1, first, false, groups[..inFirst], isPreparation);
        System.Text.Json.Nodes.JsonArray sessions = [firstSession];

        if (inFirst < groups.Count)
        {
            DateTime firstEnd = (DateTime)firstSession["expectedEnd"]!;
            // The first hour or half hour at or after the end plus 30 minutes for awards.
            DateTime awardsOver = firstEnd.AddMinutes(30);
            DateTime nextStart = awardsOver.AddMinutes((30 - (awardsOver.Minute % 30)) % 30);
            DateTime second = twoDays ? first.AddDays(1) : nextStart.AddHours(-2);
            sessions.Add(Session(2, second, !twoDays, groups[inFirst..], isPreparation));

            if (!twoDays && isPreparation)
            {
                firstSession["earliestNextStart"] = nextStart;
            }
        }

        if (state == "untimed")
        {
            foreach (string time in (string[])["weighInFrom", "weighInTo", "startsAt", "expectedEnd", "awardsUntil"])
            {
                firstSession[time] = null;
            }

            firstSession["timelines"] = new System.Text.Json.Nodes.JsonArray();

            foreach (System.Text.Json.Nodes.JsonNode group in groups)
            {
                group["estimatedStart"] = null;
                group["lifts"] = new System.Text.Json.Nodes.JsonArray();
            }
        }

        root["days"] = twoDays ? new System.Text.Json.Nodes.JsonArray(Iso(day), Iso(day.AddDays(1))) : new System.Text.Json.Nodes.JsonArray(Iso(day));

        if (isPreparation)
        {
            root["expectedEnd"] = sessions[^1]!["expectedEnd"]?.DeepClone();
        }

        root["sessions"] = sessions;
    }

    // One platform: the groups take turns lift by lift, with a break of 10 minutes, or 20 for a group alone.
    private static System.Text.Json.Nodes.JsonObject Session(int number, DateTime weighInFrom, bool isSuggested, List<System.Text.Json.Nodes.JsonNode> groups, bool isPreparation)
    {
        DateTime start = weighInFrom.AddHours(2);
        DateTime next = start;
        System.Text.Json.Nodes.JsonArray timeline = [];
        List<System.Text.Json.Nodes.JsonArray> liftStarts = [.. groups.Select(_ => new System.Text.Json.Nodes.JsonArray())];

        for (int lift = 0; lift < 3; lift++)
        {
            next = lift == 0 ? next : next.AddMinutes(groups.Count == 1 ? 20 : 10);
            DateTime liftStart = next;

            for (int i = 0; i < groups.Count; i++)
            {
                liftStarts[i].Add((System.Text.Json.Nodes.JsonNode)new System.Text.Json.Nodes.JsonObject
                {
                    ["lift"] = lift + 1,
                    ["startsAt"] = next,
                    ["isEstimate"] = lift > 0 || i > 0,
                });

                if (lift == 0 && isPreparation)
                {
                    groups[i]["estimatedStart"] = i == 0 ? null : next;
                }

                next = next.AddMinutes(Math.Round(groups[i]["lifters"]!.AsArray().Count * 3 * 1.1 / 5, MidpointRounding.AwayFromZero) * 5);
            }

            timeline.Add((System.Text.Json.Nodes.JsonNode)new System.Text.Json.Nodes.JsonObject { ["lift"] = lift + 1, ["startsAt"] = liftStart, ["endsAt"] = next });
        }

        System.Text.Json.Nodes.JsonObject session = new()
        {
            ["sessionId"] = number,
            ["number"] = number,
            ["day"] = Iso(DateOnly.FromDateTime(weighInFrom)),
            ["weighInFrom"] = weighInFrom,
            ["isWeighInSuggested"] = isSuggested,
            ["weighInTo"] = weighInFrom.AddMinutes(90),
            ["startsAt"] = start,
            ["expectedEnd"] = next,
        };

        if (isPreparation)
        {
            session["timelines"] = new System.Text.Json.Nodes.JsonArray(
                new System.Text.Json.Nodes.JsonObject { ["platformNumber"] = 1, ["lifts"] = timeline });
            session["awardsUntil"] = next.AddMinutes(30);
            session["earliestNextStart"] = null;
        }
        else
        {
            for (int i = 0; i < groups.Count; i++)
            {
                groups[i]["lifts"] = liftStarts[i];
            }
        }

        session["groups"] = new System.Text.Json.Nodes.JsonArray([.. groups]);
        return session;
    }

    private static string Iso(DateOnly day) => day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
}
