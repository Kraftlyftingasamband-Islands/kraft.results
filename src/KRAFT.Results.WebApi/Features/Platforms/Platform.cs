namespace KRAFT.Results.WebApi.Features.Platforms;

// A platform ("pallur") a meet's groups lift on (DOMAIN.md § Groups and platforms). Shown as "Pallur {Number}".
internal sealed class Platform
{
    // For EF Core
    private Platform()
    {
    }

    public int PlatformId { get; private set; }

    public int MeetId { get; private set; }

    public int Number { get; private set; }

    internal static Platform Create(int meetId, int number) => new() { MeetId = meetId, Number = number };

    internal void Renumber(int number) => Number = number;
}
