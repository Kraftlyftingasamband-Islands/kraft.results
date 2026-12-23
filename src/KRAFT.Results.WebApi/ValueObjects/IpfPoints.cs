using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.Meets;

namespace KRAFT.Results.WebApi.ValueObjects;

/// <summary>
/// https://www.powerlifting.sport/fileadmin/ipf/data/ipf-formula/IPF_GL_Coefficients-2020.pdf.
/// </summary>
internal sealed class IpfPoints : ValueObject<decimal>
{
    private const string Male = "m";
    private const string Female = "f";

    private static readonly IpfPoints None = new(0);

    private IpfPoints(decimal value)
        : base(value)
    {
    }

    public static IpfPoints Create(
        bool isClassic,
        Gender gender,
        MeetCategory category,
        decimal bodyWeight,
        decimal weight)
    {
        if (bodyWeight < MinimumBodyWeight(gender))
        {
            return None;
        }

        decimal denominator = Denominator(isClassic, gender, category, bodyWeight);

        if (denominator == 0)
        {
            return None;
        }

        return new IpfPoints(100 / denominator * weight);
    }

    /// <summary>
    /// The lifted weight that scores <paramref name="points"/> at <paramref name="bodyWeight"/>; the inverse of <see cref="Create"/>.
    /// </summary>
    internal static decimal LiftFor(
        bool isClassic,
        Gender gender,
        MeetCategory category,
        decimal bodyWeight,
        decimal points) =>
        points * Denominator(isClassic, gender, category, bodyWeight) / 100;

    // Below this body weight the formula gives no points.
    internal static decimal MinimumBodyWeight(Gender gender) => gender.Value is Male ? 40 : 35;

    internal static IpfPoints ForParticipation(
        bool disqualified,
        MeetCategory category,
        bool isRaw,
        Gender gender,
        decimal bodyWeight,
        decimal total,
        decimal benchpress)
    {
        if (disqualified)
        {
            return None;
        }

        MeetCategory ipfCategory;
        decimal liftWeight;

        if (category.IsBenchCategory())
        {
            ipfCategory = MeetCategory.Benchpress;
            liftWeight = benchpress;
        }
        else if (category == MeetCategory.Powerlifting)
        {
            ipfCategory = MeetCategory.Powerlifting;
            liftWeight = total;
        }
        else
        {
            return None;
        }

        if (liftWeight <= 0)
        {
            return None;
        }

        return Create(isRaw, gender, ipfCategory, bodyWeight, liftWeight);
    }

    // a − b·e^(−c·bw), or 0 when no coefficients exist for the combination.
    private static decimal Denominator(bool isClassic, Gender gender, MeetCategory category, decimal bodyWeight)
    {
        (decimal a, decimal b, decimal c) = (isClassic, gender.Value, category) switch
        {
            (false, Male, MeetCategory.Powerlifting) => (1236.25115m, 1449.21864m, 0.01644m),
            (true, Male, MeetCategory.Powerlifting) => (1199.72839m, 1025.18162m, 0.00921m),
            (false, Male, MeetCategory.Benchpress) => (381.22073m, 733.79378m, 0.02398m),
            (true, Male, MeetCategory.Benchpress) => (320.98041m, 281.40258m, 0.01008m),
            (false, Female, MeetCategory.Powerlifting) => (758.63878m, 949.31382m, 0.02435m),
            (true, Female, MeetCategory.Powerlifting) => (610.32796m, 1045.59282m, 0.03048m),
            (false, Female, MeetCategory.Benchpress) => (221.82209m, 357.00377m, 0.02937m),
            (true, Female, MeetCategory.Benchpress) => (142.40398m, 442.52671m, 0.04724m),
            _ => (0m, 0m, 0m),
        };

        if (a == 0)
        {
            return 0;
        }

        decimal power = -c * bodyWeight;
        return a - (b * (decimal)Math.Exp((double)power));
    }
}
