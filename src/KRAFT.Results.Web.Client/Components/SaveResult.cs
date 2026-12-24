namespace KRAFT.Results.Web.Client.Components;

public sealed record SaveResult
{
    private SaveResult(string? error, string? fieldId)
    {
        Error = error;
        FieldId = fieldId;
    }

    public static SaveResult Saved { get; } = new(error: null, fieldId: null);

    public string? Error { get; }

    // The form field the error belongs to; the form shows it under that field instead of below the form.
    public string? FieldId { get; }

    public bool IsSaved => Error is null;

    public static SaveResult Failed(string error)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(error);
        return new SaveResult(error, fieldId: null);
    }

    public static SaveResult FailedOn(string fieldId, string error)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fieldId);
        ArgumentException.ThrowIfNullOrWhiteSpace(error);
        return new SaveResult(error, fieldId);
    }
}
