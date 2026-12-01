using System.Text.RegularExpressions;
using VVidman.BlogBuild;
using VVidman.BlogBuild.Renderers;

namespace BlogBuild.Tests;

public class PageRenderingTests : IClassFixture<SiteFixture>, IClassFixture<NoHuSiteFixture>, IClassFixture<TakeawaysSiteFixture>
{
    private readonly SiteFixture _site;
    private readonly NoHuSiteFixture _noHu;
    private readonly TakeawaysSiteFixture _tk;

    public PageRenderingTests(SiteFixture site, NoHuSiteFixture noHu, TakeawaysSiteFixture tk) { _site = site; _noHu = noHu; _tk = tk; }

    [Fact]
    public void Real_content_builds_without_errors() => Assert.True(_site.Report.Errors == 0, _site.Log);

    [Fact]
    public void Series_post_has_tree_pager_and_meta()
    {
        var html = _site.Read("posts/inferrouter-02.html");
        Assert.Contains("series-tree", html);
        Assert.Contains("aria-current=\"page\"", html);
        Assert.Contains("class=\"pager\"", html);
        Assert.Contains("2/4", html);
        Assert.Contains("min read", html);
        Assert.Contains("post-layout has-series", html);
    }

    [Fact]
    public void Series_tree_is_open_collapsible_details_with_name_and_position()
    {
        var html = _site.Read("posts/inferrouter-02.html");
        Assert.Matches("<details class=\"series-tree\" open>", html);
        Assert.Matches(new Regex("<summary>(?:(?!</summary>).)*InferRouter(?:(?!</summary>).)*2/4(?:(?!</summary>).)*</summary>", RegexOptions.Singleline), html);
        Assert.Contains("</details>", html);
        Assert.DoesNotContain("<aside class=\"series-tree\"", html);
    }

    [Fact]
    public void Js_collapses_series_tree_only_on_mobile()
    {
        var js = File.ReadAllText(Path.Combine(TestPaths.RepoRoot, "docs", "assets", "javascript", "site.js"));
        Assert.Contains("series-tree", js);
        Assert.Contains("(max-width: 760px)", js);
    }

    [Fact]
    public void Single_part_series_has_no_tree_pill_or_pager()
    {
        var html = _site.Read("posts/raglab-01.html");
        Assert.DoesNotContain("series-tree", html);
        Assert.DoesNotContain("1/1", html);
        Assert.DoesNotContain("class=\"pager\"", html);
        Assert.DoesNotContain("has-series", html);
    }

    [Fact]
    public void About_page_has_no_post_meta()
    {
        var html = _site.Read("about/index.html");
        Assert.DoesNotContain("post-meta", html);
        Assert.DoesNotContain("min read", html);
        Assert.DoesNotContain("pill", html);
        Assert.DoesNotContain("series-tree", html);
        Assert.Contains("page-layout", html);
    }

    [Fact]
    public void Missing_hu_title_falls_back_to_en()
    {
        var html = _noHu.Read("posts/nohu.html");
        var en = Regex.Match(html, "data-title-en=\"([^\"]*)\"").Groups[1].Value;
        var hu = Regex.Match(html, "data-title-hu=\"([^\"]*)\"").Groups[1].Value;
        Assert.NotEmpty(en);
        Assert.Equal(en, hu);
        Assert.Contains("&quot;quoted&quot; &amp; title", en);
        Assert.DoesNotContain("data-l=\"hu\"></span>", html);
        var h1 = Regex.Match(html, "<h1[^>]*>(.*?)</h1>", RegexOptions.Singleline).Groups[1].Value;
        Assert.DoesNotContain("data-l=", h1);
    }

    [Fact]
    public void Missing_hu_section_falls_back_to_en_content()
    {
        var html = _noHu.Read("posts/nohu.html");
        var hu = html.Substring(html.IndexOf("<div class=\"prose\" data-l=\"hu\">", StringComparison.Ordinal));
        Assert.Contains("Some English text.", hu);
    }

    [Fact]
    public void Literal_placeholders_in_posts_survive()
    {
        var slug = MarkdownDslParser.Parse(Path.Combine(TestPaths.RepoRoot, "content", "posts", "post_dslForSiteGenerator.md")).Metadata.Slug;
        var html = _site.Read(slug);
        Assert.Equal(0, _site.Report.Errors);
        Assert.Contains("&#123;&#123;", html);
    }

