using KRAFT.Results.WebApi.Enums;

namespace KRAFT.Results.WebApi.Features.Meets;

internal sealed record AttemptRecordRow(RecordCategory Category, string? AgeCategorySlug, string AgeCategoryTitle);
