using System.Text.RegularExpressions;
using AwesomeAssertions;

namespace Tinapayan.Shared.Testing.Components;

/// <summary>
/// The words of the decision on formal wording (docs/adr/0021-formal-business-wording.md), kept to: compiled into each app's
/// component tests and Shared's, it reads that folder's own screens, messages, printouts and user manual.
/// </summary>
public partial class WordingTests
{
    /// <summary>The folders whose wording isn't done yet. One is taken out as it's done, and the list only shrinks.</summary>
    private static readonly string[] NotYet = ["TinapayanSMS", "TinapayanBMS"];

    /// <summary>What keeps the old words, as the decision says: the comment setup's lines in PostgreSQL's access file are found by.</summary>
    private static readonly string[] Kept = ["# The shop's other PCs, by its setup"];

    private static readonly string[] ReadParts = ["src", "installer"];

    private static readonly string[] BuildOutput = ["bin", "obj", "Migrations", "CompiledModels"];

    [Test]
    public void What_the_user_reads_is_worded_formally()
    {
        var folder = ProjectsFolder();
        if (NotYet.Contains(folder.Name, StringComparer.Ordinal))
        {
            return;
        }

        var found = Sources(folder).SelectMany(file => Informal(OnScreen(File.ReadAllText(file), Path.GetExtension(file))).Select(words => $"{Path.GetRelativePath(folder.FullName, file)}: {words}")).ToList();
        var manual = Path.Combine(folder.FullName, "docs", "user-manual.md");
        if (File.Exists(manual))
        {
            found.AddRange(Informal(File.ReadAllText(manual)).Select(words => $"docs/user-manual.md: {words}"));
        }

        string.Join(Environment.NewLine, found.Distinct(StringComparer.Ordinal)).Should().BeEmpty("docs/adr/0021-formal-business-wording.md says what to write instead");
    }

    [Test]
    [Arguments("The shop's data")]
    [Arguments("It can't be undone")]
    [Arguments("It’s saved")]
    [Arguments("Typed in by")]
    [Arguments("Something went wrong")]
    [Arguments("Extra Info")]
    [Arguments("Base Cost Today")]
    [Arguments("Short %")]
    public void An_informal_wording_is_found(string text) => Informal(text).Should().ContainSingle();

    [Test]
    [Arguments("Tinapayan Festival Bakeshoppe")]
    [Arguments("The business's data cannot be read")]
    [Arguments("Encoded By")]
    [Arguments("The product's price")]
    [Arguments("What its materials cost now, and the price then")]
    [Arguments("# The shop's other PCs, by its setup")]
    public void A_formal_wording_is_not(string text) => Informal(text).Should().BeEmpty();

    [Test]
    public void A_comment_is_not_what_the_user_reads() =>
        OnScreen("Label=\"Save\" // it's the shop's\n/// <summary>can't</summary>\n@* don't *@ <!-- isn't -->\nvar url = \"https://x\";")
            .Should().Be("Label=\"Save\" \n\n \nvar url = \"https://x\";");

    [Test]
    public void A_columns_key_is_not() =>
        Informal(OnScreen("new(\"Shortfall\", r => r.Short, key: \"Short By\") { Key = \"Short By\" }")).Should().BeEmpty("it's what a saved layout names the column by");

    [Test]
    public void A_scripts_comment_is_not_either() =>
        OnScreen("<# don't #>\n# it's the shop's\nWrite-Output \"PC #1\" # can't", ".ps1").Should().Be("\n\nWrite-Output \"PC ", "a # in a text ends what's read of its line");

    private static IEnumerable<string> Informal(string text)
    {
        text = Kept.Aggregate(text, (rest, kept) => rest.Replace(kept, "", StringComparison.Ordinal));
        return InformalWording().Matches(text).Concat(ReplacedLabel().Matches(text)).Select(match => match.Value);
    }

    /// <summary>
    /// A source file without its comments, which keep their own style, and without the keys a renamed column's layout is still
    /// kept by on someone's computer.
    /// </summary>
    private static string OnScreen(string source, string extension = ".cs") =>
        extension is ".ps1" or ".psd1" ? ScriptsComment().Replace(source, "") : ColumnKey().Replace(Comment().Replace(source, ""), "");

    private static IEnumerable<string> Sources(DirectoryInfo folder) =>
        ReadParts
            .Select(part => Path.Combine(folder.FullName, part))
            .Where(Directory.Exists)
            .SelectMany(part => Directory.EnumerateFiles(part, "*", SearchOption.AllDirectories))
            .Where(file => Path.GetExtension(file) is ".cs" or ".razor" or ".js" or ".html" or ".xaml" or ".ps1" or ".psd1")
            .Where(file => !Path.GetFileName(file).Contains(".min.", StringComparison.Ordinal))
            .Where(file => !Path.GetRelativePath(folder.FullName, file).Split(Path.DirectorySeparatorChar).Any(part => BuildOutput.Contains(part, StringComparer.Ordinal)));

    /// <summary>The app's folder, or Shared: the one with the solution, above where the tests run from.</summary>
    private static DirectoryInfo ProjectsFolder()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !folder.EnumerateFiles("*.slnx").Any())
        {
            folder = folder.Parent;
        }

        return folder ?? throw new InvalidOperationException("The tests aren't running under the repository's folder.");
    }

    /// <summary>"shop" as a word, a contraction, and what the decision replaced wherever it's said.</summary>
    [GeneratedRegex(
        @"(?<![$\w-])shops?\b|\b\w+n['’]t\b|\b(it|that|there|what|who|here|let)['’]s\b|\b(you|they|we|it)['’](re|ll|ve|d)\b" +
        @"|\bsomething went wrong\b|\bwhoever (set up|looks after)\b|\b(typed|put) in by\b|\bVAT out\b|\bthrow\w* away\b|\bis\w* (not )?(there|here) any more\b" +
        @"|(?<![\w-])pick (a|an|the|one|another|why|which|what|where|how)\b|\bthe one picked\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex InformalWording();

    /// <summary>The names the decision replaced, as a label has them: "it was bought in packs" is no label.</summary>
    [GeneratedRegex(
        @"\b(Extra Info|Start Over|Bought In|Buy In|Buy Cost|Put Back|Left Over|Most a Day|Short By|Work Out|Worked Out|To Come|Still to Make" +
        @"|(Price|Cost|Markup %) (Then|Now|Today))\b|\bShort %|\b[Uu]ntick(s|ed)?\s+\w",
        RegexOptions.CultureInvariant)]
    private static partial Regex ReplacedLabel();

    [GeneratedRegex(@"@\*[\s\S]*?\*@|<!--[\s\S]*?-->|/\*[\s\S]*?\*/|(?<!:)//[^\r\n]*")]
    private static partial Regex Comment();

    [GeneratedRegex(@"<#[\s\S]*?#>|(?<![`\w$])#[^\r\n]*")]
    private static partial Regex ScriptsComment();

    [GeneratedRegex(@"\b(key:|Key =) ""[^""]*""")]
    private static partial Regex ColumnKey();
}
