using System.Runtime.CompilerServices;

using KRAFT.Results.WebApi.ValueObjects;

using Shouldly;

namespace KRAFT.Results.WebApi.UnitTests.ValueObjects.CountryTests;

public sealed class FlagFiles
{
    // These codes have no flag image; the country flag component shows their code alone.
    private static readonly HashSet<string> CodesWithoutFlag = ["ANT", "XEA", "001"];

    [Fact]
    public void EveryCountryWithAFlagHasAFlagFileNamedByLowerCaseAlpha2Code()
    {
        // Arrange
        string flagsDirectory = Path.Combine(ResolveRepoRoot(), "src", "KRAFT.Results.Web", "wwwroot", "images", "flags");

        // Act
        // ICU lists the world region with an empty code, which no athlete can hold.
        List<string> missing = Country.GetAll()
            .Select(summary => summary.Code)
            .Where(code => !CodesWithoutFlag.Contains(code) && Country.FromCode(code).IsSuccess)
            .Select(code => $"{Country.Parse(code).Alpha2.ToLowerInvariant()}.svg")
            .Where(file => !File.Exists(Path.Combine(flagsDirectory, file)))
            .ToList();

        // Assert
        missing.ShouldBeEmpty();
    }

    private static string ResolveRepoRoot([CallerFilePath] string callerPath = "")
    {
        const int MaxLevels = 15;
        DirectoryInfo? directory = new FileInfo(callerPath).Directory;

        for (int level = 0; level < MaxLevels && directory is not null; level++)
        {
            if (Directory.EnumerateFiles(directory.FullName, "KRAFT.Results.slnx").Any())
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException($"Solution file KRAFT.Results.slnx not found within {MaxLevels} parent levels of '{callerPath}'.");
    }
}
