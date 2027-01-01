namespace KRAFT.Results.WebApi.Features.Eras;

internal static class MigrationText
{
    internal static void ThrowIfBlankOrTooLong(string text, int maxLength, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            throw new ArgumentException("The text is blank.", parameterName);
        }

        if (text.Length > maxLength)
        {
            throw new ArgumentException($"'{text}' is longer than {maxLength} characters.", parameterName);
        }
    }

    internal static string ToSqlLiteral(string text) => $"N'{text.Replace("'", "''", StringComparison.Ordinal)}'";
}
