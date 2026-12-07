using System.Net;
using System.Text.RegularExpressions;

namespace WalterCms;

public sealed partial class SiteTemplates(IWebHostEnvironment environment, ILogger<SiteTemplates> logger)
{
    private readonly string root = Path.Combine(environment.ContentRootPath, "templates");

    [GeneratedRegex(@"\{\{(?:title|navigation|blocks|heading|content)\}\}")]
    private static partial Regex Tokens();

    public string[] Names() => Directory.EnumerateDirectories(root)
        .Select(directory => Path.GetFileName(directory))
        .Where(name => CmsStore.ValidSlug().IsMatch(name) && File.Exists(Path.Combine(root, name, "index.html")))
        .Order(StringComparer.Ordinal)
        .ToArray();

    public string Render(CmsPage page, List<CmsPage> pages)
    {
        var name = Names().Contains(page.Template, StringComparer.Ordinal) ? page.Template : "studio";
        var directory = Path.Combine(root, name);
        var layout = File.ReadAllText(Path.Combine(directory, "index.html"));
        var blockPath = Path.Combine(directory, "block.html");
        var blockLayout = File.Exists(blockPath) ? File.ReadAllText(blockPath) :
            "<section class=\"content-block\">{{heading}}{{content}}</section>";
        var navigation = string.Concat(pages.Where(item => item.Published && item.ShowInMenu)
            .OrderBy(item => item.MenuOrder).ThenBy(item => item.Title, StringComparer.OrdinalIgnoreCase)
            .Select(item => $"<a href=\"{WebUtility.HtmlEncode(CmsStore.Url(item))}\"{(item.Id == page.Id ? " aria-current=\"page\"" : "")}>{WebUtility.HtmlEncode(item.Title)}</a>"));
        var blocks = string.Concat(page.Blocks.Select(block => Tokens().Replace(blockLayout, match => match.Value switch
        {
            "{{heading}}" => block.Heading.Length == 0 ? "" : $"<h2>{WebUtility.HtmlEncode(block.Heading)}</h2>",
            "{{content}}" => block.Content.Length == 0 ? "" :
                $"<p>{WebUtility.HtmlEncode(block.Content).ReplaceLineEndings("<br>")}</p>",
            _ => match.Value
        })));

        if (!layout.Contains("{{blocks}}", StringComparison.Ordinal))
            logger.LogWarning("Template {Template} is missing the blocks placeholder", name);

        return Tokens().Replace(layout, match => match.Value switch
        {
            "{{title}}" => WebUtility.HtmlEncode(page.Title),
            "{{navigation}}" => navigation,
            "{{blocks}}" => blocks,
            _ => match.Value
        });
    }
}
