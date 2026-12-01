using System.Text.RegularExpressions;
using VVidman.BlogBuild;
using VVidman.BlogBuild.Models;
using VVidman.BlogBuild.Renderers;

namespace BlogBuild.Tests;

/// <summary>Spec §5: post titles come from front matter only; body headings start at '##'.</summary>
public class ContentRulesTests : IClassFixture<SiteFixture>
{
    private readonly SiteFixture _site;
    public ContentRulesTests(SiteFixture site) => _site = site;

    private static IEnumerable<(string File, PageDocument Doc)> Posts() =>
        Directory.GetFiles(Path.Combine(TestPaths.RepoRoot, "content", "posts"), "*.md")
            .Select(f => (Path.GetFileName(f), MarkdownDslParser.Parse(f)));

    /// <summary>Heading levels in a markdown block, ignoring fenced code.</summary>
    private static IEnumerable<int> HeadingLevels(string markdown)
    {
        var fence = false;
        foreach (var line in markdown.Split('\n'))
        {
            if (line.TrimStart().StartsWith("```")) { fence = !fence; continue; }
            if (fence) continue;
            var m = Regex.Match(line, @"^(#{1,6})\s");
            if (m.Success) yield return m.Groups[1].Length;
        }
    }

    private static IEnumerable<(string File, string Section, string Lang, int Level)> AllHeadings() =>
        Posts().SelectMany(p => p.Doc.Sections.SelectMany(s => s.Languages.Values
            .SelectMany(b => HeadingLevels(b.Markdown).Select(l => (p.File, s.Key, b.Language, l)))));

    [Fact]
    public void No_post_body_contains_h1()
    {
        var bad = AllHeadings().Where(h => h.Level == 1).Select(h => $"{h.File} [{h.Section}/{h.Lang}]").ToList();
        Assert.True(bad.Count == 0, "H1 in body: " + string.Join(", ", bad));
    }

    [Fact]
    public void Every_post_has_description_hu()
    {
        var bad = Posts().Where(p => string.IsNullOrWhiteSpace(p.Doc.Metadata.DescriptionHu)).Select(p => p.File).ToList();
        Assert.True(bad.Count == 0, "Missing description_hu: " + string.Join(", ", bad));
    }

    [Fact]
    public void Smallest_heading_in_each_post_is_h2()
    {
        var bad = AllHeadings().GroupBy(h => h.File)
            .Where(g => g.Min(h => h.Level) != 2)
            .Select(g => $"{g.Key} (min h{g.Min(h => h.Level)})").ToList();
        Assert.True(bad.Count == 0, "Heading levels not normalised: " + string.Join(", ", bad));
    }

    [Fact]
    public void No_description_repeats_the_title()
    {
        var bad = Posts().Where(p => string.Equals(p.Doc.Metadata.Description.Trim(), p.Doc.Metadata.Title.Trim(), StringComparison.OrdinalIgnoreCase))
            .Select(p => p.File).ToList();
        Assert.True(bad.Count == 0, "Description equals title: " + string.Join(", ", bad));
    }

    [Fact]
    public void Every_post_has_a_known_topic()
    {
        var bad = Posts().Where(p => p.Doc.Metadata.Topic is null || !Topics.TryGet(p.Doc.Metadata.Topic, out _))
            .Select(p => p.File).ToList();
        Assert.True(bad.Count == 0, "Missing or unknown topic: " + string.Join(", ", bad));
    }

    [Fact]
    public void About_does_not_name_employer_or_domain()
    {
        var about = _site.Read("about/index.html");
        foreach (var banned in new[] { "3DHISTECH", "medical", "orvosi", "IVDR", "ISO 13485" })
            Assert.False(about.Contains(banned, StringComparison.OrdinalIgnoreCase), $"About contains '{banned}'");
    }

