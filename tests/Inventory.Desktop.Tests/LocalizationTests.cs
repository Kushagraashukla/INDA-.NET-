using System.IO;
using System.Text.RegularExpressions;
using Inventory.Desktop.Localization;

namespace Inventory.Desktop.Tests;

[Collection(SharedUiState.Name)]
public sealed partial class LocalizationTests
{
    private static readonly IReadOnlyDictionary<string, string> English = Loc.Load(Loc.English);
    private static readonly IReadOnlyDictionary<string, string> Hindi = Loc.Load(Loc.Hindi);

    [Fact]
    public void English_and_Hindi_have_exactly_the_same_keys()
    {
        var missingInHindi = English.Keys.Except(Hindi.Keys).Order(StringComparer.Ordinal).ToList();
        var extraInHindi = Hindi.Keys.Except(English.Keys).Order(StringComparer.Ordinal).ToList();

        Assert.True(missingInHindi.Count == 0, "Missing in Hindi: " + string.Join(", ", missingInHindi));
        Assert.True(extraInHindi.Count == 0, "Only in Hindi: " + string.Join(", ", extraInHindi));
    }

    [Fact]
    public void Every_text_used_by_the_screens_exists()
    {
        var source = Path.Combine(RepositoryRoot(), "src", "Inventory.Desktop");
        var used = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var file in Directory.EnumerateFiles(source, "*.*", SearchOption.AllDirectories)
                     .Where(f => (f.EndsWith(".xaml", StringComparison.Ordinal) || f.EndsWith(".cs", StringComparison.Ordinal))
                                 && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                                 && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)))
        {
            var text = File.ReadAllText(file);
            foreach (Match m in XamlKey().Matches(text))
            {
                used.Add(m.Groups[1].Value);
            }

            foreach (Match m in CodeKey().Matches(text))
            {
                used.Add(m.Groups[1].Value);
            }
        }

        var missing = used.Where(k => !English.ContainsKey(k)).ToList();

        Assert.True(used.Count > 300, "the scan found too few keys; the patterns may be wrong");
        Assert.True(missing.Count == 0, "Missing English text for: " + string.Join(", ", missing));
    }

    [Fact]
    public void Placeholders_match_between_languages()
    {
        var mismatched = English
            .Where(e => Hindi.TryGetValue(e.Key, out var h) && Placeholders(e.Value) != Placeholders(h))
            .Select(e => e.Key)
            .ToList();

        Assert.True(mismatched.Count == 0, "Placeholder mismatch: " + string.Join(", ", mismatched));
    }

    [Fact]
    public void Switching_language_changes_text_and_falls_back_to_English_for_unknown_keys()
    {
        var loc = Loc.Instance;
        try
        {
            loc.SetLanguage(Loc.Hindi);
            Assert.Equal(Hindi["Nav.Receive"], loc["Nav.Receive"]);
            Assert.Equal("[No.Such.Key]", loc["No.Such.Key"]);
        }
        finally
        {
            loc.SetLanguage(Loc.English);
        }

        Assert.Equal(English["Nav.Receive"], loc["Nav.Receive"]);
    }

    private static string Placeholders(string text) => string.Join(",", Placeholder().Matches(text).Select(m => m.Value).Distinct().Order(StringComparer.Ordinal));

    private static string RepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "InventorySystem.slnx")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("Repository root not found.");
    }

    [GeneratedRegex(@"\{l:T ([A-Za-z0-9_.]+)\}")]
    private static partial Regex XamlKey();

    [GeneratedRegex(@"(?:\bL|Loc\.Instance|\bl)(?:\.Format)?[\[\(]""([A-Za-z][A-Za-z0-9_]*\.[A-Za-z0-9_.]+)""")]
    private static partial Regex CodeKey();

    [GeneratedRegex(@"\{\d+\}")]
    private static partial Regex Placeholder();
}
