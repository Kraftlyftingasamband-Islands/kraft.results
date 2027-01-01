namespace KRAFT.Results.WebApi.Features.Records;

/// <summary>
/// Orders the standards of a slot with the governing one first: the one the calculation applies and a save checks.
/// </summary>
internal static class RecordStandardOrder
{
    internal static IQueryable<Record> StandardsGoverningFirst(this IQueryable<Record> records) =>
        records
            .Where(r => r.IsStandard)
            .OrderByDescending(r => r.Date)
            .ThenByDescending(r => r.RecordId);

    internal static IEnumerable<Record> StandardsGoverningFirst(this IEnumerable<Record> records) =>
        records
            .Where(r => r.IsStandard)
            .OrderByDescending(r => r.Date)
            .ThenByDescending(r => r.RecordId);
}