    [Fact]
    public void About_leads_with_the_thesis_and_groups_projects_by_topic()
    {
        var about = _site.Read("about/index.html");
        var photo = about.IndexOf("vv-profile.jpg", StringComparison.Ordinal);
        var thesis = about.IndexOf("<strong>How to put AI into a real engineering process without losing control: workflows, guardrails, and the infrastructure underneath.</strong>", StringComparison.Ordinal);
        var who = about.IndexOf("Who I am", StringComparison.Ordinal);
        Assert.True(photo > 0 && photo < thesis && thesis < who);
        Assert.Contains("<strong>Hogyan kerül az AI egy valós fejlesztési folyamatba úgy, hogy közben nem veszítjük el az irányítást: workflow-k, korlátok és az alattuk lévő infrastruktúra.</strong>", about);
        Assert.Contains("<strong>AI-augmented workflow</strong>", about);
        Assert.Contains("<strong>LLM infrastructure in .NET</strong>", about);
    }

    [Fact]
    public void Every_page_with_a_description_has_a_hungarian_one()
    {
        var bad = Directory.GetFiles(Path.Combine(TestPaths.RepoRoot, "content"), "*.md", SearchOption.AllDirectories)
            .Select(f => (File: Path.GetFileName(f), Meta: MarkdownDslParser.Parse(f).Metadata))
            .Where(p => !string.IsNullOrWhiteSpace(p.Meta.Description) && string.IsNullOrWhiteSpace(p.Meta.DescriptionHu))
            .Select(p => p.File).ToList();
        Assert.True(bad.Count == 0, "Missing description_hu: " + string.Join(", ", bad));
    }

    private const int TakeawaysMinMinutes = 3;

    private static IEnumerable<(string File, string Lang, string Markdown)> TakeawayBlocks() =>
        Posts().SelectMany(p => p.Doc.Sections.Where(s => s.Key == "takeaways")
            .SelectMany(s => s.Languages.Values.Select(b => (p.File, b.Language, b.Markdown))));

    private static List<string> NonEmptyLines(string markdown) =>
        markdown.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Trim().Length > 0).ToList();

    [Fact]
    public void Long_posts_have_takeaways()
    {
        var bad = Posts()
            .Select(p => (p.File, Minutes: PageRenderer.Minutes(p.Doc, "en"), Has: p.Doc.Sections.Any(s => s.Key == PostChromeRenderer.TakeawaysKey)))
            .Where(p => p.Minutes > TakeawaysMinMinutes && !p.Has)
            .Select(p => $"{p.File} ({p.Minutes} min)").ToList();
        Assert.True(bad.Count == 0, $"Posts over {TakeawaysMinMinutes} min without a 'takeaways' section: " + string.Join(", ", bad));
    }

    [Fact]
    public void Takeaways_have_3_to_5_bullets()
    {
        var bad = TakeawayBlocks()
            .Select(b => (b.File, b.Lang, Count: NonEmptyLines(b.Markdown).Count(l => l.StartsWith("- "))))
            .Where(b => b.Count < 3 || b.Count > 5)
            .Select(b => $"{b.File} [{b.Lang}] has {b.Count}").ToList();
        Assert.True(bad.Count == 0, "Takeaways need 3-5 bullets: " + string.Join(", ", bad));
    }

    [Fact]
    public void Takeaways_bullet_counts_match()
    {
        var bad = TakeawayBlocks().GroupBy(b => b.File)
            .Select(g => (File: g.Key, Counts: g.Select(b => NonEmptyLines(b.Markdown).Count(l => l.StartsWith("- "))).Distinct().ToList()))
            .Where(g => g.Counts.Count > 1)
            .Select(g => g.File).ToList();
        Assert.True(bad.Count == 0, "EN/HU takeaway counts differ: " + string.Join(", ", bad));
    }

    [Fact]
    public void Takeaways_contain_only_a_flat_list()
    {
        var bad = TakeawayBlocks()
            .Where(b => NonEmptyLines(b.Markdown).Any(l => !l.StartsWith("- ")))
            .Select(b => $"{b.File} [{b.Lang}]").ToList();
        Assert.True(bad.Count == 0, "Takeaways must be plain '- ' bullets only: " + string.Join(", ", bad));
    }
}
