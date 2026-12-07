using System.Text.Json;
using System.Text.RegularExpressions;

namespace WalterCms;

public sealed class CmsPage
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int Revision { get; set; }
    public string Title { get; set; } = "";
    public string Slug { get; set; } = "";
    public string Template { get; set; } = "studio";
    public bool Published { get; set; }
    public bool ShowInMenu { get; set; }
    public int MenuOrder { get; set; }
    public List<ContentBlock> Blocks { get; set; } = [];
}

public sealed class ContentBlock
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Heading { get; set; } = "";
    public string Content { get; set; } = "";
}

public sealed class CmsException(string message) : Exception(message);

public sealed partial class CmsStore(IWebHostEnvironment environment, IConfiguration configuration)
{
    private readonly string path = Path.GetFullPath(configuration["Cms:DataFile"] ?? "data/pages.json",
        environment.ContentRootPath);
    private readonly SemaphoreSlim gate = new(1, 1);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    [GeneratedRegex(@"\A[a-z0-9]+(?:-[a-z0-9]+)*\z")]
    internal static partial Regex ValidSlug();

    public async Task<List<CmsPage>> ReadAsync()
    {
        await gate.WaitAsync();
        try { return await LoadAsync(); }
        finally { gate.Release(); }
    }

    private async Task<List<CmsPage>> LoadAsync()
    {
        if (!File.Exists(path))
        {
            var seed = new List<CmsPage>
            {
                new()
                {
                    Title = "Welcome", Slug = "home", Published = true, ShowInMenu = true,
                    Blocks = [new() { Heading = "Make it yours", Content = "Edit this page or create a new one in the Walter admin." }]
                }
            };
            await WriteAsync(seed);
            return seed;
        }

        await using var stream = File.OpenRead(path);
        return await JsonSerializer.DeserializeAsync<List<CmsPage>>(stream, JsonOptions)
            ?? throw new InvalidDataException("The CMS data file must contain an array.");
    }

    public async Task<Guid> ApplyAsync(IFormCollection form, Guid pageId, SiteTemplates templates)
    {
        string Field(string name) => form[name].ToString();
        await gate.WaitAsync();
        try
        {
            var pages = await LoadAsync();
            var action = Field("operation");
            var page = action == "create" ? new CmsPage() :
                pages.Find(item => item.Id == pageId) ?? throw new CmsException("This page was deleted.");
            if (action != "create" &&
                (!int.TryParse(Field("revision"), out var revision) || revision != page.Revision))
                throw new CmsException("This page changed. Review the current version and try again.");

            switch (action)
            {
                case "create":
                case "page":
                    var title = Field("title").Trim();
                    var slug = Field("slug").Trim().ToLowerInvariant();
                    if (title.Length is 0 or > 120)
                        throw new CmsException("Enter a page title up to 120 characters.");
                    if (slug.Length is 0 or > 80 || !ValidSlug().IsMatch(slug) || slug == "walter")
                        throw new CmsException("Use letters, numbers and single hyphens for the slug. Walter is reserved.");
                    if (pages.Any(item => item.Id != page.Id && item.Slug == slug))
                        throw new CmsException("This slug is already in use.");
                    var template = Field("template");
                    if (!templates.Names().Contains(template, StringComparer.Ordinal))
                        throw new CmsException("Select an available template.");
                    if (!int.TryParse(Field("menuOrder"), out var order))
                        throw new CmsException("Enter a valid menu position.");
                    page.Title = title;
                    page.Slug = slug;
                    page.Template = template;
                    page.Published = Field("published") == "on";
                    page.ShowInMenu = Field("showInMenu") == "on";
                    page.MenuOrder = order;
                    if (action == "create")
                        pages.Add(page);
                    break;
                case "delete-page":
                    pages.Remove(page);
                    await WriteAsync(pages);
                    return Guid.Empty;
                case "add-block":
                    var newBlock = new ContentBlock();
                    UpdateBlock(newBlock, Field("heading"), Field("content"));
                    page.Blocks.Add(newBlock);
                    break;
                case "block":
                case "delete-block":
                case "up":
                case "down":
                    if (!Guid.TryParse(Field("block"), out var blockId))
                        throw new CmsException("Select a block.");
                    var index = page.Blocks.FindIndex(block => block.Id == blockId);
                    if (index < 0)
                        throw new CmsException("This block was deleted.");
                    if (action == "block")
                        UpdateBlock(page.Blocks[index], Field("heading"), Field("content"));
                    else if (action == "delete-block")
                        page.Blocks.RemoveAt(index);
                    else
                    {
                        var destination = action == "up" ? index - 1 : index + 1;
                        if (destination >= 0 && destination < page.Blocks.Count)
                            (page.Blocks[index], page.Blocks[destination]) = (page.Blocks[destination], page.Blocks[index]);
                    }
                    break;
                default:
                    throw new CmsException("Unknown operation.");
            }

            page.Revision++;
            await WriteAsync(pages);
            return page.Id;
        }
        finally { gate.Release(); }
    }

    private static void UpdateBlock(ContentBlock block, string heading, string content)
    {
        heading = heading.Trim();
        content = content.Trim();
        if (heading.Length > 120 || content.Length > 20000 || (heading.Length == 0 && content.Length == 0))
            throw new CmsException("Enter a heading or body. The limits are 120 and 20,000 characters.");
        block.Heading = heading;
        block.Content = content;
    }

    private async Task WriteAsync(List<CmsPage> pages)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            await using (var stream = File.Create(temporary))
                await JsonSerializer.SerializeAsync(stream, pages, JsonOptions);
            File.Move(temporary, path, overwrite: true);
        }
        finally { File.Delete(temporary); }
    }

    public static string Url(CmsPage page) => page.Slug == "home" ? "/" : $"/{page.Slug}";
}