    [Fact]
    public void Html_lang_attributes_present()
    {
        var html = _site.Read("posts/inferrouter-02.html");
        Assert.Matches("<html[^>]*lang=\"en\"[^>]*data-lang=\"en\"[^>]*data-title-en=\"", html);
    }

    [Fact]
    public void Every_generated_page_has_an_h1()
    {
        foreach (var file in Directory.GetFiles(_site.Output, "*.html", SearchOption.AllDirectories)
                     .Where(f => !f.EndsWith(Path.Combine("posts", "index.html"))))
        {
            var html = File.ReadAllText(file);
            if (html.Contains("http-equiv=\"refresh\"")) continue; // redirect stubs have no content
            Assert.True(Regex.Matches(html, "<h1[ >]").Count >= 1, file);
        }
    }

    [Fact]
    public void Takeaways_box_renders_before_figure()
    {
        var html = _tk.Read("posts/tk-both.html");
        var box = html.IndexOf("class=\"takeaways\"", StringComparison.Ordinal);
        Assert.True(box > html.IndexOf("post-head", StringComparison.Ordinal));
        Assert.True(box < html.IndexOf("<figure", StringComparison.Ordinal));
    }

    [Fact]
    public void Takeaways_not_duplicated_in_prose()
    {
        var html = _tk.Read("posts/tk-both.html");
        Assert.DoesNotContain("data-key=\"takeaways\"", html);
        Assert.Equal(1, Regex.Matches(html, "First <strong>takeaway</strong>").Count);
    }

    [Fact]
    public void Takeaways_has_both_languages_and_label()
    {
        var html = _tk.Read("posts/tk-both.html");
        var box = html.Substring(html.IndexOf("<aside class=\"takeaways\"", StringComparison.Ordinal));
        box = box.Substring(0, box.IndexOf("</aside>", StringComparison.Ordinal));
        Assert.Contains("data-l=\"en\"", box);
        Assert.Contains("data-l=\"hu\"", box);
        Assert.Contains("Key takeaways", box);
        Assert.Contains("Főbb tanulságok", box);
        Assert.Contains("Első tanulság.", box);
        Assert.Contains("&#123;&#123;literal&#125;&#125;", box);
    }

    [Fact]
    public void Takeaways_box_is_labelled_by_its_bilingual_label()
    {
        // aria-labelledby makes the accessible name follow the visible language (the hidden span is skipped).
        var html = _tk.Read("posts/tk-both.html");
        Assert.Contains("<aside class=\"takeaways\" aria-labelledby=\"takeaways-label\">", html);
        Assert.Contains("<p class=\"takeaways-label\" id=\"takeaways-label\">", html);
        Assert.DoesNotContain("aria-label=\"Key takeaways\"", html);
    }

    [Fact]
    public void Takeaways_missing_hu_falls_back_to_en()
    {
        var html = _tk.Read("posts/tk-enonly.html");
        var box = html.Substring(html.IndexOf("<aside class=\"takeaways\"", StringComparison.Ordinal));
        var hu = box.Substring(box.IndexOf("<div data-l=\"hu\">", StringComparison.Ordinal));
        Assert.Contains("Only English one.", hu.Substring(0, hu.IndexOf("</aside>", StringComparison.Ordinal)));
    }

    [Fact]
    public void Post_without_takeaways_has_no_box()
    {
        var html = _tk.Read("posts/tk-none.html");
        Assert.DoesNotContain("takeaways", html);
        Assert.DoesNotContain("<aside", html);
    }

    [Fact]
    public void Reading_time_ignores_takeaways()
    {
        var withBox = MarkdownDslParser.Parse(Path.Combine(TestPaths.RepoRoot, "blog-build.Tests", "Fixtures", "takeaways", "posts", "both.md"));
        var body = new VVidman.BlogBuild.Models.PageDocument { Metadata = withBox.Metadata };
        foreach (var s in withBox.Sections.Where(s => s.Key != "takeaways")) body.AddSection(s);
        foreach (var lang in new[] { "en", "hu" })
            Assert.Equal(PageRenderer.Minutes(body, lang), PageRenderer.Minutes(withBox, lang));
    }
}
