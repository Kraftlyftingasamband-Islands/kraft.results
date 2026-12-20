using System.Linq.Expressions;

using KRAFT.Results.WebApi.Enums;

namespace KRAFT.Results.WebApi.Features.Records;

internal static class MeetRecordFilter
{
    internal static readonly Expression<Func<Record, bool>> SetAtMeet = r =>
        r.Attempt != null
        && !r.IsStandard
        && r.RecordCategoryId != RecordCategory.TotalWilks
        && r.RecordCategoryId != RecordCategory.TotalIpfPoints;
}
