namespace KRAFT.Results.Web.Client.Components;

public sealed record SaveResult
{
    private SaveResult(string? error)
    {
        Error = error;
    }

    public static SaveResult Saved { get; } = new(error: null);

    public string? Error { get; }

    public bool IsSaved => Error is null;

    public static SaveResult Failed(string error)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(error);
        return new SaveResult(error);
    }
}
