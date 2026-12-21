using KRAFT.Results.Contracts;
using KRAFT.Results.Contracts.Athletes;
using KRAFT.Results.Web.Client.Components.Cards;

namespace KRAFT.Results.Web.Client.Features.Athletes.Components.Career;

public sealed record CareerRow(
    string Key,
    CareerTab Tab,
    string Day,
    string Month,
    string Year,
    string IsoDate,
    string Meet,
    string MeetHref,
    MetaPill EquipmentPill,
    string DetailLine,
    bool IsDisqualified,
    string Rank,
    int? Medal,
    CareerLift Squat,
    CareerLift Bench,
    CareerLift Deadlift,
    CareerLift Total,
    string Points)
{
    private const string Dash = "–";

    public static IReadOnlyList<CareerRow> FromParticipations(IEnumerable<AthleteParticipation> participations) =>
        participations
            .OrderByDescending(p => p.Date)
            .Select(From)
            .ToList();

    public static CareerRow From(AthleteParticipation participation)
    {
        ArgumentNullException.ThrowIfNull(participation);

        (string day, string month) = DisplayFormat.DayMonth(participation.Date);
        string meetType = participation.MeetType;
        bool isPowerlifting = meetType == Constants.Powerlifting;
        bool isPushPull = meetType == Constants.PushPull;
        bool contestsBench = isPowerlifting || isPushPull || meetType.StartsWith(Constants.Bench, StringComparison.Ordinal);
        bool contestsDeadlift = isPowerlifting || isPushPull || meetType.StartsWith(Constants.Deadlift, StringComparison.Ordinal);
        bool hasRank = !participation.IsDisqualified
            && participation.Rank > 0
            && participation.Rank < int.MaxValue - 1;

        return new CareerRow(
            Key: $"{participation.MeetSlug}/{participation.Date}",
            Tab: new CareerTab(meetType, participation.IsClassic),
            Day: day,
            Month: month,
            Year: participation.Date.Year.ToString(System.Globalization.CultureInfo.InvariantCulture),
            IsoDate: DisplayFormat.IsoDate(participation.Date),
            Meet: participation.Meet,
            MeetHref: SlugSanitizer.SlugHref("/meets/", participation.MeetSlug),
            EquipmentPill: new MetaPill(
                participation.IsClassic ? PillKind.EquipmentClassic : PillKind.EquipmentEquipped,
                EquipmentLabel(participation.IsClassic)),
            DetailLine: DetailLineFor(participation),
            IsDisqualified: participation.IsDisqualified,
            Rank: hasRank ? participation.Rank.ToString(System.Globalization.CultureInfo.InvariantCulture) : Dash,
            Medal: hasRank && participation.Rank <= 3 ? participation.Rank : null,
            Squat: Lift(participation, participation.Squat, Discipline.Squat, isPowerlifting),
            Bench: Lift(participation, participation.Benchpress, Discipline.Bench, contestsBench),
            Deadlift: Lift(participation, participation.Deadlift, Discipline.Deadlift, contestsDeadlift),
            Total: Lift(participation, participation.Total, Discipline.None, isPowerlifting || isPushPull),
            Points: PointsFor(participation));
    }

    internal static string EquipmentLabel(bool isClassic) => isClassic ? "Klassískt" : "Með búnaði";

    private static CareerLift Lift(AthleteParticipation participation, decimal value, Discipline discipline, bool isContested)
    {
        if (participation.IsDisqualified || !isContested || value <= 0)
        {
            return new CareerLift(Dash, IsRecord: false);
        }

        return new CareerLift(
            DisplayFormat.Weight(value),
            participation.CurrentRecordDisciplines.Contains(discipline));
    }

    private static string PointsFor(AthleteParticipation participation) =>
        !participation.IsDisqualified && participation.IpfPoints is decimal points && points > 0
            ? DisplayFormat.Points(points)
            : Dash;

    private static string DetailLineFor(AthleteParticipation participation)
    {
        List<string> parts = [];

        if (!string.IsNullOrWhiteSpace(participation.WeightCategory))
        {
            parts.Add($"{participation.WeightCategory} kg");
        }

        if (!string.IsNullOrWhiteSpace(participation.AgeCategory))
        {
            parts.Add(participation.AgeCategory);
        }

        if (participation.BodyWeight > 0)
        {
            parts.Add($"{DisplayFormat.BodyWeight(participation.BodyWeight)} kg");
        }

        return string.Join(" · ", parts);
    }
}
