using KRAFT.Results.Contracts;

namespace KRAFT.Results.Web.Client.Features.Records.History;

/// <param name="BaseSlug">The full-meet lift a single-lift record belongs to; the slug itself for a full-meet lift.</param>
public sealed record class RecordLift(string Slug, string Name, string ShortName, string BaseSlug)
{
    public static readonly RecordLift Squat = new("squat", Constants.Squat, "Beygja", "squat");
    public static readonly RecordLift Bench = new("bench", Constants.Bench, "Bekkur", "bench");
    public static readonly RecordLift Deadlift = new("deadlift", Constants.Deadlift, "Rétt", "deadlift");
    public static readonly RecordLift Total = new("total", Constants.Total, "Samtala", "total");
    public static readonly RecordLift BenchSingle = new("bench-single", Constants.Bench, "Bekkur", "bench");
    public static readonly RecordLift DeadliftSingle = new("deadlift-single", Constants.Deadlift, "Rétt", "deadlift");

    public static IReadOnlyList<RecordLift> All { get; } = [Squat, Bench, Deadlift, Total, BenchSingle, DeadliftSingle];

    public static IReadOnlyList<RecordLift> Tabs { get; } = [Squat, Bench, Deadlift, Total];

    public bool IsSingle => Slug != BaseSlug;

    public bool HasSingle => BaseSlug is "bench" or "deadlift";

    /// <summary>
    /// The name that tells a single lift apart from the same lift of a full meet.
    /// </summary>
    public string FullName => IsSingle ? $"{Name} ({Constants.SingeLift})" : Name;

    public string PhoneLabel => IsSingle ? $"{ShortName} (stök)" : ShortName;

    public string SingleSlug => $"{BaseSlug}-single";

    public static RecordLift? Find(string slug) => All.FirstOrDefault(lift => lift.Slug == slug);
}
