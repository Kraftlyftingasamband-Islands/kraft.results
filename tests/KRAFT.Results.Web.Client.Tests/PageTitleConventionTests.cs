using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests;

// A page without a title shows its address in the browser tab, bookmarks and history.
public sealed partial class PageTitleConventionTests
{
    private static readonly string[] WebProjects = ["KRAFT.Results.Web", "KRAFT.Results.Web.Client"];
    private static readonly char[] Separators = [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar];

    [Fact]
    public void EveryPageHasAPageTitle()
    {
        // Arrange
        string repoRoot = ResolveRepoRoot();

        // Act
        List<string> pages = EnumerateRazorFiles(repoRoot)
            .Where(file => PageDirective().IsMatch(File.ReadAllText(file)))
            .ToList();
        List<string> untitled = pages
            .Where(file => !File.ReadAllText(file).Contains("<PageTitle>", StringComparison.Ordinal))
            .Select(file => Path.GetRelativePath(repoRoot, file))
            .ToList();

        // Assert
        pages.ShouldNotBeEmpty("No .razor file with an @page directive was found.");
        untitled.ShouldBeEmpty("Pages without a <PageTitle>:\n" + string.Join("\n", untitled));
    }

    [GeneratedRegex(@"^\s*@page\s", RegexOptions.Multiline, matchTimeoutMilliseconds: 1000)]
    private static partial Regex PageDirective();

    private static IEnumerable<string> EnumerateRazorFiles(string repoRoot) =>
        WebProjects
            .SelectMany(project => Directory.EnumerateFiles(
                Path.Combine(repoRoot, "src", project),
                "*.razor",
                SearchOption.AllDirectories))
            .Where(file => !file.Split(Separators)
                .Any(segment => segment is "bin" or "obj"));

    private static string ResolveRepoRoot([CallerFilePath] string callerPath = "")
    {
        DirectoryInfo? directory = new FileInfo(callerPath).Directory;

        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "KRAFT.Results.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName
            ?? throw new InvalidOperationException($"KRAFT.Results.slnx not found above '{callerPath}'.");
    }
}
