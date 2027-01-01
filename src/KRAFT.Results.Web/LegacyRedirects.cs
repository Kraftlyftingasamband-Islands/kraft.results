using System.Globalization;

namespace KRAFT.Results.Web;

// Links from clubs, news sites and search engines use the addresses results.kraft.is had before this site
// replaced it. This runs before Blazor routing, because /records/{Gender}/{AgeCategory} would otherwise take
// /records/men/junior with values the record board does not accept.
internal static class LegacyRedirects
{
    private const string EquippedQuery = "?equipmentType=equipped";

    private static readonly string[] AgeCategories = ["open", "subjunior", "junior", "masters1", "masters2", "masters3", "masters4"];

    private static readonly Dictionary<string, string> RecordGenders = new(StringComparer.OrdinalIgnoreCase)
    {
        ["men"] = "m",
        ["women"] = "f",
    };

    private static readonly Dictionary<string, string?> RankingDisciplines = new(StringComparer.OrdinalIgnoreCase)
    {
        ["total"] = null,
        ["squat"] = "squat",
        ["benchpress"] = "bench",
        ["deadlift"] = "deadlift",
    };

    private static readonly Dictionary<string, string?> RankingEquipment = new(StringComparer.OrdinalIgnoreCase)
    {
        ["classic"] = null,
        ["equipped"] = "equipped",
    };

    private static readonly Dictionary<string, string> OldRecordEras = new(StringComparer.Ordinal)
    {
        ["1"] = "fyrir-isi",
        ["2"] = "isi-gamalt",
    };

    public static IApplicationBuilder UseLegacyRedirects(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            string? target = Target(context.Request.Path);
            if (target is null)
            {
                await next(context);
                return;
            }

            context.Response.Redirect(target, permanent: true);
        });

    private static string? Target(PathString path)
    {
        string[] segments = (path.Value ?? string.Empty).Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0)
        {
            return null;
        }

        return segments[0].ToUpperInvariant() switch
        {
            "MEET" when segments.Length == 2 => Path("meets", segments[1]),
            "MEET" when segments.Length == 3 && Is(segments[2], "gallery") => Path("meets", segments[1]) + "/gallery",
            "LIFTER" when segments.Length == 2 => Path("athletes", segments[1]),
            "LIFTERS" when segments.Length == 1 => "/athletes",
            "CLUB" when segments.Length == 2 => Path("teams", segments[1]),
            "CLUBS" when segments.Length == 1 => "/teams",
            "TEAMCOMPETITION" when segments.Length == 2 && IsYear(segments[1]) => Path("team-competition", segments[1]),
            "ADMIN" when segments.Length == 2 && Is(segments[1], "teamcompetition") => "/team-competition",
            "LOGON" when segments.Length == 1 => "/login",
            "RANKING" => Ranking(segments[1..]),
            "RECORDS" => Records(segments[1..]),
            "OLDRECORDS" when segments.Length == 2 && OldRecordEras.TryGetValue(segments[1], out string? era) =>
                $"/records?era={era}",
            _ => null,
        };
    }

    // /ranking/{equipment}/{discipline}/{year}[/{m|f}], with query names and order as RankingsIndex builds them.
    private static string? Ranking(string[] segments)
    {
        if (segments.Length is not (3 or 4)
            || !RankingEquipment.TryGetValue(segments[0], out string? equipmentType)
            || !RankingDisciplines.TryGetValue(segments[1], out string? discipline)
            || !IsYear(segments[2]))
        {
            return null;
        }

        string? gender = null;
        if (segments.Length == 4)
        {
            gender = segments[3].ToLowerInvariant();
            if (gender is not ("m" or "f"))
            {
                return null;
            }
        }

        QueryString query = QueryString.Empty;
        if (discipline is not null)
        {
            query = query.Add("discipline", discipline);
        }

        query = query.Add("year", segments[2]);

        if (equipmentType is not null)
        {
            query = query.Add("equipmentType", equipmentType);
        }

        if (gender is not null)
        {
            query = query.Add("gender", gender);
        }

        return "/rankings" + query.ToUriComponent();
    }

    // Old lists without "classic" in the path were the equipped lists; classic is the record board's default.
    private static string? Records(string[] segments)
    {
        bool isClassic = segments.Length > 0 && Is(segments[0], "classic");
        if (isClassic && segments.Length == 1)
        {
            return "/records";
        }

        string[] board = isClassic ? segments[1..] : segments;
        if (board.Length != 2
            || !RecordGenders.TryGetValue(board[0], out string? gender))
        {
            return null;
        }

        string ageCategory = board[1].ToLowerInvariant();
        if (!AgeCategories.Contains(ageCategory, StringComparer.Ordinal))
        {
            return null;
        }

        return $"/records/{gender}/{ageCategory}" + (isClassic ? string.Empty : EquippedQuery);
    }

    private static string Path(string page, string value) => new PathString("/" + page).Add("/" + value).ToUriComponent();

    private static bool Is(string segment, string word) => string.Equals(segment, word, StringComparison.OrdinalIgnoreCase);

    private static bool IsYear(string value) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out _);
}
