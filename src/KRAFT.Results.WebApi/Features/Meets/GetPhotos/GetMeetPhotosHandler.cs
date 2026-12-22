using KRAFT.Results.Contracts.Meets;
using KRAFT.Results.WebApi.Features.Photos;

using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Meets.GetPhotos;

internal sealed class GetMeetPhotosHandler(ResultsDbContext dbContext)
{
    public async Task<MeetPhotos?> Handle(string slug, CancellationToken cancellationToken)
    {
        MeetHeader? meet = await dbContext.Set<Meet>()
            .Where(m => m.Slug == slug)
            .Select(m => new MeetHeader(m.Title, m.StartDate, m.Location))
            .FirstOrDefaultAsync(cancellationToken);

        if (meet is null)
        {
            return null;
        }

        List<PhotoSummary> photos = await dbContext.Set<Photo>()
            .Where(p => p.Meet!.Slug == slug)
            .Where(p => p.ImageFilename != null)
            .Where(p => p.ImageFilename != string.Empty)
            .OrderBy(p => p.CreatedOn)
            .Select(p => new PhotoSummary(p.ImageFilename!, p.Photographer))
            .ToListAsync(cancellationToken);

        // The Location column defaults to an empty string, which means the meet has no place.
        string? location = string.IsNullOrWhiteSpace(meet.Location) ? null : meet.Location;

        return new MeetPhotos(meet.Title, DateOnly.FromDateTime(meet.StartDate), location, photos);
    }

    private sealed record MeetHeader(string Title, DateTime StartDate, string? Location);
}
