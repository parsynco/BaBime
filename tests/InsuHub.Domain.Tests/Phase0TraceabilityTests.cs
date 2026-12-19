using System.IO;
using System.Text.RegularExpressions;

namespace InsuHub.Domain.Tests;

/// <summary>
/// Phase 0 safety net: the plan keeps a full traceability list for docs 1-30,
/// rules R1-R27, and the three end-to-end stories. It also keeps migration rules.
/// </summary>
public sealed class Phase0TraceabilityTests
{
    private static string PlanText()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "docs", "R&D", "flows", "plan.md")))
        {
            dir = dir.Parent;
        }
        Assert.NotNull(dir);
        return File.ReadAllText(Path.Combine(dir!.FullName, "docs", "R&D", "flows", "plan.md"));
    }

    private static string Section(string text, string startHeading, string endHeading)
    {
        var start = text.IndexOf(startHeading, StringComparison.Ordinal);
        Assert.True(start >= 0, $"Section '{startHeading}' not found.");
        var end = text.IndexOf(endHeading, start, StringComparison.Ordinal);
        Assert.True(end > start, $"Section '{endHeading}' not found after '{startHeading}'.");
        return text[start..end];
    }

    [Fact]
    public void PlanListsEveryDocOneToThirty()
    {
        var section = Section(PlanText(), "## 10.", "## 11.");
        for (var n = 1; n <= 30; n++)
        {
            var match = Regex.IsMatch(section, @"^\|\s*" + n + @"\b", RegexOptions.Multiline);
            Assert.True(match, $"Traceability row for doc {n} is missing.");
        }
    }

    [Fact]
    public void PlanListsEveryRuleR1ToR27()
    {
        var section = Section(PlanText(), "## 12.", "## 13.");
        for (var n = 1; n <= 27; n++)
        {
            var match = Regex.IsMatch(section, @"^\|\s*R" + n + @"\s", RegexOptions.Multiline);
            Assert.True(match, $"Rules checklist row R{n} is missing.");
        }
    }

    [Fact]
    public void PlanListsThreeEndToEndStories()
    {
        var section = Section(PlanText(), "## 11.", "## 12.");
        Assert.Matches(new Regex(@"^1\.\s", RegexOptions.Multiline), section);
        Assert.Matches(new Regex(@"^2\.\s", RegexOptions.Multiline), section);
        Assert.Matches(new Regex(@"^3\.\s", RegexOptions.Multiline), section);
    }

    [Fact]
    public void MigrationRulesDocumentExists()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "docs", "R&D", "flows", "plan.md")))
        {
            dir = dir.Parent;
        }
        Assert.NotNull(dir);
        var path = Path.Combine(dir!.FullName, "docs", "R&D", "flows", "MIGRATION_RULES.md");
        Assert.True(File.Exists(path), "MIGRATION_RULES.md is missing.");
        var text = File.ReadAllText(path);
        Assert.Contains("Down migration", text, StringComparison.Ordinal);
        Assert.Contains("data check", text, StringComparison.OrdinalIgnoreCase);
    }
}
