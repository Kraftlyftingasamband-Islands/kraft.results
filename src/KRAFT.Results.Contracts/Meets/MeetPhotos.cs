namespace KRAFT.Results.Contracts.Meets;

public sealed record MeetPhotos(string MeetTitle, DateOnly StartDate, string? Location, IReadOnlyList<PhotoSummary> Photos);
