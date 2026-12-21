using System.Text.Json;

namespace KRAFT.Results.Web.Client.Components;

internal static class KeptDataLimit
{
    // Kept data rides the interactive server's 1 MB receive limit (see Web/Program.cs);
    // 400 KB of JSON leaves room for the rest of the persisted page state.
    internal const int MaxBytes = 400 * 1024;

    // Persistent component state serializes with the web defaults.
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    internal static bool Allows<T>(T data)
    {
        try
        {
            byte[] json = JsonSerializer.SerializeToUtf8Bytes(data, Options);
            return json.Length <= MaxBytes && JsonSerializer.Deserialize<T>(json, Options) is not null;
        }
        catch (Exception ex) when (ex is NotSupportedException or JsonException)
        {
            return false;
        }
    }
}
